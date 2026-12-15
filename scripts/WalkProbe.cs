using Godot;
using System;

namespace OpenWorldSeries;

/// <summary>--owswalk: two measurements. Walk 100 m in a straight line and log the height change per frame, then
/// walk straight at the map edge and report where the player ends up.</summary>
public partial class WalkProbe : Node
{
    public OpenWorldSeries.Main Game;
    private int _frames;
    private int _phase;
    private float _maxJump, _sumJump;
    private int _jumps, _big;
    private Vector3 _last;
    private float _edgeMax;
    private float _startY;

    public override void _Process(double delta)
    {
        _frames++;
        if (_frames == 3 && Game != null && System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--owslope") >= 0)
        {
            var spot = new Vector3(150f, 0f, -1068f);
            float gx2 = MapImport.HeightAt(spot.X + 6f, spot.Z) - MapImport.HeightAt(spot.X - 6f, spot.Z);
            float gz2 = MapImport.HeightAt(spot.X, spot.Z + 6f) - MapImport.HeightAt(spot.X, spot.Z - 6f);
            var gd = new Vector2(gx2, gz2).Normalized();
            // stand 45 m back down the slope so the hill reads as a hill rather than a green wall
            float bx = spot.X - gd.X * 45f, bz = spot.Z - gd.Y * 45f;
            Game.PlayerNode.Position = new Vector3(bx, MapImport.HeightAt(bx, bz) + WorldSettings.EyeHeight, bz);
            Game.PlayerNode.Yaw = Mathf.Atan2(-gd.X, -gd.Y);
            Game.PlayerNode.MoveY = 0f;
            GD.Print($"OWSWALK slope shot from ({bx:F0},{bz:F0}) h={MapImport.HeightAt(bx, bz):F1} at steepest ({spot.X:F0},{spot.Z:F0}) h={MapImport.HeightAt(spot.X, spot.Z):F1}");
            _phase = 9;
        }
        else if (_frames == 3 && Game != null)
        {
            float bestSlope = -1f; Vector3 best = new Vector3(-180f, 0f, -11.5f);
            for (float x = -260f; x <= -60f; x += 10f)
                for (float z = -260f; z <= 60f; z += 10f)
                {
                    float h = MapImport.HeightAt(x, z);
                    float dx = Mathf.Abs(MapImport.HeightAt(x + 10f, z) - h);
                    float dz = Mathf.Abs(MapImport.HeightAt(x, z + 10f) - h);
                    float s = Mathf.Max(dx, dz) / 10f;
                    if (s > bestSlope) { bestSlope = s; best = new Vector3(x, h + WorldSettings.EyeHeight, z); }
                }
            // walk straight up the gradient, so the height really changes under him
            float gx = MapImport.HeightAt(best.X + 5f, best.Z) - MapImport.HeightAt(best.X - 5f, best.Z);
            float gz = MapImport.HeightAt(best.X, best.Z + 5f) - MapImport.HeightAt(best.X, best.Z - 5f);
            var gdir = new Vector2(gx, gz).Normalized();
            Game.PlayerNode.Position = best;
            Game.PlayerNode.Yaw = Mathf.Atan2(-gdir.X, -gdir.Y);
            Game.PlayerNode.MoveY = -1f;
            _last = Game.PlayerNode.Position;
            _startY = best.Y;
            GD.Print($"OWSWALK slope spot=({best.X:F0},{best.Z:F0}) slope={bestSlope:F2} height={best.Y:F2}");
            _phase = 1;
        }
        else if (_phase == 9)
        {
            if (_frames == 22)
            {
                using var im = GetViewport().GetTexture().GetImage();
                im.SavePng("/downloads/city-slope.png");
                GD.Print("OWSWALK saved /downloads/city-slope.png");
                GetTree().Quit();
            }
        }
        else if (_phase == 1)
        {
            var p = Game.PlayerNode.Position;
            if (_frames < 10) { _last = p; return; }
            if (_frames == 18)
            {
                using var im2 = GetViewport().GetTexture().GetImage();
                im2.SavePng("/downloads/city-slope.png");
                GD.Print("OWSWALK saved /downloads/city-slope.png");
            }
            if (_frames >= 20 && _frames <= 34)
                GD.Print($"OWSWALK y f={_frames} posY={p.Y:F3} groundY={Game.PlayerNode.GroundHeight(p.X, p.Z):F3} " +
                         $"smoothed={Player.SmoothMapHeight(p.X, p.Z):F3} map={MapImport.HeightAt(p.X, p.Z):F3} x={p.X:F1} z={p.Z:F1}");
            float dy = Mathf.Abs(p.Y - _last.Y);
            float step = new Vector2(p.X - _last.X, p.Z - _last.Z).Length();
            if (step > 0.01f)
            {
                _sumJump += dy; _jumps++;
                _maxJump = Mathf.Max(_maxJump, dy);
                if (dy > 0.15f) _big++;
            }
            _last = p;
            if (_frames > 140)
            {
                GD.Print($"OWSWALK walk frames={_jumps} maxStepY={_maxJump:F3}m meanStepY={_sumJump / Mathf.Max(1, _jumps):F3}m " +
                         $"stepsOver15cm={_big} startY={_startY:F2} end=({p.X:F1},{p.Y:F2},{p.Z:F1}) climbed={p.Y - _startY:F2}m");
                using (var im = GetViewport().GetTexture().GetImage()) im.SavePng("/downloads/city-slope.png");
                GD.Print("OWSWALK saved /downloads/city-slope.png");
                var start = new Vector3(1150f, MapImport.HeightAt(1150f, 0f) + WorldSettings.EyeHeight, 0f);
                Game.PlayerNode.Position = start;
                Game.PlayerNode.Yaw = Mathf.Atan2(-1f, 0f);
                Game.PlayerNode.MoveY = -1f;
                _phase = 2;
                GD.Print($"OWSWALK edge start=({start.X:F1},{start.Z:F1})");
            }
        }
        else if (_phase == 2)
        {
            var p = Game.PlayerNode.Position;
            _edgeMax = Mathf.Max(_edgeMax, Mathf.Max(Mathf.Abs(p.X), Mathf.Abs(p.Z)));
            if (_frames > 220)
            {
                GD.Print($"OWSWALK edge end=({p.X:F1},{p.Y:F2},{p.Z:F1}) maxAbsAxis={_edgeMax:F1} inside1180={_edgeMax <= 1180.5f}");
                GetTree().Quit();
            }
        }
        if (_frames > 260) GetTree().Quit();
    }
}
