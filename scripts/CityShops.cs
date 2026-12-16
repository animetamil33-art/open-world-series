using Godot;
using System;
using System.Collections.Generic;

namespace OpenWorldSeries;

/// <summary>Shop boards in Tamil along the streets he walks. A painted or backlit band across the shopfront at
/// first floor level, on the buildings that already line the pavement, with the lettering shaped by a real Tamil
/// font so it reads as Tamil and not as boxes.</summary>
public partial class CityShops : Node3D
{
    public OpenWorldSeries.Main Game;
    public int ShopCount { get; private set; }
    public readonly List<Vector3> BoardPositions = new();
    public readonly List<Vector3> BoardFaces = new();
    public int BacklitCount { get; private set; }

    private sealed class Kind
    {
        public string Tamil;
        public Color Board;
        public Color Ink;
        public bool Backlit;
    }

    // the shops a Tamil Nadu street actually has, with the wording that goes on the board
    private static readonly Kind[] Kinds =
    {
        new() { Tamil = "காபி கடை",         Board = new Color("f3e3b0"), Ink = new Color("b3251c"), Backlit = false },
        new() { Tamil = "பேக்கரி",           Board = new Color("fbf7ee"), Ink = new Color("6d2b16"), Backlit = false },
        new() { Tamil = "பழக்கடை",           Board = new Color("1f7a3a"), Ink = new Color("fdf6d8"), Backlit = false },
        new() { Tamil = "மொபைல் கடை",        Board = new Color("1b3f8f"), Ink = new Color("ffffff"), Backlit = true  },
        new() { Tamil = "மளிகை கடை",         Board = new Color("f2c230"), Ink = new Color("22160a"), Backlit = false },
        new() { Tamil = "வன்பொருள் கடை",     Board = new Color("4a4f57"), Ink = new Color("f4f4f0"), Backlit = false },
        new() { Tamil = "தையல்கடை",          Board = new Color("f0d3dd"), Ink = new Color("7a1d3d"), Backlit = false },
        new() { Tamil = "மருந்தகம்",         Board = new Color("f7f7f2"), Ink = new Color("0f7a3d"), Backlit = true  },
        new() { Tamil = "சாப்பாட்டு ஹோட்டல்", Board = new Color("e8b52a"), Ink = new Color("9d1a12"), Backlit = true  },
        new() { Tamil = "சலூன்",             Board = new Color("12457a"), Ink = new Color("f6f6f2"), Backlit = false },
        new() { Tamil = "தங்க நகைகள்",       Board = new Color("6b1113"), Ink = new Color("f0cf6a"), Backlit = true  },
        new() { Tamil = "ஏடிஎம்",            Board = new Color("10233d"), Ink = new Color("ffffff"), Backlit = true  },
    };

    private FontFile _font;
    private byte[] _wall;
    private int _gridN;
    private float _gridCell, _gridOrigin;
    private readonly List<(Vector2[] P, float[] Cum, float Len)> _walks = new();

    public override void _Ready()
    {
        _font = GD.Load<FontFile>("res://assets/fonts/NotoSansTamil-Bold.ttf");
        LoadWalls();
        LoadWalks();
        BuildBoards();
        GD.Print($"OWSSHOPS shops={ShopCount} backlit={BacklitCount} painted={ShopCount - BacklitCount} kinds={Kinds.Length} " +
                 $"font={(_font != null ? "NotoSansTamil-Bold" : "MISSING")}");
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

    private void BuildBoards()
    {
        int kindIndex = 0;
        int seed = 7717;
        foreach (var w in _walks)
        {
            for (float s = 6f; s < w.Len - 6f; s += 14f)
            {
                var at = Sample(w, s, out var dir);
                if (ShopCount >= 180) break;
                if (at.Length() > 560f) continue;
                var across = new Vector2(dir.Y, -dir.X);
                // the building side of the pavement: walk out until a wall cell is found within 6 m
                Vector2 wallAt = Vector2.Zero; bool found = false;
                for (float d = 2.5f; d <= 6.5f && !found; d += 0.5f)
                {
                    var probe = at + across * d;
                    if (WallAt(probe.X, probe.Y)) { wallAt = probe; found = true; }
                }
                if (!found) continue;
                // stand the board a little in front of that wall face, facing the pavement
                var faceDir = -across;
                var boardAt = wallAt - across * 0.9f;
                bool clash = false;
                foreach (var placed in BoardPositions)
                    if (new Vector2(placed.X - boardAt.X, placed.Z - boardAt.Y).Length() < 5.5f) { clash = true; break; }
                if (clash) continue;
                float y = MapImport.HeightAt(boardAt.X, boardAt.Y);
                if (y < WorldSettings.WaterY + 0.6f) continue;
                seed = seed * 1103515245 + 12345;
                var kind = Kinds[kindIndex % Kinds.Length];
                kindIndex++;
                // how much unbroken wall there is either side of the anchor: the board may not run past the building
                var along = new Vector2(-faceDir.Y, faceDir.X);
                float half = 0f;
                for (float d = 0.6f; d <= 2.6f; d += 0.4f)
                {
                    if (!WallAt(wallAt.X + along.X * d, wallAt.Y + along.Y * d)) break;
                    half = d;
                }
                float halfB = 0f;
                for (float d = 0.6f; d <= 2.6f; d += 0.4f)
                {
                    if (!WallAt(wallAt.X - along.X * d, wallAt.Y - along.Y * d)) break;
                    halfB = d;
                }
                float span = half + halfB + 1.0f;
                if (span < 2.6f) continue;
                float width = Mathf.Min(span - 0.3f, 3.2f + (Math.Abs(seed >> 16) % 4) * 0.5f);
                float height = 1.0f + (Math.Abs(seed >> 8) % 3) * 0.16f;
                MakeBoard(kind, new Vector3(boardAt.X, y + 3.15f, boardAt.Y), new Vector3(faceDir.X, 0f, faceDir.Y), width, height);
                BoardPositions.Add(new Vector3(boardAt.X, y + 3.6f, boardAt.Y));
                BoardFaces.Add(new Vector3(faceDir.X, 0f, faceDir.Y));
                ShopCount++;
                if (kind.Backlit) BacklitCount++;
            }
        }
    }

    private void MakeBoard(Kind kind, Vector3 at, Vector3 face, float width, float height)
    {
        var root = new Node3D { Name = $"Shop{ShopCount}", Position = at, Rotation = new Vector3(0f, Mathf.Atan2(face.X, face.Z), 0f) };
        AddChild(root);
        // the board itself: a thin slab, painted or lit from inside
        var boardMat = new StandardMaterial3D
        {
            AlbedoColor = kind.Board,
            Roughness = kind.Backlit ? 0.35f : 0.8f,
            ShadingMode = kind.Backlit ? BaseMaterial3D.ShadingModeEnum.Unshaded : BaseMaterial3D.ShadingModeEnum.PerPixel,
            EmissionEnabled = kind.Backlit,
            Emission = kind.Board,
            EmissionEnergyMultiplier = kind.Backlit ? 1.35f : 0f,
        };
        var slab = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(width, height, 0.12f) },
            MaterialOverride = boardMat,
            Position = new Vector3(0f, 0f, 0f),
        };
        root.AddChild(slab);
        // a dark frame line under and over it, so it reads as a board and not a painted wall
        var frameMat = new StandardMaterial3D { AlbedoColor = new Color("20232a"), Roughness = 0.7f };
        foreach (float edge in new[] { -1f, 1f })
        {
            root.AddChild(new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(width + 0.12f, 0.09f, 0.16f) },
                MaterialOverride = frameMat,
                Position = new Vector3(0f, edge * (height * 0.5f + 0.05f), 0.01f),
            });
        }
        const int fontSize = 96;
        float pixelSize = 0.0062f;
        if (_font != null)
        {
            var px = _font.GetStringSize(kind.Tamil, HorizontalAlignment.Left, -1f, fontSize);
            float textMetres = px.X * pixelSize;
            if (textMetres > width * 0.88f && textMetres > 0.01f) pixelSize *= width * 0.88f / textMetres;
        }
        var label = new Label3D
        {
            Text = kind.Tamil,
            Font = _font,
            FontSize = fontSize,
            PixelSize = pixelSize,
            Modulate = kind.Ink,
            OutlineSize = 0,
            NoDepthTest = false,
            Shaded = !kind.Backlit,
            DoubleSided = false,
            Position = new Vector3(0f, 0f, 0.08f),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmaps,
        };
        root.AddChild(label);
        // (the lettering was already fitted to the board width from the font's own measurement)
    }
}
