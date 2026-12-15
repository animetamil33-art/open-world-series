using Godot;
using System;
using System.Collections.Generic;

namespace OpenWorldSeries;

/// <summary>The drivable car. It rides the surface the player walks on (his roads where there is a road, the
/// town ground where there is pavement) and stops against boxes generated from his buildings.</summary>
public partial class CityCar : Node3D
{
    public OpenWorldSeries.Main Game;
    public float Speed;
    public bool Driving;
    /// <summary>Probe only: hold the throttle down so a frame can be taken at speed.</summary>
    public bool Autodrive;
    private float _yaw;
    private Vector3 _pos;
    private bool _eHeld;
    private readonly List<(Vector3 min, Vector3 max)> _boxes = new();
    private byte[] _wall;
    private int _gridN;
    private float _gridCell, _gridOrigin;
    public int BuildingClusters => _boxes.Count;
    private Node3D _body;

    public const float MaxSpeed = 22.0f;
    private const float Accel = 7.0f, BrakeF = 16.0f, Drag = 1.8f, SteerRate = 1.5f;
    private const float HalfW = 0.95f, HalfL = 2.2f, RideHeight = 0.55f;

    public static readonly Vector3 Start = new Vector3(-186.0f, 0f, -20.0f);
    public const float StartYawDeg = 180.0f;  // Godot looks down -Z, so 180 faces +Z, down this street

    public override void _Ready()
    {
        _pos = new Vector3(Start.X, 0f, Start.Z);
        _yaw = Mathf.DegToRad(StartYawDeg);
        BuildCar();
        LoadBoxes();
        Apply();
    }

    private void LoadBoxes()
    {
        var text = FileAccess.GetFileAsString("res://assets/city/buildings.json");
        if (string.IsNullOrEmpty(text)) { GD.Print("OWSCAR no building boxes"); return; }
        var json = Json.ParseString(text).AsGodotDictionary();
        foreach (var b in json["boxes"].AsGodotArray())
        {
            var d = b.AsGodotDictionary();
            var mn = d["min"].AsGodotArray();
            var mx = d["max"].AsGodotArray();
            _boxes.Add((new Vector3((float)mn[0].AsDouble(), (float)mn[1].AsDouble(), (float)mn[2].AsDouble()),
                        new Vector3((float)mx[0].AsDouble(), (float)mx[1].AsDouble(), (float)mx[2].AsDouble())));
        }
        var meta = FileAccess.GetFileAsString("res://assets/city/buildings_grid.json");
        var raw = FileAccess.GetFileAsBytes("res://assets/city/buildings_grid.bin");
        if (!string.IsNullOrEmpty(meta) && raw != null && raw.Length > 0)
        {
            var m = Json.ParseString(meta).AsGodotDictionary();
            _gridN = (int)m["n"].AsDouble();
            _gridCell = (float)m["cell"].AsDouble();
            _gridOrigin = (float)m["origin"].AsDouble();
            _wall = raw;
            int walls = 0;
            foreach (var c in raw) if (c != 0) walls++;
            GD.Print($"OWSCAR buildingBoxes={_boxes.Count} wallGrid={_gridN}x{_gridN}@{_gridCell}m walls={walls} ({100f * walls / (_gridN * _gridN):F1}% of the town)");
        }
        else GD.Print($"OWSCAR buildingBoxes={_boxes.Count} no wall grid");
    }

    private void BuildCar()
    {
        _body = new Node3D { Name = "Body" };
        AddChild(_body);
        var paint = new StandardMaterial3D { AlbedoColor = new Color(0.62f, 0.13f, 0.12f), Roughness = 0.35f, Metallic = 0.35f };
        var glass = new StandardMaterial3D { AlbedoColor = new Color(0.10f, 0.13f, 0.16f), Roughness = 0.15f, Metallic = 0.2f };
        var rubber = new StandardMaterial3D { AlbedoColor = new Color(0.05f, 0.05f, 0.06f), Roughness = 0.95f };
        Box(new Vector3(1.85f, 0.62f, 4.35f), new Vector3(0f, 0.62f, 0f), paint);
        Box(new Vector3(1.66f, 0.55f, 2.30f), new Vector3(0f, 1.14f, -0.15f), paint);
        Box(new Vector3(1.60f, 0.42f, 2.05f), new Vector3(0f, 1.20f, -0.15f), glass);
        Box(new Vector3(1.70f, 0.16f, 0.16f), new Vector3(0f, 0.55f, -2.16f), paint);
        Box(new Vector3(1.70f, 0.16f, 0.16f), new Vector3(0f, 0.55f, 2.16f), paint);
        foreach (var xz in new[] { (-0.86f, -1.42f), (0.86f, -1.42f), (-0.86f, 1.42f), (0.86f, 1.42f) })
        {
            var wheel = new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.36f, BottomRadius = 0.36f, Height = 0.26f, RadialSegments = 12 },
                MaterialOverride = rubber,
                RotationDegrees = new Vector3(0f, 0f, 90f),
                Position = new Vector3(xz.Item1, 0.36f, xz.Item2),
            };
            _body.AddChild(wheel);
        }
    }

    private void Box(Vector3 size, Vector3 centre, Material mat)
    {
        _body.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = size }, MaterialOverride = mat, Position = centre });
    }

    private void Apply()
    {
        Position = _pos;
        Rotation = new Vector3(0f, _yaw, 0f);
    }

    private float SurfaceAt(float x, float z) => MapImport.HeightAt(x, z);

    /// <summary>Put the car back on the surface; called once the city map is the active one.</summary>
    public void SnapToSurface()
    {
        _pos.Y = SurfaceAt(_pos.X, _pos.Z) + RideHeight;
        Apply();
    }

    private bool WallAt(float x, float z)
    {
        if (_wall == null) return false;
        int i = Mathf.FloorToInt((x - _gridOrigin) / _gridCell);
        int j = Mathf.FloorToInt((z - _gridOrigin) / _gridCell);
        if (i < 0 || j < 0 || i >= _gridN || j >= _gridN) return false;
        return _wall[j * _gridN + i] != 0;
    }

    /// <summary>True when any part of the car's footprint lands on a wall cell.</summary>
    private bool Blocked(Vector3 at, float yaw)
    {
        if (_wall != null)
        {
            float sn = Mathf.Sin(yaw), cs = Mathf.Cos(yaw);
            float gx = Mathf.Abs(cs) * HalfW + Mathf.Abs(sn) * HalfL;
            float gz = Mathf.Abs(sn) * HalfW + Mathf.Abs(cs) * HalfL;
            for (float dx = -gx; dx <= gx + 0.01f; dx += 0.6f)
                for (float dz = -gz; dz <= gz + 0.01f; dz += 0.6f)
                    if (WallAt(at.X + dx, at.Z + dz)) return true;
            return false;
        }
        float s = Mathf.Sin(yaw), c = Mathf.Cos(yaw);
        float ex = Mathf.Abs(c) * HalfW + Mathf.Abs(s) * HalfL;
        float ez = Mathf.Abs(s) * HalfW + Mathf.Abs(c) * HalfL;
        var lo = new Vector3(at.X - ex, at.Y - RideHeight + 0.2f, at.Z - ez);
        var hi = new Vector3(at.X + ex, at.Y + 1.9f, at.Z + ez);
        foreach (var b in _boxes)
        {
            if (hi.X > b.min.X && lo.X < b.max.X && hi.Y > b.min.Y && lo.Y < b.max.Y && hi.Z > b.min.Z && lo.Z < b.max.Z) return true;
        }
        return false;
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        bool eNow = Input.IsKeyPressed(Key.E);
        bool eEdge = eNow && !_eHeld;
        _eHeld = eNow;

        if (!Driving)
        {
            var p = Game.PlayerNode.Position;
            float d = new Vector2(p.X - _pos.X, p.Z - _pos.Z).Length();
            if (d < 4.0f && eEdge) Enter();
            return;
        }
        if (eEdge) { Exit(); return; }

        float throttle = Autodrive ? 1f : 0f, steer = 0f;
        if (Autodrive) { if (Input.IsKeyPressed(Key.A) || Input.IsKeyPressed(Key.Left)) steer += 1f; }
        if (Input.IsKeyPressed(Key.W) || Input.IsKeyPressed(Key.Up)) throttle += 1f;
        if (Input.IsKeyPressed(Key.S) || Input.IsKeyPressed(Key.Down)) throttle -= 1f;
        if (Input.IsKeyPressed(Key.A) || Input.IsKeyPressed(Key.Left)) steer += 1f;
        if (Input.IsKeyPressed(Key.D) || Input.IsKeyPressed(Key.Right)) steer -= 1f;

        if (throttle > 0f) Speed += Accel * dt;
        else if (throttle < 0f) Speed -= BrakeF * dt;
        else Speed -= Mathf.Sign(Speed) * Mathf.Min(Mathf.Abs(Speed), Drag * dt);
        Speed = Mathf.Clamp(Speed, -6f, MaxSpeed);

        float grip = Mathf.Clamp(Mathf.Abs(Speed) / 6f, 0f, 1f);
        _yaw += steer * SteerRate * grip * dt * Mathf.Sign(Speed);

        var fwd = new Vector3(-Mathf.Sin(_yaw), 0f, -Mathf.Cos(_yaw));
        var next = _pos + fwd * Speed * dt;
        if (Mathf.Abs(next.X) > 1180f || Mathf.Abs(next.Z) > 1180f) { Speed = 0f; next = _pos; }   // the map ends here
        next.Y = SurfaceAt(next.X, next.Z) + RideHeight;
        if (Blocked(next, _yaw))
        {
            Speed = 0f;
        }
        else
        {
            float ahead = SurfaceAt(next.X + fwd.X * 2f, next.Z + fwd.Z * 2f);
            float behind = SurfaceAt(next.X - fwd.X * 2f, next.Z - fwd.Z * 2f);
            float pitch = Mathf.Atan2(behind - ahead, 4f);
            _pos = next;
            Position = _pos;
            Rotation = new Vector3(pitch, _yaw, 0f);
        }

        // the game's third-person rig sits a few metres behind the player node, so putting the node behind
        // the car is what makes the camera sit behind the car rather than on its roof
        Game.PlayerNode.Position = _pos - fwd * 4.2f + new Vector3(0f, 1.5f, 0f);
        Game.PlayerNode.Yaw = _yaw;
    }

    public void Enter()
    {
        Driving = true;
        Game.PlayerNode.GetNodeOrNull<Node3D>("ExplorerBody")?.Hide();
        Game.PlayerNode.Position = _pos + new Vector3(0f, 1.4f, 0f);
        Game.PlayerNode.Yaw = _yaw;
        GD.Print($"OWSCAR entered at ({_pos.X:F1},{_pos.Y:F2},{_pos.Z:F1})");
    }

    public void Exit()
    {
        Driving = false;
        Speed = 0f;
        Game.PlayerNode.GetNodeOrNull<Node3D>("ExplorerBody")?.Show();
        var side = new Vector3(Mathf.Cos(_yaw), 0f, -Mathf.Sin(_yaw)) * 1.6f;
        var at = _pos + side;
        Game.PlayerNode.Position = new Vector3(at.X, SurfaceAt(at.X, at.Z) + WorldSettings.EyeHeight, at.Z);
        GD.Print($"OWSCAR exited at ({at.X:F1},{at.Z:F1})");
    }
}
