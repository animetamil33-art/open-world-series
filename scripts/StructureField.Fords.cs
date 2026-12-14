using Godot;
using System.Collections.Generic;

namespace OpenWorldSeries;

public partial class StructureField
{
    // A low stone causeway, not a bridge system. Only local inland water, short spans, and accessible banks.
    public const float FordHalfWidth = 1.30f;
    public readonly record struct Ford(Vector2 A, Vector2 B, float Y0, float Y1)
    {
        public float Length => A.DistanceTo(B);
        public Vector2 Along => (B - A).Normalized();
        public Vector2 Across => new(-Along.Y, Along.X);
        public float Height(float t) => Mathf.Lerp(Y0, Y1, t);
        public bool Surface(Vector2 p, out float y)
        {
            y = 0f;
            Vector2 d = B - A, v = p - A;
            float t = d.Dot(v) / d.LengthSquared();
            if (t < 0f || t > 1f || Mathf.Abs(d.Cross(v)) > FordHalfWidth * d.Length()) return false;
            y = Height(t);
            return true;
        }
    }

    readonly Dictionary<Vector2I, List<Ford>> _fords = new();

    // b146: the rows each road ribbon emitted at its two ends, so the village entrance can start from the
    // road's own end row and the two surfaces meet at the same vertices instead of near-copies.
    readonly System.Collections.Generic.Dictionary<Vector2I, (Vector3[] firstPos, Color[] firstCol, Vector3[] lastPos, Color[] lastCol)> _roadRows = new();
    Vector3[] _ribFirstPos, _ribLastPos; Color[] _ribFirstCol, _ribLastCol;

    public bool FordSurface(float x, float z, out float y)
    {
        y = float.NegativeInfinity;
        var p = new Vector2(x + (float)WorldOrigin.X, z + (float)WorldOrigin.Z);
        foreach (var group in _fords.Values)
            foreach (var f in group)
                if (f.Surface(p, out float h) && h > y) y = h;
        return !float.IsNegativeInfinity(y);
    }

    public void WarmFordPosition(float x, float z)
    {
        var p = new Vector2(x + (float)WorldOrigin.X, z + (float)WorldOrigin.Z);
        int ci = Mathf.FloorToInt(p.X / ClusterTile), cj = Mathf.FloorToInt(p.Y / ClusterTile);
        for (int j = cj - 1; j <= cj + 1; j++)
            for (int i = ci - 1; i <= ci + 1; i++)
            {
                if (!TrackPartner(i, j, out int pi, out int pj, out float ax, out float az, out float bx, out float bz, out float len)
                    || !LaysTrack(i, j, pi, pj) || len < 34f) continue;
                if (p.X < Mathf.Min(ax, bx) - 6f || p.X > Mathf.Max(ax, bx) + 6f
                    || p.Y < Mathf.Min(az, bz) - 6f || p.Y > Mathf.Max(az, bz) + 6f) continue;
                var key = new Vector2I(i, j);
                if (_villages.ContainsKey(key)) continue;
                if (!ClusterSpot(i, j, out _, out _, out float relief, out int huts, out ClusterKind kind, out _)) continue;
                ulong h = Hash((ulong)(uint)WorldSeedManager.Current ^ 0x5BE0CD19137E2179UL, i, j);
                var points = TrackPoints(ax, az, bx, bz, len, h, pi, pj).Points;
                if (!FordsOnTrack(ax, az, points).Exists(f => f.Span.Surface(p, out _))) continue;
                AddVillage(i, j, ax, az, relief, huts, kind);
            }
    }

    static bool TryFord(Vector2 a, Vector2 b, out Ford f)
    {
        f = new Ford(a, b, Ground(a.X, a.Y) + 0.02f, Ground(b.X, b.Y) + 0.02f);
        float len = f.Length;
        if (len < 7f || len > 52f || Mathf.Abs(f.Y1 - f.Y0) > len * 0.18f) return false;
        var side = f.Across;
        int wet = 0, n = Mathf.CeilToInt(len * 2f);
        bool entered = false, left = false;
        for (int i = 0; i <= n; i++)
        {
            float t = i / (float)n, y = f.Height(t);
            Vector2 p = a.Lerp(b, t);
            bool w = Gen10Terrain.WetD(p.X, p.Y);
            if (w) { if (left) return false; entered = true; wet++; }
            else if (entered) left = true;
            for (int j = -2; j <= 2; j++)
            {
                Vector2 q = p + side * (j * FordHalfWidth * 0.5f);
                float ground = Ground(q.X, q.Y);
                if (ground < WorldSettings.WaterY + 0.1f) return false;
                if (Gen10Terrain.WetD(q.X, q.Y))
                {
                    if (i == 0 || i == n) return false;
                    double level = Gen10Terrain.Level(q.X, q.Y) - Gen10Terrain.BankDrop - Gen10Terrain.DryBelow;
                    if (y - level < 0.27f || y - level > 2.6f) return false;
                }
                else if (ground > y + 0.32f || ((i == 0 || i == n) && y > ground + 0.19f)) return false;
            }
        }
        return wet >= 8 && entered && left;
    }

    public static List<(int Start, int End, Ford Span)> FordsOnTrack(float cx, float cz, List<Vector2> pts)
    {
        var result = new List<(int, int, Ford)>();
        var origin = new Vector2(cx, cz);
        // Sample inside the old path segments too, so a narrow channel isn't skipped.
        bool SegmentWet(int i)
        {
            for (int k = 0; k <= 4; k++)
            {
                var p = origin + pts[i].Lerp(pts[i + 1], k * 0.25f);
                if (!DryGround(p.X, p.Y)) return true;
            }
            return false;
        }
        for (int i = 0; i < pts.Count - 1; i++)
        {
            if (!SegmentWet(i)) continue;
            int start = i;
            while (i < pts.Count - 1 && SegmentWet(i)) i++;
            // Require a dry section to continue to on both sides.
            if (start == 0 || i >= pts.Count - 1) continue;
            int best = int.MaxValue, entry = 0, exit = 0;
            Ford chosen = default;
            for (int sa = 0; sa < 3 && start - sa > 0; sa++)
                for (int sb = 0; sb < 3 && i + sb < pts.Count - 1; sb++)
                {
                    int a = start - sa, b = i + sb;
                    if (a < 1 || b >= pts.Count - 1 || b - a >= best) continue;
                    if (!TryFord(origin + pts[a], origin + pts[b], out Ford f)) continue;
                    entry = a; exit = b; chosen = f; best = b - a;
                }
            if (best != int.MaxValue && (result.Count == 0 || result[^1].Item2 < entry))
            {
                result.Add((entry, exit, chosen));
                i = exit;
            }
            i--;
        }
        return result;
    }

    Node3D FordStones(float cx, float cz, Ford f, ulong seed)
    {
        var st = new SurfaceTool(); st.Begin(Mesh.PrimitiveType.Triangles);
        Vector2 origin = new(cx, cz), across = f.Across;
        Vector3 P(float t, float s, float drop)
        {
            Vector2 p = f.A.Lerp(f.B, t) + across * s - origin;
            return new Vector3(p.X, f.Height(t) - drop, p.Y);
        }
        void Q(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color col)
        {
            var n = (b - a).Cross(c - a).Normalized();
            if (n.LengthSquared() < 0.5f) return;
            foreach (var v in new[] { a, c, b, a, d, c }) { st.SetNormal(n); st.SetColor(col); st.AddVertex(v); }
        }
        void Stone(float a, float b, float left, float right, float depth, Color c)
        {
            Vector3 la = P(a, left, 0), ra = P(a, right, 0), rb = P(b, right, 0), lb = P(b, left, 0);
            var la0 = P(a, left, depth); var ra0 = P(a, right, depth);
            var rb0 = P(b, right, depth); var lb0 = P(b, left, depth);
            Q(la, ra, rb, lb, c);
            Q(la, la0, ra0, ra, c.Darkened(0.21f)); Q(ra, ra0, rb0, rb, c.Darkened(0.29f));
            Q(rb, rb0, lb0, lb, c.Darkened(0.22f)); Q(lb, lb0, la0, la, c.Darkened(0.30f));
        }
        var grey = new Color("817e73"); var pale = new Color("b4ad99");
        // Dark mortar under small joints keeps the path solid and avoids bright water lines through it.
        Q(P(0, -FordHalfWidth, 0.05f), P(0, FordHalfWidth, 0.05f), P(1, FordHalfWidth, 0.05f), P(1, -FordHalfWidth, 0.05f), grey.Darkened(0.26f));
        int rows = Mathf.CeilToInt(f.Length / 1.15f);
        for (int i = 0; i < rows; i++)
        {
            ulong hash = Hash(seed, i, 97);
            float a = (i + (i == 0 ? 0 : 0.021f)) / rows, b = (i + (i == rows - 1 ? 1f : 0.979f)) / rows;
            float m = ((hash & 255UL) / 255f - 0.5f) * 0.62f;
            float edgeL = FordHalfWidth + ((hash >> 8) & 15UL) * 0.007f - 0.07f;
            float edgeR = FordHalfWidth + ((hash >> 16) & 15UL) * 0.007f - 0.07f;
            Stone(a, b, -edgeL, m - 0.024f, 0.51f, grey.Lerp(pale, ((hash >> 20) & 31UL) / 31f));
            Stone(a, b, m + 0.024f, edgeR, 0.51f, grey.Lerp(pale, ((hash >> 28) & 31UL) / 31f));
        }
        return new MeshInstance3D { Name = "Ford", Mesh = st.Commit(), MaterialOverride = _mat };
    }
}
