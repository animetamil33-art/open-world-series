using Godot;

namespace OpenWorldSeries;

/// <summary>--owsjob &lt;tag&gt;: the three moments of one city job at his own 08:30, from a single run: the passenger
/// waiting at the kerb under the pickup marker, him driving with the passenger in the back, and the drop with the
/// passenger out of the auto and the payment on screen. The camera is placed by the probe, not by the driving rig, so
/// the back seat can actually be seen.</summary>
public partial class JobProbe : Node
{
    public OpenWorldSeries.Main Game;
    private int _f;
    private string _tag = "a";
    private CityCar _car;
    private CityJob _job;
    private Vector3 _pickup, _drop;
    private bool _follow;
    private float _side = 1.0f;

    public override void _Ready()
    {
        var args = OS.GetCmdlineUserArgs();
        for (int i = 0; i < args.Length - 1; i++)
            if (args[i] == "--owsjob") _tag = args[i + 1];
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
            if (people != null) people.Visible = false;
            _car = Game.GetNodeOrNull<CityCar>("CityCar");
            _job = Game.GetNodeOrNull<CityJob>("CityJob");
            if (_job == null || _car == null) { GD.Print("OWSJOB probe: no job or car"); GetTree().Quit(); return; }
        }
        if (_f >= 6 && _f < 12 && _job != null)
        {
            _pickup = _job.PickupPoint; _drop = _job.DropPoint;
            float cx = _pickup.X + 8f, cz = _pickup.Z - 6f;
            Look(cx, cz, 0f, new Vector3(_pickup.X, _pickup.Y + 1.4f, _pickup.Z));
        }
        if (_f == 12 && _job != null)
        {
            GD.Print($"OWSJOB probe pickup=({_pickup.X:F0},{_pickup.Z:F0}) drop=({_drop.X:F0},{_drop.Z:F0}) sep={_pickup.DistanceTo(_drop):F0}m");
            Save("pickup");
            _car.ProbeUseAuto();
            _car.Enter();
            _car.ProbePlace(_pickup, 180f);
            _follow = true;
        }
        if (_follow && _job != null) FollowCar(_side);
        if (_f == 22) { Save("aboard"); GD.Print($"OWSJOB state={_job.State}"); }
        if (_f == 23) _side = 3.4f;
        if (_f == 27) { Save("aboard2"); }
        if (_f == 23) _car.ProbePlace(_job.DropPoint, 180f);
        if (_f == 30) { Save("drop"); GD.Print($"OWSJOB state={_job.State} jobs={_job.JobsDone}"); }
        if (_f == 34) GetTree().Quit();
    }

    /// <summary>Stand off the auto's rear-left quarter, low enough to see into the back seat, and look at it.</summary>
    private void FollowCar(float side)
    {
        var at = _car.Position;
        float yaw = _car.Rotation.Y;
        var fwd = new Vector3(-Mathf.Sin(yaw), 0f, -Mathf.Cos(yaw));
        var right = new Vector3(Mathf.Cos(yaw), 0f, -Mathf.Sin(yaw));
        var cam = _side > 2f ? at + right * side + new Vector3(0f, 1.45f, 0f) - fwd * 0.6f
                             : at - fwd * 3.2f + right * side + new Vector3(0f, 1.75f, 0f);
        var p = Game.PlayerNode;
        p.Position = cam;
        p.Yaw = Mathf.Atan2(-(at.X - cam.X), -(at.Z - cam.Z));
        p.Pitch = _side > 2f ? -0.05f : -0.12f;
    }

    private void Look(float x, float z, float up, Vector3 at)
    {
        var p = Game.PlayerNode;
        p.Position = new Vector3(x, p.GroundHeight(x, z) + WorldSettings.EyeHeight + up, z);
        p.Yaw = Mathf.Atan2(-(at.X - x), -(at.Z - z));
        p.Pitch = -0.05f;
    }

    private void Save(string view)
    {
        using var im = Game.GetViewport().GetTexture().GetImage();
        string path = $"/downloads/job-{_tag}-{view}.png";
        im.SavePng(path);
        GD.Print($"OWSJOB shot {path}");
    }
}
