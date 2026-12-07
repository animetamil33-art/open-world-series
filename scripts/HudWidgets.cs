using Godot;
namespace OpenWorldSeries;

/// <summary>Small code-drawn icons for the HUD (no image assets).</summary>
public partial class HudIcon : Control
{
    public enum Kind { Gear, Backpack, Log }
    public Kind Shape;
    public HudIcon() { MouseFilter = MouseFilterEnum.Ignore; }
    public override void _Draw()
    {
        var c = Size / 2f; float r = Mathf.Min(Size.X, Size.Y) / 2f;
        var white = new Color(1, 1, 1, 0.95f);
        switch (Shape)
        {
            case Kind.Gear:
                for (int i = 0; i < 8; i++)
                {
                    float a = i * Mathf.Tau / 8f;
                    var d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                    DrawLine(c + d * r * 0.55f, c + d * r * 0.88f, white, r * 0.28f);
                }
                DrawArc(c, r * 0.5f, 0, Mathf.Tau, 32, white, r * 0.2f);
                DrawCircle(c, r * 0.18f, white);
                break;
            case Kind.Backpack:
                DrawRect(new Rect2(c.X - r * 0.5f, c.Y - r * 0.35f, r, r * 1.1f), white, false, r * 0.17f);
                DrawArc(new Vector2(c.X, c.Y - r * 0.35f), r * 0.28f, Mathf.Pi, Mathf.Tau, 12, white, r * 0.16f);
                DrawRect(new Rect2(c.X - r * 0.3f, c.Y + r * 0.1f, r * 0.6f, r * 0.34f), white, false, r * 0.12f);
                break;
            case Kind.Log:
                var bark = new Color("8a5a2b"); var cut = new Color("d9b27a");
                DrawRect(new Rect2(c.X - r * 0.7f, c.Y - r * 0.3f, r * 1.3f, r * 0.6f), bark);
                DrawCircle(new Vector2(c.X + r * 0.6f, c.Y), r * 0.3f, cut);
                DrawArc(new Vector2(c.X + r * 0.6f, c.Y), r * 0.16f, 0, Mathf.Tau, 16, bark, 1.5f);
                break;
        }
    }
}

/// <summary>Round minimap. Terrain colours come from the same height function the world is built from; trees are drawn live (felled trees disappear). North is up; the arrow shows where the player faces.</summary>
public partial class Minimap : Control
{
    public Player Who;
    public System.Collections.Generic.List<ResourceGenerator> Trees;
    public const float ViewRadius = 70f;   // metres from the player to the map edge
    private TextureRect _tex;
    private ShaderMaterial _mat;
    // Local rolling window, independent of the streamed world's full extent.
    public static float MapSpan => 252f;
    private const int Pixels = 192;
    private ImageTexture _worldTex;
    private Image _building;
    private int _row;
    private Vector2 _mapCenter, _buildCenter;
    public Vector2 MapCenter => _mapCenter;
    public bool MapUpdating => _building != null;

    private static Color GroundColor(float wx, float wz)
    {
        float h = TerrainNoise.HeightAtFar(wx, wz);
        if (h < WorldSettings.WaterY) return new Color(0.16f, 0.38f, 0.62f);
        if (h < 1.2f) return new Color(0.82f, 0.75f, 0.52f);
        float k = Mathf.Clamp((h - 1.2f) / 16f, 0f, 1f);
        return new Color(0.30f, 0.58f, 0.26f).Lerp(new Color(0.62f, 0.60f, 0.46f), k * k);
    }
    private static void FillRows(Image img, Vector2 center, int first, int last)
    {
        for (int y = first; y < last; y++)
        for (int x = 0; x < Pixels; x++)
        {
            float wx = center.X - MapSpan / 2f + (x + 0.5f) * MapSpan / Pixels;
            float wz = center.Y - MapSpan / 2f + (y + 0.5f) * MapSpan / Pixels;
            img.SetPixel(x, y, GroundColor(wx, wz));
        }
    }
    private ImageTexture BuildWorldTexture()
    {
        using var img = Image.CreateEmpty(Pixels, Pixels, false, Image.Format.Rgba8);
        FillRows(img, Vector2.Zero, 0, Pixels);
        _worldTex = ImageTexture.CreateFromImage(img);
        return _worldTex;
    }
    public override void _ExitTree()
    {
        _building?.Dispose(); _building = null;
    }
    private void UpdateWindow()
    {
        var pos = new Vector2(Who.X, Who.Z);
        if (_building == null && Mathf.Max(Mathf.Abs(pos.X - _mapCenter.X), Mathf.Abs(pos.Y - _mapCenter.Y)) > 42f)
        {
            _buildCenter = new Vector2(Mathf.Round(pos.X / 42f) * 42f, Mathf.Round(pos.Y / 42f) * 42f);
            _building = Image.CreateEmpty(Pixels, Pixels, false, Image.Format.Rgba8);
            _row = 0;
        }
        if (_building == null) return;
        int end = Mathf.Min(_row + 16, Pixels);
        FillRows(_building, _buildCenter, _row, end); _row = end;
        if (_row == Pixels)
        {
            _worldTex.Update(_building);
            _mapCenter = _buildCenter;
            _building.Dispose(); _building = null;
        }
    }

    public Minimap()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        CustomMinimumSize = new Vector2(150, 150); Size = new Vector2(150, 150);
        _tex = new TextureRect { Texture = BuildWorldTexture(), MouseFilter = MouseFilterEnum.Ignore, StretchMode = TextureRect.StretchModeEnum.Scale, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize };
        _tex.TextureFilter = CanvasItem.TextureFilterEnum.Linear;
        _tex.SetAnchorsPreset(LayoutPreset.FullRect);
        var sh = new Shader();
        sh.Code = @"shader_type canvas_item;
uniform vec2 center = vec2(0.5);
uniform float half_extent = 0.17;
void fragment() {
    vec2 p = UV - vec2(0.5);
    float d = length(p);
    if (d > 0.5) discard;
    vec2 uv = center + p * 2.0 * half_extent;
    vec4 c = texture(TEXTURE, uv);
    COLOR = vec4(c.rgb, 1.0);
}";
        _mat = new ShaderMaterial { Shader = sh };
        _tex.Material = _mat;
        AddChild(_tex);
        var over = new MapOverlay { Map = this };
        over.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(over);
        _over = over;
    }
    private Control _over;

    public int DotsInRange()
    {
        int n = 0;
        if (Who == null || Trees == null) return 0;
        foreach (var t in Trees) if (t.Hp > 0 && new Vector2(t.X - Who.X, t.Z - Who.Z).Length() < ViewRadius * 0.9f) n++;
        return n;
    }

    public override void _Process(double delta)
    {
        if (Who == null || !Visible) return;
        UpdateWindow();
        float size = MapSpan;
        _mat.SetShaderParameter("center", new Vector2((Who.X - _mapCenter.X + size / 2f) / size, (Who.Z - _mapCenter.Y + size / 2f) / size));
        _mat.SetShaderParameter("half_extent", ViewRadius / size);
        _over?.QueueRedraw();
    }

    public void Paint(Control o)
    {
        var c = Size / 2f; float r = Size.X / 2f;
        if (Who != null && Trees != null)
        {
            float k = r / ViewRadius;
            foreach (var t in Trees)
            {
                if (t.Hp <= 0) continue;
                var d = new Vector2(t.X - Who.X, t.Z - Who.Z) * k;
                if (d.Length() > r - 4) continue;
                o.DrawCircle(c + d, 3f, new Color(0.03f, 0.2f, 0.06f));
            }
        }
        o.DrawArc(c, r - 1.5f, 0, Mathf.Tau, 48, new Color(1, 1, 1, 0.9f), 3f);
        o.DrawArc(c, r + 1.5f, 0, Mathf.Tau, 48, new Color(0.1f, 0.3f, 0.6f, 0.9f), 2f);
        // player arrow: facing = (-sin yaw, -cos yaw) in (x, z); screen up = -z
        float yaw = Who != null ? Who.Yaw : 0f;
        var f = new Vector2(-Mathf.Sin(yaw), -Mathf.Cos(yaw));
        var s = new Vector2(-f.Y, f.X);
        o.DrawColoredPolygon(new[] { c + f * 14f, c - f * 9f + s * 9f, c - f * 3f, c - f * 9f - s * 9f }, new Color(0.05f, 0.05f, 0.1f));
        o.DrawColoredPolygon(new[] { c + f * 11f, c - f * 7f + s * 7f, c - f * 2.5f, c - f * 7f - s * 7f }, new Color(1f, 0.85f, 0.1f));
        var font = ThemeDB.FallbackFont;
        o.DrawStringOutline(font, new Vector2(c.X - 6, 20), "N", HorizontalAlignment.Left, -1, 18, 5, new Color(0, 0, 0, 0.95f));
        o.DrawString(font, new Vector2(c.X - 6, 20), "N", HorizontalAlignment.Left, -1, 18, new Color(1, 1, 1, 1));
    }
}

/// <summary>Draws trees, ring, arrow and N on top of the map texture.</summary>
public partial class MapOverlay : Control
{
    public Minimap Map;
    public MapOverlay() { MouseFilter = MouseFilterEnum.Ignore; }
    public override void _Draw() { Map?.Paint(this); }
}
