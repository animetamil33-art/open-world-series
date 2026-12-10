using Godot;
using System;
using System.Collections.Generic;

namespace OpenWorldSeries;

/// <summary>b90: small clusters that read as a lived-in place, instead of a lone ruin. A centre with either a
/// stone well or a fenced yard, and two or three ruined huts standing around it. Placement is a pure
/// function of the world seed and the square, so the same world always has the same villages in the same
/// places. Decoration and collision only: nothing is written to the save except the crates inside the huts,
/// which use the same opened-crate record b89 already added.</summary>
public partial class StructureField
{
    public const int ClusterTile = 480;        // one candidate per 480 m square
    public const float ClusterRadius = 760f;   // villages are built this close to the player
    public const float YardMaxRelief = 3.2f;   // the whole yard has to be roughly level
    public const float YardSpread = 11f;       // half-size of the ground the yard is checked over

    public enum ClusterKind { Well, Yard }

    readonly Dictionary<Vector2I, Node3D> _villages = new();
    int _pendingV, _lastCiV = int.MinValue, _lastCjV = int.MinValue;

    /// <summary>Where the village in this square stands. Pure: same seed and square, same answer.</summary>
    public static bool ClusterSpot(int i, int j, out float cx, out float cz, out float relief, out int huts,
        out ClusterKind kind, out SpotWhy why)
    {
        cx = cz = relief = 0f; huts = 0; kind = ClusterKind.Well; why = SpotWhy.Ok;
        if (!Enabled) { why = SpotWhy.Disabled; return false; }
        ulong h = Hash((ulong)(uint)WorldSeedManager.Current ^ 0x5BE0CD19137E2179UL, i, j);
        if ((h & 3UL) != 1) { why = SpotWhy.NoRuin; return false; }   // one square in four carries a village
        for (int t = 0; t < 5; t++)
        {
            ulong q = Hash((ulong)(uint)WorldSeedManager.Current ^ (0x2545F4914F6CDD1DUL * (ulong)(t + 3)), i, j);
            float fx = (q & 1023UL) / 1023f, fz = ((q >> 20) & 1023UL) / 1023f;
            float x = (i + 0.2f + 0.6f * fx) * ClusterTile, z = (j + 0.2f + 0.6f * fz) * ClusterTile;
            float lo = 1e9f, hi = -1e9f;
            bool wet = false;
            for (int a = -1; a <= 1 && !wet; a++)
                for (int b = -1; b <= 1; b++)
                {
                    float sx = x + a * YardSpread, sz = z + b * YardSpread;
                    if (Gen10Terrain.WetD(sx, sz)) { wet = true; break; }
                    float g = Ground(sx, sz);
                    if (g < lo) lo = g;
                    if (g > hi) hi = g;
                }
            if (wet) { why = SpotWhy.Wet; continue; }
            if (lo < WorldSettings.WaterY + 0.6f) { why = SpotWhy.BelowWater; continue; }
            if (hi - lo > YardMaxRelief) { why = SpotWhy.TooSteep; continue; }
            cx = x; cz = z; relief = hi - lo;
            huts = 2 + (int)((h >> 12) & 1UL);
            kind = ((h >> 20) & 1UL) == 0 ? ClusterKind.Well : ClusterKind.Yard;
            return true;
        }
        return false;
    }

    /// <summary>One village, centred on the square's chosen point. The huts stand on a ring around the
    /// centre, each facing it, and any hut whose own ground is too steep or wet is left out.</summary>
    Node3D Village(float cx, float cz, float relief, int huts, ClusterKind kind, ulong h, string keyBase)
    {
        var root = new Node3D { Name = "Village" };
        float centreY = Ground(cx, cz);
        var centre = new Node3D { Position = new Vector3(0, centreY - 0.15f, 0) };
        centre.AddChild(kind == ClusterKind.Well ? Well(h) : Yard(h));
        root.AddChild(centre);
        for (int k = 0; k < huts; k++)
        {
            ulong q = Hash(h ^ 0x94D049BB133111EBUL, k, 5);
            float ang = (k / (float)huts) * Mathf.Tau + ((q & 255UL) / 255f) * 0.55f;
            float rad = 9.5f + ((q >> 8) & 63UL) / 63f * 3.0f;
            float hx = cx + Mathf.Cos(ang) * rad, hz = cz + Mathf.Sin(ang) * rad;
            if (Gen10Terrain.WetD(hx, hz)) continue;
            float lo = Ground(hx, hz), hi = lo;
            for (int c = 0; c < 4; c++)
            {
                float sx = hx + (c == 0 ? 3.5f : c == 1 ? -3.5f : 0f);
                float sz = hz + (c == 2 ? 3.5f : c == 3 ? -3.5f : 0f);
                float gg = Ground(sx, sz);
                if (gg < lo) lo = gg;
                if (gg > hi) hi = gg;
            }
            if (hi - lo > MaxRelief) continue;
            var holder = new Node3D
            {
                Position = new Vector3(hx - cx, lo - Sink, hz - cz),
                Rotation = new Vector3(0, -ang + Mathf.Pi * 0.5f, 0),   // the open side faces the middle
            };
            holder.AddChild(Hut(hi - lo, Hash(h ^ 0x8F51D3C7UL, k, 11), $"{keyBase}:{k}"));
            root.AddChild(holder);
        }
        return root;
    }

    // ---- the well: a stone rim with a dark water surface, two posts and a crossbar ----
    static Node3D Well(ulong h)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        var boxes = new List<(Vector3 c, Vector3 s)>();
        var stone = new Color(0.66f, 0.62f, 0.55f);
        var stone2 = new Color(0.57f, 0.53f, 0.47f);
        var wood = new Color(0.40f, 0.30f, 0.19f);
        var water = new Color(0.16f, 0.26f, 0.33f);
        const float r = 1.35f;
        // the rim, four blocks around a square well mouth
        Solid(st, boxes, new Vector3(0, 0.45f, -r), new Vector3(2.9f, 0.9f, 0.42f), stone);
        Solid(st, boxes, new Vector3(0, 0.45f, r), new Vector3(2.9f, 0.9f, 0.42f), stone2);
        Solid(st, boxes, new Vector3(-r, 0.45f, 0), new Vector3(0.42f, 0.9f, 2.9f), stone2);
        Solid(st, boxes, new Vector3(r, 0.45f, 0), new Vector3(0.42f, 0.9f, 2.9f), stone);
        Box(st, new Vector3(0, 0.42f, 0), new Vector3(2.24f, 0.12f, 2.24f), water);     // the water, just inside the rim
        // two posts and a crossbar over the mouth
        Box(st, new Vector3(-r + 0.2f, 1.55f, 0), new Vector3(0.26f, 1.3f, 0.26f), wood);
        Box(st, new Vector3(r - 0.2f, 1.55f, 0), new Vector3(0.26f, 1.3f, 0.26f), wood);
        Box(st, new Vector3(0, 2.16f, 0), new Vector3(2.9f, 0.22f, 0.24f), wood);
        var root = new Node3D { Name = "Well" };
        root.AddChild(new MeshInstance3D { Mesh = st.Commit(), MaterialOverride = _mat });
        var body = new StaticBody3D { Name = "Solid", CollisionLayer = 1, CollisionMask = 0 };
        foreach (var b in boxes) body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = b.s }, Position = b.c });
        root.AddChild(body);
        return root;
    }

    // ---- the yard: a post-and-rail fence round a square plot, with a gap to walk in ----
    static Node3D Yard(ulong h)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        var boxes = new List<(Vector3 c, Vector3 s)>();
        var wood = new Color(0.42f, 0.31f, 0.20f);
        var wood2 = new Color(0.36f, 0.26f, 0.16f);
        const float s = 5.0f;      // half-size of the yard
        const float ph = 1.05f;    // post height
        // twelve posts around the square, with a two-post gap on the south side for a way in
        var posts = new List<Vector2>();
        for (int k = 0; k < 6; k++) { float t = -s + k * (2f * s / 5f); posts.Add(new Vector2(t, -s)); posts.Add(new Vector2(t, s)); }
        for (int k = 1; k < 5; k++) { float t = -s + k * (2f * s / 5f); posts.Add(new Vector2(-s, t)); posts.Add(new Vector2(s, t)); }
        foreach (var p in posts)
            Solid(st, boxes, new Vector3(p.X, ph * 0.5f, p.Y), new Vector3(0.20f, ph, 0.20f), ((int)(Mathf.Abs(p.X + p.Y) * 7) & 1) == 0 ? wood : wood2);
        // two rails along each side, stopping short of the gap in the middle of the south side
        void Rail(float x0, float z0, float x1, float z1)
        {
            var mid = new Vector3((x0 + x1) * 0.5f, 0, (z0 + z1) * 0.5f);
            var len = new Vector2(x1 - x0, z1 - z0).Length();
            var size = Mathf.Abs(x1 - x0) > Mathf.Abs(z1 - z0) ? new Vector3(len, 0.10f, 0.09f) : new Vector3(0.09f, 0.10f, len);
            Box(st, mid + Vector3.Up * 0.82f, size, wood);
            Box(st, mid + Vector3.Up * 0.42f, size, wood2);
        }
        Rail(-s, -s, s, -s);
        Rail(-s, -s, -s, s);
        Rail(s, -s, s, s);
        Rail(-s, s, -2.1f, s);        // south side, gap in the middle
        Rail(2.1f, s, s, s);
        var root = new Node3D { Name = "Yard" };
        root.AddChild(new MeshInstance3D { Mesh = st.Commit(), MaterialOverride = _mat });
        var body = new StaticBody3D { Name = "Solid", CollisionLayer = 1, CollisionMask = 0 };
        foreach (var b in boxes) body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = b.s }, Position = b.c });
        root.AddChild(body);
        return root;
    }

    /// <summary>Builds villages around the player, one or two per call so a frame never stalls.</summary>
    void TickVillages(Vector3 p)
    {
        float ox = (float)WorldOrigin.X, oz = (float)WorldOrigin.Z;
        int ci = Mathf.FloorToInt((p.X + ox) / ClusterTile), cj = Mathf.FloorToInt((p.Z + oz) / ClusterTile);
        if (ci == _lastCiV && cj == _lastCjV && _pendingV == 0) return;
        _lastCiV = ci; _lastCjV = cj;
        int span = Mathf.CeilToInt(ClusterRadius / ClusterTile);
        int budget = 1;
        _pendingV = 0;
        for (int j = cj - span; j <= cj + span; j++)
            for (int i = ci - span; i <= ci + span; i++)
            {
                var key = new Vector2I(i, j);
                if (_villages.ContainsKey(key)) continue;
                if (budget <= 0) { _pendingV++; continue; }
                budget--;
                _villages[key] = null;
                if (!ClusterSpot(i, j, out float cx, out float cz, out float relief, out int huts, out ClusterKind kind, out _)) continue;
                var node = new Node3D { Name = $"Village_{i}_{j}", Position = new Vector3(cx - ox, 0, cz - oz) };
                node.AddChild(Village(cx, cz, relief, huts, kind, Hash((ulong)(uint)WorldSeedManager.Current ^ 0x5BE0CD19137E2179UL, i, j), $"c{i}:{j}"));
                AddChild(node);
                _villages[key] = node;
            }
        var drop = new List<Vector2I>();
        foreach (var k in _villages.Keys)
            if (Mathf.Abs(k.X - ci) > span + 1 || Mathf.Abs(k.Y - cj) > span + 1) drop.Add(k);
        foreach (var k in drop) { _villages[k]?.QueueFree(); _villages.Remove(k); }
    }

    /// <summary>Villages move with the floating origin like the ruins do.</summary>
    void RebaseVillages()
    {
        foreach (var kv in _villages)
        {
            var k = kv.Key;
            if (!ClusterSpot(k.X, k.Y, out float cx, out float cz, out _, out _, out _, out _)) continue;
            if (kv.Value != null && GodotObject.IsInstanceValid(kv.Value))
                kv.Value.Position = new Vector3(cx - (float)WorldOrigin.X, 0, cz - (float)WorldOrigin.Z);
        }
    }
}
