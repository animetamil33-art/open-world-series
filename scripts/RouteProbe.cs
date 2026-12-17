using Godot;
using System.Collections.Generic;

namespace OpenWorldSeries;

/// <summary>--owsroute: walk the route a player actually takes - carriageway, kerb, pavement, apron, shopfront
/// approach - and print the drawn surface height against the walk height at every step, plus the step between
/// them, so a new lip anywhere on that route shows up as a number instead of as a surprise on his phone.</summary>
public partial class RouteProbe : Node
{
    public OpenWorldSeries.Main Game;
    private int _f;
    private readonly List<Vector3> _v = new();
    private readonly List<int> _i = new();
    private Vector3 _from, _to;

    public override void _Process(double delta)
    {
        _f++;
        if (_f == 20)
        {
            foreach (var name in new[] { "StreetSurface", "FrontagePaving" })
            {
                if (Find(Game.GetTree().Root, name) is not MeshInstance3D mi || mi.Mesh == null) continue;
                for (int surf = 0; surf < mi.Mesh.GetSurfaceCount(); surf++)
                {
                    var a = mi.Mesh.SurfaceGetArrays(surf);
                    var vs = a[(int)Mesh.ArrayType.Vertex].AsVector3Array();
                    var idx = a[(int)Mesh.ArrayType.Index].AsInt32Array();
                    int b = _v.Count;
                    _v.AddRange(vs);
                    for (int k = 0; k < idx.Length; k++) _i.Add(b + idx[k]);
                }
            }
            GD.Print($"OWSROUTE meshVerts={_v.Count} meshTris={_i.Count / 3} aprons={StreetBuilder.Aprons.Count}");
            if (StreetBuilder.Aprons.Count == 0) { GetTree().Quit(); return; }

            // the apron nearest the spawn, then the street it belongs to
            var p = Game.PlayerNode.Position;
            (float x0, float x1, float z0, float z1) best = default;
            float bestD = float.MaxValue;
            foreach (var a in StreetBuilder.Aprons)
            {
                float ax = (a.x0 + a.x1) * 0.5f, az = (a.z0 + a.z1) * 0.5f;
                float d = new Vector2(ax - p.X, az - p.Z).LengthSquared();
                if (d < bestD) { bestD = d; best = a; }
            }
            bool nsStreet = (best.z1 - best.z0) > (best.x1 - best.x0);
            GD.Print($"OWSROUTE apron=({best.x0:F1},{best.x1:F1},{best.z0:F1},{best.z1:F1}) ns={nsStreet}");

            if (nsStreet)
            {
                float z = (best.z0 + best.z1) * 0.5f;
                float line = StreetNearest(Mathf.Abs(best.x0 - StreetNearest(best.x0)) < Mathf.Abs(best.x1 - StreetNearest(best.x1)) ? best.x0 : best.x1);
                bool nearIsX0 = Mathf.Abs(best.x0 - line) < Mathf.Abs(best.x1 - line);
                float far = nearIsX0 ? best.x1 : best.x0;
                float side2 = Mathf.Sign(far - line);
                // from the middle of the carriageway, out across the kerb, the pavement and the apron to the shopfront
                _from = new Vector3(line, 0f, z);
                _to = new Vector3(far + side2 * 0.3f, 0f, z);
            }
            else
            {
                float x = (best.x0 + best.x1) * 0.5f;
                float line = StreetNearestZ(Mathf.Abs(best.z0 - StreetNearestZ(best.z0)) < Mathf.Abs(best.z1 - StreetNearestZ(best.z1)) ? best.z0 : best.z1);
                bool nearIsZ0 = Mathf.Abs(best.z0 - line) < Mathf.Abs(best.z1 - line);
                float far = nearIsZ0 ? best.z1 : best.z0;
                float side2 = Mathf.Sign(far - line);
                _from = new Vector3(x, 0f, line);
                _to = new Vector3(x, 0f, far + side2 * 0.3f);
            }
            GD.Print($"OWSROUTE from=({_from.X:F1},{_from.Z:F1}) to=({_to.X:F1},{_to.Z:F1})");

            float prev = float.NaN;
            int n = Mathf.Max(2, Mathf.RoundToInt(_from.DistanceTo(_to) / 0.5f));
            for (int k = 0; k <= n; k++)
            {
                var q = _from.Lerp(_to, (float)k / n);
                float mesh = MeshTop(q.X, q.Z);
                float walk = Game.PlayerNode.GroundHeight(q.X, q.Z);
                float step = float.IsNaN(prev) ? 0f : walk - prev;
                if (float.IsNaN(prev) || Mathf.Abs(step) > 0.01f || k % 8 == 0)
                    GD.Print($"OWSROUTE at=({q.X:F1},{q.Z:F1}) mesh={mesh:F3} walk={walk:F3} step={(float.IsNaN(prev) ? 0f : step):F3}");
                prev = walk;
            }
            // stand him at the shopfront approach and frame it
            // stand back on the pavement and look at the shopfront, so the frame shows pavement, apron and wall
            var stand = _from.Lerp(_to, 0.42f);
            float gy = Game.PlayerNode.GroundHeight(stand.X, stand.Z) + WorldSettings.EyeHeight;
            Game.PlayerNode.Position = new Vector3(stand.X, gy, stand.Z);
            var dir = (_to - _from).Normalized();
            Game.PlayerNode.Yaw = Mathf.Atan2(-dir.X, -dir.Z);
            Game.PlayerNode.Pitch = -0.06f;
            GD.Print($"OWSROUTE stand=({stand.X:F1},{gy:F2},{stand.Z:F1})");
        }
        if (_f == 60)
        {
            using var im = Game.GetViewport().GetTexture().GetImage();
            im.SavePng("/downloads/shopfront-paving.png");
            GD.Print("OWSROUTE saved shopfront-paving");
        }
        if (_f == 66) GetTree().Quit();
    }

    private static float StreetNearest(float x)
    {
        float best = StreetBuilder.NsX[0];
        foreach (var sx in StreetBuilder.NsX) if (Mathf.Abs(x - sx) < Mathf.Abs(x - best)) best = sx;
        return best;
    }

    private static float StreetNearestZ(float z)
    {
        float best = StreetBuilder.EwZ[0];
        foreach (var sz in StreetBuilder.EwZ) if (Mathf.Abs(z - sz) < Mathf.Abs(z - best)) best = sz;
        return best;
    }

    private float MeshTop(float x, float z)
    {
        float top = float.NaN;
        for (int t = 0; t + 2 < _i.Count; t += 3)
        {
            Vector3 a = _v[_i[t]], b = _v[_i[t + 1]], c = _v[_i[t + 2]];
            float d = (b.Z - c.Z) * (a.X - c.X) + (c.X - b.X) * (a.Z - c.Z);
            if (Mathf.Abs(d) < 1e-6f) continue;
            float l1 = ((b.Z - c.Z) * (x - c.X) + (c.X - b.X) * (z - c.Z)) / d;
            float l2 = ((c.Z - a.Z) * (x - c.X) + (a.X - c.X) * (z - c.Z)) / d;
            float l3 = 1f - l1 - l2;
            if (l1 < -0.0001f || l2 < -0.0001f || l3 < -0.0001f) continue;
            float y = l1 * a.Y + l2 * b.Y + l3 * c.Y;
            if (float.IsNaN(top) || y > top) top = y;
        }
        return top;
    }

    private static Node Find(Node n, string name)
    {
        if (n.Name == name) return n;
        foreach (var c in n.GetChildren())
        {
            var r = Find(c, name);
            if (r != null) return r;
        }
        return null;
    }
}
