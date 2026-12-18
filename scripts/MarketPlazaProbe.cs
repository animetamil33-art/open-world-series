using Godot;

namespace OpenWorldSeries;

/// <summary>--owsplaza &lt;tag&gt;: two fixed frames of the market district at his own 08:30, one from the street he
/// spawns on and one looking down over the stall blocks, so the ground under the stalls can be compared before and
/// after a change with the camera in exactly the same place both times.</summary>
public partial class MarketPlazaProbe : Node
{
    public OpenWorldSeries.Main Game;
    private int _f;
    private int _shot;
    private string _tag = "before";
    private float _x, _z = 236f, _pitch = 0.06f, _up;

    public override void _Ready()
    {
        var args = OS.GetCmdlineUserArgs();
        for (int i = 0; i < args.Length - 1; i++)
            if (args[i] == "--owsplaza") _tag = args[i + 1];
    }

    public override void _Process(double delta)
    {
        _f++;
        Game.GameMinutes = 8 * 60 + 30;
        if (_f == 3)
        {
            var clouds = Game.GetNodeOrNull<AnimeClouds>("AnimeClouds");
            if (clouds != null) clouds.Frozen = true;
            var people = Game.GetNodeOrNull<Node3D>("CityPeople");
            if (people != null) people.Visible = false;      // a walking vendor would move between the two runs
            var traffic = Game.GetNodeOrNull<Node3D>("CityTraffic");
            if (traffic != null) traffic.Visible = false;
            GD.Print($"OWSPLAZA tag={_tag} street at z={_z:F0} minute={Game.GameMinutes}");
        }
        if (_f == 3 && _tag == "probe") ProbeGround();
        if (_f >= 3) Stand();
        if (_f > 8 && _shot == 0)
        {
            Save("street");
            _shot = 1;
            _z = 210f; _pitch = -0.50f; _up = 26f;
            GD.Print($"OWSPLAZA tag={_tag} over at z={_z:F0} up={_up:F0}");
        }
        if (_f > 16 && _shot == 1)
        {
            Save("over");
            _shot = 2;
        }
        if (_shot >= 2) { GD.Print($"OWSPLAZA saved=2 tag={_tag}"); GetTree().Quit(); }
    }
    /// <summary>How far the map's own ground sits above the baked height field across the whole market district: the
    /// paving has to clear the surface that is drawn, not the field the walk code reads.</summary>
    private void ProbeGround()
    {
        var tiles = Game.FindChild("City", true, false) as CityTiles;
        if (tiles == null) { GD.Print("OWSPROBE no CityTiles"); return; }
        var meshes = new System.Collections.Generic.List<(MeshInstance3D mi, Transform3D xf)>();
        foreach (var node in tiles.GetChildren())
            if (node is MeshInstance3D mi && mi.Mesh != null && mi.Name.ToString() != "MarketPlaza")
                meshes.Add((mi, mi.GlobalTransform));

        float lo = 99f, hi = -99f, sum = 0f; int n = 0, none = 0;
        for (float x = -105f; x <= 105f; x += 15f)
        {
            for (float z = 145f; z <= 360f; z += 15f)
            {
                if (Mathf.Abs(x) < 8f) continue;                       // the street corridor
                float top = float.MinValue;
                foreach (var (mi, xf) in meshes)
                {
                    for (int sfc = 0; sfc < mi.Mesh.GetSurfaceCount(); sfc++)
                    {
                        var arr = mi.Mesh.SurfaceGetArrays(sfc);
                        if (arr[(int)Mesh.ArrayType.Vertex].AsVector3Array() is not Vector3[] vs) continue;
                        var idx = arr[(int)Mesh.ArrayType.Index].AsInt32Array();
                        int count = idx.Length > 0 ? idx.Length : vs.Length;
                        for (int t = 0; t + 2 < count; t += 3)
                        {
                            var a = xf * vs[idx.Length > 0 ? idx[t] : t];
                            var b = xf * vs[idx.Length > 0 ? idx[t + 1] : t + 1];
                            var c = xf * vs[idx.Length > 0 ? idx[t + 2] : t + 2];
                            float d = (b.Z - c.Z) * (a.X - c.X) + (c.X - b.X) * (a.Z - c.Z);
                            if (Mathf.Abs(d) < 1e-6f) continue;
                            float l1 = ((b.Z - c.Z) * (x - c.X) + (c.X - b.X) * (z - c.Z)) / d;
                            float l2 = ((c.Z - a.Z) * (x - c.X) + (a.X - c.X) * (z - c.Z)) / d;
                            float l3 = 1f - l1 - l2;
                            if (l1 < 0f || l2 < 0f || l3 < 0f) continue;
                            float y = l1 * a.Y + l2 * b.Y + l3 * c.Y;
                            if (y > top) top = y;
                        }
                    }
                }
                if (top == float.MinValue) { none++; continue; }
                float off = top - MapImport.HeightAt(x, z);
                lo = Mathf.Min(lo, off); hi = Mathf.Max(hi, off); sum += off; n++;
            }
        }
        GD.Print($"OWSPROBE mapGround over market: n={n} none={none} min={lo:F2} max={hi:F2} mean={(n > 0 ? sum / n : 0f):F2}");
    }


    /// <summary>Put him there, facing -z, and hold him there: the player node falls under gravity, so the position is
    /// set every frame and the camera sits exactly where the run started.</summary>
    private void Stand()
    {
        var p = Game.PlayerNode;
        p.Position = new Vector3(_x, p.GroundHeight(_x, _z) + WorldSettings.EyeHeight + _up, _z);
        p.Yaw = 0f;
        p.Pitch = _pitch;
    }

    private void Save(string view)
    {
        using var im = Game.GetViewport().GetTexture().GetImage();
        string path = $"/downloads/plaza-{_tag}-{view}.png";
        im.SavePng(path);
        GD.Print($"OWSPLAZA shot {path}");
    }
}
