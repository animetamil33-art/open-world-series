using Godot;

namespace OpenWorldSeries;

/// <summary>--owsflicker: hold the clock, stand still, look up at the sky, and take a run of frames a fixed
/// interval apart so two frames can be diffed and the pixels that change found. Clouds are frozen by default,
/// so anything that still changes is a real flicker rather than drifting cloud.</summary>
public partial class FlickerProbe : Node
{
    public OpenWorldSeries.Main Game;
    public bool MoveClouds;
    public bool Up;
    public bool RunClock;
    public int AtMinute = 11 * 60 + 45;
    private int _f;
    private double _t;
    private int _shot;
    private const int Shots = 12;

    public override void _Process(double delta)
    {
        _f++;
        // the clock is held every frame: nothing in the sky should be time-dependent between shots
        if (!RunClock) Game.GameMinutes = AtMinute;
        if (_f == 4)
        {
            var clouds = Game.GetNodeOrNull<AnimeClouds>("AnimeClouds");
            if (clouds != null) clouds.Frozen = !MoveClouds;
            // traffic and people move every frame, and a moving vehicle would dominate any diff
            // traffic and people stay: a moving vehicle is what the diff must show if it is the thing blinking
            var people = Game.GetNodeOrNull<Node3D>("CityPeople");
            if (people != null) people.Visible = false;
            if (Up) { var tr = Game.GetNodeOrNull<Node3D>("CityTraffic"); if (tr != null) tr.Visible = false; }
            var p = Game.PlayerNode;
            var at = new Vector3(CityWorld.Spawn.X, 0f, CityWorld.Spawn.Z);
            p.Position = new Vector3(at.X, Game.PlayerNode.GroundHeight(at.X, at.Z) + WorldSettings.EyeHeight, at.Z);
            p.Yaw = 0f;
            p.Pitch = Up ? 1.10f : 0.30f;                      // up at the sky, buildings only at the edges
            var tiles = Game.FindChild("City", true, false) as CityTiles;
            if (tiles != null) GD.Print("OWSFLICKER " + tiles.AtRiskPieces(Game.PlayerNode.Position, 40f));
            GD.Print($"OWSFLICKER stand=({p.Position.X:F1},{p.Position.Y:F2},{p.Position.Z:F1}) cloudsFrozen={!MoveClouds} clock={(RunClock ? "running" : "held")} minute={Game.GameMinutes}");
        }
        if (_f > 8 && _shot < Shots)
        {
            _t += delta;
            if (_t >= 0.25)
            {
                _t = 0;
                using var im = Game.GetViewport().GetTexture().GetImage();
                im.SavePng($"/downloads/{(Up ? "sky" : "flicker")}-{_shot:00}.png");
                _shot++;
            }
        }
        if (_shot >= Shots)
        {
            var traffic = Game.GetNodeOrNull<CityTraffic>("CityTraffic");
            GD.Print($"OWSFLICKER saved={_shot} offRoadHeld={traffic?.OffRoadHeld} blinkChanges={traffic?.BlinkFixes}");
            GetTree().Quit();
        }
    }
}
