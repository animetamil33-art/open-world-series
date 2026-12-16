using Godot;
using System;

namespace OpenWorldSeries;

/// <summary>His street cars, built in the same flat-shaded, vertex-coloured style as his own models: a small
/// Indian hatchback and a saloon, in real proportions (3.6 m and 4.2 m long, 1.5 m wide, wheels on the ground)
/// with glass, lights, bumpers and a number plate, so a car on the street reads as a car and not as a crate on
/// wheels. One merged mesh per car, one draw call.</summary>
public static class CarArt
{
    public const int Hatchback = 0, Saloon = 1;

    private static readonly Color Glass = new Color("1d2733");
    private static readonly Color Rubber = new Color("15161a");
    private static readonly Color Hub = new Color("9aa0a6");
    private static readonly Color Trim = new Color("2a2d31");
    private static readonly Color Head = new Color("f2efe2");
    private static readonly Color Tail = new Color("b2201c");
    private static readonly Color Plate = new Color("e8e6d8");

    private static readonly System.Collections.Generic.Dictionary<string, ArrayMesh> Cache = new();

    public static ArrayMesh Get(int kind, Color paint)
    {
        string key = kind + "|" + paint.ToHtml();
        if (Cache.TryGetValue(key, out var cached)) return cached;
        var mesh = Build(kind, paint);
        Cache[key] = mesh;
        return mesh;
    }

    private static ArrayMesh Build(int kind, Color paint)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        bool hatch = kind == Hatchback;
        float length = hatch ? 3.62f : 4.24f;
        float width = hatch ? 1.52f : 1.60f;
        float wheelR = 0.31f;
        float halfL = length * 0.5f, halfW = width * 0.5f;
        float floor = 0.42f, waist = 0.86f, roof = 1.46f;
        float axleF = halfL - (hatch ? 0.70f : 0.86f);
        float axleR = -halfL + (hatch ? 0.72f : 0.88f);
        var glass = new Color("2a3644");

        foreach (float sx in new[] { -1f, 1f })
            Panel(st, V(sx * halfW, floor, halfL), V(sx * halfW, floor, -halfL), V(sx * halfW, waist, -halfL), V(sx * halfW, waist, halfL), paint);
        Panel(st, V(-halfW, floor, halfL), V(halfW, floor, halfL), V(halfW, floor, -halfL), V(-halfW, floor, -halfL), Trim);
        Panel(st, V(-halfW, floor, -halfL), V(halfW, floor, -halfL), V(halfW, waist, -halfL), V(-halfW, waist, -halfL), paint);
        Panel(st, V(halfW, floor, halfL), V(-halfW, floor, halfL), V(-halfW, waist - 0.06f, halfL), V(halfW, waist - 0.06f, halfL), paint);

        // a dark sill along the bottom of the flank, so the body meets the road instead of hovering
        foreach (float sx in new[] { -1f, 1f })
            Box(st, new Vector3(sx * (halfW + 0.002f), floor - 0.06f, 0f), new Vector3(0.03f, 0.12f, length - 0.30f), new Color("17191d"));

        float bonnetFront = halfL - 0.02f, bonnetBack = hatch ? 0.58f : 0.82f;
        Panel(st, V(-halfW, waist, bonnetBack), V(halfW, waist, bonnetBack), V(halfW, waist - 0.10f, bonnetFront), V(-halfW, waist - 0.10f, bonnetFront), paint);
        foreach (float sx in new[] { -1f, 1f })
            Panel(st, V(sx * halfW, waist, bonnetBack), V(sx * halfW, waist - 0.10f, bonnetFront), V(sx * halfW, waist, bonnetFront), V(sx * halfW, waist, bonnetBack), paint);

        float roofFront = hatch ? 0.10f : 0.34f;
        float roofBack = hatch ? -0.92f : -1.06f;
        float hatchBase = hatch ? -1.44f : -1.62f;
        Panel(st, V(-halfW, waist, bonnetBack), V(halfW, waist, bonnetBack), V(halfW, roof, roofFront), V(-halfW, roof, roofFront), glass);
        Panel(st, V(-halfW, roof, roofFront), V(halfW, roof, roofFront), V(halfW, roof, roofBack), V(-halfW, roof, roofBack), paint);
        Panel(st, V(-halfW, roof, roofBack), V(halfW, roof, roofBack), V(halfW, waist + 0.08f, hatchBase), V(-halfW, waist + 0.08f, hatchBase), glass);
        foreach (float sx in new[] { -1f, 1f })
            Panel(st, V(sx * halfW, waist, bonnetBack - 0.06f), V(sx * halfW, waist, hatchBase + 0.06f), V(sx * halfW, roof - 0.02f, roofBack + 0.02f), V(sx * halfW, roof - 0.02f, roofFront - 0.02f), glass);
        foreach (float sx in new[] { -1f, 1f })
        {
            Panel(st, V(sx * halfW, waist, bonnetBack), V(sx * halfW, waist, bonnetBack - 0.10f), V(sx * halfW, roof, roofFront - 0.10f), V(sx * halfW, roof, roofFront), paint);
            Panel(st, V(sx * halfW, waist, hatchBase + 0.10f), V(sx * halfW, waist, hatchBase), V(sx * halfW, roof, roofBack), V(sx * halfW, roof, roofBack + 0.10f), paint);
            Box(st, new Vector3(sx * (halfW - 0.005f), waist + 0.28f, (roofFront + roofBack) * 0.5f), new Vector3(0.03f, roof - waist, 0.07f), paint);
        }

        Box(st, new Vector3(0f, waist - 0.24f, halfL + 0.01f), new Vector3(width - 0.44f, 0.16f, 0.06f), new Color("14161a"));
        foreach (float sx in new[] { -1f, 1f })
            Box(st, new Vector3(sx * (halfW - 0.30f), waist - 0.14f, halfL + 0.005f), new Vector3(0.36f, 0.15f, 0.05f), Head);
        Box(st, new Vector3(0f, floor + 0.10f, halfL + 0.03f), new Vector3(width - 0.04f, 0.20f, 0.10f), Trim);
        foreach (float sx in new[] { -1f, 1f })
            Box(st, new Vector3(sx * (halfW - 0.28f), waist - 0.16f, -halfL - 0.005f), new Vector3(0.34f, 0.19f, 0.05f), Tail);
        Box(st, new Vector3(0f, waist - 0.42f, -halfL - 0.03f), new Vector3(0.44f, 0.14f, 0.03f), Plate);
        Box(st, new Vector3(0f, floor + 0.10f, -halfL - 0.03f), new Vector3(width - 0.04f, 0.20f, 0.10f), Trim);
        foreach (float sx in new[] { -1f, 1f })
            Box(st, new Vector3(sx * (halfW + 0.07f), waist + 0.14f, bonnetBack - 0.14f), new Vector3(0.15f, 0.09f, 0.06f), Trim);

        foreach (float sx in new[] { -1f, 1f })
            foreach (float az in new[] { axleF, axleR })
            {
                float x = sx * (halfW - 0.05f);
                Cylinder(st, new Vector3(x, wheelR, az), wheelR, 0.20f, Rubber, true, 14);
                Cylinder(st, new Vector3(x + sx * 0.10f, wheelR, az), wheelR * 0.52f, 0.02f, Hub, true, 14);
            }

        st.SetMaterial(new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            Roughness = 0.5f,
            Metallic = 0.1f,
            // the body is built from panels; two-sided keeps every face visible whatever the winding
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        });
        return st.Commit();
    }

    private static Vector3 V(float sx, float y, float z) => new Vector3(sx, y, z);

    /// <summary>A flat panel with corners in order; the normal comes from the winding.</summary>
    private static void Panel(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color col)
    {
        var n = (b - a).Cross(c - a).Normalized();
        Quad(st, a, b, c, d, col, n);
    }

    public static int TriangleCount(ArrayMesh mesh)
    {
        int n = 0;
        for (int s = 0; s < mesh.GetSurfaceCount(); s++)
        {
            var arrays = mesh.SurfaceGetArrays(s);
            var idx = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
            n += (idx != null && idx.Length > 0 ? idx.Length : (arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array()?.Length ?? 0)) / 3;
        }
        return n;
    }

    /// <summary>An axis-aligned box, six quads with their own normals.</summary>
    private static void Box(SurfaceTool st, Vector3 centre, Vector3 size, Color col)
    {
        var h = size * 0.5f;
        var c = new Vector3[8];
        int i = 0;
        for (int x = -1; x <= 1; x += 2)
            for (int y = -1; y <= 1; y += 2)
                for (int z = -1; z <= 1; z += 2)
                    c[i++] = centre + new Vector3(x * h.X, y * h.Y, z * h.Z);
        // index layout: bit0 = x, bit1 = y, bit2 = z
        Quad(st, c[0], c[1], c[3], c[2], col, new Vector3(-1f, 0f, 0f));
        Quad(st, c[4], c[6], c[7], c[5], col, new Vector3(1f, 0f, 0f));
        Quad(st, c[0], c[4], c[5], c[1], col, new Vector3(0f, -1f, 0f));
        Quad(st, c[2], c[3], c[7], c[6], col, new Vector3(0f, 1f, 0f));
        Quad(st, c[0], c[2], c[6], c[4], col, new Vector3(0f, 0f, -1f));
        Quad(st, c[1], c[5], c[7], c[3], col, new Vector3(0f, 0f, 1f));
    }

    /// <summary>A cylinder lying on its side, axis along X, for a wheel.</summary>
    private static void Cylinder(SurfaceTool st, Vector3 centre, float radius, float width, Color col, bool alongX, int segments = 12)
    {
        var half = new Vector3(width * 0.5f, 0f, 0f);
        for (int s = 0; s < segments; s++)
        {
            float a0 = Mathf.Tau * s / segments;
            float a1 = Mathf.Tau * (s + 1) / segments;
            var n0 = new Vector3(0f, Mathf.Cos(a0), Mathf.Sin(a0));
            var n1 = new Vector3(0f, Mathf.Cos(a1), Mathf.Sin(a1));
            var p0 = centre + n0 * radius - half;
            var p1 = centre + n1 * radius - half;
            var p2 = centre + n1 * radius + half;
            var p3 = centre + n0 * radius + half;
            Quad(st, p0, p1, p2, p3, col, (n0 + n1).Normalized());
        }
        // the two faces
        for (int side = -1; side <= 1; side += 2)
        {
            var c0 = centre + half * side;
            var n = new Vector3(side, 0f, 0f);
            for (int s = 0; s < segments; s++)
            {
                float a0 = Mathf.Tau * s / segments;
                float a1 = Mathf.Tau * (s + 1) / segments;
                var p0 = c0 + new Vector3(0f, Mathf.Cos(a0), Mathf.Sin(a0)) * radius;
                var p1 = c0 + new Vector3(0f, Mathf.Cos(a1), Mathf.Sin(a1)) * radius;
                Tri(st, c0, p0, p1, col, n);
            }
        }
    }

    private static void Quad(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color col, Vector3 n)
    {
        Tri(st, a, b, c, col, n);
        Tri(st, a, c, d, col, n);
    }

    private static void Tri(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Color col, Vector3 n)
    {
        st.SetColor(col);
        st.SetNormal(n);
        st.AddVertex(a);
        st.SetColor(col);
        st.SetNormal(n);
        st.AddVertex(b);
        st.SetColor(col);
        st.SetNormal(n);
        st.AddVertex(c);
    }
}
