using Godot;
using System;
using System.Collections.Generic;

namespace OpenWorldSeries;

/// <summary>Auto horns. A short two-tone horn, positional so he hears which way it came from, fired from a
/// vehicle event rather than at random: an auto held up behind something, an auto about to pass a cycle, and
/// occasionally on a busy stretch. Rate limited so a dozen autos cannot clip the mix.</summary>
public partial class CityHorns : Node3D
{
    public OpenWorldSeries.Main Game;
    public int HonksFired { get; private set; }
    public int HonkRedLight { get; private set; }
    public int HonkHeldUp { get; private set; }
    public int HonkBike { get; private set; }
    public int HonkBusy { get; private set; }
    public int HonksSuppressed { get; private set; }
    public int SuppressedFar { get; private set; }
    public int SuppressedRate { get; private set; }
    public int VoiceCount => _voices.Count;
    public string StreamInfo { get; private set; } = "none";

    private readonly List<AudioStreamPlayer3D> _voices = new();
    private readonly List<double> _recent = new();
    private const int MaxPerTwoSeconds = 3;
    private const float HearingRange = 260f;

    public override void _Ready()
    {
        var horn = GD.Load<AudioStreamWav>("res://assets/audio/auto_horn.wav");
        StreamInfo = horn != null ? $"{horn.GetLength():F2}s {horn.GetMixRate()}Hz {(horn.Stereo ? "stereo" : "mono")}" : "missing";
        for (int i = 0; i < 8; i++)
        {
            var voice = new AudioStreamPlayer3D
            {
                Stream = horn,
                UnitSize = 16f,
                MaxDistance = 220f,
                VolumeDb = -4f,
                AttenuationModel = AudioStreamPlayer3D.AttenuationModelEnum.InverseSquareDistance,
            };
            AddChild(voice);
            _voices.Add(voice);
        }
        GD.Print($"OWSHORN voices={_voices.Count} stream={StreamInfo} bus={AudioServer.GetBusName(0)} " +
                 $"busMuted={AudioServer.IsBusMute(0)} busVolumeDb={AudioServer.GetBusVolumeDb(0):F1} " +
                 $"driver={AudioServer.GetDriverName()}");
    }

    /// <summary>One horn at a vehicle, if he could hear it and the mix has room.</summary>
    public void Honk(Vector3 at, float pitch, string cause = "test")
    {
        if (_voices.Count == 0 || _voices[0].Stream == null) return;
        var player = Game?.PlayerNode;
        if (player != null && at.DistanceTo(player.Position) > HearingRange) { HonksSuppressed++; SuppressedFar++; return; }
        double now = Time.GetTicksMsec() / 1000.0;
        _recent.RemoveAll(t => now - t > 2.0);
        if (_recent.Count >= MaxPerTwoSeconds) { HonksSuppressed++; SuppressedRate++; return; }
        AudioStreamPlayer3D voice = null;
        foreach (var v in _voices) if (!v.Playing) { voice = v; break; }
        if (voice == null) { HonksSuppressed++; return; }
        voice.Position = at + new Vector3(0f, 0.8f, 0f);
        voice.PitchScale = pitch;
        voice.Play();
        _recent.Add(now);
        HonksFired++;
        if (cause == "red") HonkRedLight++;
        else if (cause == "held") HonkHeldUp++;
        else if (cause == "bike") HonkBike++;
        else if (cause == "busy") HonkBusy++;
    }

    /// <summary>Probe: how many voices are sounding right now, and where the loudest one is.</summary>
    public int PlayingVoices(out Vector3 where)
    {
        int n = 0;
        where = Vector3.Zero;
        foreach (var v in _voices) if (v.Playing) { n++; where = v.Position; }
        return n;
    }
}
