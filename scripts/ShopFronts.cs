using Godot;
using System.Collections.Generic;

namespace OpenWorldSeries;

/// <summary>Shopfronts on the ground floor of the buildings that face a street: a dark glass band with mullions, a
/// doorway, and an awning over the paving. Vertex-coloured quads in one mesh, one draw call for the whole city.</summary>
public static class ShopFronts
{
    private static readonly List<Vector3> _v = new();
    private static readonly List<Color> _c = new();
    private static readonly List<int> _i = new();

    private static readonly Color Glass = new(0.10f, 0.17f, 0.19f);
    private static readonly Color Frame = new(0.86f, 0.83f, 0.76f);
    private static readonly Color Door = new(0.16f, 0.13f, 0.11f);
    private static readonly Color AwningA = new(0.46f, 0.17f, 0.15f);
    private static readonly Color AwningB = new(0.15f, 0.31f, 0.24f);
    private static readonly Color AwningC = new(0.22f, 0.24f, 0.34f);

    public static int Build(Node3D parent)
    {
        var boxes = CityPack.LoadBoxes("res://assets/city2/buildings.json");
        if (boxes.Count == 0) return 0;
        _v.Clear(); _c.Clear(); _i.Clear();
        int fronts = 0;
        int pick = 0;
        foreach (var b in boxes)
        {
            float cx = (b.Min.X + b.Max.X) * 0.5f, cz = (b.Min.Z + b.Max.Z) * 0.5f;
            float bestD = float.MaxValue, line = 0f;
            bool ns = true;
            foreach (var sx in StreetBuilder.NsX) { float d = Mathf.Abs(cx - sx); if (d < bestD) { bestD = d; line = sx; ns = true; } }
            foreach (var sz in StreetBuilder.EwZ) { float d = Mathf.Abs(cz - sz); if (d < bestD) { bestD = d; line = sz; ns = false; } }
            if (bestD > 45f) continue;          // not a street frontage

            // the wall that faces the street, and the direction along it
            Vector3 face, along, outward;
            float baseY, width;
            if (ns)
            {
                bool east = cx > line;
                float fx = east ? b.Min.X : b.Max.X;
                face = new Vector3(fx, 0f, 0f);
                along = new Vector3(0f, 0f, 1f);
                outward = new Vector3(east ? -1f : 1f, 0f, 0f);
                baseY = MapImport.HeightAt(fx, cz) + StreetBuilder.PaveY;
                width = b.Max.Z - b.Min.Z;
                face = new Vector3(fx, 0f, (b.Min.Z + b.Max.Z) * 0.5f);
            }
            else
            {
                bool south = cz > line;
                float fz = south ? b.Min.Z : b.Max.Z;
                along = new Vector3(1f, 0f, 0f);
                outward = new Vector3(0f, 0f, south ? -1f : 1f);
                baseY = MapImport.HeightAt(cx, fz) + StreetBuilder.PaveY;
                width = b.Max.X - b.Min.X;
                face = new Vector3((b.Min.X + b.Max.X) * 0.5f, 0f, fz);
            }
            width -= 0.8f;
            if (width < 2.4f) continue;
            var awning = pick % 3 == 0 ? AwningA : pick % 3 == 1 ? AwningB : AwningC;
            pick++;
            fronts++;
            float half = width * 0.5f;
            var o = outward * 0.06f;
            var p0 = face - along * half;
            var p1 = face + along * half;

            // frame behind the glass, then the glass band itself
            Band(p0 + o, p1 + o, baseY + 0.35f, baseY + 3.05f, Frame);
            Band(p0 + o * 2f + along * 0.25f, p1 + o * 2f - along * 0.25f, baseY + 0.55f, baseY + 2.85f, Glass);
            // mullions
            int mull = Mathf.Max(2, Mathf.RoundToInt(width / 2.2f));
            for (int m = 1; m < mull; m++)
            {
                float t = (float)m / mull;
                var at = p0.Lerp(p1, t) + o * 3f;
                Band(at - along * 0.07f, at + along * 0.07f, baseY + 0.55f, baseY + 2.85f, Frame);
            }
            // doorway at one end, alternating so a row of shops is not identical
            float doorAt = (pick % 2 == 0) ? -half + 0.75f : half - 0.75f;
            var d0 = face + along * (doorAt - 0.6f) + o * 3f;
            var d1 = face + along * (doorAt + 0.6f) + o * 3f;
            Band(d0, d1, baseY + 0.02f, baseY + 2.45f, Door);
            // awning: a slab over the paving, tilted down toward the street
            var a0 = p0 + o * 2f + outward * 0.05f;
            var a1 = p1 + o * 2f + outward * 0.05f;
            var a0o = a0 + outward * 1.45f;
            var a1o = a1 + outward * 1.45f;
            Slab(a0, a1, a1o, a0o, baseY + 3.30f, baseY + 3.02f, awning);
            // a fascia band above the awning, so the awning does not float on bare wall
            Band(a0, a1, baseY + 3.34f, baseY + 3.62f, awning.Darkened(0.15f));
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
            Roughness = 0.85f,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            SpecularMode = BaseMaterial3D.SpecularModeEnum.Disabled,
        };
        parent.AddChild(new MeshInstance3D { Name = "ShopFronts", Mesh = mesh, MaterialOverride = mat });
        GD.Print($"OWSSHOPFRONTS fronts={fronts} verts={_v.Count} tris={_i.Count / 3}");
        return fronts;
    }

    /// <summary>A vertical quad on the wall, between two heights.</summary>
    private static void Band(Vector3 a, Vector3 b, float y0, float y1, Color col)
    {
        int i0 = _v.Count;
        _v.Add(new Vector3(a.X, y0, a.Z));
        _v.Add(new Vector3(b.X, y0, b.Z));
        _v.Add(new Vector3(b.X, y1, b.Z));
        _v.Add(new Vector3(a.X, y1, a.Z));
        for (int k = 0; k < 4; k++) _c.Add(col);
        _i.Add(i0); _i.Add(i0 + 1); _i.Add(i0 + 2);
        _i.Add(i0); _i.Add(i0 + 2); _i.Add(i0 + 3);
    }

    /// <summary>The awning: four corners, high at the wall and low at the street edge.</summary>
    private static void Slab(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float yIn, float yOut, Color col)
    {
        int i0 = _v.Count;
        _v.Add(new Vector3(a.X, yIn, a.Z));
        _v.Add(new Vector3(b.X, yIn, b.Z));
        _v.Add(new Vector3(c.X, yOut, c.Z));
        _v.Add(new Vector3(d.X, yOut, d.Z));
        for (int k = 0; k < 4; k++) _c.Add(col);
        _i.Add(i0); _i.Add(i0 + 1); _i.Add(i0 + 2);
        _i.Add(i0); _i.Add(i0 + 2); _i.Add(i0 + 3);
        // and its underside, so it is not see-through from below
        _i.Add(i0 + 2); _i.Add(i0 + 1); _i.Add(i0);
        _i.Add(i0 + 3); _i.Add(i0 + 2); _i.Add(i0);
    }
}
