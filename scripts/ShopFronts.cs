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
    private static readonly Color LitWall = new(0.74f, 0.62f, 0.44f);
    private static readonly Color Shelf = new(0.36f, 0.26f, 0.17f);
    private static readonly Color Counter = new(0.46f, 0.33f, 0.21f);
    private static readonly Color[] Goods =
    {
        new(0.72f, 0.20f, 0.16f), new(0.85f, 0.72f, 0.30f), new(0.24f, 0.44f, 0.30f),
        new(0.30f, 0.34f, 0.58f), new(0.80f, 0.52f, 0.20f), new(0.62f, 0.30f, 0.46f),
    };
    private static readonly Color AwningA = new(0.46f, 0.17f, 0.15f);
    private static readonly Color AwningB = new(0.15f, 0.31f, 0.24f);
    private static readonly Color AwningC = new(0.22f, 0.24f, 0.34f);

    public static int Build(Node3D parent)
    {
        if (System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--owsshopfrontsoff") >= 0) return 0;
        bool oldStyle = System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--owsshopold") >= 0;
        bool drop = System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--owsshopdrop") >= 0;
        var boxes = CityPack.LoadBoxes("res://assets/city2/buildings.json");
        if (boxes.Count == 0) return 0;
        _v.Clear(); _c.Clear(); _i.Clear();
        int fronts = 0;
        int pick = 0;
        var _dzs = new List<float>(); int _floats = 0, _wide = 0; float _dzMin = 0f, _dzMed = 0f, _dzMax = 0f;
        float _pave = 0f; var _glass = new List<float>(); var _wall = new List<float>();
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
                if (drop) baseY = b.Min.Y + StreetBuilder.PaveY;
                _pave = MapImport.HeightAt(fx, cz) + StreetBuilder.PaveY;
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
                if (drop) baseY = b.Min.Y + StreetBuilder.PaveY;
                _pave = MapImport.HeightAt(cx, fz) + StreetBuilder.PaveY;
                width = b.Max.X - b.Min.X;
                face = new Vector3((b.Min.X + b.Max.X) * 0.5f, 0f, fz);
            }
            width -= 0.8f;
            if (width < 2.4f) continue;
            _glass.Add((baseY + 0.42f) - _pave); _wall.Add(baseY - b.Min.Y);
            float dz = baseY - b.Min.Y;
            _dzs.Add(dz);
            if (Mathf.Abs(dz) > 1.2f) _floats++;
            if (width > (ns ? (b.Max.Z - b.Min.Z) : (b.Max.X - b.Min.X)) + 0.01f) _wide++;
            var awning = pick % 3 == 0 ? AwningA : pick % 3 == 1 ? AwningB : AwningC;
            pick++;
            fronts++;
            float half = width * 0.5f;
            var o = outward * 0.06f;
            var p0 = face - along * half;
            var p1 = face + along * half;

            // the surround stays on the wall face; everything inside it is set back, so the opening has depth
            Band(p0 + o, p1 + o, baseY + 0.35f, baseY + 3.05f, Frame);
            float yb = baseY + 0.42f, yt = baseY + 2.92f;
            float inw = 0.55f;                       // how deep the opening is recessed
            float room = inw + 1.15f;                // and how deep the shop box behind it goes
            var innerP0 = p0 + outward * -inw;
            var innerP1 = p1 + outward * -inw;
            var backP0 = p0 + outward * -room;
            var backP1 = p1 + outward * -room;
            // jambs and soffit: the reveal that gives the opening its depth
            for (int sd = 0; sd < 2; sd++)
            {
                var edge = sd == 0 ? p0 : p1;
                var inn = sd == 0 ? innerP0 : innerP1;
                Quad(new Vector3(edge.X, yb, edge.Z), new Vector3(edge.X, yt, edge.Z),
                     new Vector3(inn.X, yt, inn.Z), new Vector3(inn.X, yb, inn.Z), Frame.Darkened(0.12f));
            }
            Quad(new Vector3(p0.X, yt, p0.Z), new Vector3(p1.X, yt, p1.Z),
                 new Vector3(innerP1.X, yt, innerP1.Z), new Vector3(innerP0.X, yt, innerP0.Z), Frame.Darkened(0.22f));
            Quad(new Vector3(p0.X, yb, p0.Z), new Vector3(innerP0.X, yb, innerP0.Z),
                 new Vector3(innerP1.X, yb, innerP1.Z), new Vector3(p1.X, yb, p1.Z), new Color(0.56f, 0.53f, 0.47f));
            // the shop box: a lit back wall, a counter and two shelves of goods, so the opening is not a void
            Quad(new Vector3(innerP0.X, yb, innerP0.Z), new Vector3(innerP0.X, yt, innerP0.Z),
                 new Vector3(backP0.X, yt, backP0.Z), new Vector3(backP0.X, yb, backP0.Z), LitWall);
            Quad(new Vector3(innerP1.X, yb, innerP1.Z), new Vector3(innerP1.X, yt, innerP1.Z),
                 new Vector3(backP1.X, yt, backP1.Z), new Vector3(backP1.X, yb, backP1.Z), LitWall);
            Quad(new Vector3(backP0.X, yb, backP0.Z), new Vector3(backP0.X, yt, backP0.Z),
                 new Vector3(backP1.X, yt, backP1.Z), new Vector3(backP1.X, yb, backP1.Z), LitWall.Darkened(0.10f));
            // shelves on the back wall, with goods, and a counter across the front of the box
            float shelfW = width * 0.86f;
            var shA = face - along * (shelfW * 0.5f) + outward * -(room - 0.06f);
            var shB = face + along * (shelfW * 0.5f) + outward * -(room - 0.06f);
            for (int sh = 0; sh < 2; sh++)
            {
                float sy = yb + 0.95f + sh * 0.62f;
                Quad(new Vector3(shA.X, sy, shA.Z), new Vector3(shB.X, sy, shB.Z),
                     new Vector3(shB.X, sy + 0.07f, shB.Z), new Vector3(shA.X, sy + 0.07f, shA.Z), Shelf);
                // coloured packets standing on the shelf
                int nGoods = Mathf.Max(3, Mathf.RoundToInt(shelfW / 0.9f));
                for (int g = 0; g < nGoods; g++)
                {
                    float t0 = (g + 0.18f) / nGoods, t1 = (g + 0.82f) / nGoods;
                    var g0 = shA.Lerp(shB, t0) + outward * 0.04f;
                    var g1 = shA.Lerp(shB, t1) + outward * 0.04f;
                    var col = Goods[(pick + g + sh * 3) % Goods.Length];
                    Quad(new Vector3(g0.X, sy + 0.07f, g0.Z), new Vector3(g1.X, sy + 0.07f, g1.Z),
                         new Vector3(g1.X, sy + 0.42f, g1.Z), new Vector3(g0.X, sy + 0.42f, g0.Z), col);
                }
            }
            var cA = face - along * (width * 0.28f) + outward * -(inw + 0.55f);
            var cB = face + along * (width * 0.28f) + outward * -(inw + 0.55f);
            Quad(new Vector3(cA.X, yb, cA.Z), new Vector3(cB.X, yb, cB.Z),
                 new Vector3(cB.X, yb + 0.92f, cB.Z), new Vector3(cA.X, yb + 0.92f, cA.Z), Counter);
            Quad(new Vector3(cA.X, yb + 0.92f, cA.Z), new Vector3(cB.X, yb + 0.92f, cB.Z),
                 new Vector3(cB.X, yb + 0.98f, cB.Z), new Vector3(cA.X, yb + 0.98f, cA.Z), Counter.Darkened(0.25f));
            // mullions and a glazed transom over the opening, at the recess plane
            int mull = Mathf.Max(2, Mathf.RoundToInt(width / 2.2f));
            for (int m = 1; m < mull; m++)
            {
                float t = (float)m / mull;
                var at = innerP0.Lerp(innerP1, t);
                Quad(new Vector3(at.X - along.X * 0.07f, yb, at.Z - along.Z * 0.07f),
                     new Vector3(at.X + along.X * 0.07f, yb, at.Z + along.Z * 0.07f),
                     new Vector3(at.X + along.X * 0.07f, yt, at.Z + along.Z * 0.07f),
                     new Vector3(at.X - along.X * 0.07f, yt, at.Z - along.Z * 0.07f), Frame);
            }
            Band(innerP0, innerP1, baseY + 2.42f, yt, Glass);
            // a doorway he could walk through, one bay at one end, alternating along the row
            float doorAt = (pick % 2 == 0) ? -half + 0.85f : half - 0.85f;
            var d0 = face + along * (doorAt - 0.62f) + outward * -inw;
            var d1 = face + along * (doorAt + 0.62f) + outward * -inw;
            Band(d0, d1, yb, yb + 2.05f, Door);
            // its leaf stands open into the shop, so the doorway reads as an opening, not a dark panel
            var leafA = face + along * (doorAt + 0.62f) + outward * -inw;
            var leafB = leafA + outward * -0.85f;
            Quad(new Vector3(leafA.X, yb, leafA.Z), new Vector3(leafB.X, yb, leafB.Z),
                 new Vector3(leafB.X, yb + 2.02f, leafB.Z), new Vector3(leafA.X, yb + 2.02f, leafA.Z), Door.Darkened(0.2f));
            // awning: a slab over the paving, tilted down toward the street, closed at both ends and with a valance
            // hanging off its outer edge. A bare slab reads at distance as a thin coloured line floating in the air,
            // and a row of them at one height merges into a single ribbon across the horizon, so the height is
            // staggered per building and one building in six has no awning at all.
            if (oldStyle || pick % 6 != 3)
            {
                float st = oldStyle ? 0f : ((pick * 7) % 5 - 2) * 0.055f;
                float yIn = baseY + 3.30f + st, yOut = baseY + 3.02f + st;
                var a0 = p0 + o * 2f + outward * 0.05f;
                var a1 = p1 + o * 2f + outward * 0.05f;
                var a0o = a0 + outward * (oldStyle ? 1.45f : 0.95f);
                var a1o = a1 + outward * (oldStyle ? 1.45f : 0.95f);
                Slab(a0, a1, a1o, a0o, yIn, yOut, awning);
                if (!oldStyle)
                {
                    Quad(new Vector3(a0o.X, yOut, a0o.Z), new Vector3(a1o.X, yOut, a1o.Z),
                         new Vector3(a1o.X, yOut - 0.42f, a1o.Z), new Vector3(a0o.X, yOut - 0.42f, a0o.Z), awning.Darkened(0.10f));
                    for (int sd = 0; sd < 2; sd++)
                    {
                        var inn = sd == 0 ? a0 : a1;
                        var outr = sd == 0 ? a0o : a1o;
                        Quad(new Vector3(inn.X, yIn, inn.Z), new Vector3(outr.X, yOut, outr.Z),
                             new Vector3(outr.X, yOut - 0.42f, outr.Z), new Vector3(inn.X, yIn - 0.42f, inn.Z), awning.Darkened(0.22f));
                    }
                }
                // a fascia band above the awning, so the awning does not float on bare wall
                Band(a0, a1, yIn + 0.04f, yIn + 0.32f, awning.Darkened(0.15f));
            }
        }
        _glass.Sort(); _wall.Sort(); _dzs.Sort();
        if (_dzs.Count > 0) { _dzMin = _dzs[0]; _dzMax = _dzs[^1]; _dzMed = _dzs[_dzs.Count / 2]; }
        if (System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--owsshopfrontsoff") < 0)
            GD.Print($"OWSSHOPGEOM fronts={fronts} dz_min={_dzMin:F2} dz_med={_dzMed:F2} dz_max={_dzMax:F2} floats={_floats} wide={_wide} " +
                     $"glassVsPave_min={_glass[0]:F2} med={_glass[_glass.Count / 2]:F2} max={_glass[^1]:F2} baseVsWall_min={_wall[0]:F2} med={_wall[_wall.Count / 2]:F2}");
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

    /// <summary>Any quad, given its four corners in order, wound both ways so it is never culled.</summary>
    private static void Quad(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Color col)
    {
        int i0 = _v.Count;
        _v.Add(p0); _v.Add(p1); _v.Add(p2); _v.Add(p3);
        for (int k = 0; k < 4; k++) _c.Add(col);
        _i.Add(i0); _i.Add(i0 + 1); _i.Add(i0 + 2);
        _i.Add(i0); _i.Add(i0 + 2); _i.Add(i0 + 3);
        _i.Add(i0 + 2); _i.Add(i0 + 1); _i.Add(i0);
        _i.Add(i0 + 3); _i.Add(i0 + 2); _i.Add(i0);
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
