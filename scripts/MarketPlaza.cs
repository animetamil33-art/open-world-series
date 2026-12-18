using Godot;
using System.Collections.Generic;
using System.Text.Json;

namespace OpenWorldSeries;

/// <summary>Paving under the market rows. The map's own ground there is bare sand, so the 320 stalls stand in a field
/// instead of on a market square. This lays stone paving over the four blocks the stall rows occupy, between the
/// streets that cross the district, as one mesh in one draw call: stone slabs with joints, an edging band along the
/// block perimeter, and every block registered with the street surface so his feet stand on the paving he sees.</summary>
public static class MarketPlaza
{
    private static readonly List<Vector3> _v = new();
    private static readonly List<Color> _c = new();
    private static readonly List<int> _i = new();

    // warm granite setts, four tones so the field is laid stone rather than one flat colour
    private static readonly Color[] Slab =
    {
        new(0.50f, 0.46f, 0.40f), new(0.54f, 0.49f, 0.42f),
        new(0.46f, 0.43f, 0.38f), new(0.52f, 0.47f, 0.40f),
    };
    private static readonly Color Joint = new(0.33f, 0.31f, 0.28f);
    private static readonly Color Edge = new(0.41f, 0.38f, 0.34f);

    private const float SlabSize = 2.4f;     // a slab you could carry, so the joints read at street level
    private const float JointHalf = 0.055f;
    // The map's own ground over the market sits 0.30 m above the baked height field (measured at 18 points across the
    // district: min 0.30, max 0.30), so paving at pavement height would be buried under it. The plaza stands 9 cm above
    // the street pavement: a kerb up onto the square, which is what a paved market square has anyway.
    private const float GroundOffset = 0.30f;
    public const float Top = StreetBuilder.PaveY + GroundOffset + 0.03f;
    private const float SlabLift = 0.004f;   // the slab face above its own joint bed
    private const float EdgeBand = 2.4f;     // one slab of edging inside each block perimeter

    public static int Build(Node3D parent)
    {
        var spots = Load("res://assets/city2/stalls.json");
        if (spots.Count == 0) { GD.Print("OWSMARKETPLAZA spots=0 (stalls.json missing)"); return 0; }
        float minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
        foreach (var s in spots)
        {
            minX = Mathf.Min(minX, s.x); maxX = Mathf.Max(maxX, s.x);
            minZ = Mathf.Min(minZ, s.z); maxZ = Mathf.Max(maxZ, s.z);
        }

        _v.Clear(); _c.Clear(); _i.Clear();
        int blocks = 0, slabs = 0;
        float inset = StreetBuilder.RoadHalf + StreetBuilder.PavementWidth;
        for (int i = 0; i < StreetBuilder.NsX.Length - 1; i++)
        {
            for (int j = 0; j < StreetBuilder.EwZ.Length - 1; j++)
            {
                float x0 = StreetBuilder.NsX[i] + inset, x1 = StreetBuilder.NsX[i + 1] - inset;
                float z0 = StreetBuilder.EwZ[j] + inset, z1 = StreetBuilder.EwZ[j + 1] - inset;
                // only the blocks the stall rows stand in: the map's own market district
                if (x1 < minX - 4f || x0 > maxX + 4f || z1 < minZ - 4f || z0 > maxZ + 4f) continue;
                slabs += Block(x0, x1, z0, z1, i * 31 + j);
                StreetBuilder.Lifted.Add((x0, x1, z0, z1, Top));   // so his walk height is the paving he sees
                blocks++;
            }
        }
        if (_i.Count == 0) { GD.Print("OWSMARKETPLAZA blocks=0"); return 0; }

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
            Roughness = 0.92f,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            SpecularMode = BaseMaterial3D.SpecularModeEnum.Disabled,
        };
        parent.AddChild(new MeshInstance3D
        {
            Name = "MarketPlaza",
            Mesh = mesh,
            MaterialOverride = mat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
        GD.Print($"OWSMARKETPLAZA blocks={blocks} slabs={slabs} verts={_v.Count} tris={_i.Count / 3}");
        return blocks;
    }

    /// <summary>One block: a grid of slabs over the ground, each slab a stone face laid on a darker joint bed, so the
    /// joints show as lines rather than gaps. The outer band is the edging.</summary>
    private static int Block(float x0, float x1, float z0, float z1, int seed)
    {
        int nx = Mathf.Max(1, Mathf.RoundToInt((x1 - x0) / SlabSize));
        int nz = Mathf.Max(1, Mathf.RoundToInt((z1 - z0) / SlabSize));
        for (int i = 0; i < nx; i++)
        {
            for (int j = 0; j < nz; j++)
            {
                float ax = Mathf.Lerp(x0, x1, (float)i / nx), bx = Mathf.Lerp(x0, x1, (float)(i + 1) / nx);
                float az = Mathf.Lerp(z0, z1, (float)j / nz), bz = Mathf.Lerp(z0, z1, (float)(j + 1) / nz);
                bool edge = ax - x0 < EdgeBand || x1 - bx < EdgeBand || az - z0 < EdgeBand || z1 - bz < EdgeBand;
                var face = edge ? Edge : Slab[(i * 7 + j * 13 + seed) & 3];
                // the joint bed under the whole cell
                Quad(ax, az, bx, bz, Joint, Top);
                // the slab itself, inset by the joint, so the joint reads as a line between stones
                Quad(ax + JointHalf, az + JointHalf, bx - JointHalf, bz - JointHalf, face, Top + SlabLift);
            }
        }
        return nx * nz;
    }

    private static void Quad(float ax, float az, float bx, float bz, Color col, float top)
    {
        int i0 = _v.Count;
        _v.Add(new Vector3(ax, MapImport.HeightAt(ax, az) + top, az));
        _v.Add(new Vector3(bx, MapImport.HeightAt(bx, az) + top, az));
        _v.Add(new Vector3(bx, MapImport.HeightAt(bx, bz) + top, bz));
        _v.Add(new Vector3(ax, MapImport.HeightAt(ax, bz) + top, bz));
        for (int k = 0; k < 4; k++) _c.Add(col);
        // a horizontal face has to point up or it is backface-culled and the paving simply is not there
        _i.Add(i0); _i.Add(i0 + 1); _i.Add(i0 + 2);
        _i.Add(i0); _i.Add(i0 + 2); _i.Add(i0 + 3);
    }

    public record Spot(float x, float z);

    private static List<Spot> Load(string path)
    {
        var list = new List<Spot>();
        var text = FileAccess.GetFileAsString(path);
        if (string.IsNullOrEmpty(text)) return list;
        using var doc = JsonDocument.Parse(text);
        foreach (var e in doc.RootElement.EnumerateArray())
            list.Add(new Spot((float)e.GetProperty("x").GetDouble(), (float)e.GetProperty("z").GetDouble()));
        return list;
    }
}
