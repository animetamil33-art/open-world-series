using Godot;

namespace OpenWorldSeries;

/// <summary>--owsvillage: stand in the village lane and look down it at the shrine, the way he would walk in.</summary>
public partial class VillageProbe : Node
{
    public OpenWorldSeries.Main Game;
    private int _f;
    public string Target = "Village_West";
    public string File = "village-lane";
    /// <summary>look out to sea instead of at the shrine: stand at the inland end and look down the lane to the water</summary>
    public bool Sea;

    public override void _Process(double delta)
    {
        _f++;
        if (_f == 18)
        {
            // midday, so the frame is not shot in the long shadow of a six-thirty sun
            Game.GameMinutes = 11 * 60 + 45;
        }
        if (_f == 20)
        {
            var node = Find(Game.GetTree().Root, Target) as Node3D;
            if (node == null) { GD.Print("OWSPROBE no Village"); GetTree().Quit(); return; }
            var at = node.GlobalPosition;
            var basis = node.GlobalTransform.Basis;
            var fwd = basis.Z.Normalized();          // the lane runs along local +Z, the shrine is at local -Z
            // stand back down the lane so the lane, the houses both sides and the shrine fill the frame
            var right = basis.X.Normalized();
            float shore = VillageBuilder.LastShoreZ;
            // stand on the sand, low, with a boat and the jetty in the left third and the sea behind them
            var cam = Sea && shore > 0f ? at + fwd * (shore - 17f) - right * 9f : at + fwd * 30f;
            var target = Sea && shore > 0f ? at + fwd * (shore + 9f) + right * 9f : at - fwd * 18f;
            float gy = Game.PlayerNode.GroundHeight(cam.X, cam.Z) + WorldSettings.EyeHeight;
            Game.PlayerNode.Position = new Vector3(cam.X, gy, cam.Z);
            Game.PlayerNode.Yaw = Mathf.Atan2(-(target.X - cam.X), -(target.Z - cam.Z));
            Game.PlayerNode.Pitch = 0.02f;
            GD.Print($"OWSPROBE village at=({at.X:F1},{at.Y:F2},{at.Z:F1}) cam=({cam.X:F1},{gy:F2},{cam.Z:F1})");
        }
        if (_f == 42)
        {
            using var im = Game.GetViewport().GetTexture().GetImage();
            im.SavePng($"/downloads/{File}.png");
            GD.Print($"OWSPROBE saved {File}");
        }
        if (_f == 58)
        {
            // close on the nearest cow, so the rebuilt animal can be checked rather than assumed
            var cow = Find(Game.GetTree().Root, "Cow") as Node3D;
            if (cow != null)
            {
                var at = cow.GlobalPosition;
                var cam = at + new Vector3(3.2f, 0f, 4.2f);
                float gy = Game.PlayerNode.GroundHeight(cam.X, cam.Z) + WorldSettings.EyeHeight;
                Game.PlayerNode.Position = new Vector3(cam.X, gy, cam.Z);
                Game.PlayerNode.Yaw = Mathf.Atan2(-(at.X - cam.X), -(at.Z - cam.Z));
                Game.PlayerNode.Pitch = -0.10f;
                GD.Print($"OWSPROBE cow at=({at.X:F1},{at.Y:F2},{at.Z:F1})");
            }
        }
        if (_f == 74)
        {
            using var im = Game.GetViewport().GetTexture().GetImage();
            im.SavePng("/downloads/village-cow.png");
            GD.Print("OWSPROBE saved village-cow");
        }
        if (_f > 78) GetTree().Quit();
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
