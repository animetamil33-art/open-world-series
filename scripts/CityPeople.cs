using Godot;
using System;
using System.Collections.Generic;

namespace OpenWorldSeries;

/// <summary>People walking the pavements. Their walks are his road centre lines shifted 5.5 m to the side, so
/// they are beside the road rather than in it, and their feet take the height of the ground under them, which
/// on the pavement is his Town_Ground and not the road ribbon.</summary>
public partial class CityPeople : Node3D
{
    public OpenWorldSeries.Main Game;
    public int PersonCount => _people.Count;
    public int TriangleCount { get; private set; }
    public const int PerPersonTriangles = 6 * 12;   // torso, head, two legs, two arms

    private sealed class Walk { public Vector2[] P; public float[] Cum; public float Len; public float PauseS = -1f; }
    private sealed class Person
    {
        public int Walk; public float S; public int Dir = 1; public float Speed;
        public Node3D Body; public readonly List<MeshInstance3D> Legs = new();
        public MeshInstance3D Head; public float Wait; public float Phase;
        public Vector3 Pos;
        public bool Pinned; public Vector2 Pin;
        public float YOffset;
    }

    private readonly List<Walk> _walks = new();
    private readonly List<Person> _people = new();
    public const float RideHeight = 0.0f;

    private static readonly Color[] Shirts =
    {
        new Color("c94f3d"), new Color("3b6ea5"), new Color("d8c48a"), new Color("4f7a52"), new Color("8a5f9e"),
        new Color("d9d5cc"), new Color("2f3a45"),
    };
    private static readonly Color Skin = new Color("c98d6b");
    private static readonly Color Trousers = new Color("2b3038");

    public override void _Ready()
    {
        LoadWalks();
        SpawnPeople(240);
        SpawnStreetLife();
        GD.Print($"OWSPEOPLE walks={_walks.Count} walkMetres={WalkMetres:F0}m people={_people.Count} trisPerPerson={PerPersonTriangles} peopleTris={TriangleCount}");
    }

    public float WalkMetres { get; private set; }

    /// <summary>Probe: put a person on a crossing point, facing a direction, for a photograph.</summary>
    public bool PlacePersonAt(Vector2 at, Vector2 facing)
    {
        foreach (var p in _people)
        {
            if (!p.Pinned) continue;
            p.Pin = at;
            p.YOffset = 0f;
            p.Body.Rotation = new Vector3(0f, Mathf.Atan2(facing.X, facing.Y), 0f);
            foreach (var leg in p.Legs) { leg.RotationDegrees = Vector3.Zero; }
            return true;
        }
        return false;
    }

    /// <summary>The nearest walking person's position, so a frame can be taken where a person certainly is.</summary>
    public bool NearestPerson(Vector3 at, out Vector3 pos)
    {
        pos = Vector3.Zero;
        float best = float.MaxValue;
        foreach (var p in _people)
        {
            float d = p.Pos.DistanceTo(at);
            if (d < best) { best = d; pos = p.Pos; }
        }
        return best < float.MaxValue;
    }

    /// <summary>How far the nearest walking person is from a point, for clean photographs and placement checks.</summary>
    public float NearestPersonDistance(Vector3 at)
    {
        float best = 1e9f;
        foreach (var p in _people) best = Mathf.Min(best, p.Pos.DistanceTo(at));
        return best;
    }

    /// <summary>Probe: the pavement point with the longest clear view down the street, and its direction.</summary>
    public bool BestViewPoint(CityTraffic traffic, out Vector2 pos, out Vector2 dir)
    {
        pos = Vector2.Zero; dir = Vector2.Up;
        float best = 0f;
        for (int w = 0; w < _walks.Count; w++)
        {
            var walk = _walks[w];
            for (float s = 0f; s < walk.Len; s += 4f)
            {
                var p = Sample(walk, s, out var d);
                int clear = 0;
                for (float look = 4f; look <= 40f; look += 4f)
                {
                    var q = p + d * look;
                    if (traffic != null && traffic.IsWallAt(q.X, q.Y)) break;
                    clear++;
                }
                if (clear > best) { best = clear; pos = p; dir = d; }
            }
        }
        return best > 3;
    }

    /// <summary>Probe: put a person on a chosen walk at a chosen distance along it.</summary>
    public void PlacePersonAt(int index, int walk, float metres)
    {
        if (index >= _people.Count || walk >= _walks.Count) return;
        _people[index].Walk = walk;
        _people[index].S = Mathf.Clamp(metres, 0f, _walks[walk].Len);
        _people[index].Dir = 1;
    }

    public int WalkCount => _walks.Count;

    public int LongestWalk()
    {
        int best = 0;
        for (int i = 1; i < _walks.Count; i++) if (_walks[i].Len > _walks[best].Len) best = i;
        return best;
    }

    /// <summary>Probe only: hold a person at an exact spot so a frame can be taken of them there.</summary>
    public void PinPerson(int index, Vector2 at)
    {
        if (index >= _people.Count) return;
        _people[index].Pinned = true;
        _people[index].Pin = at;
    }

    public Vector2 PointOn(int walk, float metres) => _walks.Count > walk ? Sample(_walks[walk], metres, out _) : Vector2.Zero;

    public Vector2 DirOn(int walk, float metres)
    {
        if (_walks.Count <= walk) return Vector2.Up;
        Sample(_walks[walk], metres, out var d);
        return d;
    }

    /// <summary>Index of the walk whose point is nearest to a position, and the distance along it there.</summary>
    public int NearestWalkIndex(Vector2 at, out float along)
    {
        int best = 0; along = 0f; float bestD = 1e9f;
        for (int w = 0; w < _walks.Count; w++)
        {
            var walk = _walks[w];
            for (float s = 0f; s < walk.Len; s += 2f)
            {
                var p = Sample(walk, s, out _);
                float d = p.DistanceTo(at);
                if (d < bestD) { bestD = d; best = w; along = s; }
            }
        }
        return best;
    }

    public Vector2 FirstWalkPoint() => _walks.Count > 0 ? _walks[0].P[0] : Vector2.Zero;

    public Vector2 DirAlongFirstWalk(float metres)
    {
        if (_walks.Count == 0) return Vector2.Up;
        Sample(_walks[0], metres, out var d);
        return d;
    }

    public Vector2 PointAlongFirstWalk(float metres)
    {
        if (_walks.Count == 0) return Vector2.Zero;
        return Sample(_walks[0], metres, out _);
    }

    public Vector2 FirstWalkDir()
    {
        if (_walks.Count == 0) return Vector2.Up;
        return (_walks[0].P[1] - _walks[0].P[0]).Normalized();
    }

    public int WaitingCount()
    {
        int n = 0;
        foreach (var p in _people) if (p.Wait > 0f) n++;
        return n;
    }

    public int WalksWithCrossing()
    {
        int n = 0;
        foreach (var w in _walks) if (w.PauseS >= 0f) n++;
        return n;
    }

    public float NearestDistance(Vector3 at)
    {
        float best = 1e9f;
        foreach (var p in _people) best = Mathf.Min(best, p.Pos.DistanceTo(at));
        return best;
    }

    /// <summary>Probe: move a person onto a spot so a frame can be taken with somebody close.</summary>
    public void PlacePerson(int index, Vector2 at)
    {
        if (index >= _people.Count) return;
        var p = _people[index];
        var w = _walks[p.Walk];
        int best = 0; float bestD = 1e9f;
        for (int i = 0; i < w.P.Length; i++)
        {
            float d = at.DistanceTo(w.P[i]);
            if (d < bestD) { bestD = d; best = i; }
        }
        p.S = w.Cum[best];
        p.Dir = 1;
    }

    private void LoadWalks()
    {
        var text = FileAccess.GetFileAsString("res://assets/city2/people.json");
        if (string.IsNullOrEmpty(text)) { GD.Print("OWSPEOPLE no people.json"); return; }
        var json = Json.ParseString(text).AsGodotDictionary();
        foreach (var w in json["paths"].AsGodotArray())
        {
            var arr = w.AsGodotArray();
            if (arr.Count < 8) continue;
            var pts = new Vector2[arr.Count];
            for (int i = 0; i < arr.Count; i++)
            {
                var v = arr[i].AsGodotArray();
                pts[i] = new Vector2((float)v[0].AsDouble(), (float)v[1].AsDouble());
            }
            var cum = new float[pts.Length];
            float total = 0f;
            for (int i = 1; i < pts.Length; i++) { total += pts[i].DistanceTo(pts[i - 1]); cum[i] = total; }
            if (total < 30f) continue;
            _walks.Add(new Walk { P = pts, Cum = cum, Len = total });
            WalkMetres += total;
        }
        // where a walk steps off the pavement and crosses the road: the person waits there first
        if (json.ContainsKey("crossings"))
            foreach (var c in json["crossings"].AsGodotArray())
            {
                var d = c.AsGodotDictionary();
                int pi = (int)d["path"].AsDouble();
                int at = (int)d["at"].AsDouble();
                if (pi < _walks.Count && at < _walks[pi].Cum.Length) _walks[pi].PauseS = _walks[pi].Cum[at];
            }
    }

    private Vector2 Sample(Walk w, float s, out Vector2 dir)
    {
        s = Mathf.Clamp(s, 0f, w.Len);
        int i = 1;
        while (i < w.Cum.Length - 1 && w.Cum[i] < s) i++;
        float segLen = Mathf.Max(0.01f, w.Cum[i] - w.Cum[i - 1]);
        float t = Mathf.Clamp((s - w.Cum[i - 1]) / segLen, 0f, 1f);
        dir = (w.P[i] - w.P[i - 1]).Normalized();
        return w.P[i - 1].Lerp(w.P[i], t);
    }

    private void SpawnPeople(int count)
    {
        if (_walks.Count == 0) return;
        for (int c = 0; c < count; c++)
        {
            var w = _walks[c % _walks.Count];
            var p = new Person
            {
                Walk = c % _walks.Count,
                S = w.Len * ((c / _walks.Count) + 0.2f * ((c * 5) % 4) / 4f),
                Dir = (c % 2 == 0) ? 1 : -1,
                Speed = 1.1f + 0.1f * ((c * 3) % 5),
                Phase = c * 1.7f,
            };
            BuildBody(p, c);
            _people.Add(p);
        }
        TriangleCount = _people.Count * PerPersonTriangles;
    }

    /// <summary>People standing about and a couple sitting on a shopfront step, so the pavement is a street
    /// rather than a treadmill of walkers.</summary>
    private void SpawnStreetLife()
    {
        int standing = 0;
        for (int i = 3; i < _walks.Count && standing < 16; i += 17)
        {
            var w = _walks[i];
            var at = Sample(w, w.Len * 0.5f, out var dir);
            if (at.Length() > 480f) continue;
            var person = new Person { Walk = i, Speed = 0f, Pinned = true, Pin = at, Phase = i * 2.3f };
            BuildBody(person, 100 + standing);
            person.Body.Rotation = new Vector3(0f, Mathf.Atan2(dir.X, dir.Y) + (standing % 3 - 1) * 1.1f, 0f);
            _people.Add(person);
            standing++;
        }
        int couples = 0;
        for (int i = 9; i < _walks.Count && couples < 3; i += 31)
        {
            var w = _walks[i];
            var at = Sample(w, w.Len * 0.42f, out var dir);
            if (at.Length() > 420f) continue;
            var across = new Vector2(dir.Y, -dir.X);
            var stepAt = at + across * 1.5f;
            var step = new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(1.9f, 0.42f, 0.55f) },
                MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color("8d8578"), Roughness = 0.9f },
                Position = new Vector3(stepAt.X, FootY(stepAt.X, stepAt.Y) + 0.21f, stepAt.Y),
                Rotation = new Vector3(0f, Mathf.Atan2(dir.X, dir.Y), 0f),
            };
            AddChild(step);
            for (int k = 0; k < 2; k++)
            {
                var pin = stepAt - across * (k == 0 ? 0.42f : -0.42f) * -1f;
                var p = new Person { Speed = 0f, Pinned = true, Pin = pin, Phase = 5f * k, YOffset = 0.42f - 0.78f };
                BuildBody(p, 200 + couples * 2 + k);
                p.Body.Rotation = new Vector3(0f, Mathf.Atan2(across.X, across.Y), 0f);
                foreach (var leg in p.Legs)
                {
                    leg.RotationDegrees = new Vector3(-82f, 0f, 0f);
                    leg.Position = new Vector3(leg.Position.X, leg.Position.Y + 0.33f, leg.Position.Z + 0.28f);
                }
                _people.Add(p);
            }
            couples++;
        }
        GD.Print($"OWSPEOPLE streetlife standing={standing} sittingCouples={couples} total={_people.Count}");
    }

    private void BuildBody(Person p, int index)
    {
        var root = new Node3D { Name = $"Person{index}" };
        AddChild(root);
        var shirt = new StandardMaterial3D { AlbedoColor = Shirts[index % Shirts.Length], Roughness = 0.8f };
        var skin = new StandardMaterial3D { AlbedoColor = Skin, Roughness = 0.7f };
        var trousers = new StandardMaterial3D { AlbedoColor = Trousers, Roughness = 0.85f };
        Box(root, new Vector3(0.44f, 0.62f, 0.26f), new Vector3(0f, 1.06f, 0f), shirt);     // torso
        p.Head = Box(root, new Vector3(0.24f, 0.26f, 0.24f), new Vector3(0f, 1.50f, 0f), skin);   // head
        var l1 = Box(root, new Vector3(0.15f, 0.75f, 0.17f), new Vector3(-0.11f, 0.38f, 0f), trousers);
        var l2 = Box(root, new Vector3(0.15f, 0.75f, 0.17f), new Vector3(0.11f, 0.38f, 0f), trousers);
        Box(root, new Vector3(0.12f, 0.55f, 0.14f), new Vector3(-0.28f, 1.05f, 0f), shirt); // arms
        Box(root, new Vector3(0.12f, 0.55f, 0.14f), new Vector3(0.28f, 1.05f, 0f), shirt);
        p.Body = root;
        p.Legs.Add(l1); p.Legs.Add(l2);
    }

    private MeshInstance3D Box(Node3D parent, Vector3 size, Vector3 at, Material mat)
    {
        var mi = new MeshInstance3D { Mesh = new BoxMesh { Size = size }, MaterialOverride = mat, Position = at };
        parent.AddChild(mi);
        return mi;
    }

    private Vector3 PlayerPoint()
    {
        if (Game?.PlayerNode == null) return Vector3.Zero;
        var car = Game.GetNodeOrNull<CityCar>("CityCar");
        if (car != null && car.Driving) return car.Position;
        return Game.PlayerNode.Position;
    }

    private bool _gridWalks;

    /// <summary>Walks along the new map's pavements, taken from the street grid: the pavement centre of every street,
    /// 5.75 m from the centre line, which is where the kerb is not.</summary>
    private void BuildGridWalks()
    {
        float off = StreetBuilder.RoadHalf + StreetBuilder.PavementWidth * 0.5f;
        foreach (var sx in StreetBuilder.NsX)
        {
            foreach (float side in new[] { -1f, 1f })
                AddWalk(new Vector2(sx + side * off, StreetBuilder.ZFromNs + 8f), new Vector2(sx + side * off, StreetBuilder.ZToNs - 8f));
        }
        foreach (var sz in StreetBuilder.EwZ)
        {
            foreach (float side in new[] { -1f, 1f })
                AddWalk(new Vector2(StreetBuilder.XFromEw + 8f, sz + side * off), new Vector2(StreetBuilder.XToEw - 8f, sz + side * off));
        }
        GD.Print($"OWSPEOPLEGRID walks={_walks.Count} metres={WalkMetres:F0}");
    }

    private void AddWalk(Vector2 a, Vector2 b)
    {
        float len = a.DistanceTo(b);
        int steps = Mathf.Max(2, Mathf.CeilToInt(len / 4f));
        var pts = new Vector2[steps + 1];
        for (int k = 0; k <= steps; k++) pts[k] = a.Lerp(b, (float)k / steps);
        var cum = new float[pts.Length];
        float total = 0f;
        for (int k = 1; k < pts.Length; k++) { total += pts[k].DistanceTo(pts[k - 1]); cum[k] = total; }
        if (total < 30f) return;
        _walks.Add(new Walk { P = pts, Cum = cum, Len = total });
        WalkMetres += total;
    }

    private float FootY(float x, float z) => StreetBuilder.Active ? StreetBuilder.SurfaceY(x, z) : MapImport.HeightAt(x, z);

    public override void _Process(double delta)
    {
        if (!_gridWalks && _walks.Count == 0 && StreetBuilder.Active)
        {
            _gridWalks = true;
            BuildGridWalks();
            SpawnPeople(180);
            GD.Print($"OWSPEOPLEGRID people={_people.Count}");
            for (int i = 0; i < Mathf.Min(3, _people.Count); i++)
            {
                var p0 = _people[i];
                GD.Print($"OWSPEOPLEGRID p{i} body={(p0.Body != null)} vis={(p0.Body != null && p0.Body.Visible)} pos={p0.Pos} s={p0.S:F1} walk={p0.Walk} len={_walks[p0.Walk].Len:F1}");
            }
            GD.Print($"OWSPEOPLEGRID player=({Game.PlayerNode.Position.X:F0},{Game.PlayerNode.Position.Y:F2},{Game.PlayerNode.Position.Z:F0})");
        }
        if (_people.Count == 0) return;
        float dt = Mathf.Min((float)delta, 0.1f);
        var player = PlayerPoint();
        var traffic = Game?.GetNodeOrNull<CityTraffic>("CityTraffic");

        foreach (var p in _people)
        {
            if (p.Pinned)
            {
                float py = FootY(p.Pin.X, p.Pin.Y);
                p.Pos = new Vector3(p.Pin.X, py, p.Pin.Y);
                p.Body.Position = p.Pos + new Vector3(0f, p.YOffset, 0f);
                continue;
            }
            var w = _walks[p.Walk];
            var at = Sample(w, p.S, out var dir);
            if (p.Dir < 0) dir = -dir;

            bool stop = false;
            // his car: stop and face it rather than be walked through
            var toCar = new Vector2(player.X, player.Z) - at;
            if (toCar.Length() < 4.5f) stop = true;
            // a traffic car in the way
            if (!stop && traffic != null)
            {
                traffic.NearestDistance(new Vector3(at.X, 0f, at.Y), out var carAt);
                if (new Vector2(carAt.X, carAt.Z).DistanceTo(at) < 3.5f) stop = true;
            }
            // another person right in front
            if (!stop)
            {
                foreach (var other in _people)
                {
                    if (ReferenceEquals(other, p)) continue;
                    var o = new Vector2(other.Pos.X, other.Pos.Z);
                    var d = o - at;
                    if (d.Length() < 1.3f && d.Dot(dir) > 0.2f) { stop = true; break; }
                }
            }

            // a person at a crossing stops, looks, then walks across
            if (p.Wait > 0f) { p.Wait -= dt; stop = true; }
            else if (w.PauseS >= 0f && Mathf.Abs(p.S - w.PauseS) < 0.7f && p.Dir > 0) { p.Wait = 1.6f; stop = true; }

            if (!stop)
            {
                p.S += p.Speed * dt * p.Dir;
                if (p.S >= w.Len) { p.S = w.Len; p.Dir = -1; }
                else if (p.S <= 0f) { p.S = 0f; p.Dir = 1; }
            }

            var q = Sample(w, p.S, out var d2);
            if (p.Dir < 0) d2 = -d2;
            float y = FootY(q.X, q.Y);
            p.Pos = new Vector3(q.X, y, q.Y);
            p.Body.Position = p.Pos;
            p.Body.Rotation = new Vector3(0f, Mathf.Atan2(-d2.X, -d2.Y), 0f);
            // a head that turns now and then: cheap life at distance
            if (p.Head != null)
                p.Head.Rotation = new Vector3(0f, Mathf.Sin((float)Time.GetTicksMsec() / 1400f + p.Phase) * 0.5f, 0f);
            if (!stop)
                for (int i = 0; i < p.Legs.Count; i++)
                    p.Legs[i].Position = new Vector3(p.Legs[i].Position.X, 0.38f, Mathf.Sin(p.S * 2.2f + i * Mathf.Pi) * 0.16f);
        }
    }

    /// <summary>Measured: how far the ground under each person's feet sits below the road beside them, and how
    /// many of them are on the road ribbon instead of the pavement. Road points come from the same centre lines
    /// the walks were shifted off.</summary>
    public string PavementReport(CityTraffic traffic)
    {
        int aboveKerb = 0, level = 0, belowRoad = 0, n = 0;
        float sum = 0f, min = 99f, max = -99f;
        foreach (var p in _people)
        {
            var feet = MapImport.HeightAt(p.Pos.X, p.Pos.Z);
            var road = traffic.NearestRoadPoint(new Vector3(p.Pos.X, 0f, p.Pos.Z), out var rp);
            if (rp == Vector3.Zero) continue;
            float roadH = MapImport.HeightAt(rp.X, rp.Z);
            float step = roadH - feet;
            n++; sum += step;
            if (step < -0.02f) aboveKerb++; else if (step > 0.02f) belowRoad++; else level++;
            min = Mathf.Min(min, step); max = Mathf.Max(max, step);
        }
        return $"pavement people={n} meanFeetMinusRoad={-sum / Mathf.Max(1, n):F3}m min={-max:F3} max={-min:F3} " +
               $"feetAboveRoad(kerbBand)={aboveKerb} levelWithRoad={level} feetBelowRoad={belowRoad}";
    }
}

/// <summary>--owspeopleshot: stand him on the pavement at street level with people at walking distance.</summary>
public partial class CityPeopleShot : Node
{
    public OpenWorldSeries.Main Game;
    private int _frames;
    private CityPeople _people;
    private CityTraffic _traffic;
    private bool _shot;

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
            _people = Game.GetNodeOrNull<CityPeople>("CityPeople");
            _traffic = Game.GetNodeOrNull<CityTraffic>("CityTraffic");
            Game.GameMinutes = 660;
            // stand him on the first pavement walk, looking along it
            // stand on a pavement run and put people up it, ahead of the camera on the same run
            int w = _people.LongestWalk();
            var at = _people.PointOn(w, 30f);
            var dir = _people.DirOn(w, 30f);
            var right = new Vector2(-dir.Y, dir.X);
            _people.PinPerson(0, at + dir * 10f + right * 2.5f);
            _people.PinPerson(1, at + dir * 16f + right * 2.0f);
            _people.PinPerson(2, at + dir * 22f + right * 3.0f);
            // move everyone else off this run so the frame shows the three in front and nobody on the lens
            for (int i = 3; i < _people.PersonCount; i++)
                _people.PlacePersonAt(i, (w + 1 + i) % _people.WalkCount, 15f + i * 7f);
            Game.PlayerNode.Position = new Vector3(at.X, MapImport.HeightAt(at.X, at.Y) + WorldSettings.EyeHeight, at.Y);
            Game.PlayerNode.Yaw = Mathf.Atan2(-dir.X, -dir.Y);
            Game.PlayerNode.Pitch = -0.04f;
            GD.Print($"OWSPEOPLESHOT stand=({at.X:F1},{at.Y:F1}) dir=({dir.X:F2},{dir.Y:F2}) " +
                     $"people={_people.PersonCount} trisPerPerson={CityPeople.PerPersonTriangles} peopleTris={_people.TriangleCount}");
        }
        if (_people == null) { if (_frames > 30) GetTree().Quit(); return; }
        if (_frames == 30)
        {
            // put three people where the camera is actually looking, so the frame shows them whatever the rig does
            var cam = GetViewport().GetCamera3D();
            if (cam != null)
            {
                var fwd = -cam.GlobalBasis.Z; fwd.Y = 0f; fwd = fwd.Normalized();
                var eye = cam.GlobalPosition;
                _people.PlacePerson(0, new Vector2(eye.X + fwd.X * 7f, eye.Z + fwd.Z * 7f));
                _people.PlacePerson(1, new Vector2(eye.X + fwd.X * 11f, eye.Z + fwd.Z * 11f));
                _people.PlacePerson(2, new Vector2(eye.X + fwd.X * 15f, eye.Z + fwd.Z * 15f));
                GD.Print($"OWSPEOPLESHOT aim fwd=({fwd.X:F2},{fwd.Z:F2}) eye=({eye.X:F1},{eye.Z:F1})");
            }
        }
        if (!_shot && _frames >= 90)
        {
            _shot = true;
            var city = Game.GetNodeOrNull<CityTiles>("World/City");
            GD.Print($"OWSPEOPLESHOT frame cityTris={city?.VisibleTriangles} trafficTris={_traffic?.TriangleCount} " +
                     $"peopleTris={_people.TriangleCount} total={(city?.VisibleTriangles ?? 0) + (_traffic?.TriangleCount ?? 0) + _people.TriangleCount} " +
                     $"people={_people.PersonCount} nearestPerson={_people.NearestDistance(Game.PlayerNode.GlobalPosition):F1}m " +
                     $"walksWithCrossing={_people.WalksWithCrossing()} waiting={_people.WaitingCount()}");
            GD.Print($"OWSPEOPLESHOT {_people.PavementReport(_traffic)}");
            using var im = GetViewport().GetTexture().GetImage();
            im.SavePng("/downloads/city-people.png");
            GD.Print("OWSPEOPLESHOT saved /downloads/city-people.png");
            GetTree().Quit();
        }
        if (_frames > 200) GetTree().Quit();
    }
}
