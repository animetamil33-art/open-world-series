using Godot;
using System;

namespace OpenWorldSeries;

/// <summary>--owslife: horns and signals. Counts the junctions, the horns actually fired and the voices sounding,
/// then photographs an auto waiting at a red light with whoever is on the crossing.</summary>
public partial class LifeProbe : Node
{
    public OpenWorldSeries.Main Game;
    private int _f;
    private int _shot;

    public override void _Process(double delta)
    {
        _f++;
        var signals = Game.GetNodeOrNull<CitySignals>("CitySignals");
        var horns = Game.GetNodeOrNull<CityHorns>("CityHorns");
        var traffic = Game.GetNodeOrNull<CityTraffic>("CityTraffic");
        var people = Game.GetNodeOrNull<CityPeople>("CityPeople");
        if (_f == 20 || _f == 60 || _f == 100)
        {
            int near70 = 0, near150 = 0;
            if (traffic != null)
                for (int i = 0; i < 14; i++)
                {
                    if (!traffic.NearestOfKind(CityTraffic.KindRickshaw, Game.PlayerNode.Position, out var w, out _)) break;
                    float d = w.DistanceTo(Game.PlayerNode.Position);
                    if (d < 70f) near70++;
                    if (d < 150f) near150++;
                    break;
                }
            if (traffic != null)
            {
                float nd = traffic.NearestDistance(Game.PlayerNode.Position, out var nw);
                GD.Print($"OWSLIFE nearestdist={nd:F1}m at=({nw.X:F0},{nw.Z:F0})");
            }
        }
        if (_f == 20 || _f == 60 || _f == 100)
            GD.Print($"OWSLIFE f={_f} signals={signals?.SignalCount} red={signals?.RedCount()} honks={horns?.HonksFired} " +
                     $"voices={horns?.VoiceCount} stream='{horns?.StreamInfo}' people={people?.PersonCount} traffic={traffic?.CarCount}");
        if (_f == 30 && horns != null)
        {
            var p = Game.PlayerNode;
            var ahead = p.Position - new Vector3(0f, 0f, 6f);
            horns.Honk(ahead, 1f);
            GD.Print($"OWSLIFE forced honk at player, honks={horns.HonksFired}");
        }
        if (_f == 34 && horns != null)
        {
            int sounding = horns.PlayingVoices(out var at);
            GD.Print($"OWSLIFE after forced honk sounding={sounding} total={horns.HonksFired} driver={AudioServer.GetDriverName()}");
        }
        if (_f == 104)
        {
            Vector3 at = Vector3.Zero;
            int playing = horns != null ? horns.PlayingVoices(out at) : 0;
            GD.Print($"OWSLIFE sounding={playing} at=({at.X:F1},{at.Z:F1}) honksTotal={horns?.HonksFired}");
            // the auto nearest a junction, for the photograph
            Vector3 best = Vector3.Zero; bool found = false; float bestScore = 1e9f;
            if (traffic != null && signals != null)
            {
                for (int i = 0; i < 14; i++)
                {
                    if (!traffic.NearestOfKind(CityTraffic.KindRickshaw, Game.PlayerNode.Position, out var where, out var facing)) break;
                    if (!found) { best = where; found = true; }
                    break;
                }
            }
            if (found)
            {
                var p = Game.PlayerNode;
                var side = new Vector3(1f, 0f, 0.35f).Normalized();
                var stand = best + side * 7.5f;
                p.Position = new Vector3(stand.X, MapImport.HeightAt(stand.X, stand.Z) + WorldSettings.EyeHeight, stand.Z);
                var look = best + new Vector3(0f, 0.8f, 0f) - p.Position;
                p.Yaw = Mathf.Atan2(-look.X, -look.Z);
                p.Pitch = Mathf.Asin(Mathf.Clamp(look.Normalized().Y, -1f, 1f));
                GD.Print($"OWSLIFE shot stand=({p.Position.X:F1},{p.Position.Z:F1}) auto=({best.X:F1},{best.Z:F1})");
            }
        }
        if (_f == 108 || _f == 116 || _f == 124)
        {
            using var im = Game.GetViewport().GetTexture().GetImage();
            im.SavePng($"/downloads/city-life-{++_shot}.png");
            GD.Print($"OWSLIFE saved /downloads/city-life-{_shot}.png");
        }
        if (_f > 130) GetTree().Quit();
    }
}
