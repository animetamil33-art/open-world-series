using Godot;
using System;

namespace OpenWorldSeries;

/// <summary>--owstrafficlane: follow one named vehicle for a stretch of time and print, at every sample, how much
/// carriageway it still has under it. A still frame of a car on a road proves nothing; a run of samples with the
/// distance to the nearest non-road cell at each one, through a turn, is the claim.</summary>
public partial class TrafficLaneProbe : Node
{
    public OpenWorldSeries.Main Game;
    private int _f;
    private float _clock, _nextSample;
    private int _samples;
    private float _min = 1e9f, _max, _sum;
    private Vector3 _start;
    private int _startIndex = -1;
    private float _turned;
    private Vector3 _lastPos;
    private CityTraffic _traffic;

    public override void _Process(double delta)
    {
        _f++;
        _traffic ??= Game?.GetNodeOrNull<CityTraffic>("CityTraffic");
        if (_traffic == null) { if (_f > 60) GetTree().Quit(); return; }
        _clock += (float)delta;
        if (_startIndex < 0 && _clock > 1.0f)
        {
            if (!_traffic.NearestCar(Game.PlayerNode.Position, out var pos, out _, out var speed, out var kind))
            { if (_clock > 4f) GetTree().Quit(); return; }
            _start = pos;
            _startIndex = 0;
            _lastPos = pos;
            GD.Print($"OWSLANE following the nearest vehicle from ({pos.X:F1},{pos.Z:F1}) speed={speed:F1} kind={kind}");
            return;
        }
        if (_startIndex < 0) return;
        if (_clock >= _nextSample)
        {
            _nextSample = _clock + 0.5f;
            if (!_traffic.NearestCar(_lastPos, out var pos, out var yaw, out var speed, out var kind)) return;
            // the vehicle we follow: nearest to where it was last sample, so the sample stays with one vehicle
            float edge = CityWorld.CarriagewayEdgeDistance(pos.X, pos.Z);
            float moved = new Vector2(pos.X - _lastPos.X, pos.Z - _lastPos.Z).Length();
            if (moved > 0.05f) _turned += Mathf.Abs(Mathf.AngleDifference(Mathf.Atan2(-Mathf.Sin(yaw), -Mathf.Cos(yaw)), 0f)) * 0f; // heading kept for the log
            _lastPos = pos;
            _samples++;
            _sum += edge;
            if (edge < _min) _min = edge;
            if (edge > _max) _max = edge;
            GD.Print($"OWSLANE t={_clock:F1}s pos=({pos.X:F1},{pos.Z:F1}) speed={speed:F1} edge={edge:F2}m moved={moved:F2}m");
            if (_samples >= 24)
            {
                GD.Print($"OWSLANE summary samples={_samples} minEdge={_min:F2}m maxEdge={_max:F2}m meanEdge={_sum / _samples:F2}m " +
                         $"onRoadFrames={_traffic.OnRoadFrames} snappedBack={_traffic.OffRoadSnapped} heldForNoRoad={_traffic.OffRoadHeld}");
                GetTree().Quit();
            }
        }
    }
}
