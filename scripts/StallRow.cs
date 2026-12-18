using Godot;
using System.Collections.Generic;
using System.Text.Json;

namespace OpenWorldSeries;

/// <summary>Market stalls on the rows the map's own stall pieces stood on. The map's pieces are a canopy slab on
/// four 0.2 m posts with nothing else under it, which draws at distance as a ribbon floating over the pavement; these
/// replace them with a stall that has legs, a counter with goods on it, crates behind, a pitched canvas roof with an
/// overhang and a vendor standing at the counter. One mesh, one draw call.</summary>
public static class StallRow
{
    private static readonly List<Vector3> _v = new();
    private static readonly List<Color> _c = new();
    private static readonly List<int> _i = new();

    private static readonly Color Wood = new(0.42f, 0.29f, 0.17f);
    private static readonly Color WoodDark = new(0.30f, 0.20f, 0.12f);
    private static readonly Color TableTop = new(0.62f, 0.47f, 0.29f);
    private static readonly Color[] Canvas =
    {
        new(0.62f, 0.20f, 0.17f), new(0.17f, 0.36f, 0.26f), new(0.21f, 0.27f, 0.42f), new(0.74f, 0.62f, 0.38f),
    };
    private static readonly Color[] Goods =
    {
        new(0.78f, 0.22f, 0.16f), new(0.86f, 0.72f, 0.28f), new(0.26f, 0.46f, 0.28f),
        new(0.32f, 0.36f, 0.60f), new(0.82f, 0.52f, 0.20f), new(0.64f, 0.32f, 0.46f),
    };
    private static readonly Color[] Shirt =
    {
        new(0.72f, 0.68f, 0.58f), new(0.36f, 0.42f, 0.58f), new(0.58f, 0.30f, 0.28f), new(0.44f, 0.52f, 0.36f),
    };
    private static readonly Color Skin = new(0.60f, 0.44f, 0.32f);

    public static int Build(Node3D parent)
    {
        var spots = Load("res://assets/city2/stalls.json");
        if (spots.Count == 0) { GD.Print("OWSSTALLROW spots=0 (stalls.json missing)"); return 0; }
        _v.Clear(); _c.Clear(); _i.Clear();
        int built = 0;
        foreach (var s in spots)
        {
            float gy = StreetBuilder.SurfaceY(s.x, s.z);   // the plaza where there is one, else the pavement
            Stall(s.x, gy, s.z, s.w, s.d, built);
            built++;
        }
        if (_i.Count == 0) return 0;
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = _v.ToArray();
        arrays[(int)Mesh.ArrayType.Color] = _c.ToArray();
        arrays[(int)Mesh.ArrayType.Index] = _i.ToArray();
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        var mat = new StandardMaterial3D
        {
            AlbedoColor = Colors.White,
            VertexColorUseAsAlbedo = true,
            Roughness = 0.9f,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            SpecularMode = BaseMaterial3D.SpecularModeEnum.Disabled,
        };
        parent.AddChild(new MeshInstance3D { Name = "StallRow", Mesh = mesh, MaterialOverride = mat });
        GD.Print($"OWSSTALLROW stalls={built} verts={_v.Count} tris={_i.Count / 3}");
        return built;
    }

    public record Spot(float x, float z, float w, float d);

    private static List<Spot> Load(string path)
    {
        var list = new List<Spot>();
        var text = FileAccess.GetFileAsString(path);
        if (string.IsNullOrEmpty(text)) return list;
        using var doc = JsonDocument.Parse(text);
        foreach (var e in doc.RootElement.EnumerateArray())
        {
            list.Add(new Spot((float)e.GetProperty("x").GetDouble(), (float)e.GetProperty("z").GetDouble(),
                              (float)e.GetProperty("w").GetDouble(), (float)e.GetProperty("d").GetDouble()));
        }
        return list;
    }

    /// <summary>One stall: four posts, a counter with goods, crates behind, a pitched roof with an overhang, and the
    /// person working it.</summary>
    private static void Stall(float cx, float gy, float cz, float w, float d, int pick)
    {
        float hw = w * 0.5f, hd = d * 0.5f;
        var canvas = Canvas[pick % Canvas.Length];
        // posts, inset from the corners so the roof overhangs them
        for (int k = 0; k < 4; k++)
        {
            float px = cx + ((k & 1) == 0 ? -1f : 1f) * (hw - 0.18f);
            float pz = cz + ((k & 2) == 0 ? -1f : 1f) * (hd - 0.18f);
            Box(px, gy, pz, 0.14f, 2.42f, 0.14f, WoodDark);
        }
        // the counter along the front, with a lighter top and goods standing on it
        float frontZ = cz - hd + 0.62f;
        Box(cx, gy, frontZ, w - 0.55f, 0.86f, 0.68f, Wood);
        Box(cx, gy + 0.86f, frontZ, w - 0.45f, 0.07f, 0.76f, TableTop);
        int n = Mathf.Clamp(Mathf.RoundToInt(w / 0.85f), 3, 7);
        for (int g = 0; g < n; g++)
        {
            float t = (g + 0.5f) / n;
            float gx = cx - (w - 0.9f) * 0.5f + (w - 0.9f) * t;
            float gh = 0.26f + ((g * 7 + pick) % 3) * 0.04f;
            Box(gx, gy + 0.93f, frontZ - 0.06f, 0.30f, gh, 0.26f, Goods[(pick + g) % Goods.Length]);
        }
        // crates and sacks stacked at the back of the stall
        Box(cx - hw + 0.75f, gy, cz + hd - 0.65f, 0.62f, 0.55f, 0.55f, WoodDark);
        Box(cx - hw + 0.78f, gy + 0.55f, cz + hd - 0.62f, 0.5f, 0.42f, 0.46f, Wood);
        Box(cx + hw - 0.85f, gy, cz + hd - 0.7f, 0.55f, 0.72f, 0.5f, Wood);
        // a pitched canvas roof: eaves past the posts, ridge along the row, closed at both ends
        float eaveY = gy + 2.42f, ridgeY = gy + 3.24f, outX = hw + 0.30f, outZ = hd + 0.42f;
        var ridgeA = new Vector3(cx - outX, ridgeY, cz);
        var ridgeB = new Vector3(cx + outX, ridgeY, cz);
        Quad(new Vector3(cx - outX, eaveY, cz - outZ), new Vector3(cx + outX, eaveY, cz - outZ), ridgeB, ridgeA, canvas);
        Quad(new Vector3(cx + outX, eaveY, cz + outZ), new Vector3(cx - outX, eaveY, cz + outZ), ridgeA, ridgeB, canvas.Darkened(0.08f));
        // the hanging valance along both eaves, so the roof has an edge instead of a line
        Band(new Vector3(cx - outX, eaveY, cz - outZ), new Vector3(cx + outX, eaveY, cz - outZ), eaveY - 0.20f, eaveY, canvas.Darkened(0.18f));
        Band(new Vector3(cx + outX, eaveY, cz + outZ), new Vector3(cx - outX, eaveY, cz + outZ), eaveY - 0.20f, eaveY, canvas.Darkened(0.18f));
        // gable ends
        Tri(new Vector3(cx - outX, eaveY, cz - outZ), new Vector3(cx - outX, eaveY, cz + outZ), ridgeA, canvas.Darkened(0.12f));
        Tri(new Vector3(cx + outX, eaveY, cz + outZ), new Vector3(cx + outX, eaveY, cz - outZ), ridgeB, canvas.Darkened(0.12f));
        // the person working the stall, behind the counter
        float vx = cx + (pick % 2 == 0 ? -0.35f : 0.35f), vz = cz + 0.30f;
        var shirt = Shirt[pick % Shirt.Length];
        Box(vx, gy, vz, 0.30f, 0.82f, 0.24f, new Color(0.24f, 0.22f, 0.20f));   // legs
        Box(vx, gy + 0.82f, vz, 0.40f, 0.58f, 0.26f, shirt);                    // torso
        Box(vx - 0.27f, gy + 0.86f, vz - 0.10f, 0.12f, 0.46f, 0.14f, shirt);    // arms
        Box(vx + 0.27f, gy + 0.86f, vz - 0.10f, 0.12f, 0.46f, 0.14f, shirt);
        Box(vx, gy + 1.40f, vz, 0.21f, 0.24f, 0.21f, Skin);                     // head
        Box(vx, gy + 1.64f, vz, 0.23f, 0.07f, 0.23f, WoodDark);                 // hair
    }

    /// <summary>An axis-aligned box standing on y0.</summary>
    private static void Box(float cx, float y0, float cz, float sx, float sy, float sz, Color col)
    {
        float x0 = cx - sx * 0.5f, x1 = cx + sx * 0.5f;
        float z0 = cz - sz * 0.5f, z1 = cz + sz * 0.5f;
        float y1 = y0 + sy;
        Quad(new Vector3(x0, y1, z0), new Vector3(x1, y1, z0), new Vector3(x1, y1, z1), new Vector3(x0, y1, z1), col);            // top
        Quad(new Vector3(x0, y0, z1), new Vector3(x1, y0, z1), new Vector3(x1, y1, z1), new Vector3(x0, y1, z1), col.Darkened(0.06f));
        Quad(new Vector3(x1, y0, z0), new Vector3(x0, y0, z0), new Vector3(x0, y1, z0), new Vector3(x1, y1, z0), col.Darkened(0.10f));
        Quad(new Vector3(x0, y0, z0), new Vector3(x0, y0, z1), new Vector3(x0, y1, z1), new Vector3(x0, y1, z0), col.Darkened(0.14f));
        Quad(new Vector3(x1, y0, z1), new Vector3(x1, y0, z0), new Vector3(x1, y1, z0), new Vector3(x1, y1, z1), col.Darkened(0.14f));
    }

    /// <summary>A vertical band between two heights.</summary>
    private static void Band(Vector3 a, Vector3 b, float y0, float y1, Color col)
    {
        int i0 = _v.Count;
        _v.Add(new Vector3(a.X, y0, a.Z)); _v.Add(new Vector3(b.X, y0, b.Z));
        _v.Add(new Vector3(b.X, y1, b.Z)); _v.Add(new Vector3(a.X, y1, a.Z));
        for (int k = 0; k < 4; k++) _c.Add(col);
        _i.Add(i0); _i.Add(i0 + 1); _i.Add(i0 + 2);
        _i.Add(i0); _i.Add(i0 + 2); _i.Add(i0 + 3);
    }

    /// <summary>Any quad. The material draws both faces, so one winding is enough.</summary>
    private static void Quad(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Color col)
    {
        int i0 = _v.Count;
        _v.Add(p0); _v.Add(p1); _v.Add(p2); _v.Add(p3);
        for (int k = 0; k < 4; k++) _c.Add(col);
        _i.Add(i0); _i.Add(i0 + 1); _i.Add(i0 + 2);
        _i.Add(i0); _i.Add(i0 + 2); _i.Add(i0 + 3);
    }

    private static void Tri(Vector3 p0, Vector3 p1, Vector3 p2, Color col)
    {
        int i0 = _v.Count;
        _v.Add(p0); _v.Add(p1); _v.Add(p2);
        for (int k = 0; k < 3; k++) _c.Add(col);
        _i.Add(i0); _i.Add(i0 + 1); _i.Add(i0 + 2);
    }
}
