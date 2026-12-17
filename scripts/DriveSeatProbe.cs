using Godot;

namespace OpenWorldSeries;

/// <summary>--owsdriveseat: walk up to the auto, get in, drive it, and take two frames at 11:45, one from the
/// driving camera and one from outside the auto, so his seat can be judged rather than assumed.</summary>
public partial class DriveSeatProbe : Node
{
    public OpenWorldSeries.Main Game;
    private int _f;
    private CityCar _car;
    private Camera3D _cam;

    private void Render(string tag, float dist, int atlas)
    {
        GD.Print($"OWSDRIVESEAT render {tag} shadowDist={dist:F0} atlas={atlas} " +
                 $"drawCalls={Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame)} " +
                 $"objects={Performance.GetMonitor(Performance.Monitor.RenderTotalObjectsInFrame)} " +
                 $"prims={Performance.GetMonitor(Performance.Monitor.RenderTotalPrimitivesInFrame)} " +
                 $"videoMem={Performance.GetMonitor(Performance.Monitor.RenderVideoMemUsed) / 1048576f:F0}MB");
    }

    public override void _Process(double delta)
    {
        _f++;
        if (_f == 3)
        {
            Game.GameMinutes = 11 * 60 + 45;
            _car = Game.GetNodeOrNull<CityCar>("CityCar");
            if (_car == null) { GD.Print("OWSDRIVESEAT no car"); GetTree().Quit(); return; }
            _car.Autodrive = true;
            _car.Restore(0f, 190f, 180f);          // on the north-south street, facing up it
            var p = Game.PlayerNode;
            p.Position = new Vector3(2.5f, p.GroundHeight(2.5f, 190f) + WorldSettings.EyeHeight, 190f);
        }
        if (_f == 5)
        {
            _car.Enter();
            var sp = _car.GetNodeOrNull<Node3D>("Body/SeatedPlayer");
            GD.Print($"OWSDRIVESEAT entered driving={_car.Driving} auto={_car.IsAuto} seated={(sp != null)} " +
                     $"seatedAt={(sp != null ? sp.GlobalPosition.ToString() : "none")} carAt={_car.Position}");
        }
        if (_f == 12)
        {
            using var im = Game.GetViewport().GetTexture().GetImage();
            im.SavePng("/downloads/drive-seat-view.png");
            GD.Print($"OWSDRIVESEAT shot /downloads/drive-seat-view.png speed={_car.Speed:F1}");
            Render("chase", 90f, 4096);
        }
        if (_f == 17)
        {
            using var im = Game.GetViewport().GetTexture().GetImage();
            im.SavePng("/downloads/shadow-after-view.png");
            Render("side", 90f, 4096);
        }
        if (_f >= 14 && _f <= 19)
        {
            if (_cam == null)
            {
                _cam = new Camera3D { Name = "ProbeCam", Fov = 50f };
                Game.AddChild(_cam);
            }
            float yaw = Mathf.DegToRad(_car.CarYaw);
            var fwd = new Vector3(-Mathf.Sin(yaw), 0f, -Mathf.Cos(yaw));
            var right = new Vector3(fwd.Z, 0f, -fwd.X);
            var at = new Vector3(_car.CarX, _car.Position.Y, _car.CarZ);
            // front three-quarter, kept on the auto as it drives, so his seat and his hands on the bars are in frame
            _cam.GlobalPosition = at + right * 2.6f + fwd * 0.4f + new Vector3(0f, 1.35f, 0f);
            _cam.LookAt(at + fwd * 0.3f + new Vector3(0f, 0.95f, 0f));
            _cam.MakeCurrent();
        }
        if (_f == 19)
        {
            using var im = Game.GetViewport().GetTexture().GetImage();
            im.SavePng("/downloads/drive-seat-outside.png");
            GD.Print($"OWSDRIVESEAT shot /downloads/drive-seat-outside.png speed={_car.Speed:F1}");
        }
        if (_f == 23) GetTree().Quit();
    }
}
