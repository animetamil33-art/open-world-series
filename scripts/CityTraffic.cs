using Godot;
using System;
using System.Collections.Generic;

namespace OpenWorldSeries;

/// <summary>Traffic. The routes are loops walked along the cells his road ribbons cover, built offline from the
/// Roads mesh in big_map.glb, so a car is always on asphalt: it goes round a junction because the loop does,
/// not because it was told to turn. Each car keeps to the right of the centre line, slows for the car in front
/// of it, and stops for him and for his buildings.</summary>
public partial class CityTraffic : Node3D
{
    public OpenWorldSeries.Main Game;
    public int TriangleCount { get; private set; }
    public float TravelledMetres { get; private set; }
    public int CarCount => _cars.Count;
    public int RouteCount => _routes.Count;
    /// <summary>How many times a vehicle body changed visibility: a rising count means something is blinking.</summary>
    public int BlinkFixes { get; private set; }
    private double _blinkReport;
    public float RouteMetres { get; private set; }
    /// <summary>Two boxes and four 14-segment wheels, the same parts his parked cars use.</summary>
    public const int PerCarTriangles = 2 * 12 + 4 * (14 * 2 + 14 * 2);

    private sealed class Route
    {
        public Vector2[] P;
        public float[] Cum;
        public float Len;
    }

    private sealed class Car
    {
        public int Route;
        public int Kind;
        public int Triangles;
        public float YawOffset;
        public float GroundOffset = RideHeight;
        public float LaneOffset = 1.0f;
        public float S;
        public float Speed;
        public float Cruise;
        public Node3D Body;
        public StaticBody3D Solid;
        public MeshInstance3D Shadow;
        public float Stuck;
        public float HonkCool;
        public float Hold;
        public bool Frozen;
        /// <summary>Seconds the vehicle is held still because it could not push him anywhere safe.</summary>
        public readonly List<MeshInstance3D> Wheels = new();
        public Vector3 Pos;
    }

    private readonly List<Route> _routes = new();
    private readonly List<Car> _cars = new();
    private Vector3 _lastProofPos;
    private CitySignals _signals;
    private CityHorns _horns;
    private byte[] _wall;
    private int _gridN;
    private float _gridCell, _gridOrigin;

    private static readonly Color[] Paint =
    {
        new Color("8c2f2f"), new Color("2f4a7a"), new Color("d8d8d4"), new Color("222428"), new Color("6b6f73"),
    };

    public const float RideHeight = 0.55f;
    public const int KindCar = 0, KindRickshaw = 1, KindBike = 2;
    public int RickshawCount { get; private set; }
    public int BikeCount { get; private set; }

    public override void _Ready()
    {
        LoadWalls();
        LoadRoutes();
        SpawnCars();
        GD.Print($"OWSTRAFFIC routes={_routes.Count} network={RouteMetres:F0}m cars={_cars.Count} trisPerCar={PerCarTriangles} trafficTris={TriangleCount}");
    }

    private void LoadWalls()
    {
        var meta = FileAccess.GetFileAsString("res://assets/city2/buildings_grid.json");
        var raw = FileAccess.GetFileAsBytes("res://assets/city2/buildings_grid.bin");
        if (string.IsNullOrEmpty(meta) || raw == null || raw.Length == 0) return;
        var m = Json.ParseString(meta).AsGodotDictionary();
        _gridN = (int)m["n"].AsDouble();
        _gridCell = (float)m["cell"].AsDouble();
        _gridOrigin = (float)m["origin"].AsDouble();
        _wall = raw;
    }

    private bool WallAt(float x, float z)
    {
        if (_wall == null) return false;
        int i = Mathf.FloorToInt((x - _gridOrigin) / _gridCell);
        int j = Mathf.FloorToInt((z - _gridOrigin) / _gridCell);
        if (i < 0 || j < 0 || i >= _gridN || j >= _gridN) return false;
        return _wall[j * _gridN + i] != 0;
    }

    private void LoadRoutes()
    {
        var text = FileAccess.GetFileAsString("res://assets/city2/traffic.json");
        if (string.IsNullOrEmpty(text)) { GD.Print("OWSTRAFFIC no traffic.json"); return; }
        var json = Json.ParseString(text).AsGodotDictionary();
        foreach (var r in json["routes"].AsGodotArray())
        {
            var arr = r.AsGodotArray();
            if (arr.Count < 8) continue;
            var pts = new Vector2[arr.Count];
            for (int i = 0; i < arr.Count; i++)
            {
                var v = arr[i].AsGodotArray();
                pts[i] = new Vector2((float)v[0].AsDouble(), (float)v[1].AsDouble());
            }
            var cum = new float[pts.Length];
            float total = 0f;
            for (int i = 1; i < pts.Length; i++)
            {
                total += pts[i].DistanceTo(pts[i - 1]);
                cum[i] = total;
            }
            if (total < 40f) continue;
            _routes.Add(new Route { P = pts, Cum = cum, Len = total });
            RouteMetres += total;
        }
    }

    private bool _gridRoutes;

    /// <summary>The new map names its streets on a 120 m grid, so the loops come from the grid itself instead of an
    /// offline trace of the old map's roads: one loop round each block, corners pulled inside the junction so the
    /// turn happens in the crossing rather than on the corner.</summary>
    private void BuildGridRoutes()
    {
        var nx = StreetBuilder.NsX;
        var ez = StreetBuilder.EwZ;
        float pull = StreetBuilder.RoadHalf * 0.6f;
        for (int i = 0; i + 1 < nx.Length; i++)
        {
            for (int j = 0; j + 1 < ez.Length; j++)
            {
                float x0 = nx[i] + pull, x1 = nx[i + 1] - pull;
                float z0 = ez[j] + pull, z1 = ez[j + 1] - pull;
                var pts = new List<Vector2>();
                AddRun(pts, new Vector2(x0, z0), new Vector2(x1, z0));
                AddRun(pts, new Vector2(x1, z0), new Vector2(x1, z1));
                AddRun(pts, new Vector2(x1, z1), new Vector2(x0, z1));
                AddRun(pts, new Vector2(x0, z1), new Vector2(x0, z0));
                if (pts.Count < 8) continue;
                var arr = pts.ToArray();
                var cum = new float[arr.Length];
                float total = 0f;
                for (int k = 1; k < arr.Length; k++) { total += arr[k].DistanceTo(arr[k - 1]); cum[k] = total; }
                if (total < 40f) continue;
                _routes.Add(new Route { P = arr, Cum = cum, Len = total });
                RouteMetres += total;
            }
        }
        GD.Print($"OWSTRAFFICGRID blocks={_routes.Count} metres={RouteMetres:F0}");
    }

    private static void AddRun(List<Vector2> pts, Vector2 a, Vector2 b)
    {
        float len = a.DistanceTo(b);
        int steps = Mathf.Max(1, Mathf.CeilToInt(len / 4f));
        for (int k = 0; k <= steps; k++)
        {
            var p = a.Lerp(b, (float)k / steps);
            if (pts.Count > 0 && pts[^1].DistanceTo(p) < 0.01f) continue;
            pts.Add(p);
        }
    }

    private Vector2 Sample(Route r, float s, out Vector2 dir)
    {
        s = Mathf.PosMod(s, r.Len);
        int i = 1;
        while (i < r.Cum.Length - 1 && r.Cum[i] < s) i++;
        float segLen = Mathf.Max(0.01f, r.Cum[i] - r.Cum[i - 1]);
        float t = Mathf.Clamp((s - r.Cum[i - 1]) / segLen, 0f, 1f);
        dir = (r.P[i] - r.P[i - 1]).Normalized();
        return r.P[i - 1].Lerp(r.P[i], t);
    }

    /// <summary>Put a point on the right-hand side of the route, unless that side is a building.</summary>
    private Vector2 LanePoint(Vector2 at, Vector2 dir, float offset)
    {
        var right = new Vector2(-dir.Y, dir.X) * offset;
        var p = at + right;
        if (WallAt(p.X, p.Y)) p = at + right * 0.4f;
        if (WallAt(p.X, p.Y)) p = at;
        return p;
    }

    private void SpawnCars()
    {
        if (_routes.Count == 0) return;
        // his street: autos are the common vehicle, a couple of cars, a couple of cycles at the edge
        const int cars = 180;
        for (int c = 0; c < cars; c++)
        {
            int r = c % _routes.Count;
            var route = _routes[r];
            // spread the cars round their loop so they do not start in a queue
            // spread right round the loop, so the street he looks down has traffic on it rather than a queue at one corner
            float s = route.Len * Mathf.PosMod(c * 0.37f, 1f);
            int kind = c % 7 == 5 ? KindCar : c % 7 == 6 ? KindBike : KindRickshaw;
            float cruise = kind == KindBike ? 4.2f : kind == KindRickshaw ? 7.6f + 0.4f * ((c * 3) % 4) : 9.2f + 0.6f * ((c * 3) % 4);
            var car = new Car
            {
                Route = r,
                Kind = kind,
                S = Mathf.PosMod(s, route.Len),
                Cruise = cruise,
                Speed = cruise,
            };
            BuildCar(car, c);
            _cars.Add(car);
        }
        TriangleCount = 0;
        foreach (var car in _cars)
        {
            TriangleCount += car.Triangles;
            if (car.Kind == KindRickshaw) RickshawCount++;
            else if (car.Kind == KindBike) BikeCount++;
        }
    }

    private void BuildCar(Car car, int index)
    {
        var root = new Node3D { Name = $"Traffic{index}" };
        AddChild(root);
        // a contact shadow under every vehicle: a soft dark patch on the road, which grounds it more than any
        // reflection we could afford on a phone
        // the patch is wider than the body on purpose: from behind, a shadow no wider than the car is hidden by
        // the car itself, which is why the first version read as no shadow at all
        var shadowSize = car.Kind == KindBike ? new Vector2(1.3f, 2.3f)
                       : car.Kind == KindRickshaw ? new Vector2(2.3f, 3.5f)
                       : new Vector2(2.6f, 4.9f);
        var shadowMat = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/contact_shadow.gdshader") };
        shadowMat.SetShaderParameter("opacity", 0.46f);
        shadowMat.SetShaderParameter("softness", 0.34f);
        // the plane's UV runs across X and along Z, so the ellipse is stretched along the vehicle's length
        shadowMat.SetShaderParameter("squash", new Vector2(1.0f, 1.0f));
        // the shadow rides with the root, which carries the vehicle's heading, so it always turns with the car;
        // it sits 5 cm up, above the road's own bumps, which keeps it off the depth buffer's fighting range
        var shadow = new MeshInstance3D
        {
            Name = "ContactShadow",
            Mesh = new PlaneMesh { Size = shadowSize },
            MaterialOverride = shadowMat,
            Position = new Vector3(0f, 0.05f, 0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        root.AddChild(shadow);
        car.Shadow = shadow;
        if (car.Kind == KindRickshaw || car.Kind == KindBike)
        {
            string file = car.Kind == KindRickshaw ? "rickshaw" : CityBikes.Colours[index % CityBikes.Colours.Length];
            var art = VehicleArt.Get(file);
            if (art != null)
            {
                root.AddChild(new MeshInstance3D { Mesh = art.Mesh });
                if (car.Kind == KindRickshaw) root.AddChild(DriverFigure(index));
                // the models are built front +Z with the wheels on y=0; the traffic code drives -Z forward and
                // puts the root at road + RideHeight, so both are corrected from the model's own bounds
                car.YawOffset = Mathf.Pi;
                car.GroundOffset = -art.Box.Position.Y;
                car.LaneOffset = car.Kind == KindBike ? 1.75f : 1.1f;
                var size = car.Kind == KindBike ? new Vector3(0.7f, 1.3f, 1.9f) : new Vector3(1.5f, 1.7f, 3.0f);
                var body = new StaticBody3D { Name = "Solid", CollisionLayer = 1, CollisionMask = 0 };
                body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size }, Position = new Vector3(0f, size.Y * 0.5f, 0f) });
                root.AddChild(body);
                car.Body = root;
                car.Solid = body;
                car.Triangles = art.Triangles;
                GD.Print($"OWSVEHICLE index={index} kind={(car.Kind == KindRickshaw ? "rickshaw" : "bicycle")} file={file} tris={art.Triangles} " +
                         $"size=({art.Box.Size.X:F2},{art.Box.Size.Y:F2},{art.Box.Size.Z:F2}) groundOffset={car.GroundOffset:F3} lane={car.LaneOffset:F2}");
                return;
            }
            GD.Print($"OWSVEHICLE index={index} model {file} did not load, falling back to a box car");
        }
        // his street cars: a hatchback or a saloon, built flat-shaded in his own style, one draw call each
        var bodyColour = Paint[index % Paint.Length];
        int shape = index % 3 == 0 ? CarArt.Saloon : CarArt.Hatchback;
        var mesh = CarArt.Get(shape, bodyColour);
        root.AddChild(new MeshInstance3D { Mesh = mesh });
        // a body the walking player is stopped by: traffic is solid to him
        float bodyLength = shape == CarArt.Saloon ? 4.24f : 3.62f;
        var solid = new StaticBody3D { Name = "Solid", CollisionLayer = 1, CollisionMask = 0 };
        solid.AddChild(new CollisionShape3D
        {
            Shape = new BoxShape3D { Size = new Vector3(1.62f, 1.5f, bodyLength) },
            Position = new Vector3(0f, 0.75f, 0f),
        });
        root.AddChild(solid);
        car.Body = root;
        car.Solid = solid;
        car.YawOffset = Mathf.Pi;          // built front +Z; the traffic code drives -Z
        car.GroundOffset = 0f;             // the wheels are built on y = 0
        car.LaneOffset = 1.0f;
        car.Triangles = CarArt.TriangleCount(mesh);
        GD.Print($"OWSVEHICLE index={index} kind={(shape == CarArt.Saloon ? "saloon" : "hatchback")} tris={car.Triangles} paint={bodyColour.ToHtml()}");
    }

    private Vector3 PlayerPoint()
    {
        if (Game?.PlayerNode == null) return Vector3.Zero;
        var car = Game.GetNodeOrNull<CityCar>("CityCar");
        if (car != null && car.Driving) return car.Position;
        return Game.PlayerNode.Position;
    }

    // traffic proof: every vehicle's position at two moments, how far each one actually moved, and why a
    // vehicle that did not move was standing still
    private float _gridProofT;
    private Vector3 _gridProofA;
    private bool _gridProofA_done, _gridProofB_done;
    private float _proofClock;
    private readonly List<Vector3> _proofStart = new();
    private bool _proofSampled;
    private bool _proofDone;
    private int _proofWanted;

    public override void _Process(double delta)
    {
        _blinkReport += delta;
        if (_blinkReport >= 10.0) { _blinkReport = 0; GD.Print($"OWSTRAFFICBLINK changes={BlinkFixes} offRoadHeld={OffRoadHeld}"); }
        // the street grid exists only once the city has built it, so the loops are made here rather than in _Ready
        if (!_gridRoutes && _routes.Count == 0 && StreetBuilder.Active)
        {
            _gridRoutes = true;
            BuildGridRoutes();
            SpawnCars();
            GD.Print($"OWSTRAFFICGRID spawned={_cars.Count} player=({Game.PlayerNode.Position.X:F0},{Game.PlayerNode.Position.Z:F0})");
            for (int i = 0; i < Mathf.Min(3, _cars.Count); i++)
            {
                var c0 = _cars[i];
                GD.Print($"OWSTRAFFICGRID car{i} body={(c0.Body != null)} vis={(c0.Body != null && c0.Body.Visible)} pos={(c0.Body != null ? c0.Body.Position.ToString() : "-")} s={c0.S:F1} len={_routes[c0.Route].Len:F1}");
            }
        }
        if (_cars.Count == 0) return;
        // motion proof: the same vehicle's position at two moments and how far it went between them
        if (_gridRoutes)
        {
            _gridProofT += (float)delta;
            if (!_gridProofA_done && _gridProofT > 0.5f)
            {
                _gridProofA = _cars[0].Pos; _gridProofA_done = true;
                GD.Print($"OWSTRAFFICMOVE a=({_gridProofA.X:F1},{_gridProofA.Y:F2},{_gridProofA.Z:F1}) t=0.5 fps={Engine.GetFramesPerSecond()}");
            }
            else if (_gridProofA_done && !_gridProofB_done && _gridProofT > 1.5f)
            {
                var b = _cars[0].Pos; _gridProofB_done = true;
                GD.Print($"OWSTRAFFICMOVE b=({b.X:F1},{b.Y:F2},{b.Z:F1}) t=1.5 moved={_gridProofA.DistanceTo(b):F2}m fps={Engine.GetFramesPerSecond()}");
            }
        }
        float dt = Mathf.Min((float)delta, 0.1f);
        var player = PlayerPoint();
        // the 12-second traffic proof costs real wall-clock time on a software renderer, so a probe run that only
        // wants a photograph skips it: any --ows* probe arg other than the proof's own turns it off
        if (_proofWanted == 0)
        {
            _proofWanted = -1;
            foreach (var a in OS.GetCmdlineUserArgs())
                if (a.StartsWith("--ows") && a != "--owstrafficproof") { _proofWanted = 2; break; }
            if (System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--owstrafficproof") >= 0) _proofWanted = 1;
        }
        if (_proofWanted == 2) { _proofDone = true; }
        if (!_proofDone)
        {
            _proofClock += dt;
            if (!_proofSampled && _proofClock >= 1f)
            {
                _proofStart.Clear();
                foreach (var car in _cars) _proofStart.Add(car.Pos);
                _proofSampled = true;
                GD.Print($"OWSTRAFFICPROOF sample t=1.0s cars={_cars.Count} routes={_routes.Count}");
            }
            else if (_proofSampled && _proofClock >= 12f)
            {
                int moved = 0, stoppedByWall = 0, stoppedAtLight = 0, stoppedByQueue = 0;
                float minD = 1e9f, maxD = -1f, sum = 0f;
                for (int i = 0; i < _cars.Count && i < _proofStart.Count; i++)
                {
                    var car = _cars[i];
                    float d = car.Pos.DistanceTo(_proofStart[i]);
                    sum += d;
                    if (d < minD) minD = d;
                    if (d > maxD) maxD = d;
                    if (d > 2f) { moved++; continue; }
                    var route = _routes[car.Route];
                    var at = Sample(route, car.S, out var dir);
                    bool wall = false;
                    for (float look = 3f; look <= 7f && !wall; look += 2f)
                    {
                        var probe = at + dir * look;
                        if (WallAt(probe.X, probe.Y)) wall = true;
                    }
                    bool red = car.Kind != KindBike && _signals != null && _signals.RedAhead(at, dir);
                    float gap = 1e9f;
                    foreach (var other in _cars)
                    {
                        if (ReferenceEquals(other, car) || other.Route != car.Route) continue;
                        float ds = Mathf.PosMod(other.S - car.S, route.Len);
                        if (ds > 0.1f && ds < gap) gap = ds;
                    }
                    if (wall) stoppedByWall++;
                    else if (red) stoppedAtLight++;
                    else if (gap < 12f) stoppedByQueue++;
                    if (i < 4) GD.Print($"OWSTRAFFICPROOF car{i} moved={d:F1}m pos=({car.Pos.X:F1},{car.Pos.Z:F1}) wallAhead={wall} red={red} gap={gap:F1}m kind={car.Kind}");
                }
                GD.Print($"OWSTRAFFICPROOF summary over {_proofClock:F1}s: moved={moved}/{_cars.Count} " +
                         $"min={minD:F1}m max={maxD:F1}m mean={sum / Mathf.Max(1, _cars.Count):F1}m " +
                         $"stoppedWall={stoppedByWall} stoppedRed={stoppedAtLight} stoppedQueue={stoppedByQueue}");
                _proofDone = true;
            }
        }

        foreach (var car in _cars)
        {
            if (car.Frozen) continue;
            var route = _routes[car.Route];
            var at = Sample(route, car.S, out var dir);

            float target = car.Cruise;
            // a wall ahead: his buildings are walls, so it brakes rather than drives into one. If the car is
            // already on a wall cell it keeps going, otherwise a wide lane would freeze it there forever.
            if (!WallAt(at.X, at.Y))
            {
                for (float look = 3f; look <= 7f; look += 2f)
                {
                    var probe = at + dir * look;
                    if (WallAt(probe.X, probe.Y)) { target = 0f; break; }
                }
            }
            // a red light at a junction: autos and cars wait, cycles slip through because that is what happens
            if (car.Kind != KindBike)
            {
                if (_signals == null) _signals = Game?.GetNodeOrNull<CitySignals>("CitySignals");
                if (_signals != null && _signals.RedAhead(at, dir)) target = 0f;
            }
            // him: inside a 3 m corridor ahead within 12 m, so it stops instead of driving through him
            var toP = new Vector2(player.X, player.Z) - at;
            float ahead = toP.Dot(dir);
            float side = Mathf.Abs(toP.X * dir.Y - toP.Y * dir.X);
            if (ahead > 0f && ahead < 12f && side < 3.0f) target = 0f;
            // the car in front on the same loop
            float gap = 1e9f;
            foreach (var other in _cars)
            {
                if (ReferenceEquals(other, car) || other.Route != car.Route) continue;
                float ds = Mathf.PosMod(other.S - car.S, route.Len);
                if (ds > 0.1f && ds < gap) gap = ds;
            }
            // hard spacing: never closer than 6 m bumper to bumper to the car ahead on this loop
            float aheadGap = gap - 4.5f;
            if (aheadGap < 6f) target = 0f;
            if (gap < 12f) target = Mathf.Min(target, Mathf.Max(0f, (aheadGap - 6f) * 1.2f));
            // and the same against him, measured in this car's own direction. Only when he is actually in front:
            // a negative gap means he is behind the vehicle and it should drive away from him.
            float carGap = ahead - 4.5f;
            if (ahead > 0f && carGap < 6f) target = 0f;

            if (car.Hold > 0f) { car.Hold -= dt; target = 0f; }
            float rate = target < car.Speed ? 9f : 3.5f;
            car.Speed = Mathf.MoveToward(car.Speed, target, rate * dt);
            if (car.Speed < 0.1f) car.Stuck += dt; else car.Stuck = 0f;
            if (car.Stuck > 4f) { car.Speed = 1.2f; car.Stuck = 0f; }   // keep the loop moving at a tight corner
            // an auto's horn: held up, about to pass a cycle, or once in a while on a busy stretch
            car.HonkCool = Mathf.Max(0f, car.HonkCool - dt);
            if (car.Kind == KindRickshaw && car.HonkCool <= 0f)
            {
                if (_horns == null) _horns = Game?.GetNodeOrNull<CityHorns>("CityHorns");
                if (_horns != null)
                {
                    // standing still in traffic at all: held up behind something, or waiting at a red light
                    bool heldUp = car.Speed < 0.8f;
                    bool passingBike = false;
                    if (!heldUp)
                        foreach (var other in _cars)
                        {
                            if (other.Kind != KindBike || other.Route != car.Route) continue;
                            float ds = Mathf.PosMod(other.S - car.S, route.Len);
                            if (ds > 1f && ds < 12f) { passingBike = true; break; }
                        }
                    bool busy = false;
                    if (!heldUp && !passingBike && car.Speed > 2f)
                    {
                        int near = 0;
                        foreach (var other in _cars)
                            if (!ReferenceEquals(other, car) && other.Pos.DistanceTo(car.Pos) < 25f) near++;
                        busy = near >= 1 && GD.Randf() < 0.02f;
                    }
                    // waiting at a red light is the other place an auto sounds its horn here
                    bool atRed = !heldUp && !passingBike && car.Speed < 1.5f && _signals != null && _signals.RedAhead(at, dir, 14f);
                    if (heldUp || passingBike || busy || atRed)
                    {
                        string cause = atRed ? "red" : heldUp ? "held" : passingBike ? "bike" : "busy";
                        _horns.Honk(car.Pos, 0.94f + 0.12f * Mathf.Abs(Mathf.Sin(car.S * 0.37f)), cause);
                        car.HonkCool = atRed ? 6f : heldUp ? 5f : passingBike ? 9f : 11f;
                    }
                }
            }
            TravelledMetres += car.Speed * dt;
            float nextS = Mathf.PosMod(car.S + car.Speed * dt, route.Len);
            // refuse the step if it would put the car inside the 6 m spacing
            var nextAt = Sample(route, nextS, out var nextDir);
            bool tooClose = false;
            if (aheadGap < 6f) tooClose = true;
            var nextToP = new Vector2(player.X, player.Z) - nextAt;
            if (nextToP.Dot(nextDir) > 0f && nextToP.Length() - 4.5f < 6f) tooClose = true;
            foreach (var other in _cars)
            {
                if (ReferenceEquals(other, car) || other.Route != car.Route) continue;
                float ds = Mathf.PosMod(other.S - nextS, route.Len);
                if (ds > 0.1f && ds < 10.5f) { tooClose = true; break; }
            }
            if (tooClose) { car.Speed = 0f; }
            else car.S = nextS;

            var p2 = Sample(route, car.S, out var d2);
            var lane = LanePoint(p2, d2, car.LaneOffset);
            // The loops came from a smoothed path, not from the road: hold every vehicle to the carriageway the road
            // mesh actually describes, so one cannot be drawn on a pavement or through a building. A point that is
            // off the road is pulled to the nearest road cell within 6 m; if there is none the vehicle waits where it
            // is rather than driving across the pavement.
            bool drawIt = true;
            if (!CityWorld.OnCarriageway(lane.X, lane.Y))
            {
                if (CityWorld.NearestCarriageway(lane.X, lane.Y, 6f, out float rx, out float rz, out _))
                {
                    OffRoadSnapped++;
                    lane = new Vector2(rx, rz);
                }
                else
                {
                    // no road within reach on this loop: the vehicle is not drawn while it is off the carriageway,
                    // rather than being frozen there or driven across a pavement. It keeps its place on the loop and
                    // reappears when the loop comes back to the road. The loops themselves still need regenerating on
                    // the carriageway; this only guarantees nothing is ever drawn off it.
                    OffRoadHeld++;
                    drawIt = false;
                    lane = new Vector2(car.Pos.X, car.Pos.Z);
                }
            }
            else OnRoadFrames++;
            // one decision per frame, and only one: showing the body again after hiding it in the same frame made a
            // vehicle that is off the carriageway blink on and off every frame, which is the orange blink in the sky
            if (car.Body != null)
            {
                if (car.Body.Visible != drawIt) { BlinkFixes++; car.Body.Visible = drawIt; }
            }
            float y = (StreetBuilder.Active ? StreetBuilder.SurfaceY(lane.X, lane.Y) : MapImport.HeightAt(lane.X, lane.Y)) + car.GroundOffset;
            var pos = new Vector3(lane.X, y, lane.Y);
            float yaw = Mathf.Atan2(-d2.X, -d2.Y) + car.YawOffset;
            float aheadY = MapImport.HeightAt(lane.X + d2.X * 2f, lane.Y + d2.Y * 2f);
            float backY = MapImport.HeightAt(lane.X - d2.X * 2f, lane.Y - d2.Y * 2f);
            car.Body.Position = pos;
            car.Body.Rotation = new Vector3(Mathf.Atan2(backY - aheadY, 4f), yaw, 0f);
            foreach (var w in car.Wheels) w.RotateX(car.Speed * dt / 0.375f);
            car.Pos = pos;
        }
        PushPlayer(dt);
    }

    /// <summary>True when the player's car would land on a traffic car.</summary>
    public bool Blocks(Vector3 at)
    {
        foreach (var car in _cars)
        {
            float dx = at.X - car.Pos.X, dz = at.Z - car.Pos.Z;
            if (dx * dx + dz * dz < 2.7f * 2.7f) return true;
        }
        return false;
    }

    /// <summary>Probe: is the model's nose pointing the way it drives? 1 means yes, -1 means it drives backwards.</summary>
    public float FrontVsTravel(out string kind)
    {
        kind = "none";
        foreach (var car in _cars)
        {
            if (car.Body == null) continue;
            var route = _routes[car.Route];
            Sample(route, car.S, out var dir);
            var travel = new Vector3(dir.X, 0f, dir.Y).Normalized();
            var nose = car.Body.GlobalTransform.Basis.Z.Normalized();   // the models are built front +Z
            kind = car.Kind == KindRickshaw ? "rickshaw" : car.Kind == KindBike ? "bicycle" : "car";
            return nose.Dot(travel);
        }
        return 0f;
    }

    /// <summary>Nearest vehicle of one kind, for the probe.</summary>
    public bool NearestOfKind(int kind, Vector3 at, out Vector3 where, out Vector3 facing)
    {
        float best = 1e9f; where = Vector3.Zero; facing = Vector3.Forward; bool found = false;
        foreach (var car in _cars)
        {
            if (car.Kind != kind || car.Body == null) continue;
            float d = car.Pos.DistanceTo(at);
            if (d >= best) continue;
            best = d; where = car.Pos; facing = -car.Body.GlobalTransform.Basis.Z; found = true;
        }
        return found;
    }

    /// <summary>Probe: hold an auto at a point, facing a direction, so a photograph can be taken of it waiting.</summary>
    public bool FreezeRickshawAt(Vector3 at, Vector3 facing)
    {
        Car best = null; float bestD = 1e9f;
        foreach (var car in _cars)
        {
            if (car.Kind != KindRickshaw || car.Body == null) continue;
            float d = car.Pos.DistanceTo(at);
            if (d < bestD) { bestD = d; best = car; }
        }
        if (best == null) return false;
        best.Frozen = true;
        best.Body.Position = at;
        best.Body.Rotation = new Vector3(0f, Mathf.Atan2(facing.X, facing.Z), 0f);
        best.Pos = at;
        return true;
    }

    /// <summary>Probe: how many vehicles currently have a red light close ahead on their own lane.</summary>
    public int RedsAheadCount()
    {
        if (_signals == null) return 0;
        int n = 0;
        foreach (var car in _cars)
        {
            if (car.Kind == KindBike) continue;
            var route = _routes[car.Route];
            var at = Sample(route, car.S, out var dir);
            if (_signals.RedAhead(at, dir, 14f)) n++;
        }
        return n;
    }

    /// <summary>A vehicle of one kind, with the way it is pointing, for a probe that wants a close look at a model.</summary>
    public bool FirstOfKind(int kind, out Vector3 pos, out float yaw)
    {
        foreach (var car in _cars)
        {
            if (car.Kind != kind || car.Body == null) continue;
            pos = car.Pos;
            yaw = car.Body.Rotation.Y;
            return true;
        }
        pos = Vector3.Zero; yaw = 0f;
        return false;
    }

    /// <summary>The nearest moving vehicle to a point, with its heading and speed, for a probe that wants to walk
    /// into one.</summary>
    /// <summary>The nearest vehicle that is actually moving, for a probe that wants to be hit by one rather than
    /// stand next to something parked at a red light.</summary>
    public bool NearestMovingCar(Vector3 at, float minSpeed, out Vector3 pos, out float yaw, out float speed, out int kind)
    {
        pos = Vector3.Zero; yaw = 0f; speed = 0f; kind = KindRickshaw;
        float best = 1e9f;
        foreach (var car in _cars)
        {
            if (car.Body == null || car.Speed < minSpeed) continue;
            float d = car.Pos.DistanceTo(at);
            if (d >= best) continue;
            best = d; pos = car.Pos; yaw = car.Body.Rotation.Y; speed = car.Speed; kind = car.Kind;
        }
        return best < 1e8f;
    }

    public bool NearestCar(Vector3 at, out Vector3 pos, out float yaw, out float speed, out int kind)
    {
        pos = Vector3.Zero; yaw = 0f; speed = 0f; kind = KindRickshaw;
        float best = 1e9f;
        foreach (var car in _cars)
        {
            if (car.Body == null) continue;
            float d = car.Pos.DistanceTo(at);
            if (d >= best) continue;
            best = d; pos = car.Pos; yaw = car.Body.Rotation.Y; speed = car.Speed; kind = car.Kind;
        }
        return best < 1e8f;
    }

    public int PushedFrames { get; private set; }
    public int PushBlockedFrames { get; private set; }

    /// <summary>A vehicle that reaches him nudges him out of its way instead of driving through him. The nudge is
    /// gentle (1.6 m/s at most) and sideways, along the shortest way out of the body. If the only way out is into a
    /// wall, the vehicle is held still instead: he is never pushed into geometry.</summary>
    private void PushPlayer(float dt)
    {
        var p = Game?.PlayerNode;
        if (p == null) return;
        _collision ??= Game?.GetNodeOrNull<CityCollision>("CityCollision");
        foreach (var car in _cars)
        {
            if (car.Body == null) continue;
            float yaw = car.Body.Rotation.Y;
            var fwd = new Vector3(-Mathf.Sin(yaw), 0f, -Mathf.Cos(yaw));
            var right = new Vector3(-fwd.Z, 0f, fwd.X);
            var d = p.Position - car.Pos;
            d.Y = 0f;
            float along = d.Dot(fwd), lateral = d.Dot(right);
            float halfLen = car.Kind == KindBike ? 1.05f : car.Kind == KindRickshaw ? 1.55f : 2.25f;
            float halfWid = car.Kind == KindBike ? 0.45f : car.Kind == KindRickshaw ? 0.78f : 0.90f;
            if (Mathf.Abs(along) > halfLen + 0.40f || Mathf.Abs(lateral) > halfWid + 0.30f) continue;
            float need = halfWid + 0.30f - Mathf.Abs(lateral);
            if (need <= 0.001f) continue;
            float side = lateral >= 0f ? 1f : -1f;
            float step = Mathf.Min(need, 1.6f * dt);
            var dest = p.Position + right * (side * step);
            dest.Y = p.Position.Y;
            if (_collision != null && _collision.InsideBuilding(dest, 0.35f))
            {
                car.Hold = 1.5f;                       // no room to move him aside: the vehicle waits instead
                PushBlockedFrames++;
                continue;
            }
            p.Position = dest;
            PushedFrames++;
        }
    }

    private CityCollision _collision;
    /// <summary>How often the lane point had to be pulled back onto the carriageway, and how often a vehicle had to
    /// wait because there was no road within reach. Both are printed by the traffic probe.</summary>
    public int OffRoadSnapped { get; private set; }
    public int OffRoadHeld { get; private set; }
    public int OnRoadFrames { get; private set; }

    /// <summary>Every moving vehicle within a radius, for a probe that wants to photograph traffic.</summary>
    public void CarsNear(Vector3 from, float radius, List<Vector3> into)
    {
        foreach (var car in _cars)
            if (car.Pos.DistanceTo(from) <= radius) into.Add(car.Pos);
    }

    /// <summary>The nearest moving vehicle, for a probe that wants to photograph traffic.</summary>
    public bool NearestCarTo(Vector3 from, out Vector3 pos, out float dist)
    {
        pos = Vector3.Zero; dist = 1e9f; bool found = false;
        foreach (var car in _cars)
        {
            float d = car.Pos.DistanceTo(from);
            if (d < dist) { dist = d; pos = car.Pos; found = true; }
        }
        return found;
    }

    /// <summary>Slowest rickshaw within a radius, for the probe: an auto waiting at a red light.</summary>
    public float SlowestRickshawNear(Vector3 at, float radius, out Vector3 where)
    {
        float best = 1e9f; where = Vector3.Zero;
        foreach (var car in _cars)
        {
            if (car.Kind != KindRickshaw) continue;
            if (car.Pos.DistanceTo(at) > radius) continue;
            if (car.Speed < best) { best = car.Speed; where = car.Pos; }
        }
        return best;
    }

    /// <summary>Nearest rickshaw ahead of a point along a heading, for the probe: an auto actually in the frame.</summary>
    public float NearestRickshawAhead(Vector3 at, Vector3 fwd, float maxDist, out Vector3 where)
    {
        float best = 1e9f; where = Vector3.Zero;
        foreach (var car in _cars)
        {
            if (car.Kind != KindRickshaw || car.Body == null || !car.Body.Visible) continue;
            var d = car.Pos - at;
            float along = d.X * fwd.X + d.Z * fwd.Z;
            if (along < 2f || along > maxDist) continue;
            float side = Mathf.Abs(d.X * fwd.Z - d.Z * fwd.X);
            if (side > along * 0.6f + 2f) continue;      // off the side of the road, not in the view
            if (along < best) { best = along; where = car.Pos; }
        }
        return best;
    }

    /// <summary>The nearest point on the road network and the direction the road runs there, so a kerb can be found
    /// beside it: the lane centre is no place to stand a passenger.</summary>
    public float NearestRoadPointDir(Vector3 at, out Vector3 where, out Vector3 dir)
    {
        float best = 1e9f; where = Vector3.Zero; dir = new Vector3(0f, 0f, 1f);
        var q = new Vector2(at.X, at.Z);
        foreach (var r in _routes)
        {
            for (int i = 0; i < r.P.Length; i++)
            {
                float d = r.P[i].DistanceTo(q);
                if (d >= best) continue;
                best = d;
                where = new Vector3(r.P[i].X, 0f, r.P[i].Y);
                var a = r.P[i];
                var b = r.P[(i + 1) % r.P.Length];
                var v = b - a;
                if (v.LengthSquared() > 1e-4f) { v = v.Normalized(); dir = new Vector3(v.X, 0f, v.Y); }
            }
        }
        return best;
    }

    /// <summary>Nearest traffic car to a point, for the probe.</summary>
    public float NearestDistance(Vector3 at, out Vector3 where)
    {
        float best = 1e9f;
        where = Vector3.Zero;
        foreach (var car in _cars)
        {
            float d = car.Pos.DistanceTo(at);
            if (d < best) { best = d; where = car.Pos; }
        }
        return best;
    }

    public float SlowestSpeed()
    {
        float s = 1e9f;
        foreach (var car in _cars) s = Mathf.Min(s, car.Speed);
        return s;
    }

    public int StoppedCars()
    {
        int n = 0;
        foreach (var car in _cars) if (car.Speed < 0.05f) n++;
        return n;
    }

    public bool IsWallAt(float x, float z) => WallAt(x, z);

    /// <summary>Nearest point on a road centre line (a traffic loop), used to measure the pavement step.</summary>
    public float NearestRoadPoint(Vector3 at, out Vector3 where)
    {
        float best = 1e9f; where = Vector3.Zero;
        var q = new Vector2(at.X, at.Z);
        foreach (var r in _routes)
            foreach (var pt in r.P)
            {
                float d = pt.DistanceTo(q);
                if (d < best) { best = d; where = new Vector3(pt.X, 0f, pt.Y); }
            }
        return best;
    }

    public Vector2 FirstRoutePoint() => _routes.Count > 0 ? _routes[0].P[0] : Vector2.Zero;

    public Vector2 FirstRouteDir()
    {
        if (_routes.Count == 0) return Vector2.Up;
        var r = _routes[0];
        return (r.P[1] - r.P[0]).Normalized();
    }

    /// <summary>Probe: put a chosen car at a distance behind a point on its loop, driving toward it.</summary>
    public void StageApproach(int index, Vector3 point, float behindMetres) => StageApproach(index, point, behindMetres, -1f);

    public void StageApproach(int index, Vector3 point, float behindMetres, float startSpeed)
    {
        if (index >= _cars.Count) return;
        var car = _cars[index];
        var route = _routes[car.Route];
        int best = 0;
        float bestD = 1e9f;
        for (int i = 0; i < route.P.Length; i++)
        {
            float d = new Vector2(point.X, point.Z).DistanceTo(route.P[i]);
            if (d < bestD) { bestD = d; best = i; }
        }
        car.S = Mathf.PosMod(route.Cum[best] - behindMetres, route.Len);
        car.Speed = startSpeed >= 0f ? startSpeed : car.Cruise;
        GD.Print($"OWSTRAFFIC staged car{index} on route{car.Route} at s={car.S:F0} aiming at a point {bestD:F0}m off the loop");
    }

    /// <summary>A placeholder driver seated at the rickshaw's bars, so no auto drives itself. When he sends NPC
    /// models with animations, set NpcScenePath and this is swapped for the real driver in the same seat.</summary>
    public static string NpcScenePath = "";

    public static Node3D DriverFigure(int index) => DriverFigure(index, Seat);

    /// <summary>The same seated figure at a chosen seat offset, for the auto he drives himself.</summary>
    public static Node3D DriverFigure(int index, Vector3 seat)
    {
        var root = new Node3D { Name = "Driver" };
        if (!string.IsNullOrEmpty(NpcScenePath) && ResourceLoader.Exists(NpcScenePath))
        {
            var scene = GD.Load<PackedScene>(NpcScenePath);
            if (scene != null)
            {
                var npc = scene.Instantiate<Node3D>();
                npc.Name = "DriverModel";
                npc.Position = seat;
                root.AddChild(npc);
                return root;
            }
        }
        var shirt = DriverShirts[Mathf.Abs(index) % DriverShirts.Length];
        var skin = new Color(0.52f, 0.36f, 0.24f);
        var cloth = new StandardMaterial3D { AlbedoColor = shirt, Roughness = 0.9f };
        var flesh = new StandardMaterial3D { AlbedoColor = skin, Roughness = 0.8f };
        var hair = new StandardMaterial3D { AlbedoColor = new Color(0.07f, 0.06f, 0.05f), Roughness = 1f };
        void Part(StandardMaterial3D mat, Vector3 size, Vector3 at, Vector3? rot = null)
        {
            var mi = new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = size },
                MaterialOverride = mat,
                Position = seat + at,
            };
            if (rot.HasValue) mi.Rotation = rot.Value;
            root.AddChild(mi);
        }
        // seated: hips, a leaning torso, a head with hair, two arms out to the bars and two legs forward
        Part(cloth, new Vector3(0.34f, 0.16f, 0.26f), new Vector3(0f, 0.02f, 0f));
        Part(cloth, new Vector3(0.38f, 0.46f, 0.24f), new Vector3(0f, 0.30f, 0.04f), new Vector3(0.18f, 0f, 0f));
        Part(flesh, new Vector3(0.19f, 0.21f, 0.19f), new Vector3(0f, 0.63f, 0.08f));
        Part(hair, new Vector3(0.20f, 0.09f, 0.20f), new Vector3(0f, 0.73f, 0.07f));
        for (int sd = 0; sd < 2; sd++)
        {
            float sx = sd == 0 ? -0.24f : 0.24f;
            Part(flesh, new Vector3(0.09f, 0.09f, 0.42f), new Vector3(sx, 0.40f, 0.26f), new Vector3(-0.55f, 0f, 0f));
            Part(cloth, new Vector3(0.13f, 0.40f, 0.15f), new Vector3(sx * 0.6f, 0.05f, 0.24f), new Vector3(1.25f, 0f, 0f));
            Part(flesh, new Vector3(0.10f, 0.36f, 0.11f), new Vector3(sx * 0.6f, -0.18f, 0.44f), new Vector3(0.25f, 0f, 0f));
        }
        return root;
    }

    /// <summary>The seat he sits in when he drives the auto himself (0.52 m up, 0.08 m behind the cab centre), so an
    /// NPC drives it sitting exactly the way he does. In root space the model's front is +Z, so 8 cm back is -0.08.</summary>
    private static readonly Vector3 Seat = new Vector3(0f, 0.52f, -0.08f);
    private static readonly Color[] DriverShirts =
    {
        new(0.72f, 0.26f, 0.22f), new(0.24f, 0.36f, 0.55f), new(0.85f, 0.78f, 0.62f),
        new(0.30f, 0.45f, 0.32f), new(0.62f, 0.50f, 0.30f),
    };
}

/// <summary>--owstrafficshot: stand on the pavement, photograph a car going past, then stand in the road and
/// prove the traffic stops for him. Prints the triangle budget the traffic adds and the tree tier saving.</summary>
public partial class CityTrafficShot : Node
{
    public OpenWorldSeries.Main Game;
    private int _frames;
    private CityTraffic _traffic;
    private CityCar _car;
    private bool _shot;
    private float _passMin = 1e9f;
    private Vector3 _stand;
    private float _stopMin = 1e9f;
    private bool _staged;

    public override void _Process(double delta)
    {
        _frames++;
        if (_frames == 2 && Game != null)
        {
            Game.SetState(OpenWorldSeries.GameState.Game);
            WorldSeedManager.SetWorld(7, 14);
            MapImport.Set(CityWorld.HeightMap, CityWorld.MetresPerPixel, CityWorld.HeightMin, CityWorld.HeightMax,
                          CityWorld.WaterY, CityWorld.OriginX, CityWorld.OriginZ);
            Game.DropSpawnCover();
            _car = Game.GetNodeOrNull<CityCar>("CityCar");
            _traffic = Game.GetNodeOrNull<CityTraffic>("CityTraffic");
            if (_car != null) _car.SnapToSurface();
            // put his car in the street the traffic uses and look down it from behind the car, the view he drives
            var route = _traffic != null ? _traffic.FirstRoutePoint() : Vector2.Zero;
            var dir = _traffic != null ? _traffic.FirstRouteDir() : Vector2.Up;
            _stand = new Vector3(route.X, 0f, route.Y);
            if (_car != null)
            {
                _car.Restore(route.X, route.Y, Mathf.RadToDeg(Mathf.Atan2(-dir.X, -dir.Y)));
                Game.PlayerNode.Position = _car.Position;
                _car.Enter();
                _car.Autodrive = false;
            }
            // one car 25 m up the road so the frame has traffic in it
            _traffic.StageApproach(0, _stand, -25f);
            Game.GameMinutes = 660;
            GD.Print($"OWSTRAFFICSHOT stand=({_stand.X:F1},{_stand.Z:F1}) road=({route.X:F1},{route.Y:F1}) " +
                     $"cars={_traffic?.CarCount} routes={_traffic?.RouteCount} network={_traffic?.RouteMetres:F0}m " +
                     $"trafficTris={_traffic?.TriangleCount}");
        }
        if (_traffic == null) { if (_frames > 30) GetTree().Quit(); return; }

        var cam = Game.PlayerNode.GlobalPosition;
        float d = _traffic.NearestDistance(cam, out var where);
        if (!_shot) _passMin = Mathf.Min(_passMin, d);

        if (_frames == 190 && _car != null) _traffic.StageApproach(0, _car.Position, -24f, 0f);
        if (!_shot && _frames >= 205)
        {
            _shot = true;
            var city = Game.GetNodeOrNull<CityTiles>("World/City");
            GD.Print($"OWSTRAFFICSHOT pass car={where} distance={d:F1}m cityTris={city?.VisibleTriangles} " +
                     $"trafficTris={_traffic.TriangleCount} total={(city?.VisibleTriangles ?? 0) + _traffic.TriangleCount} " +
                     $"fps={Engine.GetFramesPerSecond():F0} stopped={_traffic.StoppedCars()}/{_traffic.CarCount} travelled={_traffic.TravelledMetres:F0}m");
            GD.Print($"OWSTRAFFICSHOT {city?.TierReport(cam)}");
            using var im = GetViewport().GetTexture().GetImage();
            im.SavePng("/downloads/city-traffic.png");
            GD.Print("OWSTRAFFICSHOT saved /downloads/city-traffic.png");
        }
        else if (_shot && !_staged && _frames > 130)
        {
            // step into the road in front of one car and see whether it stops
            _staged = true;
            var route = _traffic.FirstRoutePoint();
            Game.PlayerNode.Position = new Vector3(route.X, MapImport.HeightAt(route.X, route.Y) + WorldSettings.EyeHeight, route.Y);
            _traffic.StageApproach(0, Game.PlayerNode.Position, 45f);
        }
        else if (_staged)
        {
            float sd = _traffic.NearestDistance(Game.PlayerNode.GlobalPosition, out var sw);
            _stopMin = Mathf.Min(_stopMin, sd);
            if (_frames % 60 == 0 && _frames < 400)
                GD.Print($"OWSTRAFFICSHOT stop t={(_frames - 130) / 6f:F1}s nearest={sd:F1}m min={_stopMin:F1}m slowest={_traffic.SlowestSpeed():F2}m/s");
            if (_frames == 400)
            {
                GD.Print($"OWSTRAFFICSHOT stopresult closest={_stopMin:F1}m stoppedShort={_stopMin > 2.0f} stoppedCars={_traffic.StoppedCars()}/{_traffic.CarCount} travelled={_traffic.TravelledMetres:F0}m");
                GetTree().Quit();
            }
        }
        if (_frames > 430) GetTree().Quit();
    }

}
