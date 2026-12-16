using Godot;
using System;

namespace OpenWorldSeries;

/// <summary>--owsvehicles: proves the two new models sit on the road facing the way they drive, counts what was
/// placed, measures the frame cost of the vehicles with them on and off, and photographs a rickshaw and a row.</summary>
public partial class VehicleProbe : Node
{
    public OpenWorldSeries.Main Game;
    private int _f;
    private double _sumVisible, _sumHidden;
    private int _nVisible, _nHidden;
    private bool _hidden;
    private Vector3 _shotPlayer;

    public override void _Process(double delta)
    {
        _f++;
        if (_f == 20)
        {
            var auto = VehicleArt.Get("rickshaw");
            var bike = VehicleArt.Get("bicycle_green");
            GD.Print($"OWSMODEL rickshaw tris={auto?.Triangles} boxMin=({auto?.Box.Position.X:F3},{auto?.Box.Position.Y:F3},{auto?.Box.Position.Z:F3}) " +
                     $"boxSize=({auto?.Box.Size.X:F3},{auto?.Box.Size.Y:F3},{auto?.Box.Size.Z:F3})");
            GD.Print($"OWSMODEL bicycle tris={bike?.Triangles} boxMin=({bike?.Box.Position.X:F3},{bike?.Box.Position.Y:F3},{bike?.Box.Position.Z:F3}) " +
                     $"boxSize=({bike?.Box.Size.X:F3},{bike?.Box.Size.Y:F3},{bike?.Box.Size.Z:F3})");
            var traffic = Game.GetNodeOrNull<CityTraffic>("CityTraffic");
            var bikes = Game.GetNodeOrNull<CityBikes>("CityBikes");
            if (traffic != null) { float dot = traffic.FrontVsTravel(out var k); GD.Print($"OWSNOSE kind={k} dot={dot:F3} (1 = nose leads)"); }
            GD.Print($"OWSPLACED traffic={traffic?.CarCount} rickshaws={traffic?.RickshawCount} movingBikes={traffic?.BikeCount} " +
                     $"trafficTris={traffic?.TriangleCount} parkedRows={bikes?.RowCount} parked={bikes?.ParkedCount} parkedTris={bikes?.ParkedTriangles}");
            // how far off the road is a rickshaw: its own y against the map height under it
            if (traffic != null && traffic.NearestOfKind(CityTraffic.KindRickshaw, Game.PlayerNode.Position, out var where, out var facing))
            {
                float ground = MapImport.HeightAt(where.X, where.Z);
                GD.Print($"OWSRICKSHAW at=({where.X:F1},{where.Y:F2},{where.Z:F1}) ground={ground:F2} lift={where.Y - ground:F3}m facing=({facing.X:F2},{facing.Z:F2})");
            }
        }
        if (_f >= 24 && _f <= 64)
        {
            if (!_hidden) { _sumVisible += delta; _nVisible++; }
        }
        if (_f == 65)
        {
            SetVisible(false); _hidden = true;
        }
        if (_f >= 66 && _f <= 106)
        {
            if (_hidden) { _sumHidden += delta; _nHidden++; }
        }
        if (_f == 107)
        {
            SetVisible(true); _hidden = false;
            GD.Print($"OWSFRAME withVehicles={(_nVisible > 0 ? _sumVisible / _nVisible * 1000.0 : 0):F1}ms " +
                     $"withoutVehicles={(_nHidden > 0 ? _sumHidden / _nHidden * 1000.0 : 0):F1}ms " +
                     $"frames={_nVisible}/{_nHidden} (headless software renderer, relative cost only)");
        }
        // photograph a rickshaw from the pavement
        if (_f == 112)
        {
            var traffic = Game.GetNodeOrNull<CityTraffic>("CityTraffic");
            if (traffic != null && traffic.NearestOfKind(CityTraffic.KindRickshaw, Game.PlayerNode.Position, out var where, out var facing))
            {
                var p = Game.PlayerNode;
                var side = new Vector3(-facing.Z, 0f, facing.X);
                var stand = where + side * 4.2f - facing * 3.2f;
                _shotPlayer = p.Position;
                p.Position = new Vector3(stand.X, MapImport.HeightAt(stand.X, stand.Z) + WorldSettings.EyeHeight, stand.Z);
                var look = where + new Vector3(0f, 0.9f, 0f) - p.Position;
                p.Yaw = Mathf.Atan2(-look.X, -look.Z);
                p.Pitch = Mathf.Asin(Mathf.Clamp(look.Normalized().Y, -1f, 1f));
                GD.Print($"OWSHOT rickshaw stand=({p.Position.X:F1},{p.Position.Z:F1}) at=({where.X:F1},{where.Z:F1}) d={p.Position.DistanceTo(where):F1}m");
            }
        }
        if (_f == 116) Shot("rickshaw");
        // photograph the best parked row
        if (_f == 120)
        {
            var bikes = Game.GetNodeOrNull<CityBikes>("CityBikes");
            if (bikes != null && bikes.BestRow(out var pos, out var dir, out int count))
            {
                var p = Game.PlayerNode;
                var across = new Vector3(dir.Z, 0f, -dir.X);
                var stand = pos + across * 5.0f - dir * 2.6f;
                p.Position = new Vector3(stand.X, MapImport.HeightAt(stand.X, stand.Z) + WorldSettings.EyeHeight, stand.Z);
                var look = pos + new Vector3(0f, 0.6f, 0f) - p.Position;
                p.Yaw = Mathf.Atan2(-look.X, -look.Z);
                p.Pitch = Mathf.Asin(Mathf.Clamp(look.Normalized().Y, -1f, 1f));
                GD.Print($"OWSHOT bikes row=({pos.X:F1},{pos.Z:F1}) count={count} stand=({p.Position.X:F1},{p.Position.Z:F1}) d={p.Position.DistanceTo(pos):F1}m");
            }
        }
        if (_f == 124) Shot("bikes");
        if (_f > 128) GetTree().Quit();
    }

    private void SetVisible(bool on)
    {
        var traffic = Game.GetNodeOrNull<CityTraffic>("CityTraffic");
        var bikes = Game.GetNodeOrNull<CityBikes>("CityBikes");
        if (traffic != null) traffic.Visible = on;
        if (bikes != null) bikes.Visible = on;
    }

    private void Shot(string name)
    {
        using var im = Game.GetViewport().GetTexture().GetImage();
        im.SavePng("/downloads/city-veh-" + name + ".png");
        GD.Print($"OWSHOT saved /downloads/city-veh-{name}.png");
    }
}
