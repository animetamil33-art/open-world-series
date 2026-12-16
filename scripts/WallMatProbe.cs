using Godot;
using System;
using System.Collections.Generic;

namespace OpenWorldSeries;

/// <summary>--owswallmat: one fixed camera on a wall with the pavement and the kerb in the same frame, shot three
/// times - his own materials, the three-sample wall finish, and the dominant-axis finish - with the frame time of
/// each so the cheaper one has a number rather than a claim.</summary>
public partial class WallMatProbe : Node
{
    public OpenWorldSeries.Main Game;
    private int _f, _stage;
    private bool _cameraSet;
    private float _t0, _sum;
    private int _n;
    private CityTiles _city;
    private Vector3 _stand, _look;

    public override void _Ready()
    {
        _city = Game?.GetNodeOrNull<CityTiles>("World/City");
    }

    public override void _Process(double delta)
    {
        _f++;
        if (_city == null) { if (_f > 40) GetTree().Quit(); return; }
        if (_f == 20 && !_cameraSet)
        {
            _cameraSet = true;
            // a shopfront, so the shot has a wall, the shop's board, the pavement and the kerb in one frame: the
            // shop the city itself placed nearest to him, seen from 9 m out along the way it faces
            var p = Game.PlayerNode.Position;
            var shops = Game.GetNodeOrNull<CityShops>("CityShops");
            var col = Game.GetNodeOrNull<CityCollision>("CityCollision");
            Vector3 front = default, face = default;
            float bestFront = 1e9f;
            if (shops != null)
                foreach (var of in shops.OpenFronts)
                {
                    float d = new Vector2(of.pos.X - p.X, of.pos.Z - p.Z).Length();
                    if (d < bestFront) { bestFront = d; front = of.pos; face = of.face; }
                }
            if (bestFront < 1e8f)
            {
                var stand = front + face * 9f;
                stand.Y = MapImport.HeightAt(stand.X, stand.Z) + WorldSettings.EyeHeight;
                float fg = MapImport.HeightAt(front.X, front.Z);
                _stand = stand;
                _look = new Vector3(front.X, fg + 2.2f, front.Z);
                _stage = 1;
                GD.Print($"OWSWALLPROBE shopfront=({front.X:F1},{front.Z:F1}) stand=({stand.X:F1},{stand.Z:F1})");
                var pl0 = Game.PlayerNode;
                pl0.Position = _stand;
                var d0 = _look - pl0.Position;
                pl0.Yaw = Mathf.Atan2(-d0.X, -d0.Z);
                pl0.Pitch = Mathf.Asin(Mathf.Clamp(d0.Normalized().Y, -1f, 1f));
                pl0.MoveX = 0f; pl0.MoveY = 0f;
                return;
            }
            bool found = false;
            if (!found) GD.Print("OWSWALLPROBE no clear wall found");
            var pl = Game.PlayerNode;
            pl.Position = _stand;
            var dir = _look - pl.Position;
            pl.Yaw = Mathf.Atan2(-dir.X, -dir.Z);
            pl.Pitch = Mathf.Asin(Mathf.Clamp(dir.Normalized().Y, -1f, 1f));
            pl.MoveX = 0f; pl.MoveY = 0f;
            GD.Print($"OWSWALLPROBE aim=({_look.X:F1},{_look.Y:F1},{_look.Z:F1}) stand=({_stand.X:F1},{_stand.Y:F1},{_stand.Z:F1})");
            _stage = 1;
            return;
        }
        if (_stage == 1 && _f == 26) { _city.ClearWallMaterial(); _stage = 2; return; }
        if (_stage == 2)
        {
            if (_n < 12) { _sum += (float)delta; _n++; return; }
            float baseMs = _sum / _n * 1000f;
            Shot("wall-plain");
            int pieces = _city.ApplyWallMaterial(false, 0.72f);
            GD.Print($"OWSWALL plain base={baseMs:F1}ms pieces={pieces}");
            _stage = 3; _sum = 0f; _n = 0;
            return;
        }
        if (_stage == 3)
        {
            if (_n < 14) { _sum += (float)delta; _n++; return; }
            float threeMs = _sum / _n * 1000f;
            Shot("wall-3tap");
            int pieces = _city.ApplyWallMaterial(true, 0.72f);
            GD.Print($"OWSWALL three-tap={threeMs:F1}ms base={_sum:F1} pieces={pieces}");
            _stage = 4; _sum = 0f; _n = 0;
            return;
        }
        if (_stage == 4)
        {
            if (_n < 14) { _sum += (float)delta; _n++; return; }
            float axisMs = _sum / _n * 1000f;
            Shot("wall-axis");
            GD.Print($"OWSWALL one-axis={axisMs:F1}ms");
            // and a frame on a brick face, from the same camera, so the brick is judged in the same light
            _stage = 5;
            return;
        }
        if (_stage == 5)
        {
            FrameBrickWall();
            _stage = 6;
            _f = 0;
            return;
        }
        if (_stage == 6 && _f == 8) { Shot("wall-brick"); _stage = 7; _f = 0; FrameGround(); return; }
        if (_stage == 7 && _f == 6) { _city.ClearGroundMaterial(); _stage = 8; return; }
        if (_stage == 8 && _f == 16) { Shot("ground-plain"); _city.ApplyGroundMaterial(true, 0.62f, 0.34f); _city.ApplyGroundMaterial(false, 0.60f, 0.40f); _stage = 9; return; }
        if (_stage == 9 && _f == 28) { Shot("ground-finish"); _stage = 10; return; }
        if (_stage == 10 && _f % 20 == 0) GetTree().Quit();
    }

    /// <summary>The shader's own hash, so the probe can find a building the shader actually draws in brick.</summary>
    private static float ShaderHash(float x, float z)
    {
        float d = x * 41.31f + z * 289.17f;
        float s = Mathf.Sin(d) * 43758.5453f;
        return s - Mathf.Floor(s);
    }

    /// <summary>Put the camera on a building the shader draws in brick, framed the same way as the first shot.</summary>
    private void FrameBrickWall()
    {
        var col = Game.GetNodeOrNull<CityCollision>("CityCollision");
        if (col == null) return;
        var p = Game.PlayerNode.Position;
        bool found = false;
        Vector3 bmin = default, bmax = default;
        float bestBrick = 1e9f;
        foreach (var (min, max) in col.Buildings)
        {
            float cx = (min.X + max.X) * 0.5f, cz = (min.Z + max.Z) * 0.5f;
            float bh = ShaderHash(Mathf.Floor(cx / 26f) + 3.7f, Mathf.Floor(cz / 26f) + 1.3f);
            if (bh >= 0.30f) continue;
            if (max.Y - min.Y > 22f) continue;          // a low block, where courses can be seen from the street
            float d = new Vector2(cx - p.X, cz - p.Z).Length();
            if (d < bestBrick) { bestBrick = d; bmin = min; bmax = max; found = true; }
        }
        if (!found) { GD.Print("OWSWALLPROBE no brick building"); return; }
        var faces = new (Vector3 n, Vector3 pt)[]
        {
            (new Vector3(1f, 0f, 0f), new Vector3(bmax.X, 0f, (bmin.Z + bmax.Z) * 0.5f)),
            (new Vector3(-1f, 0f, 0f), new Vector3(bmin.X, 0f, (bmin.Z + bmax.Z) * 0.5f)),
            (new Vector3(0f, 0f, 1f), new Vector3((bmin.X + bmax.X) * 0.5f, 0f, bmax.Z)),
            (new Vector3(0f, 0f, -1f), new Vector3((bmin.X + bmax.X) * 0.5f, 0f, bmin.Z)),
        };
        foreach (var f in faces)
        {
            var stand = f.pt + f.n * 11.5f;
            stand.Y = MapImport.HeightAt(stand.X, stand.Z) + WorldSettings.EyeHeight;
            if (col.InsideBuilding(stand, 0.6f)) continue;
            float faceGround = MapImport.HeightAt(f.pt.X, f.pt.Z);
            var aim = new Vector3(f.pt.X, faceGround + 3.0f, f.pt.Z);
            var pl = Game.PlayerNode;
            pl.Position = stand;
            var dir = aim - pl.Position;
            pl.Yaw = Mathf.Atan2(-dir.X, -dir.Z);
            pl.Pitch = Mathf.Asin(Mathf.Clamp(dir.Normalized().Y, -1f, 1f));
            pl.MoveX = 0f; pl.MoveY = 0f;
            GD.Print($"OWSWALLPROBE brick face=({f.pt.X:F1},{f.pt.Z:F1}) stand=({stand.X:F1},{stand.Z:F1})");
            return;
        }
        GD.Print("OWSWALLPROBE no clear brick face");
    }

    /// <summary>Back to the shopfront, looking a little down the street, so road, kerb and pavement are all in frame.</summary>
    private void FrameGround()
    {
        var pl = Game.PlayerNode;
        pl.Position = _stand;
        var dir = _look - pl.Position;
        pl.Yaw = Mathf.Atan2(-dir.X, -dir.Z);
        pl.Pitch = -0.16f;
        pl.MoveX = 0f;
        pl.MoveY = 0f;
        GD.Print("OWSWALLPROBE ground view near: " + _city.PiecesNear(pl.Position, 45f));
    }

    private void Shot(string name)
    {
        using var im = Game.GetViewport().GetTexture().GetImage();
        im.SavePng("/downloads/city-shops-" + name + ".png");
        GD.Print($"OWSWALLPROBE saved /downloads/city-shops-{name}.png");
    }
}
