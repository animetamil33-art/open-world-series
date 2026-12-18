using Godot;
using System;
using System.Collections.Generic;

namespace OpenWorldSeries;

/// <summary>The drivable car. It rides the surface the player walks on (his roads where there is a road, the
/// town ground where there is pavement) and stops against boxes generated from his buildings.</summary>
public partial class CityCar : Node3D
{
    public OpenWorldSeries.Main Game;
    public CityTraffic Traffic;
    public float Speed;
    public bool Driving;
    /// <summary>Probe only: hold the throttle down so a frame can be taken at speed.</summary>
    public bool Autodrive;
    /// <summary>Drive the auto instead of the car: his rickshaw model, and the camera rig dropped to a cab's height
    /// so he sits in the auto rather than looking down on it from above the roof.</summary>
    public bool IsAuto;
    private float CamBack => IsAuto ? 4.8f : 6.5f;
    private float CamUp => IsAuto ? 2.55f : 2.6f;
    /// <summary>The auto's cab is open at the side, so its chase camera sits a little off the centre line: from
    /// directly behind, the body hides everybody inside it, the driver included.</summary>
    private float CamSide => IsAuto ? -2.35f : 0f;
    private float _yaw;
    private Vector3 _pos;
    private bool _eHeld;
    private readonly List<(Vector3 min, Vector3 max)> _boxes = new();
    private byte[] _wall;
    private int _gridN;
    private float _gridCell, _gridOrigin;
    public int BuildingClusters => _boxes.Count;
    private Node3D _body;
    private Node3D _seated;

    public const float MaxSpeed = 22.0f;
    private const float Accel = 7.0f, BrakeF = 16.0f, Drag = 1.8f, SteerRate = 1.5f;
    private const float HalfW = 0.95f, HalfL = 2.2f, RideHeight = 0.55f;

    public static readonly Vector3 Start = new Vector3(-186.0f, 0f, -20.0f);
    public const float StartYawDeg = 180.0f;  // Godot looks down -Z, so 180 faces +Z, down this street

    public override void _Ready()
    {
        // the auto is the vehicle he drives: three builds of work have gone into it being his vehicle, so it is
        // the default rather than a probe flag. --owsauto still turns on the autodrive used for the driving shots.
        IsAuto = true;
        if (System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--owsauto") >= 0) Autodrive = true;
        _pos = new Vector3(Start.X, 0f, Start.Z);
        _yaw = Mathf.DegToRad(StartYawDeg);
        BuildCar();
        BuildCarButtons();
        LoadBoxes();
        Apply();
    }

    private void LoadBoxes()
    {
        var text = FileAccess.GetFileAsString("res://assets/city2/buildings.json");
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
        var meta = FileAccess.GetFileAsString("res://assets/city2/buildings_grid.json");
        var raw = FileAccess.GetFileAsBytes("res://assets/city2/buildings_grid.bin");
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

    private readonly List<MeshInstance3D> _wheels = new();

    /// <summary>His own car, from the parts and colours his generator uses for the parked cars: body
    /// 4.5 x 0.7 x 1.9, cabin 2.4 x 0.62 x 1.7 in #25323d at 90 percent of the body colour, four wheels
    /// 0.75 x 0.7 x 0.3 in #161616 at 1.4 and 0.85 offsets.</summary>
    private void BuildCar()
    {
        _body = new Node3D { Name = "Body" };
        AddChild(_body);
        if (IsAuto)
        {
            var art = VehicleArt.Get("rickshaw");
            if (art != null)
            {
                // the rear stays closed: the comparison run of 18 Dec showed the closed back reads better from
                // behind and from the side, so the opened body is kept only behind a probe flag
                bool open = System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--owsopen") >= 0;
                var autoMi = new MeshInstance3D { Mesh = open ? OpenAutoRear(art.Mesh) : art.Mesh };
                if (System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--owsnoshadow") >= 0)
                { autoMi.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off; GD.Print("OWSCAR auto shadow off"); }
                _body.AddChild(autoMi);
                if (open) AddAutoRear(_body);
                // the rickshaw model faces +Z; the car drives toward -Z, so turn the whole visual body round, and the
                // seated driver with it, or he sits facing backwards
                _body.RotationDegrees = new Vector3(0f, 180f, 0f);
                if (System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--owsmeshdump") >= 0)
                {
                    int nSurf = art.Mesh.GetSurfaceCount();
                    for (int s = 0; s < nSurf; s++)
                    {
                        var arr2 = art.Mesh.SurfaceGetArrays(s);
                        var vs2 = (Vector3[])arr2[(int)Mesh.ArrayType.Vertex];
                        var cs2 = (Color[])arr2[(int)Mesh.ArrayType.Color];
                        var bb = new Aabb(vs2[0], Vector3.Zero);
                        float r = 0f, g = 0f, b2 = 0f;
                        foreach (var v in vs2) bb = bb.Expand(v);
                        if (cs2 != null) foreach (var c in cs2) { r += c.R; g += c.G; b2 += c.B; }
                        int n = vs2.Length;
                        GD.Print($"OWSMESH surface {s} verts={n} box=({bb.Size.X:F2},{bb.Size.Y:F2},{bb.Size.Z:F2}) " +
                                 $"min=({bb.Position.X:F2},{bb.Position.Y:F2},{bb.Position.Z:F2}) " +
                                 $"meanCol=({r / n:F2},{g / n:F2},{b2 / n:F2}) cols={(cs2 != null)}");
                    }
                }
                if (System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--owsrear") >= 0)
                {
                    // where the auto's own body stands above seat height, slab by slab along its length, so a
                    // rear window can be cut at a measured place instead of a guessed one
                    var ra = art.Mesh.SurfaceGetArrays(0);
                    var rv = (Vector3[])ra[(int)Mesh.ArrayType.Vertex];
                    for (float z0 = -1.4f; z0 < 1.5f; z0 += 0.2f)
                    {
                        int n = 0; float lo = 9f, hi = -9f;
                        for (int i = 0; i + 2 < rv.Length; i += 3)
                        {
                            var c = (rv[i] + rv[i + 1] + rv[i + 2]) / 3f;
                            if (c.Z < z0 || c.Z >= z0 + 0.2f || c.Y < 0.85f) continue;
                            n++; lo = Mathf.Min(lo, c.Y); hi = Mathf.Max(hi, c.Y);
                        }
                        GD.Print($"OWSREAR z={z0:F2}..{z0 + 0.2f:F2} trisAboveSeat={n} yRange={(n > 0 ? $"{lo:F2}..{hi:F2}" : "none")}");
                    }
                }
                if (System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--owsseatmap") >= 0)
                {
                    var arr = art.Mesh.SurfaceGetArrays(0);
                    var vs = (Vector3[])arr[(int)Mesh.ArrayType.Vertex];
                    for (float z0 = -1.5f; z0 < 1.5f; z0 += 0.25f)
                    {
                        float top = -9f; int n = 0; float ysum = 0f;
                        foreach (var v in vs)
                            if (v.Z >= z0 && v.Z < z0 + 0.25f && Mathf.Abs(v.X) < 0.55f && v.Y > 0.2f)
                            { n++; ysum += v.Y; if (v.Y > top) top = v.Y; }
                        GD.Print($"OWSSEATMAP z {z0:F2}..{z0 + 0.25f:F2} verts={n} topY={(n > 0 ? top : 0f):F2} meanY={(n > 0 ? ysum / n : 0f):F2}");
                    }
                }
                GD.Print($"OWSCAR auto mesh tris={art.Triangles} box=({art.Box.Size.X:F2},{art.Box.Size.Y:F2},{art.Box.Size.Z:F2})m");
                return;
            }
            GD.Print("OWSCAR auto model did not load, building the car instead");
        }
        var bodyColour = new Color("8c2f2f");
        var paint = new StandardMaterial3D { AlbedoColor = bodyColour, Roughness = 0.45f, Metallic = 0.25f };
        var cabinMat = new StandardMaterial3D { AlbedoColor = bodyColour.Lerp(new Color("25323d"), 0.9f), Roughness = 0.25f, Metallic = 0.15f };
        var rubber = new StandardMaterial3D { AlbedoColor = new Color("161616"), Roughness = 0.95f };
        Box(new Vector3(1.9f, 0.7f, 4.5f), new Vector3(0f, 0.80f, 0f), paint);
        Box(new Vector3(1.7f, 0.62f, 2.4f), new Vector3(0f, 1.44f, -0.1f), cabinMat);
        foreach (var xz in new[] { (-0.92f, -1.4f), (0.92f, -1.4f), (-0.92f, 1.4f), (0.92f, 1.4f) })
        {
            var wheel = new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.375f, BottomRadius = 0.375f, Height = 0.3f, RadialSegments = 14 },
                MaterialOverride = rubber,
                RotationDegrees = new Vector3(0f, 0f, 90f),
                Position = new Vector3(xz.Item1, 0.375f, xz.Item2),
            };
            _body.AddChild(wheel);
            _wheels.Add(wheel);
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

    public bool EnterVisible => _enter != null && _enter.Visible;
    public bool GetOutVisible => _getOut != null && _getOut.Visible;

    public float CarX => _pos.X;
    public float CarZ => _pos.Z;
    public float CarYaw => Mathf.RadToDeg(_yaw);

    /// <summary>Put the car back where the save left it.</summary>
    public void Restore(float x, float z, float yawDeg)
    {
        _pos = new Vector3(x, SurfaceAt(x, z) + RideHeight, z);
        _yaw = Mathf.DegToRad(yawDeg);
        Apply();
    }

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
        if (Traffic != null && Traffic.Blocks(at)) return true;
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
            if (_cooldown > 0f) _cooldown -= dt;
            // an ENTER button while he is near the car, and nothing automatic: walking past a parked car must
            // not take him over with no control on screen to explain it
            // appear at 6 m, stay until he is 8 m away, so it never flickers at the threshold
            bool near = d < (_enterShown ? EnterRange + 2f : EnterRange) && _cooldown <= 0f;
            if (near != _enterShown) { _enterShown = near; ShowEnter(near); }
            if (near && eEdge) Enter();
            return;
        }
        if (eEdge) { Exit(); return; }

        float stickX = Game.PlayerNode.MoveX, stickY = Game.PlayerNode.MoveY;
        float throttle = Autodrive ? 1f : Mathf.Clamp(-stickY, -1f, 1f);
        float steer = Mathf.Clamp(-stickX, -1f, 1f);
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
            foreach (var w in _wheels) w.RotateX(Speed * dt / 0.375f);
        }

        // the game's third-person rig sits a few metres behind the player node, so putting the node behind
        // the car is what makes the camera sit behind the car rather than on its roof
        var camRight = new Vector3(Mathf.Cos(_yaw), 0f, -Mathf.Sin(_yaw));
        Game.PlayerNode.Position = _pos - fwd * CamBack + camRight * CamSide + new Vector3(0f, CamUp, 0f);
        Game.PlayerNode.Yaw = _yaw;
    }

    private float _cooldown;
    private Button _getOut, _enter;
    private bool _enterShown;
    /// <summary>How close he has to be for the ENTER button to appear: close enough to see it before he is in,
    /// and it goes away again past 8 m so it is never on screen when it would do nothing.</summary>
    public const float EnterRange = 6.0f;

    private void BuildCarButtons()
    {
        var layer = new CanvasLayer { Name = "CarUi" };
        AddChild(layer);
        _enter = new Button { Text = "ENTER", CustomMinimumSize = new Vector2(120, 64) };
        _enter.SetAnchorsPreset(Control.LayoutPreset.BottomRight);
        _enter.Position = new Vector2(-150, -110);
        _enter.Size = new Vector2(120, 64);
        _enter.Visible = false;
        _enter.Pressed += Enter;
        layer.AddChild(_enter);
        _getOut = new Button { Text = "GET OUT", CustomMinimumSize = new Vector2(120, 64) };
        _getOut.SetAnchorsPreset(Control.LayoutPreset.BottomRight);
        _getOut.Position = new Vector2(-150, -110);
        _getOut.Size = new Vector2(120, 64);
        _getOut.Visible = false;
        _getOut.Pressed += Exit;
        layer.AddChild(_getOut);
    }

    private void ShowEnter(bool on)
    {
        if (_enter == null) return;
        _enter.Visible = on && !Driving;
    }

    public void Enter()
    {
        Driving = true;
        if (_getOut == null) BuildCarButtons();
        _enter.Visible = false;
        _getOut.Visible = true;
        Game.PlayerNode.GetNodeOrNull<Node3D>("ExplorerBody")?.Hide();
        // his own body in the driver's seat while he drives the auto, so he is sitting in it and not walking
        // through it: the same seated figure the traffic autos use, in the same seat
        if (IsAuto && _body != null)
        {
            if (_seated == null)
            {
                _seated = CityTraffic.DriverFigure(0, new Vector3(0f, 0.52f, -0.08f));
                _seated.Name = "SeatedPlayer";
                // he sits inside the cab, so his boxes must not throw a shadow of their own: they are the only
                // shadow caster above the road there and the sun throws that shadow out behind the auto as a
                // detached dark blob on the tarmac
                foreach (var c in _seated.GetChildren()) if (c is GeometryInstance3D gi) gi.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
                _body.AddChild(_seated);
            }
            _seated.Visible = true;
        }
        Game.PlayerNode.Position = _pos + new Vector3(0f, 1.4f, 0f);
        Game.PlayerNode.Yaw = _yaw;
        GD.Print($"OWSCAR entered at ({_pos.X:F1},{_pos.Y:F2},{_pos.Z:F1})");
    }



    /// <summary>The auto's rear opened properly. The model is one closed shell, so the panel above the seat line is
    /// taken out of the mesh and replaced with a built rear wall that has a window in it: a frame, a roof edge and
    /// inner walls, so looking through the opening shows an interior and a seat back rather than the inside of a
    /// shell. Measured on the model: the rear panel is the body work between z -1.40 and -1.00 above seat height,
    /// 464 triangles spanning y 0.87..1.57, and the shell is 1.44 wide, 1.65 tall, 2.89 long.</summary>
    private static Color _autoBodyColour = new(0.93f, 0.78f, 0.12f);
    private static Vector3 _bodySum;
    private static int _bodyN;

    private static Mesh OpenAutoRear(Mesh src)
    {
        try
        {
            var arrays = src.SurfaceGetArrays(0);
            var verts = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            var cols = arrays[(int)Mesh.ArrayType.Color].AsColorArray();
            var norms = arrays[(int)Mesh.ArrayType.Normal].AsVector3Array();
            var idx = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
            if (verts == null || verts.Length < 3) return src;
            bool indexed = idx != null && idx.Length > 0;
            int count = indexed ? idx.Length : verts.Length;
            var st = new SurfaceTool();
            st.Begin(Mesh.PrimitiveType.Triangles);
            int cut = 0;
            _bodySum = Vector3.Zero; _bodyN = 0;
            for (int t = 0; t + 2 < count; t += 3)
            {
                int a = indexed ? idx[t] : t, b = indexed ? idx[t + 1] : t + 1, c = indexed ? idx[t + 2] : t + 2;
                if (a >= verts.Length || b >= verts.Length || c >= verts.Length) continue;
                var cen = (verts[a] + verts[b] + verts[c]) / 3f;
                // the colour of the very panel that comes out, so the wall that replaces it matches what was there
                if (cols != null && a < cols.Length && cen.Z < -1.02f && cen.Z > -1.45f && cen.Y > 0.90f && cen.Y < 1.44f && Mathf.Abs(cen.X) < 0.50f)
                {
                    var c0 = cols[a];
                    _bodySum += new Vector3(c0.R, c0.G, c0.B); _bodyN++;
                }
                if (cen.Z < -1.02f && cen.Z > -1.45f && cen.Y > 0.90f && cen.Y < 1.44f && Mathf.Abs(cen.X) < 0.50f)
                {
                    cut++;
                    continue;
                }
                var n = norms != null && a < norms.Length ? norms[a] : (verts[b] - verts[a]).Cross(verts[c] - verts[a]).Normalized();
                var col = cols != null && a < cols.Length ? cols[a] : Colors.White;
                st.SetColor(col); st.SetNormal(n);
                st.AddVertex(verts[a]); st.AddVertex(verts[b]); st.AddVertex(verts[c]);
            }
            var mesh = st.Commit();
            if (mesh == null || mesh.GetSurfaceCount() == 0) { GD.Print("OWSCAR rear opening failed, body kept closed"); return src; }
            if (_bodyN > 0) { var m = _bodySum / _bodyN; _autoBodyColour = new Color(m.X, m.Y, m.Z); }
            GD.Print($"OWSCAR rear body colour=({_autoBodyColour.R:F2},{_autoBodyColour.G:F2},{_autoBodyColour.B:F2}) from {_bodyN} tris");
            mesh.SurfaceSetMaterial(0, new StandardMaterial3D { VertexColorUseAsAlbedo = true, Roughness = 0.6f, Metallic = 0.1f });
            GD.Print($"OWSCAR rear opening cut={cut} tris kept={count / 3 - cut} of {count / 3}");
            return mesh;
        }
        catch (System.Exception e)
        {
            GD.Print($"OWSCAR rear opening failed: {e.Message}");
            return src;
        }
    }

    /// <summary>The rear wall with its window, the roof edge over it, and the cab's own inside, built in the same
    /// place as the panel that came out so the silhouette he drives behind does not change.</summary>
    private static void AddAutoRear(Node3D body)
    {
        var yellow = new StandardMaterial3D { AlbedoColor = _autoBodyColour, Roughness = 0.62f, Metallic = 0.05f };
        var dark = new StandardMaterial3D { AlbedoColor = new Color(0.20f, 0.20f, 0.19f), Roughness = 0.95f };
        var cushion = new StandardMaterial3D { AlbedoColor = new Color(0.30f, 0.24f, 0.20f), Roughness = 1f };
        // the frame is the body's own yellow, a shade deeper, so the opening reads from behind without putting a
        // red stripe on the outside of an auto that has no red on it
        var frame = new StandardMaterial3D
        {
            AlbedoColor = new Color(_autoBodyColour.R * 0.78f, _autoBodyColour.G * 0.72f, _autoBodyColour.B * 0.55f),
            Roughness = 0.7f,
        };
        void Box(StandardMaterial3D mat, Vector3 size, Vector3 at)
        {
            body.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = size }, MaterialOverride = mat, Position = at });
        }
        const float zWall = -1.31f;
        // the wall around the window: a rail under it, a rail over it, two posts, and the roof edge on top
        Box(yellow, new Vector3(1.00f, 0.16f, 0.09f), new Vector3(0f, 0.88f, zWall));
        Box(yellow, new Vector3(1.00f, 0.10f, 0.09f), new Vector3(0f, 1.42f, zWall));
        Box(yellow, new Vector3(0.14f, 0.52f, 0.09f), new Vector3(-0.43f, 1.15f, zWall));
        Box(yellow, new Vector3(0.14f, 0.52f, 0.09f), new Vector3(0.43f, 1.15f, zWall));
        // a painted frame round the opening, so the edge reads as a window and not as a cut
        Box(frame, new Vector3(0.74f, 0.05f, 0.11f), new Vector3(0f, 0.97f, zWall));
        Box(frame, new Vector3(0.74f, 0.05f, 0.11f), new Vector3(0f, 1.37f, zWall));
        Box(frame, new Vector3(0.05f, 0.42f, 0.11f), new Vector3(-0.36f, 1.17f, zWall));
        Box(frame, new Vector3(0.05f, 0.42f, 0.11f), new Vector3(0.36f, 1.17f, zWall));
        // the cab inside: a floor, two side panels and the seat back behind the passenger, so the opening looks
        // into a vehicle rather than through it
        Box(dark, new Vector3(1.24f, 0.08f, 1.70f), new Vector3(0f, 0.30f, -0.45f));
        // the cab's own rear corner, behind the right half of the window, so looking in shows trim and not the
        // street through the far side of an open cab
        Box(dark, new Vector3(0.34f, 0.50f, 0.06f), new Vector3(0.39f, 1.14f, -1.18f));
        // the far side of the cab above the waistline, so the window looks into the vehicle instead of through it
        Box(dark, new Vector3(0.06f, 0.42f, 1.30f), new Vector3(-0.58f, 1.02f, -0.52f));
        Box(cushion, new Vector3(1.10f, 0.34f, 0.12f), new Vector3(0f, 0.70f, -1.02f));
        Box(cushion, new Vector3(1.10f, 0.12f, 0.48f), new Vector3(0f, 0.52f, -0.76f));
    }

    private Node3D _backPassenger;

    /// <summary>A passenger in the back seat, behind the driver, so a job has somebody visibly riding with him.
    /// The seat is behind the driver's: the driver sits 0.08 m back of the cab centre, the passenger 0.9 m.</summary>
    public void ShowBackPassenger(bool on)
    {
        if (on && _backPassenger == null && _body != null)
        {
            _backPassenger = CityTraffic.DriverFigure(3, new Vector3(0f, 0.52f, -0.75f));
            _backPassenger.Name = "BackPassenger";
            foreach (var c in _backPassenger.GetChildren())
                if (c is GeometryInstance3D gi) gi.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            _body.AddChild(_backPassenger);
        }
        if (_backPassenger != null) _backPassenger.Visible = on;
    }

    /// <summary>Probe only: hide the get-out button, which sits over the cab in a photograph.</summary>
    public void ProbeHideUi() { if (_getOut != null) _getOut.Visible = false; }

    /// <summary>Probe only: drive the auto rather than the car, rebuilt now, so the job frames show the vehicle he
    /// actually drives.</summary>
    public void ProbeUseAuto()
    {
        IsAuto = true;
        if (_body != null) { _body.QueueFree(); _body = null; }
        _wheels.Clear();
        BuildCar();
    }

    /// <summary>Probe only: put the vehicle somewhere and hold it there, so a job state can be photographed.</summary>
    public void ProbePlace(Vector3 at, float yawDeg)
    {
        _pos = new Vector3(at.X, SurfaceAt(at.X, at.Z) + RideHeight, at.Z);
        _yaw = Mathf.DegToRad(yawDeg);
        Position = _pos;
        Rotation = new Vector3(0f, _yaw, 0f);
    }

    public void Exit()
    {
        Driving = false;
        _cooldown = 1.5f;
        if (_seated != null) _seated.Visible = false;
        if (_getOut != null) _getOut.Visible = false;
        Speed = 0f;
        Game.PlayerNode.GetNodeOrNull<Node3D>("ExplorerBody")?.Show();
        var side = new Vector3(Mathf.Cos(_yaw), 0f, -Mathf.Sin(_yaw)) * 1.6f;
        var at = _pos + side;
        Game.PlayerNode.Position = new Vector3(at.X, SurfaceAt(at.X, at.Z) + WorldSettings.EyeHeight, at.Z);
        GD.Print($"OWSCAR exited at ({at.X:F1},{at.Z:F1})");
    }
}
