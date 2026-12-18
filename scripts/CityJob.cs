using Godot;

namespace OpenWorldSeries;

/// <summary>A job in the city: one passenger at a kerb who wants to go somewhere across town. He drives his own
/// vehicle, the passenger gets in and sits in the back, and at the drop he gets out and is paid. One job at a time:
/// pick up, drive, drop, done, and the next one starts a few seconds later.</summary>
public partial class CityJob : Node3D
{
    public OpenWorldSeries.Main Game;
    private CityCar _car;
    private CityTraffic _traffic;

    private Node3D _waiting;          // the passenger standing at the kerb
    private MeshInstance3D _pickupBeam, _dropBeam;
    private Label _label;
    private Label _toast;
    private float _toastT;
    private int _state;               // 0 to the pickup, 1 to the drop, 2 paid, 3 waiting for the next job
    private float _stateT;
    private int _jobs;
    private bool _started;
    private Vector3 _pickup, _drop, _pickupKerb, _dropKerb, _pickupDir, _dropDir;
    private const float KerbOffset = StreetBuilder.RoadHalf + 0.55f;   // the pavement band starts at the road edge
    private const float PickRange = 7f, DropRange = 9f;

    public Vector3 PickupPoint => _pickup;
    public Vector3 PickupKerb => _pickupKerb;
    public Vector3 DropKerb => _dropKerb;
    public Vector3 PickupDir => _pickupDir;
    public Vector3 DropDir => _dropDir;
    public Vector3 DropPoint => _drop;
    public int State => _state;
    public int JobsDone => _jobs;

    private static readonly Color BeamGreen = new(0.30f, 0.85f, 0.42f);
    private static readonly Color BeamGold = new(0.95f, 0.76f, 0.22f);

    public override void _Ready()
    {
        _car = Game.GetNodeOrNull<CityCar>("CityCar");
        _traffic = Game.GetNodeOrNull<CityTraffic>("CityTraffic");
        BuildUi();
    }

    private void BuildUi()
    {
        var layer = new CanvasLayer { Name = "JobUi" };
        AddChild(layer);
        _label = new Label { Text = "", Name = "JobText" };
        _label.AddThemeFontSizeOverride("font_size", 26);
        _label.AddThemeColorOverride("font_color", new Color(1f, 1f, 1f));
        _label.AddThemeColorOverride("font_outline_color", new Color(0f, 0f, 0f));
        _label.AddThemeConstantOverride("outline_size", 6);
        _label.SetAnchorsPreset(Control.LayoutPreset.CenterTop);
        _label.Position = new Vector2(-260, 84);
        _label.Size = new Vector2(520, 40);
        _label.HorizontalAlignment = HorizontalAlignment.Center;
        layer.AddChild(_label);
        _toast = new Label { Text = "", Name = "JobToast" };
        _toast.AddThemeFontSizeOverride("font_size", 34);
        _toast.AddThemeColorOverride("font_color", new Color(1f, 0.92f, 0.55f));
        _toast.AddThemeColorOverride("font_outline_color", new Color(0f, 0f, 0f));
        _toast.AddThemeConstantOverride("outline_size", 7);
        _toast.SetAnchorsPreset(Control.LayoutPreset.CenterTop);
        _toast.Position = new Vector2(-300, 130);
        _toast.Size = new Vector2(600, 50);
        _toast.HorizontalAlignment = HorizontalAlignment.Center;
        _toast.Visible = false;
        layer.AddChild(_toast);
    }

    /// <summary>Put the pickup a short walk from where his vehicle is parked, and the drop a good distance across
    /// town, both snapped onto the road network so a marker never stands in a building or on the pavement.</summary>
    private void StartJob(int seed)
    {
        if (_traffic == null) { GD.Print("OWSJOB no traffic: no road network to place a job on"); return; }
        var start = new Vector3(CityCar.Start.X, 0f, CityCar.Start.Z);
        float px = start.X + 10f + (seed % 3) * 6f;
        float pz = start.Z - 55f;
        _traffic.NearestRoadPoint(new Vector3(px, 0f, pz), out _pickup);
        _drop = Vector3.Zero;
        for (int tries = 0; tries < 40; tries++)
        {
            float ang = 0.6f + tries * 0.55f;
            var want = start + new Vector3(Mathf.Cos(ang) * 620f, 0f, Mathf.Sin(ang) * 620f);
            _traffic.NearestRoadPoint(want, out var cand);
            if (cand.DistanceTo(_pickup) > 480f) { _drop = cand; break; }
        }
        if (_drop == Vector3.Zero) _drop = _pickup + new Vector3(0f, 0f, 500f);

        // the kerb, not the lane: step off the centre line by the carriageway half width plus the pavement, on the
        // side the road runs, so the passenger waits where a passenger actually waits
        // both ends must stand on pavement, not on the grass the map draws beside its roads: snap the road point
        // onto a street of his own grid and step onto that street's pavement band, checked against the pavement
        // height the street builder itself reports there
        SnapToStreet(_pickup, out _pickup, out var pdir);
        SnapToStreet(_drop, out _drop, out var ddir);
        _pickupDir = pdir; _dropDir = ddir;
        _pickupKerb = Kerb(_pickup, pdir);
        _dropKerb = Kerb(_drop, ddir);
        _pickup.Y = SurfaceAt(_pickup) + 0.05f;
        _drop.Y = SurfaceAt(_drop) + 0.05f;
        _pickupKerb.Y = SurfaceAt(_pickupKerb);
        _dropKerb.Y = SurfaceAt(_dropKerb);
        if (_waiting != null) { _waiting.QueueFree(); _waiting = null; }
        _waiting = StandingFigure(seed);
        _waiting.Position = _pickupKerb;
        AddChild(_waiting);

        if (_pickupBeam != null) _pickupBeam.QueueFree();
        _pickupBeam = Beam(_pickupKerb, BeamGreen, "PickupMarker");
        AddChild(_pickupBeam);
        if (_dropBeam != null) _dropBeam.QueueFree();
        _dropBeam = Beam(_dropKerb, BeamGold, "DropMarker");
        AddChild(_dropBeam);
        _dropBeam.Visible = false;

        _state = 0;
        _stateT = 0f;
        SetLabel($"Job {_jobs + 1}: pick up the passenger {_pickup.DistanceTo(start):F0} m away");
        GD.Print($"OWSJOB kerb pickup=({_pickupKerb.X:F1},{_pickupKerb.Z:F1}) offRoad={_pickupKerb.DistanceTo(_pickup):F1}m " +
                 $"dropKerb=({_dropKerb.X:F1},{_dropKerb.Z:F1}) offRoad={_dropKerb.DistanceTo(_drop):F1}m " +
                 $"pickupPave={PaveRise(_pickupKerb):F2}m dropPave={PaveRise(_dropKerb):F2}m");
        GD.Print($"OWSJOB job={_jobs + 1} pickup=({_pickup.X:F0},{_pickup.Z:F0}) drop=({_drop.X:F0},{_drop.Z:F0}) " +
                 $"pickupToDrop={_pickup.DistanceTo(_drop):F0}m carToPickup={_pickup.DistanceTo(start):F0}m");
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        _stateT += dt;
        if (_toastT > 0f)
        {
            _toastT -= dt;
            if (_toastT <= 0f) _toast.Visible = false;
        }
        if (!_started)
        {
            if (_traffic != null && _traffic.RouteCount > 0) { _started = true; StartJob(0); }
            return;
        }
        if (_car == null) return;
        var at = _car.Position;

        switch (_state)
        {
            case 0:
                if (_car.Driving && at.DistanceTo(_pickup) < PickRange)
                {
                    _waiting.Visible = false;
                    _pickupBeam.Visible = false;
                    _dropBeam.Visible = true;
                    _car.ShowBackPassenger(true);
                    _state = 1; _stateT = 0f;
                    SetLabel("Take the passenger across town");
                    Toast("Passenger aboard");
                    GD.Print($"OWSJOB picked up at ({at.X:F0},{at.Z:F0}) drop {at.DistanceTo(_drop):F0}m away");
                }
                break;
            case 1:
                if (_car.Driving && at.DistanceTo(_drop) < DropRange)
                {
                    _dropBeam.Visible = false;
                    _car.ShowBackPassenger(false);
                    _waiting.Position = _dropKerb;
                    _waiting.Visible = true;
                    GD.Print($"OWSJOB passenger out at ({_dropKerb.X:F1},{_dropKerb.Z:F1}) " +
                             $"fromCar={_dropKerb.DistanceTo(at):F1}m");
                    _jobs++;
                    _state = 2; _stateT = 0f;
                    SetLabel("Job done");
                    Toast("+₹120  job done");
                    GD.Print($"OWSJOB dropped off job={_jobs} at ({at.X:F0},{at.Z:F0})");
                }
                break;
            case 2:
                if (_stateT > 6f)
                {
                    _waiting.Visible = false;
                    StartJob(_jobs);
                }
                break;
        }
    }

    private void SetLabel(string text) { if (_label != null) _label.Text = text; }

    private void Toast(string text)
    {
        if (_toast == null) return;
        _toast.Text = text;
        _toast.Visible = true;
        _toastT = 4.5f;
    }

    private static Vector3 Perp(Vector3 dir) => new(-dir.Z, 0f, dir.X);

    /// <summary>How far the street builder's surface stands above the map ground here: 0.24 m means pavement,
    /// 0.09 m means carriageway, 0.00 m means grass with no street on it.</summary>
    private static float PaveRise(Vector3 at) => StreetBuilder.SurfaceY(at.X, at.Z) - MapImport.HeightAt(at.X, at.Z);

    /// <summary>True where his streets put a pavement under a point, rather than the map's grass verge.</summary>
    public static bool IsPavement(float x, float z) => PaveRise(new Vector3(x, 0f, z)) >= StreetBuilder.PaveY - 0.03f;

    /// <summary>Put a road point on the nearest street of his own grid, so the pavement beside it is real.</summary>
    private static void SnapToStreet(Vector3 at, out Vector3 road, out Vector3 dir)
    {
        int bi = -1; float bd = 1e9f; bool ns = true;
        for (int i = 0; i < StreetBuilder.NsX.Length; i++)
        {
            float d = Mathf.Abs(at.X - StreetBuilder.NsX[i]);
            if (d < bd) { bd = d; bi = i; ns = true; }
        }
        for (int i = 0; i < StreetBuilder.EwZ.Length; i++)
        {
            float d = Mathf.Abs(at.Z - StreetBuilder.EwZ[i]);
            if (d < bd) { bd = d; bi = i; ns = false; }
        }
        if (ns)
        {
            road = new Vector3(StreetBuilder.NsX[bi], 0f, at.Z);
            dir = new Vector3(0f, 0f, 1f);
        }
        else
        {
            road = new Vector3(at.X, 0f, StreetBuilder.EwZ[bi]);
            dir = new Vector3(1f, 0f, 0f);
        }
    }

    /// <summary>The pavement point beside a road point: the pavement band of that street, on whichever side has
    /// one, so the passenger waits on stone and not on grass.</summary>
    private static Vector3 Kerb(Vector3 road, Vector3 dir)
    {
        var p = Perp(dir);
        float off = StreetBuilder.RoadHalf + StreetBuilder.PavementWidth * 0.5f;
        var a = road + p * off;
        var b = road - p * off;
        bool pa = IsPavement(a.X, a.Z), pb = IsPavement(b.X, b.Z);
        var pick = pa ? a : pb ? b : a;
        pick.Y = 0f;
        GD.Print($"OWSJOB kerbside road=({road.X:F1},{road.Z:F1}) off={off:F2}m sideA={pa} sideB={pb}");
        return pick;
    }


    private float SurfaceAt(Vector3 at) => StreetBuilder.SurfaceY(at.X, at.Z);

    private static MeshInstance3D Beam(Vector3 at, Color col, string name)
    {
        var mat = new StandardMaterial3D
        {
            AlbedoColor = new Color(col.R, col.G, col.B, 0.55f),
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        };
        var mi = new MeshInstance3D
        {
            Name = name,
            Mesh = new CylinderMesh { TopRadius = 0.12f, BottomRadius = 0.12f, Height = 4.5f },
            MaterialOverride = mat,
            Position = at + new Vector3(0f, 2.25f, 0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        // a ring on the ground at its foot, so the waypoint is marked without a pillar standing in the street
        var ringMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(col.R, col.G, col.B, 0.8f),
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        };
        var ring = new MeshInstance3D
        {
            Name = "Ring",
            Mesh = new TorusMesh { InnerRadius = 1.15f, OuterRadius = 1.45f, RingSegments = 24, Rings = 8 },
            MaterialOverride = ringMat,
            Position = at + new Vector3(0f, 0.12f, 0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        mi.AddChild(ring);
        return mi;
    }

    /// <summary>The passenger at the kerb: a standing figure, not the seated driver shape, so nobody reads him as
    /// already in a vehicle.</summary>
    private static Node3D StandingFigure(int seed)
    {
        var root = new Node3D { Name = "Passenger" };
        var shirt = seed % 2 == 0 ? new Color(0.72f, 0.30f, 0.26f) : new Color(0.26f, 0.42f, 0.62f);
        var cloth = new StandardMaterial3D { AlbedoColor = shirt, Roughness = 0.9f };
        var trouser = new StandardMaterial3D { AlbedoColor = new Color(0.24f, 0.26f, 0.30f), Roughness = 0.95f };
        var skin = new StandardMaterial3D { AlbedoColor = new Color(0.55f, 0.39f, 0.26f), Roughness = 0.8f };
        var hair = new StandardMaterial3D { AlbedoColor = new Color(0.07f, 0.06f, 0.05f), Roughness = 1f };
        void Part(StandardMaterial3D mat, Vector3 size, Vector3 at)
        {
            root.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = size }, MaterialOverride = mat, Position = at });
        }
        Part(trouser, new Vector3(0.15f, 0.78f, 0.16f), new Vector3(-0.10f, 0.39f, 0f));
        Part(trouser, new Vector3(0.15f, 0.78f, 0.16f), new Vector3(0.10f, 0.39f, 0f));
        Part(cloth, new Vector3(0.40f, 0.52f, 0.24f), new Vector3(0f, 1.02f, 0f));
        Part(skin, new Vector3(0.18f, 0.20f, 0.18f), new Vector3(0f, 1.40f, 0f));
        Part(hair, new Vector3(0.19f, 0.08f, 0.19f), new Vector3(0f, 1.51f, 0f));
        Part(cloth, new Vector3(0.11f, 0.44f, 0.13f), new Vector3(-0.26f, 1.00f, 0f));
        Part(cloth, new Vector3(0.11f, 0.44f, 0.13f), new Vector3(0.26f, 1.00f, 0f));
        Part(skin, new Vector3(0.10f, 0.10f, 0.10f), new Vector3(-0.26f, 0.74f, 0f));
        Part(skin, new Vector3(0.10f, 0.10f, 0.10f), new Vector3(0.26f, 0.74f, 0f));
        return root;
    }
}
