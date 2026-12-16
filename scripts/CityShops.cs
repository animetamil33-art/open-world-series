using Godot;
using System;
using System.Collections.Generic;

namespace OpenWorldSeries;

/// <summary>Shopfronts in Tamil along the streets he walks: a shutter or an open doorway with goods, a step at
/// the kerb and the board above it. Boards are fitted to the wall they hang on and never run past it, and a
/// building too narrow to carry a legible board is skipped rather than given a floating sign.</summary>
public partial class CityShops : Node3D
{
    public OpenWorldSeries.Main Game;
    public int ShopCount { get; private set; }
    public int BacklitCount { get; private set; }
    public int OpenCount { get; private set; }
    public int ClosedCount { get; private set; }
    public readonly List<Vector3> BoardPositions = new();
    public readonly List<Vector3> BoardFaces = new();
    public readonly List<float> BoardWidths = new();

    private sealed class Kind
    {
        public string Tamil;
        public Color Board;
        public Color Ink;
        public bool Backlit;
    }

    private static readonly Kind[] Kinds =
    {
        new() { Tamil = "காபி கடை",          Board = new Color("f3e3b0"), Ink = new Color("b3251c"), Backlit = false },
        new() { Tamil = "பேக்கரி",            Board = new Color("fbf7ee"), Ink = new Color("6d2b16"), Backlit = false },
        new() { Tamil = "பழக்கடை",            Board = new Color("1f7a3a"), Ink = new Color("fdf6d8"), Backlit = false },
        new() { Tamil = "மொபைல் கடை",         Board = new Color("1b3f8f"), Ink = new Color("ffffff"), Backlit = true  },
        new() { Tamil = "மளிகை கடை",          Board = new Color("f2c230"), Ink = new Color("22160a"), Backlit = false },
        new() { Tamil = "வன்பொருள் கடை",      Board = new Color("4a4f57"), Ink = new Color("f4f4f0"), Backlit = false },
        new() { Tamil = "தையல்கடை",           Board = new Color("f0d3dd"), Ink = new Color("7a1d3d"), Backlit = false },
        new() { Tamil = "மருந்தகம்",          Board = new Color("f7f7f2"), Ink = new Color("0f7a3d"), Backlit = true  },
        new() { Tamil = "சாப்பாட்டு ஹோட்டல்",  Board = new Color("e8b52a"), Ink = new Color("9d1a12"), Backlit = true  },
        new() { Tamil = "சலூன்",              Board = new Color("12457a"), Ink = new Color("f6f6f2"), Backlit = false },
        new() { Tamil = "தங்க நகைகள்",        Board = new Color("6b1113"), Ink = new Color("f0cf6a"), Backlit = true  },
        new() { Tamil = "ஏடிஎம்",             Board = new Color("10233d"), Ink = new Color("ffffff"), Backlit = true  },
    };

    private static readonly Color[] CrateColours =
    {
        new Color("8a5a2b"), new Color("a8823c"), new Color("6f7f4a"), new Color("9c3f2f"), new Color("3f5f7f"),
    };

    private FontFile _font;
    private byte[] _wall;
    private int _gridN;
    private float _gridCell, _gridOrigin;
    private readonly List<(Vector2[] P, float[] Cum, float Len)> _walks = new();
    private int _seed = 7717;

    public override void _Ready()
    {
        _font = GD.Load<FontFile>("res://assets/fonts/NotoSansTamil-Bold.ttf");
        LoadWalls();
        LoadWalks();
        BuildShops();
        GD.Print($"OWSSHOPS shops={ShopCount} open={OpenCount} shuttered={ClosedCount} backlit={BacklitCount} " +
                 $"kinds={Kinds.Length} font={(_font != null ? "NotoSansTamil-Bold" : "MISSING")}");
    }

    private void LoadWalls()
    {
        var meta = FileAccess.GetFileAsString("res://assets/city/buildings_grid.json");
        var raw = FileAccess.GetFileAsBytes("res://assets/city/buildings_grid.bin");
        if (string.IsNullOrEmpty(meta) || raw == null || raw.Length == 0) return;
        var m = Json.ParseString(meta).AsGodotDictionary();
        _gridN = (int)m["n"].AsDouble();
        _gridCell = (float)m["cell"].AsDouble();
        _gridOrigin = (float)m["origin"].AsDouble();
        _wall = raw;
    }

    private bool WallAt(float x, float z)
    {
        if (_wall == null) return false;
        int i = Mathf.FloorToInt((x - _gridOrigin) / _gridCell);
        int j = Mathf.FloorToInt((z - _gridOrigin) / _gridCell);
        if (i < 0 || j < 0 || i >= _gridN || j >= _gridN) return false;
        return _wall[j * _gridN + i] != 0;
    }

    private void LoadWalks()
    {
        var text = FileAccess.GetFileAsString("res://assets/city/people.json");
        if (string.IsNullOrEmpty(text)) return;
        var json = Json.ParseString(text).AsGodotDictionary();
        foreach (var w in json["paths"].AsGodotArray())
        {
            var arr = w.AsGodotArray();
            if (arr.Count < 8) continue;
            var pts = new Vector2[arr.Count];
            for (int i = 0; i < arr.Count; i++)
            {
                var v = arr[i].AsGodotArray();
                pts[i] = new Vector2((float)v[0].AsDouble(), (float)v[1].AsDouble());
            }
            var cum = new float[pts.Length];
            float total = 0f;
            for (int i = 1; i < pts.Length; i++) { total += pts[i].DistanceTo(pts[i - 1]); cum[i] = total; }
            if (total < 30f) continue;
            _walks.Add((pts, cum, total));
        }
    }

    private Vector2 Sample((Vector2[] P, float[] Cum, float Len) w, float s, out Vector2 dir)
    {
        s = Mathf.Clamp(s, 0f, w.Len - 0.01f);
        int i = 1;
        while (i < w.Cum.Length - 1 && w.Cum[i] < s) i++;
        float segLen = Mathf.Max(0.01f, w.Cum[i] - w.Cum[i - 1]);
        float t = Mathf.Clamp((s - w.Cum[i - 1]) / segLen, 0f, 1f);
        dir = (w.P[i] - w.P[i - 1]).Normalized();
        return w.P[i - 1].Lerp(w.P[i], t);
    }

    /// <summary>How far the wall runs either side of an anchor, in metres, along the facade.</summary>
    private void WallSpan(Vector2 anchor, Vector2 along, out float left, out float right)
    {
        left = 0f; right = 0f;
        for (float d = 0.5f; d <= 6f; d += 0.5f)
        {
            if (!WallAt(anchor.X + along.X * d, anchor.Y + along.Y * d)) break;
            left = d;
        }
        for (float d = 0.5f; d <= 6f; d += 0.5f)
        {
            if (!WallAt(anchor.X - along.X * d, anchor.Y - along.Y * d)) break;
            right = d;
        }
    }

    private void BuildShops()
    {
        int kindIndex = 0;
        foreach (var w in _walks)
        {
            for (float s = 6f; s < w.Len - 6f; s += 14f)
            {
                if (ShopCount >= 180) break;
                var at = Sample(w, s, out var dir);
                if (at.Length() > 560f) continue;
                var across = new Vector2(dir.Y, -dir.X);
                Vector2 wallAt = Vector2.Zero; bool found = false;
                for (float d = 2.5f; d <= 6.5f && !found; d += 0.5f)
                {
                    var probe = at + across * d;
                    if (WallAt(probe.X, probe.Y)) { wallAt = probe; found = true; }
                }
                if (!found) continue;
                var faceDir = -across;                       // board faces the pavement
                var along = new Vector2(-faceDir.Y, faceDir.X);
                WallSpan(wallAt, along, out float left, out float right);
                float span = left + right + 1.0f;             // the grid cell the anchor sits in, plus both runs
                // a house is not a shop: a commercial frontage is wide, and anything narrower is left alone
                if (span < 7.0f) continue;
                var centre = wallAt + along * ((right - left) * 0.5f);
                var boardAt = centre - across * 0.9f;
                float y = MapImport.HeightAt(boardAt.X, boardAt.Y);
                if (y < WorldSettings.WaterY + 0.6f) continue;
                bool clash = false;
                foreach (var placed in BoardPositions)
                    if (new Vector2(placed.X - boardAt.X, placed.Z - boardAt.Y).Length() < span * 0.5f + 2f) { clash = true; break; }
                if (clash) continue;
                _seed = _seed * 1103515245 + 12345;
                int noise = Math.Abs(_seed >> 16);
                // the board fits inside the wall, and if that leaves it too small to read, the shop is skipped
                float width = Mathf.Min(span - 1.0f, 3.4f + noise % 4 * 0.4f);
                if (width < 2.8f) continue;
                var kind = Kinds[kindIndex % Kinds.Length];
                kindIndex++;
                bool open = (noise / 7) % 2 == 0;
                BuildFront(kind, new Vector3(boardAt.X, y, boardAt.Y), new Vector3(faceDir.X, 0f, faceDir.Y),
                           new Vector3(along.X, 0f, along.Y), width, open, noise);
                BoardPositions.Add(new Vector3(boardAt.X, y + 3.05f, boardAt.Y));
                BoardFaces.Add(new Vector3(faceDir.X, 0f, faceDir.Y));
                BoardWidths.Add(width);
                ShopCount++;
                if (kind.Backlit) BacklitCount++;
                if (open) OpenCount++; else ClosedCount++;
            }
        }
    }

    private void BuildFront(Kind kind, Vector3 at, Vector3 face, Vector3 along, float width, bool open, int noise)
    {
        var root = new Node3D { Name = $"Shop{ShopCount}", Position = at, Rotation = new Vector3(0f, Mathf.Atan2(face.X, face.Z), 0f) };
        AddChild(root);
        float shopWidth = width + 0.6f;
        // the board, painted or lit from inside
        var boardMat = new StandardMaterial3D
        {
            AlbedoColor = kind.Board,
            Roughness = kind.Backlit ? 0.35f : 0.8f,
            ShadingMode = kind.Backlit ? BaseMaterial3D.ShadingModeEnum.Unshaded : BaseMaterial3D.ShadingModeEnum.PerPixel,
            EmissionEnabled = kind.Backlit,
            Emission = kind.Board,
            EmissionEnergyMultiplier = kind.Backlit ? 1.35f : 0f,
        };
        root.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(width, 1.0f + noise % 3 * 0.1f, 0.12f) },
            MaterialOverride = boardMat,
            Position = new Vector3(0f, 3.05f, 0f),
        });
        var frameMat = new StandardMaterial3D { AlbedoColor = new Color("20232a"), Roughness = 0.7f };
        foreach (float edge in new[] { -1f, 1f })
            root.AddChild(new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(width + 0.12f, 0.09f, 0.16f) },
                MaterialOverride = frameMat,
                Position = new Vector3(0f, 3.05f + edge * 0.55f, 0.01f),
            });
        const int fontSize = 96;
        float pixelSize = 0.0062f;
        if (_font != null)
        {
            var px = _font.GetStringSize(kind.Tamil, HorizontalAlignment.Left, -1f, fontSize);
            float textMetres = px.X * pixelSize;
            if (textMetres > width * 0.86f && textMetres > 0.01f) pixelSize *= width * 0.86f / textMetres;
        }
        root.AddChild(new Label3D
        {
            Text = kind.Tamil,
            Font = _font,
            FontSize = fontSize,
            PixelSize = pixelSize,
            Modulate = kind.Ink,
            Shaded = !kind.Backlit,
            DoubleSided = false,
            Position = new Vector3(0f, 3.05f, 0.08f),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmaps,
        });
        // the shopfront itself, under the board
        float openingWidth = shopWidth - 0.5f, openingHeight = 2.5f;
        if (open)
        {
            var inside = new StandardMaterial3D { AlbedoColor = new Color("14171b"), Roughness = 1f };
            root.AddChild(new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(openingWidth, openingHeight, 0.08f) },
                MaterialOverride = inside,
                Position = new Vector3(0f, 1.35f, -0.05f),
            });
            // goods stacked at the door
            int crates = 2 + noise % 3;
            for (int i = 0; i < crates; i++)
            {
                float cw = 0.45f + (noise >> (i + 2)) % 3 * 0.12f;
                float cx = -openingWidth * 0.5f + 0.45f + i * (openingWidth - 0.9f) / Mathf.Max(1, crates - 1);
                var crate = new MeshInstance3D
                {
                    Mesh = new BoxMesh { Size = new Vector3(cw, cw * 0.8f, cw * 0.9f) },
                    MaterialOverride = new StandardMaterial3D { AlbedoColor = CrateColours[(noise + i) % CrateColours.Length], Roughness = 0.9f },
                    Position = new Vector3(cx, cw * 0.4f + 0.12f, 0.32f),
                };
                root.AddChild(crate);
            }
        }
        else
        {
            // a closed roller shutter, ribbed, with its box above
            var shutterMat = new StandardMaterial3D { AlbedoColor = new Color("8f9499"), Roughness = 0.55f, Metallic = 0.35f };
            root.AddChild(new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(openingWidth, openingHeight, 0.06f) },
                MaterialOverride = shutterMat,
                Position = new Vector3(0f, 1.35f, 0.02f),
            });
            var ribMat = new StandardMaterial3D { AlbedoColor = new Color("767b80"), Roughness = 0.6f, Metallic = 0.3f };
            for (int i = 0; i < 9; i++)
                root.AddChild(new MeshInstance3D
                {
                    Mesh = new BoxMesh { Size = new Vector3(openingWidth, 0.05f, 0.05f) },
                    MaterialOverride = ribMat,
                    Position = new Vector3(0f, 0.25f + i * 0.27f, 0.06f),
                });
            root.AddChild(new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(openingWidth + 0.2f, 0.28f, 0.16f) },
                MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color("3b4046"), Roughness = 0.7f },
                Position = new Vector3(0f, 2.68f, 0.06f),
            });
        }
        // the step at the kerb, so the shop sits on the pavement rather than floating on the wall
        root.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(shopWidth + 0.2f, 0.16f, 0.85f) },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color("9a9a94"), Roughness = 0.9f },
            Position = new Vector3(0f, 0.08f, 0.45f),
        });
    }
}
