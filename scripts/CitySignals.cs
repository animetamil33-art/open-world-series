using Godot;
using System;
using System.Collections.Generic;

namespace OpenWorldSeries;

/// <summary>Traffic signals standing at the crossings his pavements already have. Three lamps on a pole at the
/// kerb, a fixed cycle per junction, and the vehicles ask before they roll through a red.</summary>
public partial class CitySignals : Node3D
{
    public OpenWorldSeries.Main Game;
    public int SignalCount { get; private set; }
    /// <summary>Where every signal pole stands, so it can be made solid.</summary>
    public readonly List<Vector3> PolePositions = new();

    private sealed class Sig
    {
        public Vector2 P;
        public float Offset;
        public MeshInstance3D Red, Amber, Green;
    }

    private readonly List<Sig> _signals = new();
    private double _t;
    private const float CycleSeconds = 18f;
    private const float GreenSeconds = 9f;
    private const float AmberSeconds = 2f;
    private const int MaxSignals = 40;

    private static readonly Color LitRed = new("ff3b30");
    private static readonly Color LitAmber = new("ffb300");
    private static readonly Color LitGreen = new("35d94a");
    private static readonly Color DarkLamp = new("1a1d20");

    public override void _Ready()
    {
        BuildSignals();
        GD.Print($"OWSSIGNALS signals={SignalCount} cycle={CycleSeconds:F0}s green={GreenSeconds:F0}s amber={AmberSeconds:F0}s red={CycleSeconds - GreenSeconds - AmberSeconds:F0}s");
    }

    /// <summary>Points along the traffic loops, so a junction is only signalled where the autos actually drive.</summary>
    private readonly List<Vector2> _routePoints = new();

    private void LoadRoutePoints()
    {
        var text = FileAccess.GetFileAsString("res://assets/city2/traffic.json");
        if (string.IsNullOrEmpty(text)) return;
        var json = Json.ParseString(text).AsGodotDictionary();
        foreach (var r in json["routes"].AsGodotArray())
        {
            var arr = r.AsGodotArray();
            for (int i = 1; i < arr.Count; i += 2)
            {
                var v = arr[i].AsGodotArray();
                _routePoints.Add(new Vector2((float)v[0].AsDouble(), (float)v[1].AsDouble()));
            }
        }
    }

    private bool OnARoute(Vector2 p, float within)
    {
        if (_routePoints.Count == 0) return true;
        foreach (var q in _routePoints) if (q.DistanceTo(p) <= within) return true;
        return false;
    }

    private void BuildSignals()
    {
        LoadRoutePoints();
        var text = FileAccess.GetFileAsString("res://assets/city2/people.json");
        if (string.IsNullOrEmpty(text)) return;
        var json = Json.ParseString(text).AsGodotDictionary();
        var paths = json["paths"].AsGodotArray();
        if (!json.ContainsKey("crossings")) return;
        var poleMesh = new BoxMesh { Size = new Vector3(0.12f, 3.1f, 0.12f) };
        var poleMat = new StandardMaterial3D { AlbedoColor = new Color("2c3238"), Roughness = 0.7f };
        var boxMesh = new BoxMesh { Size = new Vector3(0.78f, 2.05f, 0.30f) };
        var boxMat = new StandardMaterial3D { AlbedoColor = new Color("14181b"), Roughness = 0.8f };
        var lampMesh = new CylinderMesh { TopRadius = 0.30f, BottomRadius = 0.30f, Height = 0.05f, RadialSegments = 16 };
        int index = 0;
        foreach (var c in json["crossings"].AsGodotArray())
        {
            if (SignalCount >= MaxSignals) break;
            var d = c.AsGodotDictionary();
            int pi = (int)d["path"].AsDouble();
            int at = (int)d["at"].AsDouble();
            if (pi >= paths.Count) continue;
            var arr = paths[pi].AsGodotArray();
            if (at < 1 || at >= arr.Count) continue;
            var v0 = arr[at - 1].AsGodotArray();
            var v1 = arr[at].AsGodotArray();
            var p = new Vector2((float)v0[0].AsDouble(), (float)v0[1].AsDouble());
            var q = new Vector2((float)v1[0].AsDouble(), (float)v1[1].AsDouble());
            if (p.Length() > 560f) continue;
            if (!OnARoute(p, 11f)) continue;      // only where the vehicles drive, or the light is decoration
            var across = (q - p).Normalized();
            if (across.LengthSquared() < 0.5f) continue;
            // the pole stands at the kerb end of the crossing, so it reads as a signal for that stripe
            var poleAt = p + across * 3.4f;
            float y = MapImport.HeightAt(poleAt.X, poleAt.Y);
            // the lenses face the road they control, not a fixed world direction
            var root = new Node3D { Name = $"Signal{index}", Position = new Vector3(poleAt.X, y, poleAt.Y) };
            PolePositions.Add(root.Position);
            root.Rotation = new Vector3(0f, Mathf.Atan2(-across.X, -across.Y), 0f);
            AddChild(root);
            root.AddChild(new MeshInstance3D { Mesh = poleMesh, MaterialOverride = poleMat, Position = new Vector3(0f, 1.55f, 0f) });
            var box = new MeshInstance3D { Mesh = boxMesh, MaterialOverride = boxMat, Position = new Vector3(0f, 3.15f, 0f) };
            root.AddChild(box);
            var sig = new Sig { P = p, Offset = (index * 7) % 18 };
            sig.Red = Lamp(root, lampMesh, new Vector3(0f, 3.62f, 0.18f));
            sig.Amber = Lamp(root, lampMesh, new Vector3(0f, 3.15f, 0.18f));
            sig.Green = Lamp(root, lampMesh, new Vector3(0f, 2.68f, 0.18f));
            _signals.Add(sig);
            SignalCount++;
            index++;
        }
    }

    private static MeshInstance3D Lamp(Node3D parent, CylinderMesh mesh, Vector3 at)
    {
        // a flat lens facing the road, drawn unshaded so its colour reads at twenty metres instead of picking up the sky
        var lamp = new MeshInstance3D
        {
            Mesh = mesh,
            Position = at,
            RotationDegrees = new Vector3(90f, 0f, 0f),
            MaterialOverride = new StandardMaterial3D { AlbedoColor = DarkLamp, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded },
        };
        parent.AddChild(lamp);
        return lamp;
    }

    public override void _Process(double delta)
    {
        _t += delta;
        foreach (var s in _signals)
        {
            float phase = (float)((_t + s.Offset) % CycleSeconds);
            int state = phase < GreenSeconds ? 0 : phase < GreenSeconds + AmberSeconds ? 1 : 2;   // 0 green, 1 amber, 2 red
            Paint(s.Green, state == 0 ? LitGreen : DarkLamp);
            Paint(s.Amber, state == 1 ? LitAmber : DarkLamp);
            Paint(s.Red, state == 2 ? LitRed : DarkLamp);
        }
    }

    private static void Paint(MeshInstance3D lamp, Color colour)
    {
        if (lamp.MaterialOverride is StandardMaterial3D mat && mat.AlbedoColor == colour) return;
        bool lit = colour != DarkLamp;
        lamp.MaterialOverride = new StandardMaterial3D
        {
            AlbedoColor = lit ? colour : DarkLamp,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            EmissionEnabled = lit,
            Emission = colour,
            EmissionEnergyMultiplier = lit ? 4.0f : 0f,
        };
    }

    /// <summary>True when a vehicle at this point, heading this way, has a red light close enough to obey.</summary>
    public bool RedAhead(Vector2 lane, Vector2 dir, float reach = 12f)
    {
        foreach (var s in _signals)
        {
            float phase = (float)((_t + s.Offset) % CycleSeconds);
            if (phase < GreenSeconds + AmberSeconds) continue;    // green or amber: keep rolling
            var to = s.P - lane;
            float ahead = to.Dot(dir);
            if (ahead <= 0.2f || ahead > reach) continue;
            float side = Mathf.Abs(to.X * dir.Y - to.Y * dir.X);
            if (side < 10f) return true;
        }
        return false;
    }

    /// <summary>Probe: the junction nearest a point and whether it is red, with the crossing point.</summary>
    public bool NearestRed(Vector3 at, out Vector3 where, out Vector2 crossing)
    {
        where = Vector3.Zero; crossing = Vector2.Zero;
        float best = 1e9f; bool found = false;
        foreach (var s in _signals)
        {
            if ((float)((_t + s.Offset) % CycleSeconds) < GreenSeconds + AmberSeconds) continue;
            var p = new Vector3(s.P.X, MapImport.HeightAt(s.P.X, s.P.Y), s.P.Y);
            float d = p.DistanceTo(at);
            if (d >= best) continue;
            best = d; where = p; crossing = s.P; found = true;
        }
        return found;
    }

    /// <summary>Probe: how many junctions are red at this moment.</summary>
    public int RedCount()
    {
        int n = 0;
        foreach (var s in _signals) if ((float)((_t + s.Offset) % CycleSeconds) >= GreenSeconds + AmberSeconds) n++;
        return n;
    }

    public bool Nearest(out Vector3 where)
    {
        where = Vector3.Zero;
        float best = 1e9f;
        foreach (var s in _signals)
        {
            var p = new Vector3(s.P.X, MapImport.HeightAt(s.P.X, s.P.Y), s.P.Y);
            float d = Game != null && Game.PlayerNode != null ? p.DistanceTo(Game.PlayerNode.Position) : p.Length();
            if (d < best) { best = d; where = p; }
        }
        return best < 1e8f;
    }
}
