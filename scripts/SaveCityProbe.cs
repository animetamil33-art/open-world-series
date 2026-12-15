using Godot;
using System;

namespace OpenWorldSeries;

/// <summary>--owssavecheck: does SAVE work in his city world, and does loading put him back where he stood?</summary>
public partial class SaveCityProbe : Node
{
    public OpenWorldSeries.Main Game;
    private int _f;
    private Vector3 _saved;
    private float _savedYaw, _savedPitch;
    private bool _did;

    public override void _Process(double delta)
    {
        _f++;
        var p = Game.PlayerNode;
        if (_f == 40)
        {
            GD.Print($"OWSSAVE path='{Game.CurrentSavePath}' city={CityWorld.Active} mapActive={MapImport.Active} state={Game.State}");
            float x = -140f, z = 60f;
            p.Position = new Vector3(x, MapImport.HeightAt(x, z) + WorldSettings.EyeHeight, z);
            p.Yaw = 0.93f; p.Pitch = -0.11f;
        }
        if (_f == 44)
        {
            _saved = p.Position; _savedYaw = p.Yaw; _savedPitch = p.Pitch;
            bool ok = Game.SaveGame();
            var d = WorldSaveManager.Load(Game.CurrentSavePath);
            GD.Print($"OWSSAVE saved ok={ok} at=({_saved.X:F2},{_saved.Y:F2},{_saved.Z:F2}) yaw={_savedYaw:F3} pitch={_savedPitch:F3}");
            GD.Print($"OWSSAVE file x={d?.x:F2} z={d?.z:F2} yaw={d?.yaw:F3} pitch={d?.pitch:F3} carX={d?.carX:F1} carZ={d?.carZ:F1} minutes={d?.gameMinutes}");
            float mx = 300f, mz = -300f;
            p.Position = new Vector3(mx, MapImport.HeightAt(mx, mz) + WorldSettings.EyeHeight, mz);
            p.Yaw = 2.5f; p.Pitch = 0.3f;
        }
        if (_f == 46)
        {
            GD.Print($"OWSSAVE moved to=({p.Position.X:F2},{p.Position.Z:F2}) yaw={p.Yaw:F3}");
            var d = WorldSaveManager.Load(Game.CurrentSavePath);
            Game.ApplySave(d, true);
            _did = true;
        }
        if (_f == 49 && _did)
        {
            float dx = p.Position.X - _saved.X, dz = p.Position.Z - _saved.Z, dy = p.Position.Y - _saved.Y;
            GD.Print($"OWSSAVE restored at=({p.Position.X:F2},{p.Position.Y:F2},{p.Position.Z:F2}) yaw={p.Yaw:F3} pitch={p.Pitch:F3} " +
                     $"delta=({dx:F2},{dy:F2},{dz:F2}) horizontalError={new Vector2(dx, dz).Length():F2}m yawError={Mathf.Abs(p.Yaw - _savedYaw):F3}");
            GetTree().Quit();
        }
        if (_f > 70) GetTree().Quit();
    }
}
