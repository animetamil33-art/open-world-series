using Godot;
using System;
using System.Collections.Generic;

namespace OpenWorldSeries;

/// <summary>b93: two villages that stand close enough are joined by a worn track. Each village looks at the
/// eight squares around it, takes the nearest village within TrackMaxLen, and the lower-numbered square of
/// the pair lays the track, so a pair is joined once and never twice. The track is the same dirt as the
/// village paths, laid just above the ground and following it, with a shallow wobble so it does not read as a
/// ruled line. It stops short of both rings of huts and stops at water rather than wading through it.
/// Placement is a pure function of the seed and the two squares: same world, same tracks. One or two small
/// animals live along it. Decoration only - no collision, nothing new in the save.</summary>
public partial class StructureField
{
    public const float TrackMaxLen = 400f;    // villages farther apart than this are left unjoined
    public const float TrackEndGap = 9.5f;    // the track stops short of each village's ring of huts

    /// <summary>The village this one is joined to: the nearest village in the eight surrounding squares,
    /// when it stands within TrackMaxLen. Pure.</summary>
    public static bool TrackPartner(int i, int j, out int pi, out int pj, out float cx, out float cz,
        out float px, out float pz, out float len)
    {
        pi = i; pj = j; cx = cz = px = pz = 0f; len = 0f;
        if (!ClusterSpot(i, j, out cx, out cz, out _, out _, out _, out _)) return false;
        bool found = false;
        for (int dj = -1; dj <= 1; dj++)
            for (int di = -1; di <= 1; di++)
            {
                if (di == 0 && dj == 0) continue;
                if (!ClusterSpot(i + di, j + dj, out float nx, out float nz, out _, out _, out _, out _)) continue;
                float d = new Vector2(nx - cx, nz - cz).Length();
                if (d > TrackMaxLen) continue;
                if (found && d >= len) continue;
                found = true; len = d; pi = i + di; pj = j + dj; px = nx; pz = nz;
            }
        return found;
    }

    /// <summary>True when this square is the one that lays the track toward its partner.</summary>
    public static bool LaysTrack(int i, int j, int pi, int pj) => !(pi < i || (pi == i && pj < j));

    /// <summary>The closest joined pair in a box of squares, preferring the pair whose laying village is
    /// nearest to the given point. Used by the probe.</summary>
    public static bool TrackPairNear(int i0, int j0, int rad, float nx, float nz,
        out int ai, out int aj, out int bi, out int bj, out float ax, out float az, out float bx, out float bz, out float len)
    {
        ai = aj = bi = bj = 0; ax = az = bx = bz = len = 0f;
        float best = 1e9f;
        bool any = false;
        for (int j = j0 - rad; j <= j0 + rad; j++)
            for (int i = i0 - rad; i <= i0 + rad; i++)
            {
                if (!TrackPartner(i, j, out int pi, out int pj, out float cx, out float cz, out float px, out float pz, out float d)) continue;
                if (!LaysTrack(i, j, pi, pj)) continue;
                float near = new Vector2(cx - nx, cz - nz).Length();
                if (any && near >= best) continue;
                any = true; best = near;
                ai = i; aj = j; bi = pi; bj = pj;
                ax = cx; az = cz; bx = px; bz = pz; len = d;
            }
        return any;
    }

    static bool DryGround(float lx, float lz)
        => !Gen10Terrain.WetD(lx, lz) && Ground(lx, lz) > WorldSettings.WaterY + 0.5f;

    /// <summary>The track from this village out to its neighbour, or null when there is no neighbour close
    /// enough, when the other village lays it, or when the ground in between leaves no track to lay.</summary>
    Node3D VillageTrack(int i, int j, float cx, float cz, ulong h, out List<Vector2> path, out Vector2[] orchard)
    {
        path = null;
        orchard = null;
        if (!TrackPartner(i, j, out int pi, out int pj, out _, out _, out float px, out float pz, out float len))
        { GD.Print($"OWSTRACK {i},{j} no partner"); return null; }
        if (!LaysTrack(i, j, pi, pj)) { GD.Print($"OWSTRACK {i},{j} partner {pi},{pj} lays it"); return null; }
        float start = TrackEndGap, end = len - TrackEndGap;
        if (end - start < 14f) { GD.Print($"OWSTRACK {i},{j} too short {len:F0}"); return null; }

        var (pts, q, PointAt) = TrackPoints(cx, cz, px, pz, len, h, pi, pj);
        var fords = FordsOnTrack(cx, cz, pts);

        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        bool worn=System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owspathbefore")<0;
        int segs = 0;
        int run = -1;
        int firstRunStart = -1, lastRunEnd = -1, lastRunStart = -1;
        for (int k = 0; k < pts.Count; k++)
        {
            // Use the same dry segment and ford exclusions as before. A break ends the ribbon.
            bool draw = TrailSegmentDrawn(cx, cz, pts, fords, k);
            if (draw) { if (run < 0) { run = k; if (firstRunStart < 0) firstRunStart = k; lastRunStart = k; } segs++; }
            else if (run >= 0) { TrailRibbon(st,cx,cz,pts,run,k,q,worn:worn,roadApproach:true); lastRunEnd = k; run = -1; }
        }
        if (run >= 0) { TrailRibbon(st,cx,cz,pts,run,pts.Count-1,q,worn:worn,roadApproach:true); lastRunEnd = pts.Count-1; }
        if (segs < 4) { GD.Print($"OWSTRACK {i},{j}->{pi},{pj} len={len:F0} wet, only {segs} of {pts.Count - 1} segments dry"); return null; }
        GD.Print($"OWSTRACK {i},{j}->{pi},{pj} len={len:F0} segs={segs}/{pts.Count - 1}");

        st.Index();
        // only a row that actually sits on the track's own endpoint may be handed to an entrance
        _roadRows[new Vector2I(i, j)] = (firstRunStart == 0 ? _ribFirstPos : null,
                                        firstRunStart == 0 ? _ribFirstCol : null,
                                        lastRunEnd == pts.Count - 1 ? _ribLastPos : null,
                                        lastRunEnd == pts.Count - 1 ? _ribLastCol : null);
        {
            float missed = 0f;
            if (lastRunStart >= 0 && lastRunEnd == pts.Count - 1)
                for (int m = lastRunStart; m < pts.Count - 1; m++) missed += pts[m].DistanceTo(pts[m + 1]);
            GD.Print($"OWSROADROW {i},{j} pts={pts.Count} firstRunStart={firstRunStart} lastRunStart={lastRunStart} lastRunEnd={lastRunEnd} finalRunMetres={missed:F1}");
        }
        var root = new Node3D { Name = "Track" };
        root.AddChild(PathNode(st,worn));
        if (fords.Count > 0)
        {
            _fords[new Vector2I(i, j)] = fords.ConvertAll(f => f.Span);
            var origin = new Vector2(cx, cz);
            foreach (var f in fords)
            {
                var span = FordStones(cx, cz, f.Span, q ^ (ulong)f.Start);
                root.AddChild(span);
                if (TryFordMarkerSites(origin, pts, f.Start, f.End, out var first, out var second))
                {
                    span.AddChild(FordSign(origin, first, "TrailMarkerA"));
                    span.AddChild(FordSign(origin, second, "TrailMarkerB"));
                }
            }
        }

        path = pts;
        orchard = AddOrchard(root, new Vector2(cx, cz), pts, fords, q);
        TrailTrees(root, new Vector2(cx, cz), pts, fords, q, orchard);
        int n = 1 + (int)((q >> 20) & 1UL);
        for (int k = 0; k < n; k++)
        {
            ulong qq = Hash(q ^ 0x1F3D5B7A9C2E4D6FUL, k, 53);
            float t = n == 1 ? 0.34f + ((qq >> 6) & 31UL) / 31f * 0.32f : (k == 0 ? 0.30f : 0.66f);
            var home = PointAt(t);
            if (!DryGround(cx + home.X, cz + home.Y)) continue;
            bool goat = ((qq >> 3) & 1UL) == 0;
            var species = goat ? "Goat" : "Hen";
            var model = RoleAnimal.Build(species, out var anim2);
            var body = model;
            var an = new VillageAnimal
            {
                Name = goat ? "Goat" : "Chicken",
                Position = new Vector3(home.X, 0, home.Y),
                Home = home,
                Radius = 2.6f,        // it grazes along the track, never off it into a wall
                BaseY = 0f,           // the village root sits at ground level, so the real ground is its Y
            };
            an.Anim=anim2;an.Species=species;an.ActionName=RoleAnimal.ActionsFor(species)[0];
            an.Anim=anim2;an.Species=species;an.ActionName=RoleAnimal.ActionsFor(species)[0];
        an.AddChild(body);
            an.Init(body, new Vector2(cx, cz), (int)(qq & 0x7fffffff));
            root.AddChild(an);
        }
        return root;
    }
    static bool TrailSegmentDrawn(float cx, float cz, List<Vector2> pts,
        List<(int Start, int End, Ford Span)> fords, int k)
        => k < pts.Count - 1 && !fords.Exists(f => k >= f.Start && k < f.End)
            && DryGround(cx + pts[k].X, cz + pts[k].Y) && DryGround(cx + pts[k + 1].X, cz + pts[k + 1].Y);

    static float TrailPhase(ulong key) => (key & 1023UL) / 1023f * Mathf.Tau;
    static float TrailWidth(float distance, float phase)
        => 0.78f + 0.09f * Mathf.Sin(distance * 0.49f + phase) + 0.055f * Mathf.Sin(distance * 0.17f - phase);
    static float TrailTone(float distance, float phase)
        => 0.50f + 0.17f * Mathf.Sin(distance * 0.37f + phase) + 0.11f * Mathf.Sin(distance * 0.15f);

    // Tessellate each dry run as one ribbon. Each cross-section is shared by the two
    // neighbouring rows; it is not independently widened or turned by each short strip.
    void TrailRibbon(SurfaceTool st, float cx, float cz, List<Vector2> points, int first, int last, ulong key, Vector2? entryTangent = null, float entryDistance = 0f, bool connector = false, bool worn = false, bool roadApproach = false, Vector3[] firstRowPos = null, Color[] firstRowCol = null)
    {
        float phase = TrailPhase(key);
        float distance = entryDistance;
        float runLength=0f;
        if(worn&&roadApproach)for(int n=first;n<last;n++)runLength+=points[n].DistanceTo(points[n+1]);
        int cols=worn?7:3;
        Vector3[] previous = new Vector3[cols], current = new Vector3[cols];
        Color[] oldColor = new Color[cols], newColor = new Color[cols];
        bool haveRow = false;
        // b146: the first and last row this ribbon actually emits, so a connector can start from the
        // road's own end row instead of recomputing a near-copy of it.
        _ribFirstPos = null; _ribFirstCol = null; _ribLastPos = null; _ribLastCol = null;
        void Vertex(Vector3 p, Color color)
        { st.SetNormal(Vector3.Up); st.SetColor(color); st.AddVertex(p); }
        Vector2 Tangent(int n)
        {
            if (n == first) return entryTangent ?? (points[n + 1] - points[n]).Normalized();
            if (n == last) return (points[n] - points[n - 1]).Normalized();
            return ((points[n] - points[n - 1]).Normalized() + (points[n + 1] - points[n]).Normalized()).Normalized();
        }
        for (int n = first; n < last; n++)
        {
            Vector2 a = points[n], b = points[n + 1], t0 = Tangent(n), t1 = Tangent(n + 1);
            float length = a.DistanceTo(b);
            int steps = Mathf.Max(1, Mathf.CeilToInt(length / 0.95f));
            for (int i = haveRow ? 1 : 0; i <= steps; i++)
            {
                float t = i / (float)steps, d = distance + length * t;
                var p = a.Lerp(b, t);
                var tangent = t0.Lerp(t1, t).Normalized();
                var across = new Vector2(-tangent.Y, tangent.X);
                float width = TrailWidth(d, phase);
                float tone = TrailTone(d, phase);
                float blend=1f;
                if(roadApproach)
                {
                    float from=first==0?d:9999f;
                    float to=last==points.Count-1?runLength-d:9999f;
                    blend=1f-Mathf.SmoothStep(10f,37f,Mathf.Min(from,to));
                }
                for (int j = 0; j < cols; j++)
                {
                    // As it merges into an existing hut path, lift by at most 2 cm to avoid z-fighting.
                    float lift = connector ? 0.02f * Mathf.Clamp((d - entryDistance) * 0.3f, 0, 1) : 0f;
                    float u=worn?(j-3)/3f:j-1;
                    float rim=worn?Mathf.Lerp(width,1.04f,blend):width;
                    if(worn)rim-=blend*(.035f+.04f*Mathf.Sin(d*2.7f+phase+Mathf.Sign(u)));
                    var sample=p+across*(rim*u);
                    if(worn && !DryGround(cx+sample.X,cz+sample.Y))sample=p+across*(width*u);
                    current[j] = At(cx,cz,sample,lift);
                    if(worn)
                    {
                        float gy=Ground(cx+sample.X,cz+sample.Y);
                        float edge=Mathf.Clamp((Mathf.Abs(u)-.39f)/.61f,0f,1f);
                        float flatten=Mathf.Lerp(.55f,.94f,edge)*blend;
                        current[j].Y=Mathf.Lerp(current[j].Y,gy+.035f+lift,flatten);
                    }
                    var col=Dirt2.Lerp(Dirt,tone+(1f-Mathf.Abs(u))*.20f-.09f);
                    if(worn)
                    {
                        col=col.Lerp(new Color("a08a60").Darkened(.15f*Mathf.Abs(u)),blend*.66f);
                        col.A=Mathf.Lerp(1f,Mathf.Abs(u)<.8f?1f:0f,blend);
                    }
                    newColor[j]=col;
                }
                if (!haveRow && firstRowPos != null && firstRowCol != null && firstRowPos.Length == cols)
                {
                    for (int j = 0; j < cols; j++) { current[j] = firstRowPos[j]; newColor[j] = firstRowCol[j]; }
                }
                if (haveRow)
                    for (int j = 0; j < cols-1; j++)
                    {
                        // The Godot front winding for a top-facing strip.
                        Vertex(previous[j], oldColor[j]); Vertex(current[j + 1], newColor[j + 1]); Vertex(previous[j + 1], oldColor[j + 1]);
                        Vertex(previous[j], oldColor[j]); Vertex(current[j], newColor[j]); Vertex(current[j + 1], newColor[j + 1]);
                    }
                if (!haveRow)
                {
                    _ribFirstPos = (Vector3[])current.Clone();
                    _ribFirstCol = (Color[])newColor.Clone();
                }
                (previous, current) = (current, previous);
                (oldColor, newColor) = (newColor, oldColor);
                haveRow = true;
            }
            distance += length;
        }
        if (haveRow)
        {
            _ribLastPos = (Vector3[])previous.Clone();
            _ribLastCol = (Color[])oldColor.Clone();
        }
    }

    public static (List<Vector2> Points, ulong Key, Func<float, Vector2> PointAt) TrackPoints(
        float cx, float cz, float px, float pz, float len, ulong h, int pi, int pj)
    {
        float start = TrackEndGap, end = len - TrackEndGap;
        var dir = new Vector2(px - cx, pz - cz) / len;
        var side = new Vector2(-dir.Y, dir.X);
        ulong q = Hash(h ^ 0x7B9E1D4F2C3A5B6DUL, pi, pj);
        float phase = ((q & 255UL) / 255f) * Mathf.Tau;
        float amp = 2.0f + ((q >> 8) & 63UL) / 63f * 1.9f;

        // a shallow wobble, pinned to nothing at either end so the track still leaves and arrives straight
        Vector2 PointAt(float t)
        {
            float s = start + (end - start) * t;
            float w = Mathf.Sin(t * Mathf.Pi * 2f + phase) * amp * Mathf.Sin(t * Mathf.Pi);
            return dir * s + side * w;
        }

        int steps = Mathf.Max(4, Mathf.RoundToInt((end - start) / 4f));
        var pts = new List<Vector2>(steps + 1);
        for (int k = 0; k <= steps; k++) pts.Add(PointAt(k / (float)steps));

        return (pts, q, PointAt);
    }

}
