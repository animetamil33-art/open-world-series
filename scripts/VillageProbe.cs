using Godot;

namespace OpenWorldSeries;

/// <summary>--owsvillage: stand in the village lane and look down it at the shrine, the way he would walk in.</summary>
public partial class VillageProbe : Node
{
    public OpenWorldSeries.Main Game;
    private int _f;

    public override void _Process(double delta)
    {
        _f++;
        if (_f == 20)
        {
            var node = Find(Game.GetTree().Root, "Village") as Node3D;
            if (node == null) { GD.Print("OWSPROBE no Village"); GetTree().Quit(); return; }
            var at = node.GlobalPosition;
            var basis = node.GlobalTransform.Basis;
            var fwd = basis.Z.Normalized();          // the lane runs along local +Z, the shrine is at local -Z
            var cam = at + fwd * 24f;
            var target = at - fwd * 20f;
            float gy = Game.PlayerNode.GroundHeight(cam.X, cam.Z) + WorldSettings.EyeHeight;
            Game.PlayerNode.Position = new Vector3(cam.X, gy, cam.Z);
            Game.PlayerNode.Yaw = Mathf.Atan2(-(target.X - cam.X), -(target.Z - cam.Z));
            Game.PlayerNode.Pitch = 0.02f;
            GD.Print($"OWSPROBE village at=({at.X:F1},{at.Y:F2},{at.Z:F1}) cam=({cam.X:F1},{gy:F2},{cam.Z:F1})");
        }
        if (_f == 42)
        {
            using var im = Game.GetViewport().GetTexture().GetImage();
            im.SavePng("/downloads/village-lane.png");
            GD.Print("OWSPROBE saved village-lane");
        }
        if (_f > 46) GetTree().Quit();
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
