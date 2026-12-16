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
        float wheelR = 0.32f;
        float floorY = wheelR * 0.92f;
        float halfL = length * 0.5f, halfW = width * 0.5f;

        // ---- body: a lower box with a tapered nose and tail, then the cabin above it ----
        float bodyTop = floorY + 0.50f;
        Box(st, new Vector3(0f, (floorY + bodyTop) * 0.5f, 0f), new Vector3(width, bodyTop - floorY, length - 0.1f), paint);
        // bonnet and boot lids sit slightly lower than the waistline
        float bonnetY = bodyTop - 0.06f;
        float noseLen = hatch ? 0.62f : 0.92f;
        Box(st, new Vector3(0f, bonnetY, halfL - noseLen * 0.5f), new Vector3(width - 0.06f, 0.16f, noseLen), paint);
        float bootLen = hatch ? 0.30f : 0.78f;
        Box(st, new Vector3(0f, bonnetY, -halfL + bootLen * 0.5f), new Vector3(width - 0.06f, 0.16f, bootLen), paint);

        // ---- cabin: glass box with a sloped windscreen and backlight ----
        float roofY = hatch ? 1.50f : 1.46f;
        float cabinFront = hatch ? 0.72f : 0.86f;
        float cabinBack = hatch ? -1.30f : -1.16f;
        float cabinMid = (cabinFront + cabinBack) * 0.5f;
        float cabinLen = cabinFront - cabinBack;
        Box(st, new Vector3(0f, (bodyTop + roofY) * 0.5f + 0.02f, cabinMid), new Vector3(width - 0.10f, roofY - bodyTop - 0.02f, cabinLen), Glass);
        // pillars and roof in body colour, so the glass reads as windows between them
        Box(st, new Vector3(0f, roofY + 0.03f, cabinMid), new Vector3(width - 0.10f, 0.09f, cabinLen - 0.06f), paint);
        foreach (float side in new[] { -1f, 1f })
        {
            float x = side * (halfW - 0.04f);
            Box(st, new Vector3(x, (bodyTop + roofY) * 0.5f, cabinFront - 0.02f), new Vector3(0.06f, roofY - bodyTop, 0.10f), paint);   // A pillar
            Box(st, new Vector3(x, (bodyTop + roofY) * 0.5f, cabinBack + 0.02f), new Vector3(0.06f, roofY - bodyTop, 0.10f), paint);    // C pillar
            Box(st, new Vector3(x, (bodyTop + roofY) * 0.5f, cabinMid), new Vector3(0.05f, roofY - bodyTop, 0.08f), paint);             // B pillar
        }
        // a waistline crease down each flank, in a darker tone, so the side is not one flat slab
        foreach (float side in new[] { -1f, 1f })
            Box(st, new Vector3(side * (halfW + 0.005f), bodyTop - 0.10f, 0f), new Vector3(0.02f, 0.05f, length - 0.30f), Trim);

        // ---- bumpers, lights and plate ----
        Box(st, new Vector3(0f, floorY + 0.12f, halfL + 0.02f), new Vector3(width - 0.02f, 0.20f, 0.12f), Trim);
        Box(st, new Vector3(0f, floorY + 0.12f, -halfL - 0.02f), new Vector3(width - 0.02f, 0.20f, 0.12f), Trim);
        foreach (float side in new[] { -1f, 1f })
        {
            Box(st, new Vector3(side * (halfW - 0.26f), bonnetY + 0.02f, halfL - 0.02f), new Vector3(0.30f, 0.14f, 0.06f), Head);
            Box(st, new Vector3(side * (halfW - 0.24f), bonnetY + 0.02f, -halfL + 0.02f), new Vector3(0.26f, 0.16f, 0.05f), Tail);
        }
        Box(st, new Vector3(0f, floorY + 0.10f, -halfL - 0.06f), new Vector3(0.42f, 0.13f, 0.02f), Plate);
        // wing mirrors
        foreach (float side in new[] { -1f, 1f })
            Box(st, new Vector3(side * (halfW + 0.06f), bodyTop + 0.10f, cabinFront - 0.12f), new Vector3(0.14f, 0.08f, 0.06f), Trim);

        // ---- wheels: tyre, hub and a flat contact patch, on the ground ----
        foreach (float sx in new[] { -1f, 1f })
            foreach (float sz in new[] { -1f, 1f })
            {
                float x = sx * (halfW - 0.02f);
                float z = sz * (halfL - (hatch ? 0.62f : 0.78f));
                Cylinder(st, new Vector3(x, wheelR, z), wheelR, 0.20f, Rubber, true);
                Cylinder(st, new Vector3(x + sx * 0.005f, wheelR, z), wheelR * 0.52f, 0.21f, Hub, true);
            }

        st.SetMaterial(new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            Roughness = 0.45f,
            Metallic = 0.12f,
        });
        return st.Commit();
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
