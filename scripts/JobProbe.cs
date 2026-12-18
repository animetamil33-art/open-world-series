using Godot;

namespace OpenWorldSeries;

/// <summary>--owsjob &lt;tag&gt;: the three moments of one city job at his own 08:30, from a single run. The pickup is shot
/// from the pavement the passenger is standing on, the ride from the camera he actually drives behind, and the drop
/// from the pavement so the passenger getting out is in frame.</summary>
public partial class JobProbe : Node
{
    public OpenWorldSeries.Main Game;
    private int _f;
    private string _tag = "a";
    private CityCar _car;
    private CityJob _job;
    private int _mode;            // 0 fixed camera, 1 let the driving rig own the camera
    private Vector3 _cam, _aim;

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
        if (_f >= 6 && _f < 14 && _job != null)
        {
            // stand on the pavement, a few metres along it from the passenger, so he is seen waiting on the kerb
            var dir = _job.PickupDir;
            var perp = new Vector3(-dir.Z, 0f, dir.X);
            _cam = _job.PickupKerb + dir * 3.6f - perp * 0.6f;
            _aim = _job.PickupKerb + new Vector3(0f, 1.1f, 0f);
            Place(_cam, _aim);
        }
        if (_f == 14 && _job != null)
        {
            GD.Print($"OWSJOB probe pickup=({_job.PickupPoint.X:F0},{_job.PickupPoint.Z:F0}) kerb=({_job.PickupKerb.X:F0},{_job.PickupKerb.Z:F0}) " +
                     $"drop=({_job.DropPoint.X:F0},{_job.DropPoint.Z:F0}) sep={_job.PickupPoint.DistanceTo(_job.DropPoint):F0}m");
            Save("pickup");
            _car.Enter();
            _car.ProbePlace(_job.PickupPoint, 0f);
            _mode = 1;      // the driving camera takes over from here
        }
        if (_f == 22)
        {
            Save("aboard");
            var bp = _car.GetNodeOrNull<Node3D>("Body/BackPassenger");
            var body = _car.GetNodeOrNull<Node3D>("Body");
            GD.Print($"OWSJOB state={_job.State} cam=({Game.PlayerNode.Position.X:F1},{Game.PlayerNode.Position.Z:F1}) " +
                     $"body={(body != null)} back={(bp != null)} backVis={(bp != null && bp.Visible)} " +
                     $"backAt={(bp != null ? bp.GlobalPosition.ToString() : "none")} carAt={_car.Position}");
        }
        if (_f == 24)
        {
            // a second look at the same moment from the side the cab is open on, so the passenger riding in the back
            // is in frame: from directly behind, the auto's own backrest and rear body hide everybody inside it
            var at = _car.Position;
            float yaw = _car.Rotation.Y;
            var fwd = new Vector3(-Mathf.Sin(yaw), 0f, -Mathf.Cos(yaw));
            var right = new Vector3(Mathf.Cos(yaw), 0f, -Mathf.Sin(yaw));
            _cam = at + right * 3.6f - fwd * 0.4f;
            _aim = at + new Vector3(0f, 1.0f, 0f);
            _mode = 0;
        }
        if (_f >= 24 && _f < 28) Place(_cam, _aim);
        if (_f == 28) { Save("aboard2"); _mode = 1; }
        if (_f == 29)
        {
            _car.ProbePlace(_job.DropPoint, 0f);
            _mode = 0;
            var dir = _job.DropDir;
            var perp = new Vector3(-dir.Z, 0f, dir.X);
            _cam = _job.DropKerb + dir * 4.5f + perp * 3.4f;
            _aim = (_job.DropKerb + _job.DropPoint) * 0.5f + new Vector3(0f, 0.9f, 0f);
        }
        if (_f == 30 && _job != null)
        {
            Save("drop");
            GD.Print($"OWSJOB state={_job.State} jobs={_job.JobsDone} dropKerb={_job.DropKerb}");
        }
        if (_f == 34) GetTree().Quit();
    }

    private void Place(Vector3 cam, Vector3 aim)
    {
        var p = Game.PlayerNode;
        p.Position = new Vector3(cam.X, p.GroundHeight(cam.X, cam.Z) + WorldSettings.EyeHeight, cam.Z);
        p.Yaw = Mathf.Atan2(-(aim.X - cam.X), -(aim.Z - cam.Z));
        p.Pitch = -0.08f;
    }

    private void Save(string view)
    {
        using var im = Game.GetViewport().GetTexture().GetImage();
        string path = $"/downloads/job-{_tag}-{view}.png";
        im.SavePng(path);
        GD.Print($"OWSJOB shot {path}");
    }
}
