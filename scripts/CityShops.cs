using Godot;
using System;
using System.Collections.Generic;

namespace OpenWorldSeries;

/// <summary>Shopfronts in Tamil along the streets he walks: a shutter or an open doorway with goods, a step at
/// the kerb and the board above it. Boards are fitted to the wall they hang on and never run past it, and a
/// building too narrow to carry a legible board is skipped rather than given a floating sign. The goods on the
/// step are the shop's own trade - trays for a bakery, a fruit crate for a fruit shop, sacks and cartons for
/// provisions - and every panel, slat, sack and crate is one instance in a MultiMesh, so the whole street of
/// fronts costs a couple of dozen draw calls.</summary>
public partial class CityShops : Node3D
{
    public OpenWorldSeries.Main Game;
    public int ShopCount { get; private set; }
    public int BacklitCount { get; private set; }
    public int OpenCount { get; private set; }
    public int ClosedCount { get; private set; }
    public int PartGroups { get; private set; }
    public int PartInstances { get; private set; }
    public readonly List<Vector3> BoardPositions = new();
    public readonly List<Vector3> BoardFaces = new();
    public readonly List<float> BoardWidths = new();
    /// <summary>The fronts that stand open, so the street can put a tea stall in front of a real shop.</summary>
    public readonly List<(Vector3 pos, Vector3 face, Vector3 along, float width)> OpenFronts = new();

    private enum GoodsKind { None, Trays, Fruit, Sack, Packets, Pipes, Cloth, Bottles, Case }

    private sealed class Kind
    {
        public string Tamil;
        public Color Board;
        public Color Ink;
        public bool Backlit;
        public GoodsKind Goods;
    }

    private static readonly Kind[] Kinds =
    {
        new() { Tamil = "காபி கடை",          Board = new Color("f3e3b0"), Ink = new Color("b3251c"), Backlit = false, Goods = GoodsKind.Trays },
        new() { Tamil = "பேக்கரி",            Board = new Color("fbf7ee"), Ink = new Color("6d2b16"), Backlit = false, Goods = GoodsKind.Trays },
        new() { Tamil = "பழக்கடை",            Board = new Color("1f7a3a"), Ink = new Color("fdf6d8"), Backlit = false, Goods = GoodsKind.Fruit },
        new() { Tamil = "மொபைல் கடை",         Board = new Color("1b3f8f"), Ink = new Color("ffffff"), Backlit = true,  Goods = GoodsKind.Packets },
        new() { Tamil = "மளிகை கடை",          Board = new Color("f2c230"), Ink = new Color("22160a"), Backlit = false, Goods = GoodsKind.Sack },
        new() { Tamil = "வன்பொருள் கடை",      Board = new Color("4a4f57"), Ink = new Color("f4f4f0"), Backlit = false, Goods = GoodsKind.Pipes },
        new() { Tamil = "தையல்கடை",           Board = new Color("f0d3dd"), Ink = new Color("7a1d3d"), Backlit = false, Goods = GoodsKind.Cloth },
        new() { Tamil = "மருந்தகம்",          Board = new Color("f7f7f2"), Ink = new Color("0f7a3d"), Backlit = true,  Goods = GoodsKind.Bottles },
        new() { Tamil = "சாப்பாட்டு ஹோட்டல்",  Board = new Color("e8b52a"), Ink = new Color("9d1a12"), Backlit = true,  Goods = GoodsKind.Trays },
        new() { Tamil = "சலூன்",              Board = new Color("12457a"), Ink = new Color("f6f6f2"), Backlit = false, Goods = GoodsKind.Bottles },
        new() { Tamil = "தங்க நகைகள்",        Board = new Color("6b1113"), Ink = new Color("f0cf6a"), Backlit = true,  Goods = GoodsKind.Case },
        new() { Tamil = "ஏடிஎம்",             Board = new Color("10233d"), Ink = new Color("ffffff"), Backlit = true,  Goods = GoodsKind.None },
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
        BuildParts();
        GD.Print($"OWSSHOPS shops={ShopCount} open={OpenCount} shuttered={ClosedCount} backlit={BacklitCount} " +
                 $"kinds={Kinds.Length} font={(_font != null ? "NotoSansTamil-Bold" : "MISSING")}");
    }

    private void LoadWalls()
    {
        var meta = FileAccess.GetFileAsString("res://assets/city2/buildings_grid.json");
        var raw = FileAccess.GetFileAsBytes("res://assets/city2/buildings_grid.bin");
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
        var text = FileAccess.GetFileAsString("res://assets/city2/people.json");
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
                // the shopfront has to hang on a wall that is really there: a building with depth behind the
                // board, not a footprint cell with nothing built on it
                if (!WallAt(centre.X + across.X * 2.0f, centre.Y + across.Y * 2.0f)) continue;
                if (!WallAt(centre.X + across.X * 3.5f, centre.Y + across.Y * 3.5f)) continue;
                var boardAt = centre - across * 0.35f;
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
                // every metre of the board's width must be against wall, both ends included
                bool backed = true;
                for (float k = -0.5f; k <= 0.5f && backed; k += 0.25f)
                {
                    var p = centre + along * (width * k);
                    if (!WallAt(p.X, p.Y)) backed = false;
                }
                if (!backed) continue;
                var kind = Kinds[kindIndex % Kinds.Length];
                kindIndex++;
                bool open = (noise / 7) % 2 == 0;
                BuildFront(kind, new Vector3(boardAt.X, y, boardAt.Y), new Vector3(faceDir.X, 0f, faceDir.Y),
                           new Vector3(along.X, 0f, along.Y), width, open, noise);
                BoardPositions.Add(new Vector3(boardAt.X, y + 3.05f, boardAt.Y));
                BoardFaces.Add(new Vector3(faceDir.X, 0f, faceDir.Y));
                BoardWidths.Add(width);
                if (open)
                    OpenFronts.Add((new Vector3(boardAt.X, y, boardAt.Y), new Vector3(faceDir.X, 0f, faceDir.Y),
                                    new Vector3(along.X, 0f, along.Y), width));
                ShopCount++;
                if (kind.Backlit) BacklitCount++;
                if (open) OpenCount++; else ClosedCount++;
            }
        }
    }

    // ---- instanced street parts: one unit mesh per shape, one MultiMesh per shape + colour ----

    private static readonly Dictionary<string, PrimitiveMesh> Shapes = new();

    private static PrimitiveMesh UnitShape(string shape)
    {
        if (Shapes.TryGetValue(shape, out var cached)) return cached;
        PrimitiveMesh mesh = shape switch
        {
            "cyl" => new CylinderMesh { TopRadius = 0.5f, BottomRadius = 0.5f, Height = 1f, RadialSegments = 10, Rings = 1 },
            "cone" => new CylinderMesh { TopRadius = 0.1f, BottomRadius = 0.5f, Height = 1f, RadialSegments = 10, Rings = 1 },
            "sph" => new SphereMesh { Radius = 0.5f, Height = 1f, RadialSegments = 8, Rings = 5 },
            _ => new BoxMesh { Size = Vector3.One },
        };
        Shapes[shape] = mesh;
        return mesh;
    }

    private readonly Dictionary<string, (string shape, Color col, string finish, List<Transform3D> xf)> _parts = new();

    /// <summary>One instance of a street part. The size is carried in the transform's scale, so a thousand
    /// crates, slats and sacks of the same colour cost one draw call between them.</summary>
    private void Part(string shape, Color col, Transform3D shop, Vector3 localPos, Vector3 size,
                      Vector3 euler = default, string finish = "matt")
    {
        string key = shape + "|" + col.ToHtml() + "|" + finish;
        if (!_parts.TryGetValue(key, out var group))
        {
            group = (shape, col, finish, new List<Transform3D>());
            _parts[key] = group;
        }
        var basis = shop.Basis * Basis.FromEuler(euler).Scaled(size);
        group.xf.Add(new Transform3D(basis, shop * localPos));
    }

    private void BuildParts()
    {
        int groups = 0, instances = 0;
        foreach (var kv in _parts)
        {
            var group = kv.Value;
            if (group.xf.Count == 0) continue;
            var mm = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                Mesh = UnitShape(group.shape),
                InstanceCount = group.xf.Count,
            };
            for (int i = 0; i < group.xf.Count; i++) mm.SetInstanceTransform(i, group.xf[i]);
            bool metal = group.finish == "metal";
            var mat = new StandardMaterial3D
            {
                AlbedoColor = group.col,
                Roughness = metal ? 0.45f : 0.88f,
                Metallic = metal ? 0.35f : 0f,
            };
            AddChild(new MultiMeshInstance3D { Name = $"Parts{groups}", Multimesh = mm, MaterialOverride = mat });
            groups++;
            instances += group.xf.Count;
        }
        PartGroups = groups;
        PartInstances = instances;
        GD.Print($"OWSSHOPS parts groups={groups} instances={instances}");
    }

    private void BuildFront(Kind kind, Vector3 at, Vector3 face, Vector3 along, float width, bool open, int noise)
    {
        var root = new Node3D { Name = $"Shop{ShopCount}", Position = at, Rotation = new Vector3(0f, Mathf.Atan2(face.X, face.Z), 0f) };
        AddChild(root);
        var shop = root.Transform;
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
        var inside = new Color("14171b");
        Part("box", inside, shop, new Vector3(0f, 1.35f, -0.05f), new Vector3(openingWidth, openingHeight, 0.08f));
        if (open)
            Goods(kind, shop, openingWidth, noise);
        else
            Shutter(shop, openingWidth, openingHeight);
        // the step at the kerb, so the shop sits on the pavement rather than floating on the wall
        Part("box", new Color("9a9a94"), shop, new Vector3(0f, 0.08f, 0.45f), new Vector3(shopWidth + 0.2f, 0.16f, 0.85f));
    }

    /// <summary>A closed front: a steel panel ribbed with a lit slat over a dark groove, a bottom rail, side
    /// guides and the box the shutter rolls into, so it reads as shut rather than as a blank wall.</summary>
    private void Shutter(Transform3D shop, float w, float h)
    {
        Part("box", new Color("8b9197"), shop, new Vector3(0f, 1.35f, 0.02f), new Vector3(w, h, 0.06f), default, "metal");
        for (int i = 0; i < 10; i++)
        {
            float y = 0.24f + i * 0.245f;
            Part("box", new Color("aab1b7"), shop, new Vector3(0f, y, 0.058f), new Vector3(w - 0.03f, 0.075f, 0.03f), default, "metal");
            Part("box", new Color("565c62"), shop, new Vector3(0f, y + 0.12f, 0.05f), new Vector3(w - 0.03f, 0.05f, 0.02f));
        }
        Part("box", new Color("4a5056"), shop, new Vector3(0f, 0.1f, 0.06f), new Vector3(w, 0.13f, 0.09f), default, "metal");
        Part("box", new Color("3b4046"), shop, new Vector3(0f, 2.66f, 0.06f), new Vector3(w + 0.2f, 0.28f, 0.18f), default, "metal");
        foreach (float side in new[] { -1f, 1f })
            Part("box", new Color("4a5056"), shop, new Vector3(side * (w * 0.5f - 0.02f), 1.35f, 0.06f), new Vector3(0.07f, h, 0.1f), default, "metal");
    }

    /// <summary>The goods on the step, chosen by what the shop sells.</summary>
    private void Goods(Kind kind, Transform3D shop, float w, int noise)
    {
        float y0 = 0.16f, z = 0.5f;
        float half = Mathf.Max(0.22f, w * 0.5f - 0.42f);
        switch (kind.Goods)
        {
            case GoodsKind.Trays:
                Trays(shop, new Vector3(-half, y0, z));
                Carton(shop, new Vector3(half, y0, z));
                break;
            case GoodsKind.Fruit:
                FruitCrate(shop, new Vector3(-half, y0, z), noise);
                Sack(shop, new Vector3(half, y0, z));
                break;
            case GoodsKind.Sack:
                Sack(shop, new Vector3(-half, y0, z));
                Sack(shop, new Vector3(0f, y0, z + 0.06f));
                Carton(shop, new Vector3(half, y0, z));
                break;
            case GoodsKind.Packets:
                PacketRow(shop, new Vector3(0f, y0, z), noise);
                break;
            case GoodsKind.Pipes:
                Pipes(shop, new Vector3(0f, y0, z));
                Carton(shop, new Vector3(half, y0, z));
                break;
            case GoodsKind.Cloth:
                ClothRolls(shop, new Vector3(0f, y0, z), noise);
                break;
            case GoodsKind.Bottles:
                Bottles(shop, new Vector3(0f, y0, z), noise);
                break;
            case GoodsKind.Case:
                GlassCase(shop, new Vector3(0f, y0, z));
                PacketRow(shop, new Vector3(-half, y0, z), noise);
                break;
        }
    }

    /// <summary>A stack of flat bread trays with a few buns on the top one.</summary>
    private void Trays(Transform3D shop, Vector3 at)
    {
        for (int i = 0; i < 5; i++)
            Part("box", new Color("b6bbc0"), shop, at + new Vector3(0f, 0.03f + i * 0.055f, 0f),
                 new Vector3(0.66f, 0.05f, 0.46f), default, "metal");
        for (int i = 0; i < 4; i++)
            Part("sph", new Color("c98b4b"), shop, at + new Vector3(-0.21f + i * 0.14f, 0.33f, 0.02f),
                 new Vector3(0.13f, 0.1f, 0.13f));
    }

    private void Carton(Transform3D shop, Vector3 at)
    {
        Part("box", new Color("b98b52"), shop, at + new Vector3(0f, 0.18f, 0f), new Vector3(0.46f, 0.36f, 0.4f));
        Part("box", new Color("e4d6b8"), shop, at + new Vector3(0f, 0.365f, 0f), new Vector3(0.47f, 0.02f, 0.09f));
    }

    /// <summary>A jute sack, full and tied at the neck.</summary>
    private void Sack(Transform3D shop, Vector3 at)
    {
        var jute = new Color("c2a878");
        Part("cyl", jute, shop, at + new Vector3(0f, 0.24f, 0f), new Vector3(0.38f, 0.48f, 0.38f));
        Part("cone", jute, shop, at + new Vector3(0f, 0.53f, 0f), new Vector3(0.26f, 0.14f, 0.26f));
        Part("box", new Color("9c8558"), shop, at + new Vector3(0f, 0.6f, 0f), new Vector3(0.07f, 0.03f, 0.07f));
    }

    /// <summary>A crate of round fruit heaped above the rim.</summary>
    private void FruitCrate(Transform3D shop, Vector3 at, int noise)
    {
        var wood = CrateColours[noise % CrateColours.Length];
        Part("box", wood, shop, at + new Vector3(0f, 0.17f, 0f), new Vector3(0.54f, 0.34f, 0.44f));
        Part("box", wood.Lerp(Colors.Black, 0.25f), shop, at + new Vector3(0f, 0.34f, 0f), new Vector3(0.56f, 0.03f, 0.46f));
        var fruit = noise % 3 == 0 ? new Color("d8452c") : noise % 3 == 1 ? new Color("e8c22a") : new Color("5e8f2e");
        for (int i = 0; i < 6; i++)
        {
            float x = -0.16f + (i % 3) * 0.16f, zz = -0.09f + (i / 3) * 0.18f;
            Part("sph", fruit, shop, at + new Vector3(x, 0.4f, zz), new Vector3(0.14f, 0.14f, 0.14f));
        }
    }

    /// <summary>A rack of standing packets, the way a mobile or provision shop stacks its stock.</summary>
    private void PacketRow(Transform3D shop, Vector3 at, int noise)
    {
        Part("box", new Color("6d5238"), shop, at + new Vector3(0f, 0.36f, 0f), new Vector3(0.9f, 0.05f, 0.3f));
        var cols = new[] { new Color("d33b2f"), new Color("2f6fb3"), new Color("e0b52c"), new Color("3f8a45") };
        for (int i = 0; i < 6; i++)
            Part("box", cols[(noise + i) % cols.Length], shop, at + new Vector3(-0.35f + i * 0.14f, 0.49f, 0f),
                 new Vector3(0.11f, 0.22f, 0.05f));
    }

    /// <summary>A bundle of pipe lengths lying across the step.</summary>
    private void Pipes(Transform3D shop, Vector3 at)
    {
        var steel = new Color("9aa0a6");
        for (int i = 0; i < 3; i++)
            Part("cyl", steel, shop, at + new Vector3(0f, 0.13f + i * 0.11f, 0f), new Vector3(0.1f, 0.92f, 0.1f),
                 new Vector3(0f, 0f, Mathf.Pi * 0.5f), "metal");
    }

    /// <summary>Bolts of cloth standing on end, the tailor's stock.</summary>
    private void ClothRolls(Transform3D shop, Vector3 at, int noise)
    {
        var cols = new[] { new Color("b8323a"), new Color("2f6f4f"), new Color("c9a227"), new Color("2b4f8a") };
        for (int i = 0; i < 4; i++)
            Part("cyl", cols[(noise + i) % cols.Length], shop,
                 at + new Vector3(-0.27f + i * 0.18f, 0.14f + (i % 2) * 0.2f, 0f),
                 new Vector3(0.13f, 0.86f, 0.13f), new Vector3(0f, 0f, Mathf.Pi * 0.5f));
    }

    /// <summary>A row of medicine or lotion bottles on the step.</summary>
    private void Bottles(Transform3D shop, Vector3 at, int noise)
    {
        var cols = new[] { new Color("d9d2b6"), new Color("8a5b2a"), new Color("b23a2c"), new Color("e8e3d0") };
        for (int i = 0; i < 5; i++)
            Part("cyl", cols[(noise + i) % cols.Length], shop, at + new Vector3(-0.3f + i * 0.15f, 0.13f, 0f),
                 new Vector3(0.09f, 0.26f, 0.09f));
    }

    /// <summary>A lit glass display case, for the jeweller.</summary>
    private void GlassCase(Transform3D shop, Vector3 at)
    {
        Part("box", new Color("3a3f46"), shop, at + new Vector3(0f, 0.2f, 0f), new Vector3(0.8f, 0.4f, 0.4f));
        Part("box", new Color("bcd3dd"), shop, at + new Vector3(0f, 0.44f, 0f), new Vector3(0.82f, 0.1f, 0.42f));
    }
}
