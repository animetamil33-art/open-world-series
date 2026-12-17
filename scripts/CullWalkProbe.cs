using Godot;

namespace OpenWorldSeries;

/// <summary>--owscullwalk: walk the spawn street the way he does in the recording, panning the view, and log every
/// piece whose visibility changes, so a distant building popping in and out can be named rather than guessed.</summary>
public partial class CullWalkProbe : Node
{
    public OpenWorldSeries.Main Game;
    private int _f;
    private Vector3 _start;
    private const float Metres = 70f;

    public override void _Process(double delta)
    {
        _f++;
        if (_f == 3)
        {
            Game.GameMinutes = 8 * 60 + 26;      // his recording's clock
            var p = Game.PlayerNode;
            _start = new Vector3(CityWorld.Spawn.X, 0f, CityWorld.Spawn.Z);
            p.Position = new Vector3(_start.X, p.GroundHeight(_start.X, _start.Z) + WorldSettings.EyeHeight, _start.Z);
            p.Yaw = 0f;
            p.Pitch = 0.05f;
        }
        if (_f > 3)
        {
            var p = Game.PlayerNode;
            float t = Mathf.Min(0.05f, (_f - 3) / 240f);
            float z = _start.Z - Metres * t;
            p.Position = new Vector3(_start.X, p.GroundHeight(_start.X, z) + WorldSettings.EyeHeight, z);
            p.Yaw = Mathf.Sin(t * Mathf.Pi * 2f) * 0.9f;   // pan left and right as he does
        }
        if (_f == 30 || _f == 34 || _f == 38)
        {
            string tag = _f == 30 ? "all" : _f == 34 ? "nostall" : "noauto";
            using var im = Game.GetViewport().GetTexture().GetImage();
            im.SavePng($"/downloads/yellow-{tag}.png");
            GD.Print($"OWSCULLWALK shot /downloads/yellow-{tag}.png");
        }
        if (_f == 32 || _f == 36)
        {
            var tiles = Game.FindChild("City", true, false) as CityTiles;
            int n = 0;
            if (tiles != null) foreach (var c in tiles.GetChildren()) if (c.Name.ToString().StartsWith("Stall")) n++;
            if (_f == 32) { if (tiles != null) tiles.HidePrefix = "Stall"; GD.Print($"OWSCULLWALK hideStall tiles={(tiles != null)} stallNodes={n}"); }
            if (_f == 36) { if (tiles != null) tiles.HidePrefix = null; GD.Print($"OWSCULLWALK restore"); }
        }
        if (_f == 40) { GetTree().Quit(); }
        if (_f == 250)
        {
            var tiles = Game.FindChild("City", true, false) as CityTiles;
            GD.Print($"OWSCULLWALK flips={tiles?.FlipLog} walked={Metres}m");
            GetTree().Quit();
        }
    }
}
