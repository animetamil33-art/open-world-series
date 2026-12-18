using Godot;
using System;
using System.Collections.Generic;
using System.Text;

namespace OpenWorldSeries;

/// <summary>The city world: his big_map.glb, split offline into tiles, drawn by distance. The ground he walks
/// on is the height field baked from the same file, so collision never tests a triangle.</summary>
public static class CityWorld
{
    public static bool Active;
    public const float WaterY = 0.0f;
    public const float HeightMin = -48.38f;
    public const float HeightMax = 342.97f;
    public const float MapSpan = 4000f;
    public const float MetresPerPixel = 2.0f;
    public static readonly Vector3 Spawn = new Vector3(0.0f, 8.60f, 250.0f);
    public const float SpawnYawDeg = 180.0f;  // down the street, which runs along Z here
    /// <summary>How far from the centre he can walk or drive: the map is 1,200 m to its edge and the stop is 20 m inside it.</summary>
    public const float PlayLimit = 1960f;
    public const string HeightMap = "res://assets/maps/map2-surface.h16";   // 16-bit bake, unimported so it packs as-is
    public const string TileDir = "res://assets/city2/";
    /// <summary>World coordinate of the height field's first cell: the map is centred on the origin.</summary>
    public const float OriginX = -2000f;
    public const float OriginZ = -2000f;

    private static byte[] _wallGrid;
    private static int _wallN;
    private static float _wallCell, _wallOrigin;

    private static byte[] _roadMask;
    private static int _roadN;
    private static float _roadCell, _roadOrigin;
    private static bool _roadTried;

    /// <summary>The carriageway, measured off the road mesh itself at one metre per cell. The traffic loops were
    /// generated from a smoothed path rather than from the road, so a third of their points sit on a pavement or
    /// inside a building; every vehicle is held to this mask, which is why a car can no longer be drawn off the road.
    /// </summary>
    public static bool OnCarriageway(float x, float z)
    {
        if (!_roadTried)
        {
            _roadTried = true;
            var raw = FileAccess.GetFileAsBytes("res://assets/city2/road_mask.bin");
            var meta = FileAccess.GetFileAsString("res://assets/city2/road_mask.json");
            if (raw != null && raw.Length > 0 && !string.IsNullOrEmpty(meta))
            {
                var m = Json.ParseString(meta).AsGodotDictionary();
                _roadN = (int)m["n"].AsDouble();
                _roadCell = (float)m["cell"].AsDouble();
                _roadOrigin = (float)m["origin"].AsDouble();
                _roadMask = raw;
                int cells = 0;
                foreach (var c in raw) if (c != 0) cells++;
                GD.Print($"OWSCITY roadMask {_roadN}x{_roadN}@{_roadCell}m carriageway={cells} cells");
            }
            else GD.Print("OWSCITY no road mask");
        }
        if (_roadMask == null) return true;
        int i = Mathf.FloorToInt((x - _roadOrigin) / _roadCell);
        int j = Mathf.FloorToInt((z - _roadOrigin) / _roadCell);
        if (i < 0 || j < 0 || i >= _roadN || j >= _roadN) return false;
        return _roadMask[j * _roadN + i] != 0;
    }

    /// <summary>Nearest point on the carriageway within a radius, or false when there is none.</summary>
    public static bool NearestCarriageway(float x, float z, float radius, out float rx, out float rz, out float dist)
    {
        rx = x; rz = z; dist = 0f;
        if (_roadMask == null) return false;
        if (OnCarriageway(x, z)) return true;
        float best = radius + 1f;
        int ci = Mathf.FloorToInt((x - _roadOrigin) / _roadCell);
        int cj = Mathf.FloorToInt((z - _roadOrigin) / _roadCell);
        int span = Mathf.CeilToInt(radius / _roadCell);
        for (int j = cj - span; j <= cj + span; j++)
            for (int i = ci - span; i <= ci + span; i++)
            {
                if (i < 0 || j < 0 || i >= _roadN || j >= _roadN) continue;
                if (_roadMask[j * _roadN + i] == 0) continue;
                float px = _roadOrigin + (i + 0.5f) * _roadCell, pz = _roadOrigin + (j + 0.5f) * _roadCell;
                float d = new Vector2(px - x, pz - z).Length();
                if (d < best) { best = d; rx = px; rz = pz; }
            }
        dist = best;
        return best <= radius;
    }

    /// <summary>Distance from a point to the nearest cell that is not carriageway, up to a limit: how much road the
    /// vehicle has left under it.</summary>
    public static float CarriagewayEdgeDistance(float x, float z, float limit = 12f)
    {
        if (_roadMask == null) return -1f;
        int ci = Mathf.FloorToInt((x - _roadOrigin) / _roadCell);
        int cj = Mathf.FloorToInt((z - _roadOrigin) / _roadCell);
        int span = Mathf.CeilToInt(limit / _roadCell);
        float best = limit;
        for (int j = cj - span; j <= cj + span; j++)
            for (int i = ci - span; i <= ci + span; i++)
            {
                bool road = i >= 0 && j >= 0 && i < _roadN && j < _roadN && _roadMask[j * _roadN + i] != 0;
                if (road) continue;
                float px = _roadOrigin + (i + 0.5f) * _roadCell, pz = _roadOrigin + (j + 0.5f) * _roadCell;
                float d = new Vector2(px - x, pz - z).Length();
                if (d < best) best = d;
            }
        return best;
    }

    /// <summary>Is this spot inside a building footprint, on the one-metre grid the city was measured into.</summary>
    public static bool WallAt(float x, float z)
    {
        if (_wallGrid == null)
        {
            var meta = FileAccess.GetFileAsString("res://assets/city2/buildings_grid.json");
            var raw = FileAccess.GetFileAsBytes("res://assets/city2/buildings_grid.bin");
            if (string.IsNullOrEmpty(meta) || raw == null || raw.Length == 0) return false;
            var m = Json.ParseString(meta).AsGodotDictionary();
            _wallN = (int)m["n"].AsDouble();
            _wallCell = (float)m["cell"].AsDouble();
            _wallOrigin = (float)m["origin"].AsDouble();
            _wallGrid = raw;
        }
        int i = Mathf.FloorToInt((x - _wallOrigin) / _wallCell);
        int j = Mathf.FloorToInt((z - _wallOrigin) / _wallCell);
        if (i < 0 || j < 0 || i >= _wallN || j >= _wallN) return false;
        return _wallGrid[j * _wallN + i] != 0;
    }

    /// <summary>Is there a building within range straight ahead of a spot, looking along (fx,fz)?</summary>
    public static bool WallAhead(float x, float z, float fx, float fz, float range)
    {
        for (float d = 0.5f; d <= range; d += 0.5f)
            if (WallAt(x + fx * d, z + fz * d)) return true;
        return false;
    }
}

public sealed class CityPiece
{
    public MeshInstance3D Node;
    public int Tris;
    public string Name;
    public Vector3 Centre;
    public float Radius;
    public float VisibleDistance;
    /// <summary>Whether this piece is drawn right now, kept between frames so the distance cull can use hysteresis.</summary>
    public bool Shown;
}

public partial class CityTiles : Node3D
{
    /// <summary>Fishing_Village is built but held: see the 18 Dec note where it is placed.</summary>
    private const bool FishingVillageEnabled = false;

    private readonly List<CityPiece> _pieces = new();
    private static StandardMaterial3D _vertexMat, _waterMat;
    public int TriangleCount { get; private set; }
    public int VisiblePieces { get; private set; }
    public int VisibleTriangles { get; private set; }
    public static bool Diagnose;

    private static float LimitFor(string node)
    {
        if (node == "Trees" || node == "Tree") return 320f;
        if (node == "Bushes_Rocks") return 280f;
        if (node == "Terrain") return 900f;
        if (node == "Water" || node == "Sea") return 3000f;
        // the newer map's own names: its buildings have to be visible from far enough away to read as a city, and its
        // streets, villages and highways carry the shape of the world
        if (node.StartsWith("Building")) return 900f;
        if (node.StartsWith("City_Street") || node.StartsWith("Stall") || node.StartsWith("Village")) return 800f;
        if (node.StartsWith("Highway") || node.StartsWith("Coast") || node.StartsWith("Mountain") ||
            node.StartsWith("Forest") || node.StartsWith("Fishing") || node.StartsWith("Market")) return 900f;
        return 620f;
    }

    public override void _Ready()
    {
        Diagnose = true;
        LoadAll(CityWorld.TileDir);
        BuildGroundCollider();
        // the wall finish ships on: dominant-axis, which is the variant the probe measured at the same frame time as
        // no finish at all, so the city does not cost a phone anything for its walls
        ApplyWallMaterial(true, 0.72f);
        // The ground finish is built and measurable but NOT switched on yet: the town floor he actually sees is the
        // Terrain piece, and overriding it also hits the water and the other special surfaces it carries, which
        // turned the street into a flat teal slab. Roads and Town_Ground alone changed nothing visible, so the
        // ground stays as it was until the town floor can be picked out from the rest of the Terrain piece.
        // Ground finish stays OFF: every route tried so far (all pieces, Roads+Town_Ground, or Terrain banded by
        // height) turns the street a flat teal, so the base colour of the piece I am overriding is not the colour on
        // screen and the overlay is coming from somewhere else. It needs the drawn surface identified from a raycast
        // before it ships; until then the ground stays as it was.
        // Pavement only for now: the pavement pieces are the one ground surface whose material is its own, and the
        // measured result is a proper grey paving instead of green. The road and the town floor live in nodes that
        // also carry the water and the hills, and every attempt to finish those has recoloured the water, so they
        // stay as they are until the floor triangles can be split out of the node they share.
        ApplyGroundMaterial(false, 0.75f, 0.55f);
        CallDeferred(nameof(HideDuplicateFloorPlanes));
        CallDeferred(nameof(LowerPavementToWalkHeight));
        CallDeferred(nameof(ReplaceTrees));
        // the building pack is the world's buildings now: the map's own boxes are hidden and the pack stands on their footprints
        CallDeferred(nameof(PlacePackBuildings));
        CallDeferred(nameof(BuildStreetsDeferred));
        GD.Print($"OWSCITY tiles={_pieces.Count} tris={TriangleCount}");
        // what the cull lookup actually returns for the names this map uses, printed rather than assumed
        var seen = new HashSet<string>();
        foreach (var piece in _pieces)
        {
            if (!seen.Add(piece.Name)) continue;
            if (seen.Count > 14) break;
            GD.Print($"OWSCITYCULL name={piece.Name} limit={LimitFor(piece.Name):F0}m centre=({piece.Centre.X:F0},{piece.Centre.Z:F0})");
        }
    }

    /// <summary>The map ships two duplicate quads 732 m on a side, one centimetre above the real street, each carrying
    /// a flat teal material. They covered the whole town floor, so every carriageway, kerb and lane marking under them
    /// was invisible and every ground material change looked like it did nothing. Drop them once the tree is up.</summary>
    /// <summary>Print the material the ground piece under the camera actually carries, surface by surface, with the
    /// uniforms that decide its colour. The generic scene scan matched a rooftop instead of the street.</summary>
    public void DumpPieceMaterial(int index)
    {
        if (index < 0 || index >= _pieces.Count) { GD.Print($"OWSPMAT bad index={index}"); return; }
        var p = _pieces[index];
        if (p.Node?.Mesh is not ArrayMesh am) { GD.Print($"OWSPMAT index={index} name={p.Name} no-mesh"); return; }
        GD.Print($"OWSPMAT index={index} name={p.Name} node={p.Node.GetPath()} surfaces={am.GetSurfaceCount()}");
        for (int s = 0; s < am.GetSurfaceCount(); s++)
        {
            var ov = p.Node.GetSurfaceOverrideMaterial(s) as ShaderMaterial;
            var m = ov ?? am.SurfaceGetMaterial(s) as ShaderMaterial;
            GD.Print($"OWSPMAT surf={s} override={(ov != null)} shader={(m?.Shader?.ResourcePath ?? "none")}");
            if (m == null) continue;
            GD.Print($"OWSPMAT surf={s} ta={m.GetShaderParameter("texture_albedo")} pk={m.GetShaderParameter("paint_keep")} " +
                     $"strength={m.GetShaderParameter("strength")} tiling={m.GetShaderParameter("tiling")} ml={m.GetShaderParameter("mean_lum")}");
            if (m.GetShaderParameter("top_tex").As<Texture2D>() is Texture2D t && t.GetImage() is Image im)
            {
                var c = im.GetPixel(im.GetWidth() / 2, im.GetHeight() / 2);
                GD.Print($"OWSPMAT surf={s} top_tex={im.GetWidth()} centre=({c.R:F2},{c.G:F2},{c.B:F2})");
            }
        }
    }

    /// <summary>The pavement band the map ships sits 0.91 m above the height the player actually walks on, so he walks
    /// at road level and the pavement is a slab he cannot get onto - the shopfront problem in geometry form. Lower the
    /// band so it stands a normal 0.15 m kerb above the walk height, which his step-up already clears.</summary>
    private void LowerPavementToWalkHeight()
    {
        const float kerb = 0.15f;
        int lowered = 0;
        foreach (var piece in _pieces)
        {
            if (piece.Name != "Town_Ground" || piece.Node?.Mesh is not ArrayMesh am) continue;
            var xf = piece.Node.GlobalTransform;
            var outMesh = new ArrayMesh();
            float maxDrop = 0f;
            int moved = 0;
            for (int sfc = 0; sfc < am.GetSurfaceCount(); sfc++)
            {
                var arr = am.SurfaceGetArrays(sfc);
                if (arr[(int)Mesh.ArrayType.Vertex].AsVector3Array() is Vector3[] v && v.Length > 0)
                {
                    for (int i = 0; i < v.Length; i++)
                    {
                        // each vertex is laid down on the height the player actually walks on, 0.15 m above it, so the
                        // pavement stops being a slab he cannot reach. Vertices already below that are left alone.
                        var w = xf * v[i];
                        float target = MapImport.HeightAt(w.X, w.Z) + kerb;
                        if (v[i].Y > target + 0.02f)
                        {
                            maxDrop = Mathf.Max(maxDrop, v[i].Y - target);
                            v[i].Y = target;
                            moved++;
                        }
                    }
                    arr[(int)Mesh.ArrayType.Vertex] = v;
                }
                outMesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arr);
                outMesh.SurfaceSetMaterial(sfc, am.SurfaceGetMaterial(sfc));
            }
            if (moved == 0) continue;
            piece.Node.Mesh = outMesh;
            lowered++;
            GD.Print($"OWSPAVEHEIGHT piece={piece.Name} node={piece.Node.GetPath()} vertices={moved} maxDrop={maxDrop:F2}m kerb={kerb:F2}");
        }
        GD.Print($"OWSPAVEHEIGHT lowered={lowered}");
    }

    /// <summary>The map's trees read as one dark blob each: a flat leaf card with no trunk and no shape. Hide them and
    /// stand real trees on the trunk positions the collision already uses, so the physics does not change.</summary>
    private readonly List<CityPiece> _clusterReplaced = new();

    private void ReplaceTrees()
    {
        var trunks = TreeTrunks();
        string how = "trunk-quads";
        if (trunks.Count == 0)
        {
            trunks = TreeClusters(out int pieces);
            how = $"clusters pieces={pieces}";
        }
        int built = CityTrees.Build(this, trunks);
        // only hide the map's own trees once real trees are standing: a hidden card with nothing in its place is a
        // street with no trees at all, which is worse than the cards
        int hidden = 0;
        if (built > 0)
        {
            if (_clusterReplaced.Count > 0)
            {
                foreach (var piece in _clusterReplaced)
                {
                    piece.Node.Visible = false;
                    piece.VisibleDistance = -1f;
                    hidden++;
                }
            }
            else
            {
                foreach (var piece in _pieces)
                {
                    if (!piece.Name.StartsWith("Tree") || piece.Node == null) continue;
                    piece.Node.Visible = false;
                    piece.VisibleDistance = -1f;
                    hidden++;
                }
            }
        }
        GD.Print($"OWSTREES mapTreePiecesHidden={hidden} trunks={trunks.Count} built={built} how={how}");
        PlantStreetTrees();
    }

    /// <summary>Street trees along the verge between the pavement and the buildings: the map has no trees in the city
    /// itself, which is why the verge read as bare green. Planted clear of the junctions, so a tree never stands in a
    /// crossing, and on the verge rather than the pavement.</summary>
    private void PlantStreetTrees()
    {
        const int cap = 900;
        var at = new List<(Vector3 at, float radius)>();
        float side = StreetBuilder.RoadHalf + StreetBuilder.PavementWidth + 1.1f;
        for (int i = 0; i < StreetBuilder.NsX.Length; i++)
        {
            float sx = StreetBuilder.NsX[i];
            for (float z = StreetBuilder.ZFromNs + 18f; z <= StreetBuilder.ZToNs - 18f; z += 30f)
            {
                if (NearJunction(sx, z, 14f)) continue;
                foreach (float sgn in new[] { -1f, 1f })
                {
                    float x = sx + sgn * side;
                    if (CityWorld.WallAt(x, z)) continue;
                    at.Add((new Vector3(x, MapImport.HeightAt(x, z), z), 0.28f));
                    if (at.Count >= cap) break;
                }
                if (at.Count >= cap) break;
            }
            if (at.Count >= cap) break;
        }
        if (at.Count < cap)
        {
            for (int i = 0; i < StreetBuilder.EwZ.Length && at.Count < cap; i++)
            {
                float sz = StreetBuilder.EwZ[i];
                for (float x = StreetBuilder.XFromEw + 18f; x <= StreetBuilder.XToEw - 18f; x += 30f)
                {
                    if (NearJunction(x, sz, 14f)) continue;
                    foreach (float sgn in new[] { -1f, 1f })
                    {
                        float z = sz + sgn * side;
                        if (CityWorld.WallAt(x, z)) continue;
                        at.Add((new Vector3(x, MapImport.HeightAt(x, z), z), 0.28f));
                        if (at.Count >= cap) break;
                    }
                    if (at.Count >= cap) break;
                }
            }
        }
        int built = CityTrees.Build(this, at);
        GD.Print($"OWSTREETTREES planted={at.Count} built={built}");
        StreetLights.Build(this);
        AddChild(new GridSignals { Name = "GridSignals" });
    }

    private static bool NearJunction(float x, float z, float reach)
    {
        foreach (var sx in StreetBuilder.NsX)
            if (Mathf.Abs(x - sx) < reach)
                foreach (var sz in StreetBuilder.EwZ)
                    if (Mathf.Abs(z - sz) < reach) return true;
        return false;
    }

    /// <summary>This map's trees are many small canopy quads with no trunk quads at all, so the trunk finder finds
    /// nothing. Cluster the triangles into 1.5 m XZ cells, join neighbouring cells with a cap so a dense stand does
    /// not merge into one tree, and treat each cluster as one tree standing at its lowest point. Pieces are taken
    /// nearest the city first under a total cap, so every piece that is hidden has real trees standing on it.</summary>
    private List<(Vector3 at, float radius)> TreeClusters(out int pieces)
    {
        const int cap = 1500;
        var all = new List<(Vector3 at, float radius)>();
        _clusterReplaced.Clear();
        var order = new List<CityPiece>();
        foreach (var piece in _pieces)
            if (piece.Name.StartsWith("Tree") && piece.Node?.Mesh is ArrayMesh) order.Add(piece);
        var mid = new Vector3(0f, 0f, 250f);
        order.Sort((a, b) => a.Centre.DistanceSquaredTo(mid).CompareTo(b.Centre.DistanceSquaredTo(mid)));
        foreach (var piece in order)
        {
            var found = ClustersOf(piece, (ArrayMesh)piece.Node.Mesh);
            if (found.Count == 0) continue;
            if (all.Count + found.Count > cap) break;
            all.AddRange(found);
            _clusterReplaced.Add(piece);
        }
        pieces = _clusterReplaced.Count;
        for (int i = 0; i < Mathf.Min(3, _clusterReplaced.Count); i++)
            GD.Print($"OWSTREEPLACED i={i} centre=({_clusterReplaced[i].Centre.X:F0},{_clusterReplaced[i].Centre.Z:F0})");
        return all;
    }

    private static List<(Vector3 at, float radius)> ClustersOf(CityPiece piece, ArrayMesh mesh)
    {
        var cells = new Dictionary<(int, int), (int n, float lo, float hi, float sx, float sz)>();
        var xf = piece.Node.GlobalTransform;
        for (int surf = 0; surf < mesh.GetSurfaceCount(); surf++)
        {
            var arrays = mesh.SurfaceGetArrays(surf);
            if (arrays.Count == 0) continue;
            var verts = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            var idx = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
            int count = idx.Length > 0 ? idx.Length : verts.Length;
            for (int i = 0; i + 2 < count; i += 3)
            {
                int i0 = idx.Length > 0 ? idx[i] : i;
                int i1 = idx.Length > 0 ? idx[i + 1] : i + 1;
                int i2 = idx.Length > 0 ? idx[i + 2] : i + 2;
                var a = xf * verts[i0];
                var b = xf * verts[i1];
                var c = xf * verts[i2];
                float cx = (a.X + b.X + c.X) / 3f, cz = (a.Z + b.Z + c.Z) / 3f;
                float lo = Mathf.Min(a.Y, Mathf.Min(b.Y, c.Y));
                float hi = Mathf.Max(a.Y, Mathf.Max(b.Y, c.Y));
                var key = (Mathf.RoundToInt(cx / 1.5f), Mathf.RoundToInt(cz / 1.5f));
                if (cells.TryGetValue(key, out var e))
                    cells[key] = (e.n + 1, Mathf.Min(e.lo, lo), Mathf.Max(e.hi, hi), e.sx + cx, e.sz + cz);
                else cells[key] = (1, lo, hi, cx, cz);
            }
        }
        var found = new List<(Vector3, float)>();
        var seen = new HashSet<(int, int)>();
        var stack = new Stack<(int, int)>();
        foreach (var start in cells.Keys)
        {
            if (seen.Contains(start)) continue;
            stack.Clear();
            stack.Push(start);
            seen.Add(start);
            int n = 0, cellCount = 0;
            float lo2 = float.MaxValue, hi2 = float.MinValue, sx2 = 0f, sz2 = 0f;
            while (stack.Count > 0 && cellCount < 9)
            {
                var k = stack.Pop();
                var e = cells[k];
                cellCount++;
                n += e.n;
                lo2 = Mathf.Min(lo2, e.lo);
                hi2 = Mathf.Max(hi2, e.hi);
                sx2 += e.sx;
                sz2 += e.sz;
                for (int dx = -1; dx <= 1; dx++)
                {
                    for (int dz = -1; dz <= 1; dz++)
                    {
                        var nk = (k.Item1 + dx, k.Item2 + dz);
                        if (cells.ContainsKey(nk) && !seen.Contains(nk)) { seen.Add(nk); stack.Push(nk); }
                    }
                }
            }
            if (n < 3 || hi2 - lo2 < 2.5f) continue;
            float tx = sx2 / n, tz = sz2 / n;
            found.Add((new Vector3(tx, MapImport.HeightAt(tx, tz), tz), 0.3f));
        }
        return found;
    }

    /// <summary>The three buildings the pack does not have, placed where they read: the temple in the map's own
    /// market area, the tea shop in a real gap between two buildings on the street he spawns on, and the petrol bunk
    /// out at the edge of the grid clear of the junctions.</summary>
    private void PlaceLandmarks()
    {
        // the market area from the map's own nodes, the one nearest the city centre
        Vector3 market = new(0f, 0f, 250f);
        float bestD = float.MaxValue;
        bool found = false;
        foreach (var piece in _pieces)
        {
            if (piece.Node == null || !piece.Name.StartsWith("Market")) continue;
            float d = new Vector2(piece.Centre.X - 0f, piece.Centre.Z - 250f).LengthSquared();
            if (d < bestD) { bestD = d; market = piece.Centre; found = true; }
        }
        if (!found)
        {
            foreach (var piece in _pieces)
            {
                if (piece.Node == null || !piece.Name.StartsWith("Village")) continue;
                float d = new Vector2(piece.Centre.X - 0f, piece.Centre.Z - 250f).LengthSquared();
                if (d < bestD) { bestD = d; market = piece.Centre; found = true; }
            }
        }
        GD.Print($"OWSLANDMARK market={found} centre=({market.X:F1},{market.Z:F1})");

        // the temple: a clear plot in the market area, off the carriageway and clear of the stalls, facing the street
        // it sits back from. A plot is only taken if a 26 m square round it is free of buildings.
        float tx = market.X, tz = market.Z;
        float yaw = 0f;
        bool plot = false;
        for (float ring = 0f; ring <= 220f && !plot; ring += 10f)
        {
            for (int a = 0; a < 16 && !plot; a++)
            {
                float ang = a * Mathf.Pi / 8f;
                float cx2 = market.X + Mathf.Cos(ang) * ring;
                float cz2 = market.Z + Mathf.Sin(ang) * ring;
                if (ClearPlot(cx2, cz2, 13f) && StallClear(cx2, cz2, 19f))
                {
                    tx = cx2; tz = cz2; plot = true;
                    float nearNs2 = StreetBuilder.NsX[0];
                    foreach (var sx in StreetBuilder.NsX) if (Mathf.Abs(tx - sx) < Mathf.Abs(tx - nearNs2)) nearNs2 = sx;
                    float nearEw2 = StreetBuilder.EwZ[0];
                    foreach (var sz in StreetBuilder.EwZ) if (Mathf.Abs(tz - sz) < Mathf.Abs(tz - nearEw2)) nearEw2 = sz;
                    if (Mathf.Abs(tx - nearNs2) < Mathf.Abs(tz - nearEw2))
                        yaw = tx > nearNs2 ? -Mathf.Pi * 0.5f : Mathf.Pi * 0.5f;
                    else
                        yaw = tz > nearEw2 ? 0f : Mathf.Pi;
                }
            }
        }
        GD.Print($"OWSLANDMARK templePlot={plot}");
        AddChild(LandmarkModels.Temple(new Vector3(tx, MapImport.HeightAt(tx, tz), tz), yaw));
        // the tea shop: built against the street-facing wall of a building near the spawn, front to the road, the
        // way a shop is built onto a bigger building on a Tamil street. The wall it leans on is read from the
        // building's own footprint, not guessed. The nearest building to the spawn that leaves room between its
        // face and the carriageway wins.
        bool placedShop = false;
        float bestShopD = float.MaxValue;
        Vector3 shopAt = Vector3.Zero;
        float shopYaw = Mathf.Pi * 0.5f;
        string shopWhy = "none";
        var sp = new Vector2(-140f, 60f);
        foreach (var (pos, size, bYaw) in CityPack.PlacedBoxes)
        {
            float nearNs = StreetBuilder.NsX[0];
            foreach (var sx2 in StreetBuilder.NsX) if (Mathf.Abs(pos.X - sx2) < Mathf.Abs(pos.X - nearNs)) nearNs = sx2;
            float nearEw = StreetBuilder.EwZ[0];
            foreach (var sz2 in StreetBuilder.EwZ) if (Mathf.Abs(pos.Z - sz2) < Mathf.Abs(pos.Z - nearEw)) nearEw = sz2;
            bool nsRow = Mathf.Abs(pos.X - nearNs) <= Mathf.Abs(pos.Z - nearEw);
            // the shop is 5.8 m deep and 6.4 m wide: its back sits on the building's face, its front is toward the road
            float halfDepth = 2.9f;
            float faceX, shopX, shopZ, yawOut;
            if (nsRow)
            {
                bool east = pos.X > nearNs;
                faceX = pos.X + (east ? -1f : 1f) * size.X * 0.5f;
                shopX = faceX + (east ? -1f : 1f) * halfDepth;
                shopZ = pos.Z;
                yawOut = east ? -Mathf.Pi * 0.5f : Mathf.Pi * 0.5f;
            }
            else
            {
                bool south = pos.Z > nearEw;
                float faceZ = pos.Z + (south ? -1f : 1f) * size.Z * 0.5f;
                shopX = pos.X;
                shopZ = faceZ + (south ? -1f : 1f) * halfDepth;
                yawOut = south ? Mathf.Pi : 0f;
            }
            // keep the shop out of the carriageway and off the pavement kerb
            float line = nsRow ? nearNs : nearEw;
            float off = nsRow ? Mathf.Abs(shopX - line) : Mathf.Abs(shopZ - line);
            if (off < StreetBuilder.RoadHalf + StreetBuilder.PavementWidth + halfDepth + 0.6f) continue;
            if (Mathf.Abs(size.X) < 5f || Mathf.Abs(size.Z) < 5f) continue;
            float d2 = new Vector2(pos.X - sp.X, pos.Z - sp.Y).Length();
            if (d2 >= bestShopD) continue;
            bestShopD = d2;
            shopAt = new Vector3(shopX, MapImport.HeightAt(shopX, shopZ), shopZ);
            shopYaw = yawOut;
            shopWhy = $"wall x={pos.X:F1} z={pos.Z:F1} size=({size.X:F1},{size.Z:F1}) faceOff={off:F1}m distFromSpawn={d2:F0}m";
            placedShop = true;
        }
        if (!placedShop)
        {
            float fx = StreetBuilder.NsX[0] + StreetBuilder.RoadHalf + StreetBuilder.PavementWidth + 6f;
            shopAt = new Vector3(fx, MapImport.HeightAt(fx, 60f), 60f);
            shopYaw = -Mathf.Pi * 0.5f;
            shopWhy = "fallback open grass";
        }
        GD.Print($"OWSLANDMARK teashop wall {shopWhy} at=({shopAt.X:F1},{shopAt.Z:F1}) yaw={shopYaw:F2}");
        AddChild(LandmarkModels.TeaShop(shopAt, shopYaw));

        // the villages: one in each of the map's own village clusters, each on a plot clear of the map's village
        // houses. The map stores node names truncated to fifteen characters, so the clusters are matched on the part
        // of the name that survives ("Village_West", "Village_NorthEa"). Each village has its own lane direction and
        // its own seed, so one is not a copy of another rotated.
        void PlaceVillage(string match, string label, float yaw, int seed, bool fishing = false, Vector2? pin = null)
        {
            int pieces2 = 0;
            float vx2 = 0f, vz2 = 0f;
            foreach (var piece in _pieces)
            {
                if (piece.Node == null || !(piece.Name ?? "").Contains(match)) continue;
                vx2 += piece.Centre.X; vz2 += piece.Centre.Z; pieces2++;
            }
            if (pieces2 == 0)
            {
                GD.Print($"OWSLANDMARK {label} no map pieces, skipped");
                return;
            }
            if (!pin.HasValue && fishing)
            {
                // a fishing village needs a plot on the sea side of the coast road, close enough for its lane to reach
                // the water; if no such plot is free, leave it out rather than stand it in the sea
            }
            var vc = new Vector2(vx2 / pieces2, vz2 / pieces2);
            var vAt = new Vector3(vc.X, 0f, vc.Y);
            bool placed2 = false;
            float yawUse = yaw;
            float handRoad = -1f, handShore = -1f;
            if (pin.HasValue)
            {
                // a published village stays exactly where its frame was shot
                vAt = new Vector3(pin.Value.X, MapImport.HeightAt(pin.Value.X, pin.Value.Y), pin.Value.Y);
                placed2 = true;
            }
            if (fishing && !FishingVillageEnabled)
            {
                // held on 18 Dec: the plot lands on the strip now, but the beach reads as 50 m of empty sand with
                // half-sunk boats and no jetty in frame, so it is not shipped until it is worth looking at
                GD.Print($"OWSLANDMARK {label} held, not placed: beach still does not sell");
                return;
            }
            if (fishing && !placed2)
            {
                // Hand-placed, not searched: the plot goes on the strip between the coast road and the water.
                // The lane direction is the nearest water, the plot sits back from the waterline far enough for a
                // cut-down yard, and it slides along the shore to where the coast road's own surface leaves it clear.
                float seaYaw = 0f, seaD = float.MaxValue;
                for (int a = 0; a < 24; a++)
                {
                    float ang = a * Mathf.Pi / 12f;
                    for (float r = 10f; r <= 220f; r += 5f)
                        if (MapImport.HeightAt(vc.X + Mathf.Sin(ang) * r, vc.Y + Mathf.Cos(ang) * r) < MapImport.WaterY + 0.3f)
                        { if (r < seaD) { seaD = r; seaYaw = ang; } break; }
                }
                if (seaD < float.MaxValue)
                {
                    var sdir = new Vector2(Mathf.Sin(seaYaw), Mathf.Cos(seaYaw));
                    var tan = new Vector2(-sdir.Y, sdir.X);
                    float bestScore = float.MinValue;
                    for (float side = 0f; side <= 72f; side += 6f)
                    {
                        for (int sgn = 0; sgn < 2; sgn++)
                        {
                            float off = sgn == 0 ? side : -side;
                            var c = vc + sdir * (seaD - 30f) + tan * off;
                            if (MapImport.HeightAt(c.X, c.Y) < MapImport.WaterY + 1.2f) continue;
                            float roadD = float.MaxValue;
                            foreach (var piece in _pieces)
                            {
                                if (piece.Node == null || !(piece.Name ?? "").Contains("Road")) continue;
                                float d = new Vector2(piece.Centre.X - c.X, piece.Centre.Z - c.Y).Length() - piece.Radius;
                                if (d < roadD) roadD = d;
                            }
                            float waterNear = float.MaxValue;
                            for (float wr = 6f; wr <= 90f; wr += 4f)
                                if (MapImport.HeightAt(c.X + sdir.X * wr, c.Y + sdir.Y * wr) < MapImport.WaterY + 0.3f) { waterNear = wr; break; }
                            if (waterNear > 46f) continue;
                            float score = Mathf.Min(roadD, 60f) - Mathf.Abs(waterNear - 30f) * 0.4f - side * 0.15f;
                            if (score <= bestScore) continue;
                            bestScore = score;
                            vAt = new Vector3(c.X, MapImport.HeightAt(c.X, c.Y), c.Y);
                            yawUse = seaYaw;
                            handRoad = roadD;
                            handShore = waterNear;
                            placed2 = true;
                        }
                    }
                }
                GD.Print($"OWSLANDMARK {label} handplaced={placed2} seaYaw={seaYaw:F2} roadClear={handRoad:F0}m waterNear={handShore:F0}m " +
                         $"at=({vAt.X:F0},{vAt.Z:F0}) ground={MapImport.HeightAt(vAt.X, vAt.Z):F2} waterY={MapImport.WaterY:F2}");
                if (placed2)
                {
                    var sd = new Vector2(Mathf.Sin(yawUse), Mathf.Cos(yawUse));
                    var prof = "";
                    for (float r = 0f; r <= 90f; r += 10f)
                        prof += $"{r:F0}:{MapImport.HeightAt(vAt.X + sd.X * r, vAt.Z + sd.Y * r):F2} ";
                    GD.Print($"OWSLANDMARK {label} laneProfile {prof}");
                    foreach (var piece in _pieces)
                    {
                        if (piece.Node == null || !(piece.Name ?? "").Contains("Road")) continue;
                        float d = new Vector2(piece.Centre.X - vAt.X, piece.Centre.Z - vAt.Z).Length();
                        if (d > 140f) continue;
                        GD.Print($"OWSLANDMARK {label} roadPiece {piece.Name} centre=({piece.Centre.X:F0},{piece.Centre.Z:F0}) radius={piece.Radius:F0} d={d:F0} surf={d - piece.Radius:F0}");
                    }
                }
            }
            for (float ring = 0f; ring <= 320f && !placed2; ring += 16f)
            {
                for (int a = 0; a < 12 && !placed2; a++)
                {
                    float ang = a * Mathf.Pi / 6f;
                    float cx6 = vc.X + Mathf.Cos(ang) * ring;
                    float cz6 = vc.Y + Mathf.Sin(ang) * ring;
                    bool clear2 = true;
                    foreach (var piece in _pieces)
                    {
                        if (piece.Node == null) continue;
                        var n4 = piece.Name ?? "";
                        if (n4.Contains("Terrain") || n4.Contains("Paving") || n4.Contains("Sea")) continue;
                        // a highway surface sits about half a metre above the terrain and pokes through a village
                        // apron, so a plot has to be well clear of one
                        float need = n4.Contains("Highway") ? 60f : n4.Contains("Road") ? 30f : 20f;
                        // the clearance is to the piece's own surface, not to its centre: a road or a highway is tens of
                        // metres across, so a centre distance of 32 m can still leave the piece standing in the plot
                        float surf = new Vector2(piece.Centre.X - cx6, piece.Centre.Z - cz6).Length() - piece.Radius;
                        if (surf < need) { clear2 = false; break; }
                    }
                    if (!clear2) continue;
                    // a fishing village has to stand on land with water within reach of its lane
                    if (fishing)
                    {
                        if (MapImport.HeightAt(cx6, cz6) < MapImport.WaterY + 2f) continue;
                        bool waterNear = false;
                        for (int wa = 0; wa < 24 && !waterNear; wa++)
                        {
                            float wang = wa * Mathf.Pi / 12f;
                            for (float wr = 12f; wr <= 220f; wr += 6f)
                                if (MapImport.HeightAt(cx6 + Mathf.Sin(wang) * wr, cz6 + Mathf.Cos(wang) * wr) < MapImport.WaterY + 0.3f) { waterNear = true; break; }
                        }
                        if (!waterNear) continue;
                        // and close enough that its lane runs down to the beach rather than stopping short of it
                        float nearD = float.MaxValue;
                        for (int wa = 0; wa < 24; wa++)
                        {
                            float wang = wa * Mathf.Pi / 12f;
                            for (float wr = 12f; wr <= 120f; wr += 4f)
                                if (MapImport.HeightAt(cx6 + Mathf.Sin(wang) * wr, cz6 + Mathf.Cos(wang) * wr) < MapImport.WaterY + 0.3f) { if (wr < nearD) nearD = wr; break; }
                        }
                        if (nearD > 110f) continue;
                        // and it must stand on the sea side of the coast road, not across it
                        if (nearD < 26f) continue;
                        // and it must stand clear of the coast road's own surface, so the road does not cut the yard
                        bool roadTooClose = false;
                        foreach (var piece in _pieces)
                        {
                            if (piece.Node == null || !(piece.Name ?? "").Contains("Road")) continue;
                            if (new Vector2(piece.Centre.X - cx6, piece.Centre.Z - cz6).Length() - piece.Radius < 12f) { roadTooClose = true; break; }
                        }
                        if (roadTooClose) continue;
                    }
                    vAt = new Vector3(cx6, MapImport.HeightAt(cx6, cz6), cz6);
                    placed2 = true;
                }
            }
            // a fishing village turns its lane to the nearest water, so the lane runs down to the shore
            if (fishing && handShore < 0f)
            {
                float bestD = float.MaxValue;
                for (int a = 0; a < 24; a++)
                {
                    float ang = a * Mathf.Pi / 12f;
                    for (float r = 10f; r <= 220f; r += 5f)
                    {
                        if (MapImport.HeightAt(vAt.X + Mathf.Sin(ang) * r, vAt.Z + Mathf.Cos(ang) * r) < MapImport.WaterY + 0.3f)
                        {
                            if (r < bestD) { bestD = r; yawUse = ang; }
                            break;
                        }
                    }
                }
                GD.Print($"OWSLANDMARK {label} water yaw={yawUse:F2} shore={bestD:F0}m waterY={MapImport.WaterY:F2} plotY={vAt.Y:F1}");
            }
            GD.Print($"OWSLANDMARK {label} pieces={pieces2} centre=({vc.X:F0},{vc.Y:F0}) plot={placed2} at=({vAt.X:F0},{vAt.Z:F0}) yaw={yawUse:F2}");
            if (fishing && !placed2)
            {
                GD.Print($"OWSLANDMARK {label} no plot clear of the coast road and within reach of the water, skipped");
                return;
            }
            foreach (var piece in _pieces)
            {
                if (piece.Node == null) continue;
                float dd = new Vector2(piece.Centre.X - vAt.X, piece.Centre.Z - vAt.Z).Length();
                // the fishing village reaches 100 m to its shore, so it needs the wide list to know what it stands on
                if (dd > (fishing ? 130f : 45f)) continue;
                GD.Print($"OWSNEAR {label} name={piece.Name} d={dd:F0} centre=({piece.Centre.X:F0},{piece.Centre.Y:F1},{piece.Centre.Z:F0})");
            }
            GD.Print($"OWSNEAR {label} heightAtVillage={MapImport.HeightAt(vAt.X, vAt.Z):F2}");
            AddChild(VillageBuilder.Build(vAt, yawUse, seed, fishing, label));
        }
        PlaceVillage("Village_West", "Village_West", 0f, 20261217, false, new Vector2(-1483f, 645f));
        PlaceVillage("Village_NorthEa", "Village_NorthEast", Mathf.Pi * 0.5f, 20261218, false, new Vector2(894f, -812f));
        PlaceVillage("Village_East_Ho", "Village_East", Mathf.Pi, 20261219, false, new Vector2(1357f, -226f));
        PlaceVillage("Fishing_Village", "Fishing_Village", 0f, 20261220, true);

        // the petrol bunk: beside a street traffic actually runs on, nearest the spawn, clear of the junctions and
        // of anything already standing there. Its forecourt faces the road, and the office sits at the back.
        float bx = StreetBuilder.NsX[StreetBuilder.NsX.Length - 1] + StreetBuilder.RoadHalf + StreetBuilder.PavementWidth + 16f;
        float bz = StreetBuilder.EwZ[3];
        float bunkYaw = Mathf.Pi * 0.5f;
        float bestBunkD = float.MaxValue;
        string bunkWhy = "fallback edge of grid";
        for (int i = 0; i < StreetBuilder.NsX.Length; i++)
        {
            float sx3 = StreetBuilder.NsX[i];
            for (int j = 0; j + 1 < StreetBuilder.EwZ.Length; j++)
            {
                float mz = (StreetBuilder.EwZ[j] + StreetBuilder.EwZ[j + 1]) * 0.5f;
                for (int side = 0; side < 2; side++)
                {
                    bool east = side == 0;
                    // the apron's front edge lands on the pavement: half the forecourt is 13.2 m
                    float cx3 = sx3 + (east ? 1f : -1f) * (StreetBuilder.RoadHalf + StreetBuilder.PavementWidth + 13.4f);
                    bool blocked3 = CityWorld.WallAt(cx3, mz);
                    foreach (var q in CityPack.Placed)
                        if (Mathf.Abs(q.X - cx3) < 17f && Mathf.Abs(q.Z - mz) < 17f) { blocked3 = true; break; }
                    if (blocked3) continue;
                    if (!StallClear(cx3, mz, 14f)) continue;
                    float d3 = new Vector2(cx3 - (-140f), mz - 60f).Length();
                    if (d3 >= bestBunkD) continue;
                    bestBunkD = d3;
                    bx = cx3; bz = mz;
                    bunkYaw = east ? -Mathf.Pi * 0.5f : Mathf.Pi * 0.5f;
                    bunkWhy = $"street x={sx3:F0} z={mz:F0} side={(east ? "east" : "west")} distFromSpawn={d3:F0}m";
                }
            }
        }
        GD.Print($"OWSLANDMARK bunk {bunkWhy}");
        AddChild(LandmarkModels.PetrolBunk(new Vector3(bx, MapImport.HeightAt(bx, bz), bz), bunkYaw));
    }

    /// <summary>Is a square of ground round this point free of buildings, off the carriageway and clear of stalls?
    /// Used to give a landmark a plot instead of standing it inside whatever is already there.</summary>
    /// <summary>True when nothing but ground and paving is within <paramref name="r"/> metres: the market's stall rows
    /// count as obstacles, so the temple does not end up wedged between snack stalls with a canopy across the view.</summary>
    private bool StallClear(float x, float z, float r)
    {
        foreach (var piece in _pieces)
        {
            if (piece.Node == null) continue;
            var n = piece.Name ?? "";
            if (n.Contains("Paving") || n.Contains("Road") || n.Contains("Terrain") || n.Contains("Ground")) continue;
            if (new Vector2(piece.Centre.X - x, piece.Centre.Z - z).Length() < r) return false;
        }
        return true;
    }

    private bool ClearPlot(float x, float z, float half)
    {
        if (CityWorld.WallAt(x, z)) return false;
        for (int i = -1; i <= 1; i++)
            for (int j = -1; j <= 1; j++)
                if (CityWorld.WallAt(x + i * half, z + j * half)) return false;
        // not on a street or its pavement
        // clear of the stall band that lines the streets as well as of the carriageway itself
        foreach (var sx in StreetBuilder.NsX)
            if (Mathf.Abs(x - sx) < StreetBuilder.RoadHalf + StreetBuilder.PavementWidth + half + 8f) return false;
        foreach (var sz in StreetBuilder.EwZ)
            if (Mathf.Abs(z - sz) < StreetBuilder.RoadHalf + StreetBuilder.PavementWidth + half + 8f) return false;
        return true;
    }

    /// <summary>Review pass: the map's own buildings are hidden and the pack's meshes stand on their footprints along
    /// one street, so the swap can be looked at before it goes everywhere.</summary>
    private void PlacePackBuildings()
    {
        int placed = CityPack.Build(this);
        // hide by footprint, not by name: a map building only goes if a pack building stands on its own footprint,
        // so a block the pack does not cover keeps its building instead of becoming an empty lot
        int hidden = 0, kept = 0;
        var perKind = new Dictionary<string, int>();
        var keptNames = new Dictionary<string, int>();
        foreach (var piece in _pieces)
        {
            if (!piece.Name.StartsWith("Building") || piece.Node == null) continue;
            var box = piece.Node.GlobalTransform * piece.Node.GetAabb();
            Vector3 c = box.GetCenter();
            int hit = -1;
            for (int i = 0; i < CityPack.Placed.Count; i++)
            {
                Vector3 p = CityPack.Placed[i];
                if (Mathf.Abs(p.X - c.X) <= box.Size.X * 0.5f + 0.5f && Mathf.Abs(p.Z - c.Z) <= box.Size.Z * 0.5f + 0.5f) { hit = i; break; }
            }
            if (hit >= 0)
            {
                // the per-frame cull loop sets Visible from the piece's own cull distance, so hiding has to go through that
                piece.VisibleDistance = -1f;
                piece.Node.Visible = false;
                hidden++;
                string k = CityPack.PlacedKinds[hit];
                perKind[k] = perKind.TryGetValue(k, out int n) ? n + 1 : 1;
            }
            else
            {
                kept++;
                string nm = piece.Name.Length > 24 ? piece.Name[..24] : piece.Name;
                keptNames[nm] = keptNames.TryGetValue(nm, out int n2) ? n2 + 1 : 1;
            }
        }
        var sb = new System.Text.StringBuilder();
        foreach (var kv in perKind) sb.Append($"{kv.Key}={kv.Value} ");
        GD.Print($"OWSPACKBUILD placed={placed} mapPiecesHidden={hidden} kept={kept} perKind[{sb.ToString().Trim()}]");
        foreach (var kv in keptNames) GD.Print($"OWSPACKKEPT name={kv.Key} n={kv.Value}");
    }

    /// <summary>The street on the new map's own named grid: the map's street ribbons are hidden and ours is built in
    /// their place, so the road follows the ground, has a kerb that reads as a step and lane paint that cannot turn a
    /// whole surface a flat colour.</summary>
    private bool _streetsBuilt;

    /// <summary>The street cannot be built until the height field is loaded, or every vertex lands at y = 0.</summary>
    private void BuildStreetsDeferred()
    {
        if (MapImport.Active) { BuildStreets(); return; }
        CallDeferred(nameof(BuildStreetsDeferred));
    }

    private void BuildStreets()
    {
        if (_streetsBuilt) return;
        _streetsBuilt = true;
        int hidden = 0;
        foreach (var piece in _pieces)
        {
            if (!piece.Name.StartsWith("City_Street") || piece.Node == null) continue;
            piece.VisibleDistance = -1f;
            piece.Node.Visible = false;
            hidden++;
        }
        int tris = StreetBuilder.Build(this);
        GD.Print($"OWSTREETBUILD mapStreetPiecesHidden={hidden} tris={tris}");
        StreetBuilder.BuildAprons(this);
        ShopFronts.Build(this);
        MarketPlaza.Build(this);
        StallRow.Build(this);
        PlaceLandmarks();
    }

    private void HideDuplicateFloorPlanes()
    {
        int hidden = 0;
        foreach (var piece in _pieces)
        {
            if (piece.Node == null || piece.Node.Mesh == null) continue;
            var ab = piece.Node.GlobalTransform * piece.Node.GetAabb();
            // the sea is a single 4 km quad at water level and must stay; only the flat duplicate floor quads go
            if (piece.Name == "Sea" || piece.Name.StartsWith("Sea")) continue;
            if (ab.Size.X < 700f || ab.Size.Z < 700f) continue;
            piece.Node.Visible = false;
            hidden++;
            GD.Print($"OWSCITYDUPE off name={piece.Name} span=({ab.Size.X:F0}x{ab.Size.Z:F0}) top={ab.End.Y:F2}");
        }
        GD.Print($"OWSCITYDUPE hidden={hidden}");
    }

    /// <summary>The ground he stands on: a height-map collider from the same bake the walk height comes from,
    /// at 4 m per cell. No triangle mesh is ever used for collision.</summary>
    private void BuildGroundCollider()
    {
        const int n = 1201;
        const float step = CityWorld.MapSpan / (n - 1);   // one metre per cell: a height map cannot be scaled
        var data = new float[n * n];
        for (int z = 0; z < n; z++)
            for (int x = 0; x < n; x++)
                data[x + z * n] = MapImport.HeightAt(-CityWorld.MapSpan * 0.5f + x * step, -CityWorld.MapSpan * 0.5f + z * step);
        var shape = new HeightMapShape3D { MapWidth = n, MapDepth = n, MapData = data };
        // Layer 4 only: the walking body ignores this collider on purpose. Measured with a ray against it, its
        // surface sits 0.25 to 0.60 m above the height he actually walks on wherever a pavement is baked into the
        // map, so its edge stopped him 2 to 4 m short of every counter as an invisible wall. His feet follow the
        // height field instead, and the collider stays for props and anything else that needs a floor.
        var body = new StaticBody3D { Name = "CityGround", CollisionLayer = 4, CollisionMask = 0 };
        body.AddChild(new CollisionShape3D { Shape = shape, Scale = new Vector3(step, 1f, step) });
        // a height map is centred on its own origin, so it already spans the whole map from there
        body.Position = Vector3.Zero;
        AddChild(body);
        GD.Print($"OWSCITY ground collider cells={n}x{n} step={step:F1}m");
    }

    public void LoadAll(string dir)
    {
        _vertexMat = new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            Roughness = 0.95f,
            Metallic = 0f,
            // his ground is a flat, matte surface: the default specular picked up the blue sky and turned
            // every grey-green street teal
            SpecularMode = BaseMaterial3D.SpecularModeEnum.Disabled,
            // his ground planes wind the other way round from Godot's front face, so they were culled and the
            // sky's ground hemisphere showed through where the street should be
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        };
        _waterMat = new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            AlbedoColor = new Color(0.16f, 0.42f, 0.62f, 0.72f),
            Roughness = 0.12f,
            Metallic = 0f,
        };
        var text = FileAccess.GetFileAsString(dir + "manifest.json");
        if (string.IsNullOrEmpty(text)) { GD.Print("OWSCITY no manifest"); return; }
        var json = Json.ParseString(text).AsGodotDictionary();
        foreach (var t in json["tiles"].AsGodotArray()) LoadTile(dir + t.AsGodotDictionary()["file"].AsString());
    }

    private void LoadTile(string path)
    {
        byte[] b = FileAccess.GetFileAsBytes(path);
        if (b == null || b.Length < 12 || Encoding.ASCII.GetString(b, 0, 4) != "OWST")
        {
            GD.Print($"OWSCITY unreadable {path}");
            return;
        }
        int subs = BitConverter.ToInt32(b, 8);
        int off = 12;
        var heads = new (int mat, int vc, int ic, Vector3 lo, Vector3 span, string name)[subs];
        for (int s = 0; s < subs; s++)
        {
            int mat = BitConverter.ToInt32(b, off); off += 4;
            int vc = BitConverter.ToInt32(b, off); off += 4;
            int ic = BitConverter.ToInt32(b, off); off += 4;
            float lx = BitConverter.ToSingle(b, off), ly = BitConverter.ToSingle(b, off + 4), lz = BitConverter.ToSingle(b, off + 8); off += 12;
            float sx = BitConverter.ToSingle(b, off), sy = BitConverter.ToSingle(b, off + 4), sz = BitConverter.ToSingle(b, off + 8); off += 12;
            string nm = Encoding.ASCII.GetString(b, off, 16).TrimEnd('\0'); off += 16;
            heads[s] = (mat, vc, ic, new Vector3(lx, ly, lz), new Vector3(sx, sy, sz), nm);
        }
        for (int s = 0; s < subs; s++)
        {
            var h = heads[s];
            var verts = new Vector3[h.vc];
            var norms = new Vector3[h.vc];
            var cols = new Color[h.vc];
            for (int i = 0; i < h.vc; i++)
            {
                ushort qx = BitConverter.ToUInt16(b, off); off += 2;
                ushort qy = BitConverter.ToUInt16(b, off); off += 2;
                ushort qz = BitConverter.ToUInt16(b, off); off += 2;
                verts[i] = new Vector3(h.lo.X + h.span.X * qx / 65535f, h.lo.Y + h.span.Y * qy / 65535f, h.lo.Z + h.span.Z * qz / 65535f);
            }
            for (int i = 0; i < h.vc; i++)
            {
                sbyte nx = (sbyte)b[off], ny = (sbyte)b[off + 1], nz = (sbyte)b[off + 2]; off += 3;
                norms[i] = new Vector3(nx / 127f, ny / 127f, nz / 127f);
            }
            for (int i = 0; i < h.vc; i++)
            {
                cols[i] = new Color(b[off] / 255f, b[off + 1] / 255f, b[off + 2] / 255f, b[off + 3] / 255f); off += 4;
            }
            var idx = new int[h.ic];
            for (int i = 0; i < h.ic; i++) { idx[i] = (int)BitConverter.ToUInt32(b, off); off += 4; }
            // The map's stall pieces are a bare canopy slab: every vertex sits in a 0.35 m band about 3.3 m above
            // the pavement, with no legs, no table and no roof under it. At distance that draws as a bright yellow,
            // red and blue ribbon floating across the horizon with sky under it, which is what he filmed as the
            // orange blink. Hidden until our own stalls, with legs and a proper roof, stand on the same rows.
            if (h.name.StartsWith("Stall")) { HiddenStalls++; continue; }
            var arrays = new Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = verts;
            arrays[(int)Mesh.ArrayType.Normal] = norms;
            arrays[(int)Mesh.ArrayType.Color] = cols;
            arrays[(int)Mesh.ArrayType.Index] = idx;
            var mesh = new ArrayMesh();
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
            if (h.name == "Water") continue;
            if (System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--owsnoterrain") >= 0 && h.name == "Terrain") continue;
            var mi = new MeshInstance3D
            {
                Mesh = mesh,
                MaterialOverride = h.name == "Water" ? _waterMat : _vertexMat,
                CastShadow = (h.name == "Buildings" || h.name == "Trees" || h.name == "Props")
                    ? GeometryInstance3D.ShadowCastingSetting.On
                    : GeometryInstance3D.ShadowCastingSetting.Off,
            };
            var box = new Aabb();
            bool first = true;
            foreach (var v in verts)
            {
                if (first) { box = new Aabb(v, Vector3.Zero); first = false; }
                else box = box.Expand(v);
            }
            AddChild(mi);
            _pieces.Add(new CityPiece
            {
                Node = mi,
                Name = h.name,
                Tris = h.ic / 3,
                Centre = box.GetCenter(),
                Radius = box.Size.Length() * 0.5f,
                VisibleDistance = Mathf.Min(LimitFor(h.name) + box.Size.Length() * 0.5f, 1080f),
            });
            TriangleCount += h.ic / 3;
        }
    }

    /// <summary>Startup check: the height the map reports at a point against the height his own road and town
    /// geometry has there. If the two disagree the player is standing on a surface that is not the one drawn,
    /// which is the fault that sent him to a shoreline on his phone.</summary>
    /// <summary>Stage 2 material proof: put a triplanar material on the single tile nearest a point and report
    /// which one it was, so one wall can be judged before the whole city pays for it.</summary>
    public string ApplyTriplanarToNearest(Vector3 at, Material mat)
    {
        CityPiece best = null;
        float bestD = 1e9f;
        foreach (var piece in _pieces)
        {
            if (piece.Node == null) continue;
            float d = piece.Centre.DistanceTo(at);
            if (d < bestD) { bestD = d; best = piece; }
        }
        if (best == null) return "none";
        best.Node.MaterialOverride = mat;
        return $"{best.Name} tris={best.Tris} centre=({best.Centre.X:F0},{best.Centre.Z:F0}) d={bestD:F0}m";
    }

    /// <summary>Put the material on every city tile, for a whole-city cost measurement.</summary>
    public int ApplyTriplanarToAll(Material mat)
    {
        int n = 0;
        foreach (var piece in _pieces)
        {
            if (piece.Node == null) continue;
            piece.Node.MaterialOverride = mat;
            n++;
        }
        return n;
    }

    /// <summary>A tileable plaster texture: large mottling, a finer mottle over it, grain, and vertical dirt
    /// streaks. The noise lattice wraps, so the texture repeats without a seam at any tiling.</summary>
    public static ImageTexture BuildPlasterTexture(int size = 512)
    {
        // Weathered plaster, not sandpaper: most of the tonal movement is in patches a metre or two across, the fine
        // grain is only there to stop a flat patch looking plastic, and the dirt runs down in wide soft streaks.
        var img = Image.Create(size, size, false, Image.Format.Rgb8);
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float u = (float)x / size, v = (float)y / size;
                float patch = PeriodicNoise(u, v, 2, 3) - 0.5f;        // metre-scale patches
                float drift = PeriodicNoise(u, v, 5, 12) - 0.5f;        // two-metre tonal drift
                float grain = PeriodicNoise(u, v, 64, 21) - 0.5f;       // just enough to break up a flat patch
                float shade = 0.82f + patch * 0.20f + drift * 0.11f + grain * 0.035f;
                // dirt streaks: wide columns of dirt with soft edges, broken along their length
                float col = PeriodicNoise(u, 0.5f, 10, 41);
                float col2 = PeriodicNoise(u, 0.5f, 23, 44);
                float streak = Mathf.Max(0f, col - 0.52f) * 1.6f + Mathf.Max(0f, col2 - 0.66f) * 0.9f;
                if (streak > 0f)
                {
                    float run = PeriodicNoise(u * 3f, v, 9, 55);
                    shade -= streak * (0.16f + run * 0.22f);
                }
                shade = Mathf.Clamp(shade, 0f, 1f);
                img.SetPixel(x, y, new Color(shade, shade * 0.995f, shade * 0.985f));
            }
        img.GenerateMipmaps();
        return ImageTexture.CreateFromImage(img);
    }

    /// <summary>A brick face at a believable course size: 8 courses per tile with a mortar joint, each brick a
    /// slightly different tone, and every other course offset by half a brick.</summary>
    public static ImageTexture BuildBrickTexture(int size = 256)
    {
        var img = Image.Create(size, size, false, Image.Format.Rgb8);
        int courses = 24, perCourse = 8;   // a course about 80 mm and a brick about 230 mm at the tiling the shader uses
        int courseH = size / courses, brickW = size / perCourse;
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                int row = y / courseH;
                int shift = (row % 2) * (brickW / 2);
                int bx = ((x + shift) % size) / brickW;
                bool mortar = (y % courseH) < 3 || ((x + shift) % brickW) < 3;
                float tone = mortar ? 0.62f : 0.82f + (Hash2(bx, row, 17) - 0.5f) * 0.30f;
                tone += (PeriodicNoise((float)x / size, (float)y / size, 32, 71) - 0.5f) * 0.06f;
                tone = Mathf.Clamp(tone, 0f, 1f);
                img.SetPixel(x, y, new Color(tone, tone * 0.97f, tone * 0.93f));
            }
        img.GenerateMipmaps();
        return ImageTexture.CreateFromImage(img);
    }

    private static float Hash2(int x, int y, int seed)
    {
        uint h = (uint)(x * 374761393 + y * 668265263 + seed * 2246822519);
        h = (h ^ (h >> 13)) * 1274126177u;
        return ((h ^ (h >> 16)) & 0xffffff) / (float)0xffffff;
    }

    /// <summary>Value noise on a lattice that wraps at the given period, so a texture built from it tiles.</summary>
    private static float PeriodicNoise(float u, float v, int period, int seed)
    {
        float fx = u * period, fy = v * period;
        int x0 = Mathf.FloorToInt(fx), y0 = Mathf.FloorToInt(fy);
        float tx = fx - x0, ty = fy - y0;
        tx = tx * tx * (3f - 2f * tx);
        ty = ty * ty * (3f - 2f * ty);
        float a = Hash2(x0, y0, seed), b = Hash2(x0 + 1, y0, seed);
        float c = Hash2(x0, y0 + 1, seed), d = Hash2(x0 + 1, y0 + 1, seed);
        return Mathf.Lerp(Mathf.Lerp(a, b, tx), Mathf.Lerp(c, d, tx), ty);
    }

    /// <summary>Asphalt: tonal drift, aggregate, tar seams and patch repairs that have been dug up and filled.</summary>
    public static ImageTexture BuildAsphaltTexture(int size = 512)
    {
        var img = Image.Create(size, size, false, Image.Format.Rgb8);
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float u = (float)x / size, v = (float)y / size;
                float drift = PeriodicNoise(u, v, 3, 3) - 0.5f;
                float patch = PeriodicNoise(u, v, 7, 8) - 0.5f;
                float grit = PeriodicNoise(u, v, 96, 19) - 0.5f;
                float shade = 0.36f + drift * 0.10f + patch * 0.06f + grit * 0.10f;
                // a repair: a whole cell of the grid gets a slightly different mix and a dark seam round it
                int cx = (int)(u * 4f), cy = (int)(v * 4f);
                float fu = u * 4f - cx, fv = v * 4f - cy;
                float hh = Hash2(cx, cy, 31);
                if (hh > 0.55f)
                {
                    shade += 0.035f;
                    bool seam = fu < 0.012f || fu > 0.988f || fv < 0.012f || fv > 0.988f;
                    if (seam) shade -= 0.07f;
                }
                // tar seams: two long dark lines across the tile
                float seamA = Mathf.Abs(v - (0.28f + 0.04f * PeriodicNoise(u, 0.3f, 6, 5)));
                float seamB = Mathf.Abs(u - (0.71f + 0.03f * PeriodicNoise(v, 0.7f, 6, 6)));
                if (seamA < 0.004f || seamB < 0.004f) shade -= 0.08f;
                shade = Mathf.Clamp(shade, 0f, 1f);
                img.SetPixel(x, y, new Color(shade, shade * 0.99f, shade * 0.97f));
            }
        img.GenerateMipmaps();
        return ImageTexture.CreateFromImage(img);
    }

    /// <summary>Paving slabs: a joint grid, a slightly different tone on every slab, wear in the middle of each.</summary>
    public static ImageTexture BuildPavementTexture(int size = 512)
    {
        var img = Image.Create(size, size, false, Image.Format.Rgb8);
        int per = 4;
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float u = (float)x / size, v = (float)y / size;
                int sx = (int)(u * per), sy = (int)(v * per);
                float fu = u * per - sx, fv = v * per - sy;
                bool joint = fu < 0.045f || fu > 0.955f || fv < 0.045f || fv > 0.955f;
                float tone = 0.78f + (Hash2(sx, sy, 13) - 0.5f) * 0.30f;
                tone += (PeriodicNoise(u, v, 40, 27) - 0.5f) * 0.07f;
                // a lit chamfer along the top edge of each slab, then the joint itself in shadow
                bool chamfer = fv > 0.045f && fv < 0.075f;
                if (chamfer) tone += 0.10f;
                if (joint) tone -= 0.34f;
                tone = Mathf.Clamp(tone, 0f, 1f);
                img.SetPixel(x, y, new Color(tone, tone * 0.995f, tone * 0.985f));
            }
        img.GenerateMipmaps();
        return ImageTexture.CreateFromImage(img);
    }

    /// <summary>Kerb stone: pale concrete, a joint every metre, stained toward the road.</summary>
    public static ImageTexture BuildKerbTexture(int size = 256)
    {
        var img = Image.Create(size, size, false, Image.Format.Rgb8);
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float u = (float)x / size, v = (float)y / size;
                float tone = 0.86f + (PeriodicNoise(u, v, 8, 33) - 0.5f) * 0.10f;
                tone += (PeriodicNoise(u, v, 48, 37) - 0.5f) * 0.05f;
                if (v < 0.04f || v > 0.96f) tone -= 0.10f;           // joint between kerb stones
                if (u < 0.06f) tone -= 0.12f;                         // the gutter side is dirtier
                tone = Mathf.Clamp(tone, 0f, 1f);
                img.SetPixel(x, y, new Color(tone, tone * 0.99f, tone * 0.97f));
            }
        img.GenerateMipmaps();
        return ImageTexture.CreateFromImage(img);
    }

    /// <summary>Road and pavement finish, same dominant-axis treatment as the walls so the cost stays put. Roads take
    /// the asphalt face, the town ground takes paving slabs, and any near-vertical face on either is a kerb.</summary>
    public int ApplyGroundMaterial(bool asphalt, float strength = 0.62f, float tiling = 0.35f, string pieceName = null)
    {
        var top = asphalt ? BuildAsphaltTexture() : BuildPavementTexture();
        var kerb = BuildKerbTexture();
        var shader = GD.Load<Shader>("res://shaders/ground_axis.gdshader");
        string want = pieceName ?? (asphalt ? "Roads" : "Town_Ground");
        int n = 0;
        foreach (var piece in _pieces)
        {
            if (piece.Name != want || piece.Node == null) continue;
            if (n == 0 && piece.Node.Mesh is ArrayMesh am)
            {
                for (int sfc = 0; sfc < am.GetSurfaceCount(); sfc++)
                {
                    var m0 = piece.Node.GetSurfaceOverrideMaterial(sfc) ?? am.SurfaceGetMaterial(sfc);
                    var std = m0 as StandardMaterial3D;
                    var arrays = am.SurfaceGetArrays(sfc);
                    int vc = arrays.Count > 0 ? arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array().Length : 0;
                    GD.Print($"OWSWALLSURF surface={sfc} mat={m0?.GetType().Name ?? "null"} " +
                             $"albedo={(std != null ? std.AlbedoColor.ToHtml() : "-")} verts={vc} " +
                             $"vertexColour={(std?.VertexColorUseAsAlbedo.ToString() ?? "-")}");
                }
            }
            var mat = new ShaderMaterial { Shader = shader };
            mat.SetShaderParameter("top_tex", top);
            mat.SetShaderParameter("kerb_tex", kerb);
            mat.SetShaderParameter("strength", strength);
            mat.SetShaderParameter("tiling", tiling);
            mat.SetShaderParameter("mean_lum", asphalt ? 0.36f : 0.73f);
            if (pieceName == "Terrain") { mat.SetShaderParameter("band_lo", 13.4f); mat.SetShaderParameter("band_hi", 15.9f); }
            mat.SetShaderParameter("texture_albedo", 1f);   // the surface is our texture, not the map's teal vertex colour
            mat.SetShaderParameter("paint_keep", asphalt ? 1f : 0f);   // road markings keep their own paint
            mat.SetShaderParameter("ground_y", 14.6f);
            // the node-level override wins over a per-surface one, so it comes off and the original vertex-colour
            // material is carried onto every surface that is not the floor
            var carry = piece.Node.MaterialOverride;
            piece.Node.MaterialOverride = null;
            if (piece.Node.Mesh is ArrayMesh am2)
            {
                for (int sfc = 0; sfc < am2.GetSurfaceCount(); sfc++) piece.Node.SetSurfaceOverrideMaterial(sfc, carry);
                piece.Node.SetSurfaceOverrideMaterial(0, mat);
                _finishedSurfaces.Add((_pieces.IndexOf(piece), 0));
            }
            else piece.Node.MaterialOverride = mat;
            n++;
        }
        GD.Print($"OWSGROUND {(asphalt ? "roads" : "pavement")} piece={want} pieces={n} tiling={tiling:F2}");
        return n;
    }

    /// <summary>Cast a ray against the drawn city meshes (no colliders involved) and report the first surface it
    /// meets: piece name, surface index, hit point and distance. This is how the surface actually under his feet gets
    /// named, instead of guessing from a node name.</summary>
    public int LastHitPiece = -1;
    private readonly System.Collections.Generic.HashSet<(int, int)> _finishedSurfaces = new();

    /// <summary>Was this exact surface given the ground finish? A frame is only evidence if the surface under the
    /// camera is one the finish actually reached.</summary>
    public bool IsGroundFinished(int pieceIndex, int surface)
        => pieceIndex >= 0 && _finishedSurfaces.Contains((pieceIndex, surface));
    public string GroundHit(Vector3 from, Vector3 dir, float maxDist, out string pieceName, out int surface, out Vector3 hit)
    {
        pieceName = "none"; surface = -1; hit = Vector3.Zero;
        float best = maxDist;
        LastHitPiece = -1;
        for (int pi = 0; pi < _pieces.Count; pi++)
        {
            var piece = _pieces[pi];
            if (piece.Node == null || piece.Node.Mesh is not ArrayMesh) continue;
            var am = (ArrayMesh)piece.Node.Mesh;
            if (new Vector2(piece.Centre.X - from.X, piece.Centre.Z - from.Z).Length() > 260f) continue;
            var xf = piece.Node.GlobalTransform;
            for (int sfc = 0; sfc < am.GetSurfaceCount(); sfc++)
            {
                var arrays = am.SurfaceGetArrays(sfc);
                if (arrays.Count == 0) continue;
                var verts = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
                var idx = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
                if (idx.Length == 0) continue;
                for (int i = 0; i + 2 < idx.Length; i += 3)
                {
                    var a = xf * verts[idx[i]];
                    var b = xf * verts[idx[i + 1]];
                    var c = xf * verts[idx[i + 2]];
                    var e1 = b - a; var e2 = c - a;
                    var pv = dir.Cross(e2);
                    float det = e1.Dot(pv);
                    if (Mathf.Abs(det) < 1e-7f) continue;
                    float inv = 1f / det;
                    var tv = from - a;
                    float u = tv.Dot(pv) * inv;
                    if (u < 0f || u > 1f) continue;
                    var qv = tv.Cross(e1);
                    float v = dir.Dot(qv) * inv;
                    if (v < 0f || u + v > 1f) continue;
                    float t = e2.Dot(qv) * inv;
                    if (t <= 0.05f || t >= best) continue;
                    best = t;
                    pieceName = piece.Name;
                    surface = sfc;
                    LastHitPiece = pi;
                    hit = from + dir * t;
                }
            }
        }
        return best < maxDist ? $"hit {pieceName} surface={surface} at=({hit.X:F1},{hit.Y:F2},{hit.Z:F1}) d={best:F2}m" : "no hit";
    }

    /// <summary>Show or hide every piece with a given node name, for naming what a frame is really showing.</summary>
    public void SetNameVisible(string name, bool visible)
    {
        foreach (var piece in _pieces)
            if (piece.Name == name && piece.Node != null) piece.Node.Visible = visible;
        GD.Print($"OWSHIDE {name} visible={visible}");
    }

    /// <summary>Surfaces carried by the nearest piece of a given name, with vertex counts, so a probe can see what a
    /// node is really made of before a material is put on it.</summary>
    public string SurfaceReport(string name, Vector3 near)
    {
        CityPiece best = null;
        float bd = 1e9f;
        foreach (var piece in _pieces)
        {
            if (piece.Name != name || piece.Node?.Mesh is not ArrayMesh) continue;
            float d = new Vector2(piece.Centre.X - near.X, piece.Centre.Z - near.Z).Length();
            if (d < bd) { bd = d; best = piece; }
        }
        if (best == null) return "none";
        var am = (ArrayMesh)best.Node.Mesh;
        var sb = new System.Text.StringBuilder();
        sb.Append($"piece@({best.Centre.X:F0},{best.Centre.Z:F0}) d={bd:F0}m ");
        for (int i = 0; i < am.GetSurfaceCount(); i++)
        {
            var arrays = am.SurfaceGetArrays(i);
            int v = arrays.Count > 0 ? arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array().Length : 0;
            var m = best.Node.GetSurfaceOverrideMaterial(i) ?? am.SurfaceGetMaterial(i);
            sb.Append($"[s{i} verts={v} mat={m?.GetType().Name ?? "null"}] ");
        }
        return sb.ToString();
    }

    /// <summary>Give one surface of one piece its own ground finish, leaving every other surface - the water
    /// included - exactly as it was.</summary>
    public string ApplyGroundToSurface(int pieceIndex, int surface, bool asphalt, float strength, float tiling)
    {
        if (pieceIndex < 0 || pieceIndex >= _pieces.Count) return "bad piece";
        {
            var piece = _pieces[pieceIndex];
            if (piece.Node == null || piece.Node.Mesh is not ArrayMesh am) return "no mesh";
            if (surface < 0 || surface >= am.GetSurfaceCount()) return "bad surface";
            var top = asphalt ? BuildAsphaltTexture() : BuildPavementTexture();
            var kerb = BuildKerbTexture();
            var mat = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/ground_axis.gdshader") };
            mat.SetShaderParameter("top_tex", top);
            mat.SetShaderParameter("kerb_tex", kerb);
            mat.SetShaderParameter("strength", strength);
            mat.SetShaderParameter("tiling", tiling);
            mat.SetShaderParameter("mean_lum", asphalt ? 0.36f : 0.73f);
            mat.SetShaderParameter("texture_albedo", 1f);   // both road and pavement take the texture as colour
            mat.SetShaderParameter("paint_keep", asphalt ? 1f : 0f);
            mat.SetShaderParameter("ground_y", 14.6f);
            mat.SetShaderParameter("band_lo", -1000f);
            mat.SetShaderParameter("band_hi", 1000f);
            // a node-level MaterialOverride wins over any per-surface override, so it has to come off first: the
            // existing vertex-colour material is copied onto every other surface and only the chosen one changes
            var carry = piece.Node.MaterialOverride;
            piece.Node.MaterialOverride = null;
            for (int i = 0; i < am.GetSurfaceCount(); i++) piece.Node.SetSurfaceOverrideMaterial(i, carry);
            piece.Node.SetSurfaceOverrideMaterial(surface, mat);
            _finishedSurfaces.Add((pieceIndex, surface));
            return $"{piece.Name}#{pieceIndex} surface={surface} finished at ({piece.Centre.X:F0},{piece.Centre.Z:F0})";
        }
    }

    /// <summary>Which map pieces are near a point, so a probe can say what surface it is actually looking at.</summary>
    public string PiecesNear(Vector3 at, float radius)
    {
        var sb = new System.Text.StringBuilder();
        foreach (var piece in _pieces)
        {
            if (piece.Node == null) continue;
            if (new Vector2(piece.Centre.X - at.X, piece.Centre.Z - at.Z).Length() > radius) continue;
            sb.Append($"{piece.Name}({piece.Centre.X:F0},{piece.Centre.Z:F0},tris={piece.Tris},vis={piece.Node.Visible}) ");
        }
        return sb.ToString();
    }

    public void ClearGroundMaterial()
    {
        foreach (var piece in _pieces)
            if ((piece.Name == "Roads" || piece.Name == "Town_Ground" || piece.Name == "Terrain") && piece.Node != null)
                piece.Node.MaterialOverride = null;
    }

    /// <summary>Put the wall finish on the buildings only: the ground, roads, trees and props keep their own
    /// materials. Plaster on most buildings, brick on the rest, chosen per tile so a block of brick reads as a block.
    /// </summary>
    /// <summary>The building pieces and whether each one took the brick face, so a probe can frame one of each.</summary>
    public readonly List<(Vector3 centre, bool brick)> WallPieces = new();

    /// <summary>Take the finish back off, for a before-and-after from one camera.</summary>
    public void ClearWallMaterial()
    {
        foreach (var piece in _pieces)
            if (piece.Name == "Buildings" && piece.Node != null) piece.Node.MaterialOverride = null;
    }

    private static ImageTexture _facadeMask;
    /// <summary>The blank-facade mask: one texel per metre, white where a building has no windows of its own.</summary>
    public static ImageTexture FacadeMask()
    {
        if (_facadeMask != null) return _facadeMask;
        var raw = FileAccess.GetFileAsBytes("res://assets/city2/facade_mask.bin");
        var meta = FileAccess.GetFileAsString("res://assets/city2/facade_mask.json");
        if (raw == null || raw.Length == 0) { GD.Print("OWSWALL no facade mask"); return null; }
        var m = Json.ParseString(meta).AsGodotDictionary();
        int n = (int)m["n"].AsDouble();
        var img = Image.CreateFromData(n, n, false, Image.Format.R8, raw);
        img.GenerateMipmaps();
        _facadeMask = ImageTexture.CreateFromImage(img);
        GD.Print($"OWSWALL facadeMask n={n} blank={m["blank"].AsDouble()}");
        return _facadeMask;
    }

    public int ApplyWallMaterial(bool dominantAxis, float strength = 0.72f)
    {
        var plaster = BuildPlasterTexture(512);
        var brick = BuildBrickTexture(256);
        var mask = FacadeMask();
        var shader = GD.Load<Shader>(dominantAxis ? "res://shaders/wall_axis.gdshader" : "res://shaders/wall_tri.gdshader");
        int n = 0;
        WallPieces.Clear();
        foreach (var piece in _pieces)
        {
            if (piece.Name != "Buildings" || piece.Node == null) continue;
            var mat = new ShaderMaterial { Shader = shader };
            mat.SetShaderParameter("albedo_tex", plaster);
            mat.SetShaderParameter("brick_tex", brick);
            mat.SetShaderParameter("brick_fraction", 0.30f);
            mat.SetShaderParameter("strength", strength);
            mat.SetShaderParameter("ground_y", 14.6f);   // the town floor, where the grime line sits
            if (mask != null) mat.SetShaderParameter("facade_mask", mask);
            // Per surface, not the whole piece: a building carries its windows, doors and trim as their own surfaces
            // with their own materials, and overriding the piece painted plaster straight over the glass, which is
            // why a street of buildings came out as blank slabs.
            if (piece.Node.Mesh is ArrayMesh am)
            {
                for (int sfc = 0; sfc < am.GetSurfaceCount(); sfc++)
                {
                    var existing = piece.Node.GetSurfaceOverrideMaterial(sfc) ?? am.SurfaceGetMaterial(sfc);
                    var std = existing as StandardMaterial3D;
                    var col = std?.AlbedoColor ?? Colors.White;
                    float lum = 0.299f * col.R + 0.587f * col.G + 0.114f * col.B;
                    bool keep = std != null && !std.VertexColorUseAsAlbedo && lum < 0.55f;
                    if (n == 0)
                        GD.Print($"OWSWALLSURF surface={sfc} mat={existing?.GetType().Name ?? "null"} " +
                                 $"albedo={col.ToHtml()} vertexColour={std?.VertexColorUseAsAlbedo} keep={keep}");
                    if (!keep) piece.Node.SetSurfaceOverrideMaterial(sfc, mat);
                }
            }
            else piece.Node.MaterialOverride = mat;
            n++;
            WallPieces.Add((piece.Centre, true));
        }
        int bricks = 0;
        GD.Print($"OWSWALL pieces={n} brick={bricks} dominant={dominantAxis}");
        return n;
    }

    /// <summary>Trunk positions from the tree meshes themselves: the near-vertical triangles between ankle and
    /// head height that stand within a metre of a point are a trunk, and every 0.6 m cell that holds one becomes a
    /// cylinder for the collision pass. Trees are part of his imported map, so there is no other list to read.</summary>
    public List<(Vector3 at, float radius)> TreeTrunks()
    {
        // a trunk side is a tall narrow quad, so a candidate must be narrow across, span some height, and share its
        // column with at least one other candidate: that drops the leaf cards, which are wide, short and alone
        var cells = new Dictionary<(int, int), (float lo, float hi, int n, float cx, float cz, float r)>();
        int raw = 0;
        int diag = 0;
        foreach (var piece in _pieces)
        {
            if (!piece.Name.StartsWith("Tree") || piece.Node == null) continue;
            if (diag >= 2) break;
            diag++;
            var m = piece.Node.Mesh;
            GD.Print($"OWSTREEDIAG name={piece.Name} mesh={(m?.GetType().Name ?? "null")} isArray={(m is ArrayMesh)} surfaces={(m?.GetSurfaceCount() ?? -1)}");
            if (m is ArrayMesh am && am.GetSurfaceCount() > 0)
            {
                var ar = am.SurfaceGetArrays(0);
                GD.Print($"OWSTREEDIAG arrays={ar.Count} verts={(ar.Count > 0 ? ar[(int)Mesh.ArrayType.Vertex].AsVector3Array().Length : -1)} normals={(ar.Count > (int)Mesh.ArrayType.Normal ? ar[(int)Mesh.ArrayType.Normal].AsVector3Array().Length : -1)} index={(ar.Count > (int)Mesh.ArrayType.Index ? ar[(int)Mesh.ArrayType.Index].AsInt32Array().Length : -1)}");
                var vs = ar.Count > 0 ? ar[(int)Mesh.ArrayType.Vertex].AsVector3Array() : new Vector3[0];
                var ns = ar.Count > (int)Mesh.ArrayType.Normal ? ar[(int)Mesh.ArrayType.Normal].AsVector3Array() : new Vector3[0];
                for (int i = 0; i < Mathf.Min(6, ns.Length); i++)
                    GD.Print($"OWSTREEDIAG normal{i}=({ns[i].X:F2},{ns[i].Y:F2},{ns[i].Z:F2})");
                var xf0 = piece.Node.GlobalTransform;
                int shown = 0;
                for (int i = 0; i < vs.Length && shown < 6; i += 3, shown++)
                {
                    var a = xf0 * vs[i];
                    GD.Print($"OWSTREEDIAG vert{i}=({a.X:F1},{a.Y:F1},{a.Z:F1})");
                }
            }
        }
        foreach (var piece in _pieces)
        {
            if (!piece.Name.StartsWith("Tree") || piece.Node?.Mesh is not ArrayMesh mesh) continue;
            var xf = piece.Node.GlobalTransform;
            for (int surf = 0; surf < mesh.GetSurfaceCount(); surf++)
            {
                var arrays = mesh.SurfaceGetArrays(surf);
                if (arrays.Count == 0) continue;
                var verts = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
                var normals = arrays[(int)Mesh.ArrayType.Normal].AsVector3Array();
                var idx = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
                for (int i = 0; i + 2 < idx.Length; i += 3)
                {
                    if (Mathf.Abs(normals[idx[i]].Y) > 0.60f) continue;    // horizontal faces are canopy
                    var a = xf * verts[idx[i]];
                    var b = xf * verts[idx[i + 1]];
                    var c = xf * verts[idx[i + 2]];
                    float ground = MapImport.HeightAt(a.X, a.Z);
                    float lo = Mathf.Min(a.Y, Mathf.Min(b.Y, c.Y)), hi = Mathf.Max(a.Y, Mathf.Max(b.Y, c.Y));
                    if (hi < ground + 0.35f || lo > ground + 1.85f) continue;
                    float spanXZ = Mathf.Max(
                        Mathf.Max(Mathf.Abs(a.X - b.X), Mathf.Abs(a.Z - b.Z)),
                        Mathf.Max(Mathf.Abs(a.X - c.X), Mathf.Abs(a.Z - c.Z)));
                    if (spanXZ > 0.90f) continue;                           // too wide to be a trunk side
                    if (hi - lo > 2.4f) continue;                           // one face spanning the whole tree
                    raw++;
                    float cx = (a.X + b.X + c.X) / 3f, cz = (a.Z + b.Z + c.Z) / 3f;
                    var key = (Mathf.RoundToInt(cx / 0.9f), Mathf.RoundToInt(cz / 0.9f));
                    if (cells.TryGetValue(key, out var e))
                        cells[key] = (Mathf.Min(e.lo, lo), Mathf.Max(e.hi, hi), e.n + 1,
                                      (e.cx * e.n + cx) / (e.n + 1), (e.cz * e.n + cz) / (e.n + 1), Mathf.Max(e.r, spanXZ * 0.5f));
                    else cells[key] = (lo, hi, 1, cx, cz, spanXZ * 0.5f);
                }
            }
        }
        var found = new List<(Vector3, float)>();
        foreach (var kv in cells)
        {
            var e = kv.Value;
            if (e.n < 2 || e.hi - e.lo < 0.9f) continue;                    // a real trunk, not a leaf card
            found.Add((new Vector3(e.cx, MapImport.HeightAt(e.cx, e.cz), e.cz), Mathf.Clamp(e.r, 0.20f, 0.42f)));
        }
        GD.Print($"OWSTREET trunkTriangles={raw} trunkCells={cells.Count} trunks={found.Count}");
        return found;
    }

    public bool HeightCheck(Vector3 at, out float geometryY, out float mapY)
    {
        mapY = MapImport.HeightAt(at.X, at.Z);
        geometryY = float.NegativeInfinity;
        foreach (var p in _pieces)
        {
            if (p.Name != "Roads" && p.Name != "Town_Ground") continue;
            if (new Vector2(p.Centre.X - at.X, p.Centre.Z - at.Z).Length() > 400f) continue;
            if (p.Node.Mesh is not ArrayMesh mesh || mesh.GetSurfaceCount() == 0) continue;
            for (int surf = 0; surf < mesh.GetSurfaceCount(); surf++)
            {
            var arrays = mesh.SurfaceGetArrays(surf);
            var verts = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            var idx = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
            var xf = p.Node.Transform;
            for (int i = 0; i + 2 < idx.Length; i += 3)
            {
                var a = xf * verts[idx[i]];
                var b = xf * verts[idx[i + 1]];
                var c = xf * verts[idx[i + 2]];
                float d = (b.Z - c.Z) * (a.X - c.X) + (c.X - b.X) * (a.Z - c.Z);
                if (Mathf.Abs(d) < 1e-6f) continue;
                float u = ((b.Z - c.Z) * (at.X - c.X) + (c.X - b.X) * (at.Z - c.Z)) / d;
                float v = ((c.Z - a.Z) * (at.X - c.X) + (a.X - c.X) * (at.Z - c.Z)) / d;
                if (u < 0f || v < 0f || u + v > 1f) continue;
                geometryY = Mathf.Max(geometryY, a.Y + (b.Y - a.Y) * u + (c.Y - a.Y) * v);
            }
            }
        }
        return geometryY > float.NegativeInfinity;
    }

    /// <summary>What the view costs now, split by his node names, and what pulling the trees back would save:
    /// trees inside 120 m stay whole, everything further is drawn at a quarter of its triangles.</summary>
    public string TierReport(Vector3 eye)
    {
        var byName = new Dictionary<string, int>();
        int total = 0, treeAll = 0, treeFar = 0, treeNear = 0, treePieces = 0;
        foreach (var p in _pieces)
        {
            if (!p.Node.Visible) continue;
            total += p.Tris;
            byName[p.Name] = byName.TryGetValue(p.Name, out var c) ? c + p.Tris : p.Tris;
            if (p.Name != "Trees") continue;
            treePieces++;
            treeAll += p.Tris;
            float d = p.Centre.DistanceTo(eye);
            if (d > 120f) treeFar += p.Tris; else treeNear += p.Tris;
        }
        var sb = new StringBuilder();
        foreach (var kv in byName) sb.Append($"{kv.Key}={kv.Value} ");
        int saved = Mathf.RoundToInt(treeFar * 0.75f);
        return $"tier total={total} trees={treeAll} ({100f * treeAll / Mathf.Max(1, total):F0}%) treePieces={treePieces} " +
               $"treesWithin120m={treeNear} treesBeyond120m={treeFar} quarterTierSaving={saved} " +
               $"totalAfterTier={total - saved} ({100f * saved / Mathf.Max(1, total):F0}% off) byName {sb}";
    }

    /// <summary>Pieces whose centre sits within <paramref name="band"/> metres of their own cull limit from an eye
    /// point: these are the ones that can flicker in and out as the player walks.</summary>
    /// <summary>How many pieces have changed visibility, and the log of the first sixty.</summary>
    public int FlipLog { get; private set; }

    public string AtRiskPieces(Vector3 eye, float band)
    {
        var sb = new System.Text.StringBuilder();
        int n = 0;
        foreach (var piece in _pieces)
        {
            float d = piece.Centre.DistanceTo(eye);
            if (Mathf.Abs(d - piece.VisibleDistance) > band) continue;
            n++;
            if (n > 14) continue;
            sb.Append($"[{piece.Name} d={d:F0} limit={piece.VisibleDistance:F0} at=({piece.Centre.X:F0},{piece.Centre.Z:F0})] ");
        }
        return $"atRisk={n} {sb}";
    }

    /// <summary>Probe hook: hide every piece whose surface name starts with this prefix, so a suspect piece can be
    /// named by removing it from the frame rather than by reading colours.</summary>
    public string HidePrefix;
    public static int HiddenStalls;

    public override void _Process(double delta)
    {
        var cam = GetViewport().GetCamera3D();
        if (cam == null) return;
        var eye = cam.GlobalPosition;
        int vis = 0, tris = 0;
        foreach (var piece in _pieces)
        {
            if (HidePrefix != null && piece.Name != null && piece.Name.StartsWith(HidePrefix))
            { piece.Shown = false; piece.Node.Visible = false; continue; }
            // a piece exactly at its limit flickers on and off as the eye moves a few centimetres, which reads as a
            // distant canopy blinking against the sky: show at the limit, hide only once it is 6% past it
            float d = piece.Centre.DistanceTo(eye);
            bool show = piece.Shown ? d <= piece.VisibleDistance * 1.06f : d <= piece.VisibleDistance;
            bool interesting = piece.Name != null && (piece.Name.StartsWith("Building") || piece.Name.Contains("Market") ||
                               piece.Name.Contains("Stall") || piece.Name.StartsWith("Coast") || piece.Name.StartsWith("Highway") ||
                               piece.Name.StartsWith("City_Street"));
            if (show != piece.Shown && interesting && FlipLog < 120)
            {
                FlipLog++;
                GD.Print($"OWSCULLFLIP {(show ? "show" : "hide")} {piece.Name} d={d:F0} limit={piece.VisibleDistance:F0} " +
                         $"at=({piece.Centre.X:F0},{piece.Centre.Z:F0}) eye=({eye.X:F0},{eye.Z:F0})");
            }
            piece.Shown = show;
            piece.Node.Visible = show;
            if (show) { vis++; tris += piece.Tris; }
        }
        VisiblePieces = vis;
        VisibleTriangles = tris;
        if (Diagnose)
        {
            Diagnose = false;
            var byName = new Dictionary<string, int>();
            CityPiece nearestTerrain = null, nearestTown = null;
            float bestT = 1e9f, bestG = 1e9f;
            foreach (var piece in _pieces)
            {
                if (piece.Node.Visible) byName[piece.Name] = byName.TryGetValue(piece.Name, out var c) ? c + 1 : 1;
                float d = piece.Centre.DistanceTo(eye);
                if (piece.Name == "Terrain" && d < bestT) { bestT = d; nearestTerrain = piece; }
                if (piece.Name == "Town_Ground" && d < bestG) { bestG = d; nearestTown = piece; }
            }
            var sb = new System.Text.StringBuilder();
            foreach (var kv in byName) sb.Append($"{kv.Key}={kv.Value} ");
            GD.Print($"OWSCITYDIAG visible {sb}");
            if (nearestTerrain != null) GD.Print($"OWSCITYDIAG terrainNearest d={bestT:F0} centre={nearestTerrain.Centre} meshAabb={nearestTerrain.Node.GetAabb()} visible={nearestTerrain.Node.Visible}");
            if (nearestTown != null) GD.Print($"OWSCITYDIAG townNearest d={bestG:F0} centre={nearestTown.Centre} visible={nearestTown.Node.Visible}");
            GD.Print($"OWSCITYDIAG eye={eye} mapActive={MapImport.Active} heightAtEye={MapImport.HeightAt(eye.X, eye.Z):F2}");
        }
    }
}

/// <summary>--owscityshot: put the player on the street in his city and photograph the frame he will judge.</summary>
public partial class CityShot : Node
{
    public OpenWorldSeries.Main Game;
    private int _frames;
    private bool _shot;

    private static WaterGenerator FindWater(Node n)
    {
        if (n is WaterGenerator w) return w;
        foreach (var c in n.GetChildren())
        {
            var r = FindWater(c);
            if (r != null) return r;
        }
        return null;
    }

    public override void _Process(double delta)
    {
        _frames++;
        if (_frames == 2 && Game != null)
        {
            Game.SetState(OpenWorldSeries.GameState.Game);
            // the spawn manager already placed him on the city ground; only the facing is ours to set
            Game.PlayerNode.Yaw = Mathf.DegToRad(CityWorld.SpawnYawDeg);
            WorldSeedManager.SetWorld(7, 14);
            if (System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--owsmagenta") >= 0 && Game._envProbe != null)
            {
                Game._envProbe.BackgroundMode = Godot.Environment.BGMode.Color;
                Game._envProbe.BackgroundColor = new Color(1f, 0f, 1f);
                Game._envProbe.Sky = null;
            }
            Game.DropSpawnCover();
            // the decisive test main asked for: with the water plane gone, is the ground still teal?
            var water = FindWater(Game);
            if (water != null) { water.Visible = false; GD.Print($"OWSCITYSHOT water hidden at y={water.GlobalPosition.Y:F2}"); }
            else GD.Print("OWSCITYSHOT no water node found");
        }
        if (_frames == 3 || _frames == 10 || _frames == 40 || _frames == 120)
            GD.Print($"OWSCITYTRACE frame={_frames} playerY={Game.PlayerNode.Position.Y:F4} grounded={Game.PlayerNode.Grounded} " +
                     $"gen={WorldSeedManager.GeneratorVersion} mapActive={MapImport.Active} " +
                     $"gen10Height={Gen10Terrain.Height(Game.PlayerNode.X, Game.PlayerNode.Z):F3} " +
                     $"farHeight={TerrainNoise.HeightAtFar(Game.PlayerNode.X, Game.PlayerNode.Z):F3} " +
                     $"groundHeight={Game.PlayerNode.GroundHeight(Game.PlayerNode.X, Game.PlayerNode.Z):F3} " +
                     $"eye={WorldSettings.EyeHeight:F2}");
        if (_frames < 200) return;
        var p = Game.PlayerNode;
        var city = Game.GetNodeOrNull<CityTiles>("World/City");
        float ground = Gen10Terrain.Height(p.X, p.Z);
        var sp = WorldSpawnManager.SpawnPoint;
        GD.Print($"OWSCITYSHOT spawnPoint=({sp.X:F2},{sp.Y:F2},{sp.Z:F2}) playerPos={p.Position}");
        var space = Game.GetWorld3D().DirectSpaceState;
        var q = PhysicsRayQueryParameters3D.Create(new Vector3(p.X, 60f, p.Z), new Vector3(p.X, -5f, p.Z), 0xFFFFFFFF);
        var hit = space.IntersectRay(q);
        GD.Print(hit.Count > 0
            ? $"OWSCITYSHOT raycast hit y={((Vector3)hit["position"]).Y:F2} collider={((GodotObject)hit["collider"]).GetType().Name}"
            : "OWSCITYSHOT raycast hit nothing");
        GD.Print($"OWSCITYSHOT player=({p.X:F1},{p.GlobalPosition.Y:F1},{p.Z:F1}) ground={ground:F2} water={CityWorld.WaterY:F1} " +
                 $"visiblePieces={city?.VisiblePieces} tris={city?.TriangleCount} fps={Engine.GetFramesPerSecond():F0}");
        if (!_shot)
        {
            // the frame he judges is the one the game itself shows him: the player's own camera, third person
            _shot = true;
            var cam = Game.PlayerNode.Cam;
            GD.Print($"OWSCITYSHOT cam={(cam != null ? cam.GlobalPosition.ToString() : "none")} yawDeg={Mathf.RadToDeg(Game.PlayerNode.Yaw):F1}");
            _frames = 205;
            return;
        }
        using var im = GetViewport().GetTexture().GetImage();
        im.SavePng("/downloads/city-street.png");
        GD.Print("OWSCITYSHOT saved /downloads/city-street.png");
        GetTree().Quit();
    }
}

/// <summary>--owscarshot: get into the car on a street, drive it, and photograph the view from behind it.</summary>
public partial class CityCarShot : Node
{
    public OpenWorldSeries.Main Game;
    private int _frames;
    private CityCar _car;
    private float _top;

    public override void _Process(double delta)
    {
        _frames++;
        if (_frames == 2 && Game != null)
        {
            Game.SetState(OpenWorldSeries.GameState.Game);
            WorldSeedManager.SetWorld(7, 14);
            // the city map is the one that must be active: an older world entry can load another map first
            MapImport.Set(CityWorld.HeightMap, CityWorld.MetresPerPixel, CityWorld.HeightMin, CityWorld.HeightMax,
                          CityWorld.WaterY, CityWorld.OriginX, CityWorld.OriginZ);
            Game.DropSpawnCover();
            _car = Game.GetNodeOrNull<CityCar>("CityCar");
            if (_car != null)
            {
                _car.SnapToSurface();
                Game.PlayerNode.Position = _car.Position;
                _car.Enter();
                _car.Autodrive = true;
            }
            else GD.Print("OWSCARSHOT no car in the world");
        }
        if (_car != null) _top = Mathf.Max(_top, Mathf.Abs(_car.Speed));
        if (_frames < 60) return;
        var p = Game.PlayerNode;
        GD.Print($"OWSCARSHOT frames={_frames} car=({_car?.Position.X:F1},{_car?.Position.Y:F2},{_car?.Position.Z:F1}) " +
                 $"speed={_car?.Speed:F2}m/s top={_top:F2}m/s ({_top * 3.6f:F0}km/h) driving={_car?.Driving} " +
                 $"player=({p.X:F1},{p.GlobalPosition.Y:F1},{p.Z:F1}) fps={Engine.GetFramesPerSecond():F0} " +
                 $"drawCalls~={Game.GetNodeOrNull<CityTiles>("World/City")?.VisiblePieces} " +
                 $"visibleTris={Game.GetNodeOrNull<CityTiles>("World/City")?.VisibleTriangles}");
        using var im = GetViewport().GetTexture().GetImage();
        im.SavePng("/downloads/city-drive.png");
        GD.Print("OWSCARSHOT saved /downloads/city-drive.png");
        GetTree().Quit();
    }
}

/// <summary>--owscarlife: drive, save, move the car away, load, and prove the save puts it back.</summary>
public partial class CityCarLife : Node
{
    public OpenWorldSeries.Main Game;
    private int _frames;
    private CityCar _car;
    private Vector3 _saved;

    public override void _Process(double delta)
    {
        _frames++;
        if (_frames == 2 && Game != null)
        {
            Game.SetState(OpenWorldSeries.GameState.Game);
            WorldSeedManager.SetWorld(7, 14);
            MapImport.Set(CityWorld.HeightMap, CityWorld.MetresPerPixel, CityWorld.HeightMin, CityWorld.HeightMax,
                          CityWorld.WaterY, CityWorld.OriginX, CityWorld.OriginZ);
            Game.DropSpawnCover();
            _car = Game.GetNodeOrNull<CityCar>("CityCar");
            if (_car != null) { _car.SnapToSurface(); _car.Enter(); _car.Autodrive = true; }
        }
        if (_car == null) return;
        if (_frames == 40)
        {
            _saved = _car.Position;
            bool ok = Game.SaveGame();
            GD.Print($"OWSCARLIFE saved={ok} carAt=({_saved.X:F1},{_saved.Z:F1}) yaw={_car.CarYaw:F1}");
            _car.Restore(0f, 0f, 0f);
            GD.Print($"OWSCARLIFE movedAway carAt=({_car.Position.X:F1},{_car.Position.Z:F1})");
        }
        if (_frames == 50)
        {
            var d = WorldSaveManager.Load(Game.CurrentSavePath);
            Game.ApplySave(d, true);
            var back = Game.GetNodeOrNull<CityCar>("CityCar");
            float dx = back.Position.X - _saved.X, dz = back.Position.Z - _saved.Z;
            GD.Print($"OWSCARLIFE reloaded carAt=({back.Position.X:F1},{back.Position.Z:F1}) delta=({dx:F2},{dz:F2})m " +
                     $"ok={Mathf.Sqrt(dx * dx + dz * dz) < 0.5f}");
            GetTree().Quit();
        }
    }
}
