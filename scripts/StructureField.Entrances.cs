using Godot;
using System.Collections.Generic;

namespace OpenWorldSeries;

public partial class StructureField
{
    // b118: the trunk-free band along each entrance link, in world coordinates, per cluster.
    static readonly Dictionary<Vector2I, List<Vector2[]>> _entranceLinks = new();
    public const float EntranceTrunkRadius = 6.0f;
    public static readonly Dictionary<string, int> EntranceCleared = new();
    public int EntranceTrunksCleared { get; private set; }

    public static bool EntranceClearance =>
        System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--owsnoclear") < 0;

    public static bool TrunkAllowed(Vector2 worldPoint) =>
        !EntranceClearance || !NearEntrance(worldPoint, EntranceTrunkRadius);

    static void RegisterEntrance(int i, int j, Vector2[] world)
    {
        var key = new Vector2I(i, j);
        if (!_entranceLinks.TryGetValue(key, out var list)) _entranceLinks[key] = list = new();
        list.Add(world);
    }

    public static void DropEntranceLinks(Vector2I key) => _entranceLinks.Remove(key);
    public static void ResetEntranceLinks() => _entranceLinks.Clear();

    public static float DistanceToPoly(Vector2 worldPoint, Vector2[] poly)
    {
        float best = float.PositiveInfinity;
        for (int n = 0; n < poly.Length - 1; n++)
        {
            Vector2 a = poly[n], d = poly[n + 1] - a;
            float t = Mathf.Clamp(d.Dot(worldPoint - a) / Mathf.Max(1e-6f, d.LengthSquared()), 0f, 1f);
            best = Mathf.Min(best, worldPoint.DistanceTo(a + d * t));
        }
        return best;
    }

    public static float DistanceToEntrance(Vector2 worldPoint)
    {
        float best = float.PositiveInfinity;
        foreach (var list in _entranceLinks.Values)
            foreach (var poly in list) best = Mathf.Min(best, DistanceToPoly(worldPoint, poly));
        return best;
    }

    public static bool NearEntrance(Vector2 worldPoint, float radius) => DistanceToEntrance(worldPoint) < radius;

    // Trunks standing in the band go once the village that owns the link is built. Only plain
    // forest trunks are removed: apple trees, rocks, grass, signs, loot and huts are untouched.
    void SweepEntranceBand(string name, Vector2[] poly)
    {
        var stream = Game?.Streamer;
        if (stream == null) return;
        int n = stream.ClearTrunksNearEntrances(p => DistanceToPoly(p, poly) < EntranceTrunkRadius);
        EntranceTrunksCleared += n;
        EntranceCleared[name] = n;
        GD.Print($"OWSENTRANCEBAND {name} cleared={n}");
    }

    // Build on the village's own root so its approach is independent of which village streams first.
    void AddVillageEntrances(Node3D village, int i, int j, Vector2 centre, ClusterKind kind, List<Vector2> huts)
    {
        if (huts.Count == 0) return;
        for (int dz = -1; dz <= 1; dz++)
            for (int dx = -1; dx <= 1; dx++)
            {
                int a = i + dx, b = j + dz;
                if (!TrackPartner(a, b, out int pi, out int pj, out float ax, out float az, out float bx, out float bz, out float len)
                    || !LaysTrack(a, b, pi, pj) || len < 2f * TrackEndGap + 14f) continue;
                bool startsHere = dx == 0 && dz == 0;
                if (!startsHere && (pi != i || pj != j)) continue;
                ulong h = Hash((ulong)(uint)WorldSeedManager.Current ^ 0x5BE0CD19137E2179UL, a, b);
                var (pts, key, _) = TrackPoints(ax, az, bx, bz, len, h, pi, pj);
                var fords = FordsOnTrack(ax, az, pts);
                int last = pts.Count - 1;
                var dry = new bool[last];
                int count = 0;
                for (int n = 0; n < last; n++) if (dry[n] = TrailSegmentDrawn(ax, az, pts, fords, n)) count++;
                int endpoint = startsHere ? 0 : last;
                if (count < 4 || !dry[startsHere ? 0 : last - 1]) { GD.Print($"OWSENTRANCE skip wet {i},{j} road={a},{b}"); continue; }

                // First connector row matches the old trail end in position, width, heading and colour.
                int adjacent = startsHere ? 1 : last - 1;
                var inward = (pts[endpoint] - pts[adjacent]).Normalized();
                var routeOrigin = new Vector2(ax, az);
                var start = routeOrigin + pts[endpoint] - centre;
                float d = 0;
                if (!startsHere)
                {
                    int n = last - 1;
                    while (n > 0 && dry[n - 1]) n--;
                    for (; n < last; n++) d += pts[n].DistanceTo(pts[n + 1]);
                }
                var connector = FindEntrance(centre, start, inward, kind, huts);
                if (connector == null) { GD.Print($"OWSENTRANCE skip clearance {i},{j} {kind} road={a},{b} start={start} huts={string.Join(";",huts)}"); continue; }
                bool worn=System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owspathbefore")<0;
                var st = new SurfaceTool(); st.Begin(Mesh.PrimitiveType.Triangles);
                Vector3[] rowPos = null; Color[] rowCol = null;
                if (_roadRows.TryGetValue(new Vector2I(a, b), out var rr))
                {
                    var src = startsHere ? rr.firstPos : rr.lastPos;
                    var srcCol = startsHere ? rr.firstCol : rr.lastCol;
                    if (src != null && srcCol != null)
                    {
                        // the captured row was built in the road's own frame, so move it into this one
                        rowPos = new Vector3[src.Length];
                        for (int r = 0; r < src.Length; r++)
                            rowPos[r] = src[r] + new Vector3(routeOrigin.X - centre.X, 0f, routeOrigin.Y - centre.Y);
                        rowCol = srcCol;
                    }
                }
                GD.Print($"OWSROADROW {i},{j} road={a},{b} startsHere={startsHere} captured={(rowPos != null ? rowPos.Length : 0)}");
                TrailRibbon(st, centre.X, centre.Y, connector, 0, connector.Count - 1, key, inward, d, true, worn, false, rowPos, rowCol);
                st.Index();
                var node = PathNode(st,worn);
                node.Name = $"Entrance_{a}_{b}";
                node.SetMeta("entrance_points", connector.ToArray());
                node.SetMeta("entrance_huts", huts.ToArray());
                node.SetMeta("entrance_kind", (int)kind);
                node.SetMeta("entrance_start", startsHere);
                node.SetMeta("entrance_inward", inward);
                bool connected=true;
                for(int n=0;n<last;n++)
                    if(!dry[n] && !fords.Exists(f=>n>=f.Start && n<f.End)) {connected=false;break;}
                node.SetMeta("entrance_connected",connected);
                village.AddChild(node);
                if (EntranceClearance && connector.Count > 1)
                {
                    var poly = new Vector2[connector.Count];
                    for (int n = 0; n < connector.Count; n++) poly[n] = centre + connector[n];
                    RegisterEntrance(i, j, poly);
                    SweepEntranceBand($"Entrance_{a}_{b}", poly);
                }
            }
    }

    internal static bool EntranceClear(Vector2 centre, Vector2 p, ClusterKind kind, List<Vector2> huts)
    {
        if (!DryGround(centre.X + p.X, centre.Y + p.Y)) return false;
        // Use the outside of the entire yard, not its fence gap. Rotated hut bounds include rubble.
        float obstacle = kind == ClusterKind.Yard ? 5.20f : 1.65f;
        if (Mathf.Max(Mathf.Abs(p.X), Mathf.Abs(p.Y)) < obstacle) return false;
        foreach (var hut in huts)
        {
            Vector2 axis = hut.Normalized(), across = new(-axis.Y, axis.X), delta = p - hut;
            if (Mathf.Abs(delta.Dot(axis)) < 3.25f && Mathf.Abs(delta.Dot(across)) < 3.25f) return false;
            if (delta.LengthSquared() < 5.65f * 5.65f && delta.Dot(axis) > -3.35f) return false;
        }
        return true;
    }

    static List<Vector2> FindEntrance(Vector2 centre, Vector2 start, Vector2 inward, ClusterKind kind, List<Vector2> huts)
    {
        List<Vector2> best = null;
        float bestLen = 20f;
        foreach (var hut in huts)
        {
            var towardHut = hut.Normalized();
            // Meet a section of a hut path outside its building and clear of the well/fence.
            for (float r = 3.15f; r <= hut.Length() - 3.36f; r += 0.55f)
            {
                Vector2 goal = towardHut * r;
                float dist = start.DistanceTo(goal);
                if (dist < 1.6f || dist > bestLen) continue;
                // Finish nearly square to the existing footpath so the two strips visibly meet.
                var side = new Vector2(-towardHut.Y, towardHut.X);
                if (side.Dot(goal - start) < 0f) side = -side;
                foreach (float reach in new[] {0.31f, 0.49f, 0.17f, 0.63f})
                    foreach (float skew in new[] {0f, -0.33f, 0.33f})
                {
                    Vector2 b = start + inward * Mathf.Clamp(dist * reach, 0.7f, 4.5f);
                    Vector2 c = goal - side * Mathf.Clamp(dist * 0.22f, 0.7f, 2.1f)
                        + towardHut * Mathf.Clamp(dist * skew, -3.2f, 3.2f);
                    int steps = Mathf.Max(8, Mathf.CeilToInt(dist * 2.2f));
                    var points = new List<Vector2>(steps + 1);
                    float length = 0, lastY = 0;
                    bool good = true;
                    for (int n = 0; n <= steps && good; n++)
                    {
                        float t = n / (float)steps, u = 1f - t;
                        Vector2 p = start * (u*u*u) + b * (3*u*u*t) + c * (3*u*t*t) + goal * (t*t*t);
                        Vector2 tangent = ((b-start)*(u*u)+(c-b)*(2*u*t)+(goal-c)*(t*t)).Normalized();
                        Vector2 across = new(-tangent.Y, tangent.X);
                        float y = Ground(centre.X + p.X, centre.Y + p.Y);
                        if (n > 0)
                        {
                            float step = p.DistanceTo(points[^1]);
                            if (step < 0.04f || Mathf.Abs(y - lastY) > step * 0.42f) { good = false; break; }
                            length += step;
                        }
                        for (int w = -2; w <= 2; w++)
                            if (!EntranceClear(centre, p + across * (0.52f * w), kind, huts)) { good = false; break; }
                        points.Add(p); lastY = y;
                    }
                    if (!good || length >= bestLen) continue;
                    best = points; bestLen = length;
                }
            }
        }
        return best;
    }
}
