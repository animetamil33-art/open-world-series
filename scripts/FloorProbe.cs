using Godot;
using System.Collections.Generic;

namespace OpenWorldSeries;

/// <summary>--owsfloor: the town floor was two map-wide duplicate planes sitting 1 cm above the real street.
/// Hide them, stand on the raised pavement at eye height looking along it, and take the same frame twice -
/// finish off, finish on - with the kerb, the road and a shopfront step in shot.</summary>
public partial class FloorProbe : Node
{
    public OpenWorldSeries.Main Game;
    private int _f;
    private int _pieceIndex = -1;
    private CityTiles _city;
    private readonly List<MeshInstance3D> _dupes = new();

    public override void _Process(double delta)
    {
        _f++;
        _city ??= Game?.GetNodeOrNull<CityTiles>("World/City");
        if (_city == null) { if (_f > 60) GetTree().Quit(); return; }
        if (_f == 12)
        {
            HideDuplicatePlanes(Game.GetTree().Root);
            GD.Print($"OWSFLOOR duplicate planes hidden={_dupes.Count}");
            foreach (var d in _dupes)
            {
                var a = d.GlobalTransform * d.GetAabb();
                var act = d.GetActiveMaterial(0);
                var tex = act is StandardMaterial3D st && st.AlbedoTexture != null ? st.AlbedoTexture.ResourcePath : "-";
                GD.Print($"OWSFLOOR dupe path={d.GetPath()} top={a.End.Y:F2} span=({a.Size.X:F0}x{a.Size.Z:F0}) " +
                         $"active={(act?.GetType().Name ?? "null")} tex={tex}");
            }
            float top = MapImport.HeightAt(-127f, 80.9f);   // road level at the old stand, which gave a clean grey street
            var stand = new Vector3(-127.0f, top + WorldSettings.EyeHeight, 80.9f);
            var pl = Game.PlayerNode;
            pl.Position = stand;
            pl.Yaw = Mathf.Atan2(1f, 0f);
            pl.Pitch = -0.15f;
            pl.MoveX = 0f; pl.MoveY = 0f;
            _city.GroundHit(new Vector3(stand.X, stand.Y + 6f, stand.Z), Vector3.Down, 60f, out var pn, out var ps, out var ph);
            _pieceIndex = _city.LastHitPiece;
            GD.Print($"OWSFLOOR under camera piece={pn} surface={ps} at=({ph.X:F1},{ph.Y:F2},{ph.Z:F1}) index={_pieceIndex}");
            GD.Print($"OWSFLOOR stand=({stand.X:F2},{stand.Y:F2},{stand.Z:F2}) yaw={pl.Yaw:F2} eye={WorldSettings.EyeHeight:F2}");
        }
        if (_f == 20)
        {
            using var im = Game.GetViewport().GetTexture().GetImage();
            im.SavePng("/downloads/city-pave-plain.png");
            GD.Print("OWSFLOOR saved plain");
        }
        if (_f == 26)
        {
            int g = _city.ApplyGroundMaterial(false, 0.75f, 0.55f);
            GD.Print($"OWSFLOOR pavement only town={g}");
        }
        if (_f == 32)
        {
            using var im = Game.GetViewport().GetTexture().GetImage();
            im.SavePng("/downloads/city-only-pavement.png");
            GD.Print("OWSFLOOR saved pavement-only");
        }
        if (_f == 36)
        {
            _city.ClearGroundMaterial();
            int r = _city.ApplyGroundMaterial(true, 0.62f, 0.34f);
            GD.Print($"OWSFLOOR asphalt only roads={r}");
        }
        if (_f == 42)
        {
            using var im = Game.GetViewport().GetTexture().GetImage();
            im.SavePng("/downloads/city-only-asphalt.png");
            GD.Print("OWSFLOOR saved asphalt-only");
        }
        if (_f == 44) _city.DumpPieceMaterial(_pieceIndex);
        if (_f == 48) GetTree().Quit();
    }

    private void DumpFirstMaterial(string pieceName)
    {
        foreach (var n in Game.GetTree().Root.FindChildren("*", "MeshInstance3D", true, false))
        {
            if (n is not MeshInstance3D mi || mi.Mesh is not ArrayMesh am || am.GetSurfaceCount() == 0) continue;
            var m = mi.GetSurfaceOverrideMaterial(0) as ShaderMaterial ?? mi.MaterialOverride as ShaderMaterial;
            if (m == null) continue;
            if (!(mi.GetPath().ToString().Length > 0)) continue;
            // only the piece we want: the material we built carries our two uniforms
            if (!m.Shader.ResourcePath.EndsWith("ground_axis.gdshader")) continue;
            if (mi.Name.ToString().Length < 0) continue;
            var a = mi.GlobalTransform * mi.GetAabb();
            GD.Print($"OWSMAT piece={pieceName} node={mi.GetPath()} span=({a.Size.X:F0}x{a.Size.Z:F0}) top={a.End.Y:F2} " +
                     $"texture_albedo={m.GetShaderParameter("texture_albedo")} paint_keep={m.GetShaderParameter("paint_keep")} " +
                     $"strength={m.GetShaderParameter("strength")} tiling={m.GetShaderParameter("tiling")} " +
                     $"mean_lum={m.GetShaderParameter("mean_lum")} band=({m.GetShaderParameter("band_lo")},{m.GetShaderParameter("band_hi")})");
            if (m.GetShaderParameter("top_tex").As<Texture2D>() is Texture2D t && t.GetImage() is Image im)
            {
                var c = im.GetPixel(im.GetWidth() / 2, im.GetHeight() / 2);
                GD.Print($"OWSMAT top_tex={t.ResourcePath} size={im.GetWidth()} centre=({c.R:F2},{c.G:F2},{c.B:F2})");
                if (pieceName == "Roads") im.SavePng("/downloads/tex-asphalt-generated.png");
                else im.SavePng("/downloads/tex-pavement-generated.png");
            }
            return;
        }
    }

    private void HideDuplicatePlanes(Node n)
    {
        if (n is MeshInstance3D mi && mi.Mesh != null)
        {
            var a = mi.GlobalTransform * mi.GetAabb();
            if (a.Size.X >= 700f && a.Size.Z >= 700f) { mi.Visible = false; _dupes.Add(mi); }
        }
        foreach (var c in n.GetChildren()) HideDuplicatePlanes(c);
    }
}
