using Godot;

namespace OpenWorldSeries;

public partial class StructureField
{
    public readonly record struct FordMarkerSite(Vector2 Position, Vector2 TowardWater, float GroundY, int Inward);

    // Find stable footing entirely off the walking strip. If either bank has no safe site,
    // leave the crossing unmarked rather than showing incomplete or misleading directions.
    public static bool TryFordMarkerSites(Vector2 origin, System.Collections.Generic.List<Vector2> points,
        int start, int end, out FordMarkerSite first, out FordMarkerSite second)
    {
        bool a = TryBankMarker(origin + points[start], origin + points[start - 1], out first);
        bool b = TryBankMarker(origin + points[end], origin + points[end + 1], out second);
        return a && b;
    }

    static bool TryBankMarker(Vector2 entry, Vector2 approach, out FordMarkerSite site)
    {
        var back = (approach - entry).Normalized();
        var right = new Vector2(-back.Y, back.X);
        for (int k = 0; k < 6; k++)
        {
            var centre = entry.Lerp(approach, 0.30f + (k / 2) * 0.18f);
            int sign = (k & 1) == 0 ? 1 : -1;
            var p = centre + right * (2.18f * sign);
            float y = Ground(p.X, p.Y);
            bool dry = true;
            for (int j = -1; j <= 1 && dry; j++)
                for (int i = -1; i <= 1 && dry; i++)
                {
                    var q = p + right * (i * 0.42f) + back * (j * 0.42f);
                    dry = DryGround(q.X, q.Y) && Mathf.Abs(Ground(q.X, q.Y) - y) <= 0.44f;
                }
            if (dry) { site = new FordMarkerSite(p, -back, y, sign); return true; }
        }
        site = default;
        return false;
    }

    Node3D FordSign(Vector2 origin, FordMarkerSite site, string name)
    {
        var st = new SurfaceTool(); st.Begin(Mesh.PrimitiveType.Triangles);
        var wood = new Color("584133"); var board = new Color("79583f"); var paint = new Color("e9ce8b");
        Box(st, new Vector3(0, 0.69f, 0), new Vector3(0.19f, 2.12f, 0.20f), wood);
        Box(st, new Vector3(0, 0.05f, 0), new Vector3(0.44f, 0.49f, 0.41f), new Color("726d60"));
        Box(st, new Vector3(0, 1.34f, 0.09f), new Vector3(1.08f, 0.32f, 0.12f), board);
        Box(st, new Vector3(0.03f, 1.62f, 0.09f), new Vector3(1.14f, 0.23f, 0.12f), board.Lightened(0.07f));
        // Warm paint and hand-cut planks read at game-camera distance. Dark scratches break up the grain.
        for (int i = 0; i < 5; i++)
        {
            float x = (i % 2 == 0 ? 1 : -1) * (0.25f + i * 0.025f);
            Box(st, new Vector3(x, 1.18f + i * 0.115f, 0.151f),
                new Vector3(0.16f - i * 0.013f, 0.014f, 0.003f), wood.Lightened(0.08f));
        }
        for (int i = -1; i <= 1; i += 2)
            Box(st, new Vector3(i * 0.43f, 1.34f, 0.152f), new Vector3(0.05f, 0.05f, 0.020f), wood.Darkened(0.25f));
        // Flat, inset-looking arrow on the approach face. Sign's local +X follows the approach-facing basis.
        float dir = site.Inward;
        Vector3 P(float x, float y) => new(x * dir, y + 1.34f, 0.157f);
        void Face(Vector3 a, Vector3 b, Vector3 c)
        {
            if ((b - a).Cross(c - a).Z > 0) (b, c) = (c, b);
            st.SetColor(paint); st.SetNormal(Vector3.Back); st.AddVertex(a);
            st.SetColor(paint); st.SetNormal(Vector3.Back); st.AddVertex(b);
            st.SetColor(paint); st.SetNormal(Vector3.Back); st.AddVertex(c);
        }
        Face(P(-0.31f, -0.035f), P(0.07f, -0.035f), P(0.07f, 0.035f));
        Face(P(-0.31f, -0.035f), P(0.07f, 0.035f), P(-0.31f, 0.035f));
        Face(P(0.05f, -0.105f), P(0.32f, 0), P(0.05f, 0.105f));
        Vector2 rel = site.Position - origin;
        return new MeshInstance3D
        {
            Name = name, Mesh = st.Commit(), MaterialOverride = _mat,
            Position = new Vector3(rel.X, site.GroundY, rel.Y),
            Rotation = new Vector3(0, Mathf.Atan2(-site.TowardWater.X, -site.TowardWater.Y), 0),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
    }
}
