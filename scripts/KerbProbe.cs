using Godot;

namespace OpenWorldSeries;

/// <summary>--owskerb: read the top of the drawn street mesh at a point and the height the walk code returns
/// there, and print both, so the kerb step is measured off the geometry rather than asserted.</summary>
public partial class KerbProbe : Node
{
    public OpenWorldSeries.Main Game;
    private int _f;
    private Vector3[] _verts;
    private int[] _idx;

    public override void _Process(double delta)
    {
        _f++;
        if (_f == 12)
        {
            var surf = Find(Game.GetTree().Root, "StreetSurface") as MeshInstance3D;
            if (surf == null) { GD.Print("OWSKERB no StreetSurface node"); GetTree().Quit(); return; }
            var arrays = surf.Mesh.SurfaceGetArrays(0);
            _verts = (Vector3[])arrays[(int)Mesh.ArrayType.Vertex];
            _idx = (int[])arrays[(int)Mesh.ArrayType.Index];
            GD.Print($"OWSKERB mesh verts={_verts.Length} tris={_idx.Length / 3}");
            Measure(5.75f, 100f, "pavement middle");
            Measure(4.9f, 100f, "kerb line");
            Measure(0f, 100f, "carriageway centre");
            Measure(9.0f, 100f, "grass verge");
            float wy = Game.PlayerNode.GroundHeight(5.75f, 100f);
            Game.PlayerNode.Position = new Vector3(5.75f, wy + WorldSettings.EyeHeight + 0.6f, 100f);
            Game.PlayerNode.Yaw = Mathf.Pi;
            Game.PlayerNode.Pitch = -0.22f;
            GD.Print($"OWSKERB standTarget={wy + WorldSettings.EyeHeight:F3}");
        }
        if (_f == 40)
        {
            GD.Print($"OWSKERB settled playerY={Game.PlayerNode.Position.Y:F3} feet={Game.PlayerNode.Position.Y - WorldSettings.EyeHeight:F3}");
            using var im = Game.GetViewport().GetTexture().GetImage();
            im.SavePng("/downloads/map2-kerb.png");
            GD.Print("OWSKERB saved kerb");
        }
        if (_f == 46) GetTree().Quit();
    }

    private void Measure(float x, float z, string label)
    {
        float top = float.NaN;
        int hits = 0;
        for (int i = 0; i + 2 < _idx.Length; i += 3)
        {
            Vector3 a = _verts[_idx[i]], b = _verts[_idx[i + 1]], c = _verts[_idx[i + 2]];
            float d = (b.Z - c.Z) * (a.X - c.X) + (c.X - b.X) * (a.Z - c.Z);
            if (Mathf.Abs(d) < 1e-6f) continue;
            float l1 = ((b.Z - c.Z) * (x - c.X) + (c.X - b.X) * (z - c.Z)) / d;
            float l2 = ((c.Z - a.Z) * (x - c.X) + (a.X - c.X) * (z - c.Z)) / d;
            float l3 = 1f - l1 - l2;
            if (l1 < -0.0001f || l2 < -0.0001f || l3 < -0.0001f) continue;
            float y = l1 * a.Y + l2 * b.Y + l3 * c.Y;
            if (float.IsNaN(top) || y > top) top = y;
            hits++;
        }
        float terrain = MapImport.HeightAt(x, z);
        float walk = Game.PlayerNode.GroundHeight(x, z);
        string t = float.IsNaN(top) ? "-" : top.ToString("F3");
        string above = float.IsNaN(top) ? "-" : (top - terrain).ToString("F3");
        string diff = float.IsNaN(top) ? "-" : (walk - top).ToString("F3");
        GD.Print($"OWSKERB {label} at=({x:F2},{z:F2}) tris={hits} meshTop={t} terrain={terrain:F3} walk={walk:F3} meshAboveTerrain={above} walkMinusMesh={diff}");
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
