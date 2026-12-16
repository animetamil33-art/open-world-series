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
        if (_f == 20)
        {
            // a building face with a clear line of sight from the street, so pavement and kerb sit under the wall
            var p = Game.PlayerNode.Position;
            var col = Game.GetNodeOrNull<CityCollision>("CityCollision");
            var space = Game.GetWorld3D().DirectSpaceState;
            var order = new List<(Vector3 min, Vector3 max, float d)>();
            if (col != null)
                foreach (var (min, max) in col.Buildings)
                {
                    float d = new Vector2((min.X + max.X) * 0.5f - p.X, (min.Z + max.Z) * 0.5f - p.Z).Length();
                    order.Add((min, max, d));
                }
            order.Sort((a, b) => a.d.CompareTo(b.d));
            bool found = false;
            for (int i = 0; i < Mathf.Min(order.Count, 12) && !found; i++)
            {
                var (bmin, bmax, _) = order[i];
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
                    if (col != null && col.InsideBuilding(stand, 0.6f)) continue;
                    // the camera needs room in front of the wall, or a narrow alley fills the frame with bricks
                    var eye = new Vector3(stand.X, MapImport.HeightAt(stand.X, stand.Z) + WorldSettings.EyeHeight, stand.Z);
                    var clear = space.IntersectRay(new PhysicsRayQueryParameters3D
                    {
                        From = new Vector3(f.pt.X, eye.Y, f.pt.Z) + f.n * 0.4f,
                        To = new Vector3(f.pt.X, eye.Y, f.pt.Z) + f.n * 15f,
                        CollisionMask = 1, CollideWithBodies = true,
                    });
                    if (clear.Count > 0) continue;
                    GD.Print($"OWSWALLPROBE try face=({f.pt.X:F1},{f.pt.Z:F1}) stand=({stand.X:F1},{stand.Z:F1})");
                    // aim three metres up the wall from the ground it stands on, not from y=0
                    float faceGround = MapImport.HeightAt(f.pt.X, f.pt.Z);
                    var aim = new Vector3(f.pt.X, faceGround + 3.0f, f.pt.Z);
                    _stand = stand;
                    _look = aim;
                    found = true;
                    GD.Print($"OWSWALLPROBE face=({f.pt.X:F1},{f.pt.Z:F1}) stand=({stand.X:F1},{stand.Z:F1}) " +
                             $"box=({bmin.X:F0},{bmin.Z:F0})..({bmax.X:F0},{bmax.Z:F0})");
                    break;
                }
            }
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
        if (_stage == 1 && _f == 26) { Shot("wall-plain"); _sum = 0f; _n = 0; _t0 = 0f; _stage = 2; return; }
        if (_stage == 2)
        {
            if (_n < 12) { _sum += (float)delta; _n++; return; }
            float baseMs = _sum / _n * 1000f;
            int pieces = _city.ApplyWallMaterial(false, 0.72f);
            GD.Print($"OWSWALL three-tap pieces={pieces} base={baseMs:F1}ms");
            _stage = 3; _sum = 0f; _n = 0;
            return;
        }
        if (_stage == 3)
        {
            if (_n < 14) { _sum += (float)delta; _n++; return; }
            float threeMs = _sum / _n * 1000f;
            Shot("wall-3tap");
            int pieces = _city.ApplyWallMaterial(true, 0.72f);
            GD.Print($"OWSWALL three-tap={threeMs:F1}ms pieces={pieces}");
            _stage = 4; _sum = 0f; _n = 0;
            return;
        }
        if (_stage == 4)
        {
            if (_n < 14) { _sum += (float)delta; _n++; return; }
            float axisMs = _sum / _n * 1000f;
            Shot("wall-axis");
            GD.Print($"OWSWALL one-axis={axisMs:F1}ms");
            _stage = 5;
            return;
        }
        if (_stage == 5 && _f % 30 == 0) GetTree().Quit();
    }

    private void Shot(string name)
    {
        using var im = Game.GetViewport().GetTexture().GetImage();
        im.SavePng("/downloads/city-shops-" + name + ".png");
        GD.Print($"OWSWALLPROBE saved /downloads/city-shops-{name}.png");
    }
}
