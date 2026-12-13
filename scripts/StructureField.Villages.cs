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
    Node3D Village(float cx, float cz, float relief, int huts, ClusterKind kind, ulong h, string keyBase, out List<Vector2> spots)
    {
        var root = new Node3D { Name = "Village" };
        var args=OS.GetCmdlineUserArgs();
        bool warmTops=Array.IndexOf(args,"--owsroofbefore")<0;
        int thatchTone=Array.IndexOf(args,"--owsthatchbefore")<0?(int)((h>>44)&3UL):-1;
        spots = new List<Vector2>();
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
            ulong hutKey=Hash(h ^ 0x8F51D3C7UL, k, 11);
            var hut=Hut(hi-lo,hutKey,$"{keyBase}:{k}",warmTops,thatchTone);
            if(Array.IndexOf(args,"--owsthatch")>=0)
            {
                var baseline=Hut(hi-lo,hutKey,$"{keyBase}:{k}",warmTops);
                hut.SetMeta("roof_baseline",baseline.GetChild<MeshInstance3D>(0).Mesh);
                baseline.Free();
            }
            holder.AddChild(hut);
            var lantern = HutLantern();
            // These ruins can lose any wall section. Anchor every lantern to its own
            // narrow post outside the opening, instead of relying on a surviving wall.
            lantern.Position=new Vector3(1.65f,0,3.12f);
            var baseOffset=new Vector2(lantern.Position.X,lantern.Position.Z-.18f).Rotated(-holder.Rotation.Y);
            lantern.Position=new Vector3(lantern.Position.X,Ground(hx+baseOffset.X,hz+baseOffset.Y)-holder.Position.Y+1.55f,lantern.Position.Z);
            holder.AddChild(lantern);
            root.AddChild(holder);
            spots.Add(new Vector2(hx - cx, hz - cz));
        }
        if (spots.Count > 0) root.AddChild(Path(cx, cz, spots, h));
        root.AddChild(VillageLife(new Vector2(cx, cz), kind, spots, h));
        return root;
    }

    static ArrayMesh _lanternFrame;
    static VillageLantern HutLantern()
    {
        if(_lanternFrame==null)
        {
            var st=new SurfaceTool();st.Begin(Mesh.PrimitiveType.Triangles);
            var iron=new Color("48392f");var bronze=new Color("92734b");
            Box(st,new Vector3(0,-.032f,0),new Vector3(.37f,.064f,.36f),iron);
            Box(st,new Vector3(0,.34f,0),new Vector3(.39f,.075f,.38f),bronze);
            Box(st,new Vector3(0,.388f,0),new Vector3(.24f,.048f,.24f),iron);
            foreach(float x in new[]{-.145f,.145f})foreach(float z in new[]{-.145f,.145f})
                Box(st,new Vector3(x,.16f,z),new Vector3(.038f,.33f,.038f),iron);
            Box(st,new Vector3(0,.42f,-.15f),new Vector3(.05f,.05f,.41f),iron);
            Box(st,new Vector3(0,-.64f,-.18f),new Vector3(.12f,2.21f,.12f),new Color("684a30"));
            _lanternFrame=st.Commit();
        }
        var root=new VillageLantern {Name="DoorLantern"};
        root.AddChild(new MeshInstance3D {Mesh=_lanternFrame,MaterialOverride=_mat,CastShadow=GeometryInstance3D.ShadowCastingSetting.Off});
        return root;
    }

    static StandardMaterial3D _pathMat;

    static void Tri(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Color col)
    {
        st.SetColor(col); st.SetNormal(Vector3.Up); st.AddVertex(a);
        st.SetColor(col); st.SetNormal(Vector3.Up); st.AddVertex(b);
        st.SetColor(col); st.SetNormal(Vector3.Up); st.AddVertex(c);
    }

    static readonly Color Dirt = new Color(0.54f, 0.44f, 0.29f);
    static readonly Color Dirt2 = new Color(0.47f, 0.38f, 0.25f);

    /// <summary>One worn strip between two points, laid just above the ground and following it.</summary>
    void Strip(SurfaceTool st, float cx, float cz, Vector2 a, Vector2 b, ulong h, float yShift = 0f)
    {
        float len = (b - a).Length();
        if (len < 1.2f) return;
        var dir = (b - a) / len;
        var side = new Vector2(-dir.Y, dir.X);
        int n = Mathf.Max(3, Mathf.RoundToInt(len / 1.3f));
        for (int k = 0; k < n; k++)
        {
            float t0 = k / (float)n, t1 = (k + 1) / (float)n;
            float w0 = 0.60f + (Hash(h ^ 0x51ED270BUL, k, 3) & 63UL) / 63f * 0.36f;
            float w1 = 0.60f + (Hash(h ^ 0x51ED270BUL, k + 1, 3) & 63UL) / 63f * 0.36f;
            var p0 = a + dir * (len * t0); var p1 = a + dir * (len * t1);
            var l0 = At(cx, cz, p0 + side * -w0, yShift); var r0 = At(cx, cz, p0 + side * w0, yShift);
            var l1 = At(cx, cz, p1 + side * -w1, yShift); var r1 = At(cx, cz, p1 + side * w1, yShift);
            var col = (k & 1) == 0 ? Dirt : Dirt2;
            // both windings, so the strip is visible whichever way it is looked at or wound
            Tri(st, l0, r0, r1, col); Tri(st, l0, r1, r0, col);
            Tri(st, l0, r1, l1, col); Tri(st, l0, l1, r1, col);
        }
    }

    /// <summary>A point on the path surface: the highest ground nearby, well clear of the rendered terrain.</summary>
    Vector3 At(float cx, float cz, Vector2 p, float yShift = 0f)
    {
        float lx = cx + p.X, lz = cz + p.Y;
        float g = Ground(lx, lz);
        g = Mathf.Max(g, Ground(lx + 1.2f, lz));
        g = Mathf.Max(g, Ground(lx - 1.2f, lz));
        g = Mathf.Max(g, Ground(lx, lz + 1.2f));
        g = Mathf.Max(g, Ground(lx, lz - 1.2f));
        return new Vector3(p.X, g + 0.16f + yShift, p.Y);
    }

    Node3D PathNode(SurfaceTool st)
    {
        _pathMat ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true, Roughness = 1f, Metallic = 0f, MetallicSpecular = 0f,
            EmissionEnabled = true, Emission = new Color(0.11f, 0.11f, 0.11f),
        };
        var node = new Node3D { Name = "Path" };
        node.AddChild(new MeshInstance3D
        {
            Mesh = st.Commit(), MaterialOverride = _mat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
        return node;
    }

    /// <summary>A worn dirt path from the middle of the village out to each hut.</summary>
    Node3D Path(float cx, float cz, List<Vector2> spots, ulong h)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        foreach (var s in spots) Strip(st, cx, cz, Vector2.Zero, s, h);
        return PathNode(st);
    }

    /// <summary>b92: a lone ruin gets the same treatment - a worn track leading in from the front, and one
    /// small animal scratching about in front of the doorway, so it does not look like the odd one out.</summary>
    Node3D RuinLife(float cx, float cz, ulong h, float relief, float baseY)
    {
        var root = new Node3D { Name = "Life" };
        float dx = ((h >> 6) & 63UL) / 63f * 3.2f - 1.6f;
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        Strip(st, cx, cz, new Vector2(0, 1.6f), new Vector2(dx, 8.6f), h ^ 0x7A1F3C5DUL, -baseY);
        root.AddChild(PathNode(st));
        ulong q = Hash(h ^ 0x3C6EF372FE94F82BUL, 1, 41);
        bool goat = ((q >> 5) & 1UL) == 0;
        var body = goat ? GoatBody() : ChickenBody();
        var a = new VillageAnimal
        {
            Name = goat ? "Goat" : "Chicken",
            Position = new Vector3(dx, 0, 5.0f),
            Home = new Vector2(dx, 5.0f),
            Radius = 1.9f,          // it stays in front of the door, never through a wall
            BaseY = baseY,
        };
        a.AddChild(body);
        a.Init(body, new Vector2(cx, cz), (int)(q & 0x7fffffff));
        root.AddChild(a);
        return root;
    }

    static Node3D ChickenBody()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        var white = new Color(0.88f, 0.86f, 0.80f);
        var brown = new Color(0.72f, 0.58f, 0.38f);
        var beak = new Color(0.92f, 0.66f, 0.20f);
        var comb = new Color(0.76f, 0.22f, 0.18f);
        Box(st, new Vector3(0, 0.30f, 0), new Vector3(0.34f, 0.30f, 0.46f), white);          // body
        Box(st, new Vector3(0, 0.50f, 0.20f), new Vector3(0.19f, 0.20f, 0.19f), white);        // head
        Box(st, new Vector3(0, 0.50f, 0.31f), new Vector3(0.09f, 0.06f, 0.10f), beak);          // beak
        Box(st, new Vector3(0, 0.62f, 0.19f), new Vector3(0.06f, 0.08f, 0.14f), comb);          // comb
        Box(st, new Vector3(0, 0.34f, -0.26f), new Vector3(0.16f, 0.20f, 0.16f), brown);        // tail
        Box(st, new Vector3(-0.08f, 0.08f, 0.02f), new Vector3(0.05f, 0.16f, 0.05f), beak);     // legs
        Box(st, new Vector3(0.08f, 0.08f, 0.02f), new Vector3(0.05f, 0.16f, 0.05f), beak);
        var root = new Node3D();
        root.AddChild(new MeshInstance3D { Mesh = st.Commit(), MaterialOverride = _mat });
        return root;
    }

    static Node3D GoatBody()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        var hide = new Color(0.76f, 0.72f, 0.64f);
        var dark = new Color(0.52f, 0.48f, 0.42f);
        var horn = new Color(0.36f, 0.32f, 0.26f);
        Box(st, new Vector3(0, 0.52f, 0), new Vector3(0.42f, 0.38f, 0.86f), hide);             // body
        Box(st, new Vector3(0, 0.74f, 0.50f), new Vector3(0.26f, 0.26f, 0.30f), hide);          // head
        Box(st, new Vector3(0, 0.66f, 0.66f), new Vector3(0.20f, 0.14f, 0.14f), dark);          // muzzle
        Box(st, new Vector3(-0.10f, 0.90f, 0.48f), new Vector3(0.06f, 0.16f, 0.06f), horn);     // horns
        Box(st, new Vector3(0.10f, 0.90f, 0.48f), new Vector3(0.06f, 0.16f, 0.06f), horn);
        Box(st, new Vector3(0, 0.58f, -0.46f), new Vector3(0.08f, 0.20f, 0.08f), dark);         // tail
        Box(st, new Vector3(-0.14f, 0.16f, 0.30f), new Vector3(0.09f, 0.32f, 0.09f), dark);     // legs
        Box(st, new Vector3(0.14f, 0.16f, 0.30f), new Vector3(0.09f, 0.32f, 0.09f), dark);
        Box(st, new Vector3(-0.14f, 0.16f, -0.30f), new Vector3(0.09f, 0.32f, 0.09f), dark);
        Box(st, new Vector3(0.14f, 0.16f, -0.30f), new Vector3(0.09f, 0.32f, 0.09f), dark);
        var root = new Node3D();
        root.AddChild(new MeshInstance3D { Mesh = st.Commit(), MaterialOverride = _mat });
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

    void AddVillage(int i, int j, float cx, float cz, float relief, int huts, ClusterKind kind)
    {
        var node = new Node3D { Name = $"Village_{i}_{j}", Position = new Vector3(cx - (float)WorldOrigin.X, 0, cz - (float)WorldOrigin.Z) };
        ulong vh = Hash((ulong)(uint)WorldSeedManager.Current ^ 0x5BE0CD19137E2179UL, i, j);
        node.AddChild(Village(cx, cz, relief, huts, kind, vh, $"c{i}:{j}", out var hutSpots));
        var track = VillageTrack(i, j, cx, cz, vh, out var trail, out var orchard);   // b93: out to the neighbouring village
        if (track != null) node.AddChild(track);
        AddVillageEntrances(node, i, j, new Vector2(cx, cz), kind, hutSpots);
        VillageTrees(node, new Vector2(cx, cz), vh, trail, orchard);
        AddRestSpot(node, new Vector2(cx, cz), kind, hutSpots, vh);
        AddVillageWaymarks(node, new Vector2(cx, cz), kind, hutSpots);
        AddChild(node);
        _villages[new Vector2I(i, j)] = node;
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
                AddVillage(i, j, cx, cz, relief, huts, kind);
            }
        var drop = new List<Vector2I>();
        foreach (var k in _villages.Keys)
            if (Mathf.Abs(k.X - ci) > span + 1 || Mathf.Abs(k.Y - cj) > span + 1) drop.Add(k);
        foreach (var k in drop) { _villages[k]?.QueueFree(); _villages.Remove(k); _fords.Remove(k); }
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
