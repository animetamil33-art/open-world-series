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
    private int _dropT;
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
        if (_f == 8 && _job != null && _car != null)
        {
            // park the auto at the pickup before the frame, so the pickup shows the passenger waiting and the
            // vehicle he will get into, which is the moment the job actually is
            _car.ProbePlace(Kerbside(_job.PickupPoint, _job.PickupKerb), Yaw(_job.PickupDir));
            _car.ProbeHideUi();
        }
        if (_f >= 9 && _f < 13 && _job != null)
        {
            // stand on the pavement a few metres along it from the passenger, back enough to hold the auto too
            var dir = _job.PickupDir;
            var perp = new Vector3(-dir.Z, 0f, dir.X);
            _cam = _job.PickupKerb + dir * 5.2f + perp * 1.9f;
            _aim = (_job.PickupKerb + _job.PickupPoint) * 0.5f + new Vector3(0f, 1.0f, 0f);
            Place(_cam, _aim);
        }
        if (_f == 13 && _job != null)
        {
            GD.Print($"OWSJOB probe pickup=({_job.PickupPoint.X:F0},{_job.PickupPoint.Z:F0}) kerb=({_job.PickupKerb.X:F0},{_job.PickupKerb.Z:F0}) " +
                     $"drop=({_job.DropPoint.X:F0},{_job.DropPoint.Z:F0}) sep={_job.PickupPoint.DistanceTo(_job.DropPoint):F0}m");
            Save("pickup");
            _car.Enter();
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
            _cam = at + right * 4.2f - fwd * 0.6f;
            _aim = at + new Vector3(0f, 1.0f, 0f);
            _mode = 0;
        }
        if (_f >= 24 && _f < 28) Place(_cam, _aim);
        if (_f == 28) { Save("aboard2"); _mode = 1; }
        if (_f == 34)
        {
            // drive him to the drop and then let the job's own arrival rule fire: the frame is shot after the
            // objective line and the payment have actually changed, not one frame after the teleport
            _car.ProbePlace(Kerbside(_job.DropPoint, _job.DropKerb), Yaw(_job.DropDir));
        }
        if (_f >= 40 && _job.State == 2 && _mode == 1)
        {
            _mode = 0;
            var dir = _job.DropDir;
            var perp = new Vector3(-dir.Z, 0f, dir.X);
            _cam = _job.DropKerb + dir * 6.0f + perp * 1.2f;
            _aim = (_job.DropKerb + _job.DropPoint) * 0.5f + new Vector3(0f, 0.9f, 0f);
        }
        if (_mode == 0 && _f > 40) Place(_cam, _aim);
        if (_job != null && _job.State == 2 && _dropT == 0) _dropT = _f;
        if (_dropT > 0 && _f == _dropT + 14)
        {
            Save("drop");
            GD.Print($"OWSJOB state={_job.State} jobs={_job.JobsDone} dropKerb={_job.DropKerb}");
        }
        if (_dropT > 0 && _f >= _dropT + 20) GetTree().Quit();
        if (_f > 400) GetTree().Quit();
    }

    /// <summary>The lane beside the kerb, where a vehicle actually stops for a passenger, not the centre line.</summary>
    private static Vector3 Kerbside(Vector3 road, Vector3 kerb)
    {
        var toKerb = new Vector3(kerb.X - road.X, 0f, kerb.Z - road.Z);
        if (toKerb.LengthSquared() < 1e-4f) return road;
        toKerb = toKerb.Normalized();
        return road + toKerb * (StreetBuilder.RoadHalf - 0.9f);
    }

    private static float Yaw(Vector3 dir) => Mathf.RadToDeg(Mathf.Atan2(-dir.X, -dir.Z));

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
