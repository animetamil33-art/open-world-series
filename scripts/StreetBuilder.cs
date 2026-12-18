using Godot;
using System.Collections.Generic;

namespace OpenWorldSeries;

/// <summary>Builds the street on the new map's own named grid: a carriageway that follows the ground, a pavement each
/// side with a kerb that reads as a step, lane markings and crossings. Geometry, not a colour quad laid over the
/// street: the road is built where the map's own street ribbons are, and those ribbons are hidden.</summary>
public static class StreetBuilder
{
    private static readonly List<Vector3> _v = new();
    private static readonly List<Color> _c = new();
    private static readonly List<int> _i = new();

    // the map's grid, from its own node names: NS_0-8 at 120 m spacing across x, EW_0-8 across z
    public static readonly float[] NsX = { -480f, -360f, -240f, -120f, 0f, 120f, 240f, 360f, 480f };
    public static readonly float[] EwZ = { -230f, -110f, 10f, 130f, 250f, 370f, 490f, 610f, 730f };

    public const float RoadHalf = 4.5f;      // 9 m carriageway, inside the map's 12 m ribbon
    public const float PavementWidth = 2.5f;
    public const float Kerb = 0.15f;         // the step between pavement and carriageway
    public const float RoadY = 0.09f;        // carriageway top above the map surface
    public const float PaveY = 0.24f;        // pavement top above the map surface
    public static bool Active;               // set once the surface mesh exists
    /// <summary>Paved aprons in front of the buildings: x0,x1,z0,z1 in world space, at pavement height, so the shop
    /// row meets paving instead of bare ground and the walk height steps onto it without a new lip.</summary>
    public static readonly System.Collections.Generic.List<(float x0, float x1, float z0, float z1)> Aprons = new();
    /// <summary>Paved areas that sit above the pavement: the market plaza. x0,x1,z0,z1 and the top above the map
    /// surface, so his feet stand on the stone he sees instead of 9 cm inside it.</summary>
    public static readonly System.Collections.Generic.List<(float x0, float x1, float z0, float z1, float top)> Lifted = new();
    public const float ZFromNs = -230f, ZToNs = 730f;
    public const float XFromEw = -480f, XToEw = 480f;

    /// <summary>Top of the street surface at x,z: carriageway, pavement, or the map itself off the street.
    /// The walk height reads this, so his feet stand on the surface the mesh draws.</summary>
    public static float SurfaceY(float x, float z)
    {
        float g = MapImport.HeightAt(x, z);
        float best = g;
        foreach (var a in Aprons)
            if (x >= a.x0 && x <= a.x1 && z >= a.z0 && z <= a.z1) { best = Mathf.Max(best, g + PaveY); break; }
        foreach (var a in Lifted)
            if (x >= a.x0 && x <= a.x1 && z >= a.z0 && z <= a.z1) { best = Mathf.Max(best, g + a.top); break; }
        for (int i = 0; i < NsX.Length; i++)
        {
            if (z < ZFromNs || z > ZToNs) continue;
            float d = Mathf.Abs(x - NsX[i]);
            if (d <= RoadHalf) best = Mathf.Max(best, g + RoadY);
            else if (d <= RoadHalf + PavementWidth) best = Mathf.Max(best, g + PaveY);
        }
        for (int i = 0; i < EwZ.Length; i++)
        {
            if (x < XFromEw || x > XToEw) continue;
            float d = Mathf.Abs(z - EwZ[i]);
            if (d <= RoadHalf) best = Mathf.Max(best, g + RoadY);
            else if (d <= RoadHalf + PavementWidth) best = Mathf.Max(best, g + PaveY);
        }
        return best;
    }

    public static int Build(Node3D parent)
    {
        _v.Clear(); _c.Clear(); _i.Clear();
        var rng = new System.Random(9173);
        int segs = 0;

        foreach (var x in NsX) segs += Strip(x, true, rng);
        foreach (var z in EwZ) segs += Strip(z, false, rng);
        // crossings on all four approaches to every intersection
        foreach (var x in NsX) foreach (var z in EwZ) Crossing(x, z);

        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = _v.ToArray();
        arrays[(int)Mesh.ArrayType.Normal] = Normals(_v);
        arrays[(int)Mesh.ArrayType.Color] = _c.ToArray();
        arrays[(int)Mesh.ArrayType.Index] = _i.ToArray();
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        var mat = new StandardMaterial3D
        {
            AlbedoColor = Colors.White,
            VertexColorUseAsAlbedo = true,
            Roughness = 0.95f,
            SpecularMode = BaseMaterial3D.SpecularModeEnum.Disabled,
        };
        mesh.SurfaceSetMaterial(0, mat);
        parent.AddChild(new MeshInstance3D { Name = "StreetSurface", Mesh = mesh, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        Active = true;
        GD.Print($"OWSTREETBUILD verts={_v.Count} tris={_i.Count / 3} segments={segs} roadHalf={RoadHalf} pavement={PavementWidth} kerb={Kerb}");
        return _i.Count / 3;
    }

    private static Vector3[] Normals(List<Vector3> v)
    {
        var n = new Vector3[v.Count];
        for (int k = 0; k < v.Count; k++) n[k] = Vector3.Up;
        return n;
    }

    /// <summary>One street: carriageway, kerb faces and pavements, following the terrain along its length. Heights are
    /// explicit: the road sits 2 cm above the ground, the paint 4.5 cm, and the pavement one kerb above the road, so
    /// there is no surface that can hide another.</summary>
    private static int Strip(float at, bool alongZ, System.Random rng)
    {
        const float PatchY = 0.105f, MarkY = 0.12f;
        float from = alongZ ? ZFromNs : XFromEw;
        float to = alongZ ? ZToNs : XToEw;
        const float step = 6f;
        int segs = 0;
        var side = alongZ ? Vector3.Right : Vector3.Forward;
        for (float s = from; s < to; s += step)
        {
            float s0 = s, s1 = Mathf.Min(s + step, to);
            bool nearJunction = false;
            foreach (var other in (alongZ ? EwZ : NsX))
                if (s1 > other - 9f && s0 < other + 9f) nearJunction = true;

            var a = alongZ ? new Vector3(at, 0f, s0) : new Vector3(s0, 0f, at);
            var b = alongZ ? new Vector3(at, 0f, s1) : new Vector3(s1, 0f, at);
            float g0 = MapImport.HeightAt(a.X, a.Z), g1 = MapImport.HeightAt(b.X, b.Z);
            float shade = 0.205f + ((float)rng.NextDouble() - 0.5f) * 0.035f;
            var road = new Color(shade, shade * 0.99f, shade * 0.97f);

            Quad(a - side * RoadHalf + Vector3.Up * (g0 + RoadY), b - side * RoadHalf + Vector3.Up * (g1 + RoadY),
                 b + side * RoadHalf + Vector3.Up * (g1 + RoadY), a + side * RoadHalf + Vector3.Up * (g0 + RoadY), road);
            segs++;

            if (rng.NextDouble() < 0.18)
            {
                float p0 = Mathf.Lerp(0.15f, 0.45f, (float)rng.NextDouble());
                float p1 = Mathf.Lerp(0.55f, 0.85f, (float)rng.NextDouble());
                float w = RoadHalf * Mathf.Lerp(0.25f, 0.6f, (float)rng.NextDouble());
                var pa = a.Lerp(b, p0); var pb = a.Lerp(b, p1);
                var pc = new Color(shade * 1.12f, shade * 1.11f, shade * 1.09f);
                Quad(pa - side * w + Vector3.Up * (g0 + PatchY), pb - side * w + Vector3.Up * (g1 + PatchY),
                     pb + side * w + Vector3.Up * (g1 + PatchY), pa + side * w + Vector3.Up * (g0 + PatchY), pc);
            }

            float t0 = (s0 - from) % 8f;
            if (t0 < 3f)
            {
                var l0 = a.Lerp(b, 0f); var l1 = a.Lerp(b, Mathf.Min(1f, (3f - t0) / step));
                var white = new Color(0.86f, 0.86f, 0.84f);
                const float half = 0.09f;
                Quad(l0 - side * half + Vector3.Up * (g0 + MarkY), l1 - side * half + Vector3.Up * (g1 + MarkY),
                     l1 + side * half + Vector3.Up * (g1 + MarkY), l0 + side * half + Vector3.Up * (g0 + MarkY), white);
            }

            if (nearJunction) continue;

            for (int sgn = -1; sgn <= 1; sgn += 2)
            {
                float inner = RoadHalf, outer = RoadHalf + PavementWidth;
                var pa = a + side * (sgn * inner); var pb = b + side * (sgn * inner);
                var qa = a + side * (sgn * outer); var qb = b + side * (sgn * outer);
                var pave = new Color(0.44f, 0.43f, 0.41f);
                Quad(pa + Vector3.Up * (g0 + PaveY), pb + Vector3.Up * (g1 + PaveY),
                     qb + Vector3.Up * (g1 + PaveY), qa + Vector3.Up * (g0 + PaveY), pave);
                // the kerb face is the step he sees and steps up
                var kerbCol = new Color(0.55f, 0.54f, 0.52f);
                if (sgn > 0)
                    Quad(pa + Vector3.Up * (g0 + RoadY), pb + Vector3.Up * (g1 + RoadY),
                         pb + Vector3.Up * (g1 + PaveY), pa + Vector3.Up * (g0 + PaveY), kerbCol);
                else
                    Quad(pb + Vector3.Up * (g1 + RoadY), pa + Vector3.Up * (g0 + RoadY),
                         pa + Vector3.Up * (g0 + PaveY), pb + Vector3.Up * (g1 + PaveY), kerbCol);
            }
        }
        return segs;
    }

    /// <summary>Stripes across each approach to a junction, painted just above the carriageway.</summary>
    private static void Crossing(float x, float z)
    {
        const float MarkY = 0.12f;
        float g = MapImport.HeightAt(x, z);
        var white = new Color(0.84f, 0.84f, 0.82f);
        const int stripes = 6;
        for (int k = 0; k < stripes; k++)
        {
            float o = -RoadHalf + 0.6f + k * 1.45f;
            foreach (float d in new[] { -7.5f, 7.5f })
            {
                Quad(new Vector3(x - RoadHalf + 0.4f, 0, z + d + o - 0.28f) + Vector3.Up * (g + MarkY),
                     new Vector3(x + RoadHalf - 0.4f, 0, z + d + o - 0.28f) + Vector3.Up * (g + MarkY),
                     new Vector3(x + RoadHalf - 0.4f, 0, z + d + o + 0.28f) + Vector3.Up * (g + MarkY),
                     new Vector3(x - RoadHalf + 0.4f, 0, z + d + o + 0.28f) + Vector3.Up * (g + MarkY), white);
            }
            foreach (float d in new[] { -7.5f, 7.5f })
            {
                Quad(new Vector3(x + d + o - 0.28f, 0, z - RoadHalf + 0.4f) + Vector3.Up * (g + MarkY),
                     new Vector3(x + d + o - 0.28f, 0, z + RoadHalf - 0.4f) + Vector3.Up * (g + MarkY),
                     new Vector3(x + d + o + 0.28f, 0, z + RoadHalf - 0.4f) + Vector3.Up * (g + MarkY),
                     new Vector3(x + d + o + 0.28f, 0, z - RoadHalf + 0.4f) + Vector3.Up * (g + MarkY), white);
            }
        }
    }

    /// <summary>Paving in front of the shopfronts: for every building footprint, the strip from the pavement edge to
    /// that building's own face, on the side it faces the street. It is built at pavement height so it meets the
    /// pavement flat, and every apron is registered so the walk height knows it is there.</summary>
    public static int BuildAprons(Node3D parent)
    {
        var boxes = CityPack.LoadBoxes("res://assets/city2/buildings.json");
        if (boxes.Count == 0) { GD.Print("OWSTREETAPRONS no boxes"); return 0; }
        _v.Clear(); _c.Clear(); _i.Clear();
        Aprons.Clear();
        var paving = new Color(0.63f, 0.615f, 0.585f);
        float outer = RoadHalf + PavementWidth;
        foreach (var b in boxes)
        {
            float cx = (b.Min.X + b.Max.X) * 0.5f, cz = (b.Min.Z + b.Max.Z) * 0.5f;
            float bestD = float.MaxValue, line = 0f;
            bool ns = true;
            foreach (var sx in NsX) { float d = Mathf.Abs(cx - sx); if (d < bestD) { bestD = d; line = sx; ns = true; } }
            foreach (var sz in EwZ) { float d = Mathf.Abs(cz - sz); if (d < bestD) { bestD = d; line = sz; ns = false; } }
            float x0, x1, z0, z1;
            if (ns)
            {
                bool east = cx > line;
                float near = east ? line + outer : line - outer;
                float face = east ? b.Min.X : b.Max.X;
                float gap = east ? face - near : near - face;
                if (gap < 1.2f) continue;
                // the apron runs half a metre under the wall, so there is no strip of bare ground at the shopfront
                // and no step down at the approach
                float into = east ? 0.5f : -0.5f;
                x0 = Mathf.Min(near, face + into); x1 = Mathf.Max(near, face + into);
                z0 = b.Min.Z - 0.7f; z1 = b.Max.Z + 0.7f;
            }
            else
            {
                bool south = cz > line;
                float near = south ? line + outer : line - outer;
                float face = south ? b.Min.Z : b.Max.Z;
                float gap = south ? face - near : near - face;
                if (gap < 1.2f) continue;
                float into = south ? 0.5f : -0.5f;
                z0 = Mathf.Min(near, face + into); z1 = Mathf.Max(near, face + into);
                x0 = b.Min.X - 0.7f; x1 = b.Max.X + 0.7f;
            }
            Aprons.Add((x0, x1, z0, z1));
            ApronGrid(x0, x1, z0, z1, paving);
        }
        if (_i.Count == 0) return 0;
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = _v.ToArray();
        arrays[(int)Mesh.ArrayType.Normal] = Normals(_v);
        arrays[(int)Mesh.ArrayType.Color] = _c.ToArray();
        arrays[(int)Mesh.ArrayType.Index] = _i.ToArray();
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        var mat = new StandardMaterial3D
        {
            AlbedoColor = Colors.White,
            VertexColorUseAsAlbedo = true,
            Roughness = 0.95f,
            SpecularMode = BaseMaterial3D.SpecularModeEnum.Disabled,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        };
        parent.AddChild(new MeshInstance3D { Name = "FrontagePaving", Mesh = mesh, MaterialOverride = mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        GD.Print($"OWSTREETAPRONS aprons={Aprons.Count} verts={_v.Count} tris={_i.Count / 3}");
        return Aprons.Count;
    }

    /// <summary>A flat apron, sampled every few metres so it follows the ground under it instead of cutting into it.</summary>
    private static void ApronGrid(float x0, float x1, float z0, float z1, Color col)
    {
        int nx = Mathf.Max(1, Mathf.CeilToInt((x1 - x0) / 5f));
        int nz = Mathf.Max(1, Mathf.CeilToInt((z1 - z0) / 5f));
        for (int i = 0; i < nx; i++)
        {
            for (int j = 0; j < nz; j++)
            {
                float ax = Mathf.Lerp(x0, x1, (float)i / nx), bx = Mathf.Lerp(x0, x1, (float)(i + 1) / nx);
                float az = Mathf.Lerp(z0, z1, (float)j / nz), bz = Mathf.Lerp(z0, z1, (float)(j + 1) / nz);
                Quad(new Vector3(ax, MapImport.HeightAt(ax, az) + PaveY, az),
                     new Vector3(bx, MapImport.HeightAt(bx, az) + PaveY, az),
                     new Vector3(bx, MapImport.HeightAt(bx, bz) + PaveY, bz),
                     new Vector3(ax, MapImport.HeightAt(ax, bz) + PaveY, bz), col);
            }
        }
    }

    private static void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color col)
    {
        int i0 = _v.Count;
        _v.Add(a); _v.Add(b); _v.Add(c); _v.Add(d);
        for (int k = 0; k < 4; k++) _c.Add(col);
        // a horizontal face has to point up or it is backface-culled and the surface simply is not there: an
        // east-west street wound the other way from a north-south one made the whole carriageway invisible
        bool up = (b - a).Cross(c - b).Y < 0f;   // Godot front faces are clockwise, so the right-hand normal points down
        if (up)
        {
            _i.Add(i0); _i.Add(i0 + 1); _i.Add(i0 + 2);
            _i.Add(i0); _i.Add(i0 + 2); _i.Add(i0 + 3);
        }
        else
        {
            _i.Add(i0); _i.Add(i0 + 2); _i.Add(i0 + 1);
            _i.Add(i0); _i.Add(i0 + 3); _i.Add(i0 + 2);
        }
    }
}
