using Godot;
using System;

namespace OpenWorldSeries;

/// <summary>--owslife: a two minute window on the street. Counts the horns that actually sounded and what caused
/// each one, then sets the camera on a junction that is red and waits for an auto held there with someone on the
/// crossing before it takes the picture.</summary>
public partial class LifeProbe : Node
{
    public OpenWorldSeries.Main Game;
    private int _f;
    private double _t;
    private bool _staged;
    private Vector3 _junction;
    private int _shots;
    private int _waited;

    public override void _Process(double delta)
    {
        _f++;
        _t += delta;
        var signals = Game.GetNodeOrNull<CitySignals>("CitySignals");
        var horns = Game.GetNodeOrNull<CityHorns>("CityHorns");
        var traffic = Game.GetNodeOrNull<CityTraffic>("CityTraffic");
        var people = Game.GetNodeOrNull<CityPeople>("CityPeople");

        if (_f % 30 == 0 && _t < 130)
            GD.Print($"OWSLIFE t={_t:F0}s honks={horns?.HonksFired} far={horns?.SuppressedFar} rate={horns?.SuppressedRate} red={horns?.HonkRedLight} held={horns?.HonkHeldUp} " +
                     $"bike={horns?.HonkBike} busy={horns?.HonkBusy} suppressed={horns?.HonksSuppressed} " +
                     $"signals={signals?.SignalCount} redNow={signals?.RedCount()} redsAhead={traffic?.RedsAheadCount()} people={people?.PersonCount}");

        // counting run: stop when the window is full
        if (_t >= 120 && !_staged)
        {
            GD.Print($"OWSLIFE WINDOW citySeconds={_t:F1} honks={horns?.HonksFired} red={horns?.HonkRedLight} held={horns?.HonkHeldUp} " +
                     $"bike={horns?.HonkBike} busy={horns?.HonkBusy} suppressedFar={horns?.SuppressedFar} suppressedRate={horns?.SuppressedRate} " +
                     $"honksPerMinute={(horns != null ? horns.HonksFired / _t * 60.0 : 0):F1} frames={_f}");
            GetTree().Quit();
        }
        // take the photograph deliberately: find a red junction near him, hold an auto at it and put a person
        // on the crossing, then shoot it from the pavement at 18 m
        if (!_staged && _t > 22 && signals != null && traffic != null && people != null &&
            System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--owslifeshot") >= 0)
        {
            if (signals.NearestRed(Game.PlayerNode.Position, out var junction, out var crossing))
            {
                var p = Game.PlayerNode;
                bool placed = false;
                Vector3 stand = Vector3.Zero;
                for (int k = 0; k < 12 && !placed; k++)
                {
                    float ang = k * Mathf.Pi / 6f;
                    var off = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang)) * (18f + (k % 2) * 4f);
                    var candidate = junction + off;
                    if (traffic.IsWallAt(candidate.X, candidate.Z)) continue;
                    if (MapImport.HeightAt(candidate.X, candidate.Z) < WorldSettings.WaterY + 0.5f) continue;
                    stand = candidate; placed = true;
                }
                if (placed)
                {
                    _staged = true;
                    _junction = junction;
                    // the auto waiting at the stop line, nose toward the junction
                    var toJunction = new Vector3(junction.X - stand.X, 0f, junction.Z - stand.Z).Normalized();
                    var autoAt = junction - toJunction * 7.5f;
                    autoAt.Y = MapImport.HeightAt(autoAt.X, autoAt.Z) + 0.015f;
                    bool froze = traffic.FreezeRickshawAt(autoAt, toJunction);
                    bool stood = people.PlacePersonAt(crossing, new Vector2(-toJunction.Z, toJunction.X));
                    p.Position = new Vector3(stand.X, MapImport.HeightAt(stand.X, stand.Z) + WorldSettings.EyeHeight, stand.Z);
                    var look = junction + new Vector3(0f, 1.9f, 0f) - p.Position;
                    p.Yaw = Mathf.Atan2(-look.X, -look.Z);
                    p.Pitch = Mathf.Asin(Mathf.Clamp(look.Normalized().Y, -1f, 1f));
                    GD.Print($"OWSLIFE staged junction=({junction.X:F1},{junction.Z:F1}) autoFrozen={froze} personPlaced={stood} " +
                             $"stand=({p.Position.X:F1},{p.Position.Z:F1}) distance={p.Position.DistanceTo(junction):F1}m");
                }
                else GD.Print("OWSLIFE no clear stand point around that junction");
            }
        }
        if (_staged && _t > 25)
        {
            _waited++;
            if (_waited % 8 == 0 || _waited == 1)
            {
                float slow = traffic != null ? traffic.SlowestRickshawNear(_junction, 24f, out var autoAt) : 99f;
                float person = people != null ? people.NearestPersonDistance(_junction) : 99f;
                GD.Print($"OWSLIFE wait t={_t:F0}s slowestAuto={slow:F2}m/s personNearJunction={person:F1}m shots={_shots}");
                if (slow < 1.5f && person < 9f && _shots == 0)
                {
                    Shot("redauto");
                    _shots = 1;
                }
            }
            if (_waited == 30 && _shots == 0)
            {
                GD.Print("OWSLIFE no auto-and-crossing moment inside the window, taking the junction as it stands");
                Shot("redauto");
                _shots = 1;
            }
            if (_waited == 40) GetTree().Quit();
        }
        if (_t > 200) GetTree().Quit();
    }

    private void Shot(string name)
    {
        using var im = Game.GetViewport().GetTexture().GetImage();
        im.SavePng("/downloads/city-life-" + name + ".png");
        GD.Print($"OWSLIFE saved /downloads/city-life-{name}.png");
    }
}
