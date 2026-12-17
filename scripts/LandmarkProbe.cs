using Godot;

namespace OpenWorldSeries;

/// <summary>--owslandmark: stand where he would walk past the new buildings and frame them. Finds the models by node
/// name, so the frame is of where they actually are, not where I thought I put them.</summary>
public partial class LandmarkProbe : Node
{
    public OpenWorldSeries.Main Game;
    private int _f;
    private string _target = "Temple";

    private static readonly string[] Targets = { "Temple", "TeaShop", "PetrolBunk" };

    public override void _Process(double delta)
    {
        _f++;
        int k = _f / 24;
        if (k < Targets.Length) _target = Targets[k];
        if (_f % 24 == 4 && k < Targets.Length)
        {
            var node = Find(Game.GetTree().Root, _target) as Node3D;
            if (node == null) { GD.Print($"OWSLANDMARKPROBE no {_target}"); return; }
            var at = node.GlobalPosition;
            // stand in front of the model, a little to one side, so the frontage and the depth both read
            var fwd = node.GlobalTransform.Basis.Z.Normalized();
            var side = node.GlobalTransform.Basis.X.Normalized();
            float dist = _target == "TeaShop" ? 13f : _target == "PetrolBunk" ? 26f : 12f;
            float off = _target == "TeaShop" ? 4.5f : _target == "PetrolBunk" ? -11f : 14f;
            var cam = at + side * off + fwd * dist;
            float gy = Game.PlayerNode.GroundHeight(cam.X, cam.Z) + WorldSettings.EyeHeight;
            Game.PlayerNode.Position = new Vector3(cam.X, gy, cam.Z);
            Game.PlayerNode.Yaw = Mathf.Atan2(-(at.X - cam.X), -(at.Z - cam.Z));
            Game.PlayerNode.Pitch = _target == "Temple" ? 0.34f : _target == "PetrolBunk" ? 0.11f : 0.06f;
            GD.Print($"OWSLANDMARKPROBE {_target} at=({at.X:F1},{at.Y:F2},{at.Z:F1}) cam=({cam.X:F1},{gy:F2},{cam.Z:F1})");
        }
        if (_f % 24 == 16 && k < Targets.Length)
        {
            using var im = Game.GetViewport().GetTexture().GetImage();
            im.SavePng($"/downloads/landmark-{_target.ToLower()}.png");
            GD.Print($"OWSLANDMARKPROBE saved {_target}");
        }
        if (_f > 3 * 24 + 4) GetTree().Quit();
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
