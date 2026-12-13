using Godot;
using System;
using System.Collections.Generic;

namespace OpenWorldSeries;

/// <summary>b87: ruined stone huts out in the world. Placement is a pure function of the world seed and
/// the square it stands in, so the same world always has the same ruins in the same places and nothing
/// about them needs saving. They are decoration: no collision changes, no save entries, no terrain edits.</summary>
public partial class StructureField : Node3D
{
    public Main Game;
    public const int Tile = 160;            // one candidate per 160 m square
    public const float Radius = 460f;       // ruins are built this close to the player
    public const float MaxRelief = 1.9f;    // biggest height difference across the footprint we accept
    public const float Sink = 0.35f;        // how far the walls reach below the lowest ground point
    readonly Dictionary<Vector2I, Node3D> _live = new();
    double _acc;
    int _pending, _lastCi = int.MinValue, _lastCj = int.MinValue;
    readonly HashSet<string> _opened = new();   // crates opened this session, so a rebuilt ruin keeps them open
    public void MarkOpened(string key) { if (!string.IsNullOrEmpty(key)) _opened.Add(key); }
    public int OpenedCount => _opened.Count;
    public List<string> OpenedList() => new(_opened);

    /// <summary>Restores the crates opened in an earlier session. The live ruins are dropped so they
    /// rebuild with the right crates; nothing else about them changes.</summary>
    public void Reset(IEnumerable<string> keys)
    {
        _opened.Clear();
        if (keys != null) foreach (var k in keys) if (!string.IsNullOrEmpty(k)) _opened.Add(k);
        foreach (var kv in _live) { kv.Value?.QueueFree(); }
        _live.Clear();
        _pending = 0;
        _lastCi = _lastCj = int.MinValue;   // force a rebuild on the next tick
    }

    /// <summary>The crate the crosshair is on. The ray stops at walls, so a crate cannot be reached
    /// through a wall from outside.</summary>
    public CrateNode AimedCrate(Camera3D cam, float reach)
    {
        if (cam == null) return null;
        var origin = cam.GlobalPosition;
        var dir = -cam.GlobalBasis.Z.Normalized();
        var q = PhysicsRayQueryParameters3D.Create(origin, origin + dir * reach, 1u | 2u);
        var hit = GetWorld3D().DirectSpaceState.IntersectRay(q);
        if (hit.Count == 0) return null;
        Node n = hit["collider"].AsGodotObject() as Node;
        while (n != null && n is not CrateNode) n = n.GetParent();
        return n as CrateNode;
    }
    static StandardMaterial3D _mat;

    public static bool Enabled => WorldSeedManager.GeneratorVersion >= 10;

    public enum SpotWhy { Ok, Disabled, NoRuin, Wet, BelowWater, TooSteep }

    // Gen10Terrain.Height takes LOCAL coordinates and adds the origin itself; HeightD takes LOGICAL
    // world coordinates, which is what everything in this file works in (see PickupField.GroundAtLogical).
    static float Ground(float lx, float lz) => Gen10Terrain.HeightD(lx, lz);

    public static ulong Hash(ulong seed, int i, int j)
    {
        ulong h = seed * 0x9E3779B97F4A7C15UL;
        h ^= (ulong)(uint)i * 0xC2B2AE3D27D4EB4FUL;
        h ^= (ulong)(uint)j * 0x165667B19E3779F9UL;
        h ^= h >> 29; h *= 0xBF58476D1CE4E5B9UL; h ^= h >> 32;
        return h;
    }

    public static bool Spot(int i, int j, out float lx, out float lz, out float baseY, out float relief)
        => Spot(i, j, out lx, out lz, out baseY, out relief, out _);

    /// <summary>Where the ruin in this square stands. Pure: same seed and square, same answer.
    /// baseY is the lowest ground under the footprint minus Sink, so no wall ever floats above the slope.</summary>
    public static bool Spot(int i, int j, out float lx, out float lz, out float baseY, out float relief, out SpotWhy why)
    {
        lx = lz = baseY = relief = 0f;
        if (!Enabled) { why = SpotWhy.Disabled; return false; }
        ulong h = Hash((ulong)(uint)WorldSeedManager.Current, i, j);
        if ((h & 3UL) != 0) { why = SpotWhy.NoRuin; return false; }   // one square in four carries a ruin
        why = SpotWhy.Wet;
        for (int t = 0; t < 6; t++)
        {
            // a fresh mix per attempt, so the six tries are not correlated with each other
            ulong q = Hash((ulong)(uint)WorldSeedManager.Current ^ (0x51ED270BUL * (ulong)(t + 1)), i, j);
            float fx = (q & 1023UL) / 1023f, fz = ((q >> 20) & 1023UL) / 1023f;
            float x = (i + 0.15f + 0.7f * fx) * Tile, z = (j + 0.15f + 0.7f * fz) * Tile;
            if (Gen10Terrain.WetD(x, z)) continue;                     // never in a river, lake or the sea
            float g = Ground(x, z);
            if (g < WorldSettings.WaterY + 0.6f) { why = SpotWhy.BelowWater; continue; }  // and never at the waterline
            float lo = g, hi = g;
            for (int k = 0; k < 4; k++)
            {
                float sx = x + (k == 0 ? 3.5f : k == 1 ? -3.5f : 0f);
                float sz = z + (k == 2 ? 3.5f : k == 3 ? -3.5f : 0f);
                float gg = Ground(sx, sz);
                if (gg < lo) lo = gg;
                if (gg > hi) hi = gg;
            }
            if (hi - lo > MaxRelief) { why = SpotWhy.TooSteep; continue; }  // too steep to sit a hut on
            lx = x; lz = z; baseY = lo - Sink; relief = hi - lo;
            why = SpotWhy.Ok;
            return true;
        }
        return false;
    }

    /// <summary>Builds at most a few ruins per call, so a frame never stalls building a whole ring of them,
    /// and does nothing at all while the player stays inside squares that are already resolved.</summary>
    public void Tick(Vector3 p, double dt)
    {
        if (!Enabled) return;
        _acc += dt;
        if (_acc < 0.4) return;
        _acc = 0;
        TickVillages(p);
        float ox = (float)WorldOrigin.X, oz = (float)WorldOrigin.Z;
        int ci = Mathf.FloorToInt((p.X + ox) / Tile), cj = Mathf.FloorToInt((p.Z + oz) / Tile);
        if (ci == _lastCi && cj == _lastCj && _pending == 0) return;   // nothing new in reach
        _lastCi = ci; _lastCj = cj;
        int span = Mathf.CeilToInt(Radius / Tile);
        int budget = 3;
        _pending = 0;
        for (int j = cj - span; j <= cj + span; j++)
            for (int i = ci - span; i <= ci + span; i++)
            {
                var key = new Vector2I(i, j);
                if (_live.ContainsKey(key)) continue;
                if (budget <= 0) { _pending++; continue; }            // finished on a later tick
                budget--;
                _live[key] = null;
                if (!Spot(i, j, out float lx, out float lz, out float baseY, out float relief)) continue;
                var node = new Node3D { Name = $"Ruin_{i}_{j}", Position = new Vector3(lx - ox, baseY, lz - oz) };
                var ruinH = Hash((ulong)(uint)WorldSeedManager.Current, i, j);
                var inner = Hut(relief, ruinH, $"{i}:{j}");
                inner.AddChild(RuinLife(lx, lz, ruinH, relief, baseY));
                node.AddChild(inner);
                AddChild(node);
                _live[key] = node;
            }
        var drop = new List<Vector2I>();
        foreach (var k in _live.Keys)
            if (Mathf.Abs(k.X - ci) > span + 1 || Mathf.Abs(k.Y - cj) > span + 1) drop.Add(k);
        foreach (var k in drop) { _live[k]?.QueueFree(); _live.Remove(k); }
    }

    public void Rebase()
    {
        RebaseVillages();
        foreach (var kv in _live)
        {
            var k = kv.Key;
            if (!Spot(k.X, k.Y, out float lx, out float lz, out float baseY, out _)) continue;
            if (kv.Value != null && GodotObject.IsInstanceValid(kv.Value))
                kv.Value.Position = new Vector3(lx - (float)WorldOrigin.X, baseY, lz - (float)WorldOrigin.Z);
        }
    }

    // ---- the ruin itself: a broken stone hut, built from boxes with vertex colours ----
    static void Box(SurfaceTool st, Vector3 c, Vector3 s, Color col) => Box(st, c, s, col, Basis.Identity);

    // walls are also turned into collision boxes, so a ruin is something the player walks into
    static void Solid(SurfaceTool st, List<(Vector3 c, Vector3 s)> boxes, Vector3 c, Vector3 s, Color col, Color? top=null)
    {
        Box(st, c, s, col, Basis.Identity, top);
        boxes.Add((c, s));
    }

    static void Box(SurfaceTool st, Vector3 c, Vector3 s, Color col, Basis rot, Color? top=null)
    {
        var h = s * 0.5f;
        Vector3[] n = { Vector3.Right, Vector3.Left, Vector3.Up, Vector3.Down, Vector3.Back, Vector3.Forward };
        for (int f = 0; f < 6; f++)
        {
            var nn = rot * n[f];
            Vector3 a, b;
            if (Mathf.Abs(nn.X) > .5f) { a = Vector3.Up; b = Vector3.Back; }
            else if (Mathf.Abs(nn.Y) > .5f) { a = Vector3.Right; b = Vector3.Back; }
            else { a = Vector3.Right; b = Vector3.Up; }
            Vector3 P(float i, float j) => c + rot * (new Vector3(nn.X * h.X, nn.Y * h.Y, nn.Z * h.Z)
                + a * (i * Mathf.Abs(a.Dot(h))) + b * (j * Mathf.Abs(b.Dot(h))));
            var v0 = P(-1, -1); var v1 = P(1, -1); var v2 = P(1, 1); var v3 = P(-1, 1);
            float shade = nn.Y > .5f ? 1.05f : nn.Y < -.5f ? .72f : Mathf.Abs(nn.X) > .5f ? .88f : .96f;
            var baseCol = f==2 && top.HasValue ? top.Value : col;
            var cc = new Color(baseCol.R * shade, baseCol.G * shade, baseCol.B * shade);
            Vector3[] tri = { v0, v1, v2, v0, v2, v3 };
            for (int t = 0; t < 2; t++)
            {
                var q = new Vector3[3] { tri[t * 3], tri[t * 3 + 1], tri[t * 3 + 2] };
                if ((q[1] - q[0]).Cross(q[2] - q[0]).Dot(nn) > 0) { var tmp = q[1]; q[1] = q[2]; q[2] = tmp; }
                foreach (var v in q) { st.SetColor(cc); st.SetNormal(nn); st.AddVertex(v); }
            }
        }
    }

    /// <summary>One crumbled wall: a row of stone blocks whose heights vary and some of which have fallen
    /// out entirely, so the top edge is jagged instead of a clean box. Blocks start at the node origin and
    /// rise past the highest ground point, so the uphill side is buried and the downhill side meets the ground.</summary>
    static void WallRow(SurfaceTool st, List<(Vector3 c, Vector3 s)> boxes, ulong h, int wall, Vector3 start, bool alongX, float len, float hMax, Color a, Color b, bool doorway, Color? top, bool masonry)
    {
        int n = Mathf.Max(2, Mathf.RoundToInt(len / 1.15f));
        float bw = len / n;
        for (int k = 0; k < n; k++)
        {
            ulong q = Hash(h ^ (0x9E3779B97F4A7C15UL * (ulong)(wall + 1)), k, 3);
            if (doorway && Mathf.Abs((k + 0.5f) * bw - len * 0.5f) < bw * 1.1f) continue;   // the way in
            if (((q >> 8) & 7UL) == 0) continue;                                            // a block has fallen out
            float hh = hMax * (0.42f + 0.58f * ((q & 255UL) / 255f));
            float shade = 0.90f + 0.16f * (((q >> 16) & 63UL) / 63f);
            var col = (k & 1) == 0 ? a : b;
            col = new Color(col.R * shade, col.G * shade, col.B * shade);
            float d = (k + 0.5f) * bw;
            Vector3 c = alongX ? start + new Vector3(d, hh * 0.5f, 0) : start + new Vector3(0, hh * 0.5f, d);
            Vector3 size = alongX ? new Vector3(bw * 0.97f, hh, 0.46f) : new Vector3(0.46f, hh, bw * 0.97f);
            if(masonry)
            {
                boxes.Add((c,size));
                MasonryBlock(st,c,size,col,top?.Darkened(1f-shade),q);
            }
            else Solid(st, boxes, c, size, col, top?.Darkened(1f-shade));
        }
    }

    /// <summary>A beam fallen across the inside, tilted so it reads as leaning on the wall.</summary>
    static void Beam(SurfaceTool st, Vector3 at, float len, float tilt, Color col)
    {
        Box(st, at, new Vector3(len, 0.34f, 0.34f), col, new Basis(Vector3.Right, tilt));
    }

    /// <summary>A ruined structure. Two simple shapes: a broken stone hut with a doorway, and a corner ruin.
    /// The walls are solid, and one or two crates stand inside. Nothing is written to the save.</summary>
    internal Node3D Hut(float relief, ulong h, string key, bool warmTops=false, int thatchTone=-1, bool layeredThatch=true, bool masonry=false)
    {
        var boxes = new List<(Vector3 c, Vector3 s)>();
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        var stone = new Color(0.66f, 0.62f, 0.55f);
        var stone2 = new Color(0.57f, 0.53f, 0.47f);
        var wood = new Color(0.40f, 0.30f, 0.19f);
        Color? upper = warmTops ? new Color("cc9461") : null;
        const float w = 5.2f;
        float full = relief + 2.4f;
        int variant = (int)((h >> 58) & 1UL);
        int roofStyle=0, roofTriangles=0;
        if (variant == 0)
        {
            // a hut: three walls, and the south side broken open around a doorway with a lintel over it
            WallRow(st, boxes, h, 0, new Vector3(-w * 0.5f, 0, -w * 0.5f), true, w, full, stone, stone2, false, upper, masonry);
            WallRow(st, boxes, h, 1, new Vector3(-w * 0.5f, 0, -w * 0.5f), false, w, full * 0.88f, stone2, stone, false, upper, masonry);
            WallRow(st, boxes, h, 2, new Vector3(w * 0.5f, 0, -w * 0.5f), false, w, full * 0.74f, stone, stone2, false, upper, masonry);
            WallRow(st, boxes, h, 3, new Vector3(-w * 0.5f, 0, w * 0.5f), true, w, full * 0.55f, stone2, stone, true, upper, masonry);
            Solid(st, boxes, new Vector3(0, full * 0.52f, w * 0.5f), new Vector3(1.9f, 0.42f, 0.50f), stone, upper);   // lintel
            Beam(st, new Vector3(0.3f, relief * 0.5f + 0.45f, 0.6f), 4.0f, 0.30f, wood);
        }
        else
        {
            // a corner: two walls still standing at a right angle, one broken down to a stump
            WallRow(st, boxes, h, 0, new Vector3(-w * 0.5f, 0, -w * 0.5f), true, w, full * 0.95f, stone, stone2, false, upper, masonry);
            WallRow(st, boxes, h, 1, new Vector3(-w * 0.5f, 0, -w * 0.5f), false, w * 0.62f, full * 0.66f, stone2, stone, false, upper, masonry);
            WallRow(st, boxes, h, 2, new Vector3(w * 0.5f, 0, -w * 0.5f), false, w * 0.45f, full * 0.30f, stone, stone2, false, upper, masonry);
            Beam(st, new Vector3(0.2f, relief * 0.5f + 0.7f, 0.8f), 3.6f, -0.34f, wood);
        }
        if(variant==0 && thatchTone>=0) AddHutThatch(st,boxes,relief,thatchTone,layeredThatch,out roofStyle,out roofTriangles);
        // rubble fallen off the walls, scattered around the footprint
        for (int k = 0; k < 9; k++)
        {
            ulong q = Hash(h ^ 0x27D4EB2F165667C5UL, k, 17);
            float ang = (q & 255UL) / 255f * Mathf.Tau;
            float r = 2.4f + ((q >> 8) & 255UL) / 255f * 2.8f;
            float sz = 0.45f + ((q >> 16) & 63UL) / 63f * 0.70f;
            Box(st, new Vector3(Mathf.Cos(ang) * r, sz * 0.34f, Mathf.Sin(ang) * r), new Vector3(sz, sz * 0.8f, sz), (k & 1) == 0 ? stone2 : stone);
        }
        _mat ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true, Roughness = 1f, Metallic = 0f, MetallicSpecular = 0f,
            // a little flat lift so the shaded inside of a ruin still reads as stone instead of a black hole
            EmissionEnabled = true, Emission = new Color(0.11f, 0.11f, 0.11f),
        };
        var root = new Node3D();
        root.SetMeta("roof_style",roofStyle);root.SetMeta("roof_triangles",roofTriangles);root.SetMeta("roof_tone",thatchTone);
        root.AddChild(new MeshInstance3D { Mesh = st.Commit(), MaterialOverride = _mat });
        // the walls are solid: one static body carrying a box for every stone block
        if (boxes.Count > 0)
        {
            var body = new StaticBody3D { Name = "RuinBody", CollisionLayer = 1, CollisionMask = 0 };
            foreach (var b in boxes)
                body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = b.s }, Position = b.c });
            root.AddChild(body);
        }
        // crates inside, standing on the ground the ruin sits on
        float cy = relief * 0.5f;
        var crate0 = Crate(new Vector3(-w * 0.5f + 1.05f, cy, -w * 0.5f + 1.05f), h ^ 0xA1B2C3UL, key + ":0");
        root.AddChild(crate0);
        if (variant == 0 && ((h >> 40) & 1UL) == 0)
            root.AddChild(Crate(new Vector3(w * 0.5f - 1.10f, cy, -w * 0.5f + 1.30f), h ^ 0xD4E5F6UL, key + ":1"));
        return root;
    }

    /// <summary>A wooden crate that can be opened once for wood, stone and a stick or two.</summary>
    CrateNode Crate(Vector3 at, ulong h, string key)
    {
        var node = new CrateNode { Name = "Crate", Position = at, CollisionLayer = 1, CollisionMask = 0, Key = key };
        node.LootWood = 1 + (int)((h >> 6) & 3UL);
        node.LootStone = (int)((h >> 14) & 3UL);
        node.LootStick = (int)((h >> 22) & 3UL);
        var body = new SurfaceTool();
        body.Begin(Mesh.PrimitiveType.Triangles);
        var plank = new Color(0.55f, 0.39f, 0.22f);
        var band = new Color(0.40f, 0.27f, 0.15f);
        Box(body, new Vector3(0, 0.32f, 0), new Vector3(0.80f, 0.64f, 0.80f), plank);
        Box(body, new Vector3(0, 0.55f, 0), new Vector3(0.86f, 0.09f, 0.86f), band);
        Box(body, new Vector3(0, 0.10f, 0), new Vector3(0.86f, 0.09f, 0.86f), band);
        var lid = new SurfaceTool();
        lid.Begin(Mesh.PrimitiveType.Triangles);
        Box(lid, Vector3.Zero, new Vector3(0.86f, 0.10f, 0.86f), band);
        node.AddChild(new MeshInstance3D { Mesh = body.Commit(), MaterialOverride = _mat });
        var lidNode = new MeshInstance3D { Mesh = lid.Commit(), MaterialOverride = _mat, Position = new Vector3(0, 0.65f, 0) };
        node.AddChild(lidNode);
        node.Lid = lidNode;
        node.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(0.82f, 0.66f, 0.82f) }, Position = new Vector3(0, 0.33f, 0) });
        if (_opened.Contains(key)) node.SetOpened();
        return node;
    }
}
