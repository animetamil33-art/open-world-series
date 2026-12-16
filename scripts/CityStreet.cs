using Godot;
using System;
using System.Collections.Generic;

namespace OpenWorldSeries;

/// <summary>The things that make a pavement a Tamil street rather than an empty corridor: autos parked at the
/// kerb with their nose angled in, tea stalls with a table, a kettle, plastic chairs, a bench and a man standing
/// at it, and dogs asleep in the shade. Every part is an instance in a MultiMesh, so the whole lot costs a
/// handful of draw calls.</summary>
public partial class CityStreet : Node3D
{
    public OpenWorldSeries.Main Game;
    public int ParkedAutos { get; private set; }
    public int StallCount { get; private set; }
    public int ChairCount { get; private set; }
    public int DogCount { get; private set; }
    public int PartGroups { get; private set; }
    public int PartInstances { get; private set; }

    /// <summary>Where each tea stall stands, with the way it faces (out from the wall) and the pavement's own
    /// direction, so a probe can stand down the pavement and photograph it.</summary>
    public readonly List<(Vector3 pos, Vector3 face, Vector3 along)> Stalls = new();
    /// <summary>The shop each stall belongs to, so a probe can frame the stall and the goods on its step together.</summary>
    public readonly List<Vector3> StallShops = new();
    public readonly List<Vector3> AutoPositions = new();

    private sealed class Walk { public Vector2[] P; public float[] Cum; public float Len; }
    private readonly List<Walk> _walks = new();
    private int _seed = 41231;
    private byte[] _wall;
    private int _gridN;
    private float _gridCell, _gridOrigin;

    public override void _Ready()
    {
        LoadWalks();
        LoadWalls();
        var shops = Game?.GetNodeOrNull<CityShops>("CityShops");
        CollectAutoSpots();
        AddSpawnAutos();
        if (shops != null) PlaceStalls();
        BuildAutos();
        PlaceDogs();
        BuildParts();
        GD.Print($"OWSSTREET autos={ParkedAutos} stalls={StallCount} chairs={ChairCount} dogs={DogCount} " +
                 $"groups={PartGroups} instances={PartInstances}");
    }

    private void LoadWalls()
    {
        var meta = FileAccess.GetFileAsString("res://assets/city/buildings_grid.json");
        var raw = FileAccess.GetFileAsBytes("res://assets/city/buildings_grid.bin");
        if (string.IsNullOrEmpty(meta) || raw == null || raw.Length == 0) return;
        var m = Json.ParseString(meta).AsGodotDictionary();
        _gridN = (int)m["n"].AsDouble();
        _gridCell = (float)m["cell"].AsDouble();
        _gridOrigin = (float)m["origin"].AsDouble();
        _wall = raw;
    }

    private void LoadWalks()
    {
        var text = FileAccess.GetFileAsString("res://assets/city/people.json");
        if (string.IsNullOrEmpty(text)) return;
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
        }
    }

    private Vector2 Sample(Walk w, float s, out Vector2 dir)
    {
        s = Mathf.Clamp(s, 0f, w.Len - 0.01f);
        int i = 1;
        while (i < w.Cum.Length - 1 && w.Cum[i] < s) i++;
        float segLen = Mathf.Max(0.01f, w.Cum[i] - w.Cum[i - 1]);
        float t = Mathf.Clamp((s - w.Cum[i - 1]) / segLen, 0f, 1f);
        dir = (w.P[i] - w.P[i - 1]).Normalized();
        return w.P[i - 1].Lerp(w.P[i], t);
    }

    // ---- instanced parts ----

    private static readonly Dictionary<string, PrimitiveMesh> Shapes = new();

    private static PrimitiveMesh UnitShape(string shape)
    {
        if (Shapes.TryGetValue(shape, out var cached)) return cached;
        PrimitiveMesh mesh = shape switch
        {
            "cyl" => new CylinderMesh { TopRadius = 0.5f, BottomRadius = 0.5f, Height = 1f, RadialSegments = 10, Rings = 1 },
            "cone" => new CylinderMesh { TopRadius = 0.1f, BottomRadius = 0.5f, Height = 1f, RadialSegments = 10, Rings = 1 },
            "sph" => new SphereMesh { Radius = 0.5f, Height = 1f, RadialSegments = 8, Rings = 5 },
            _ => new BoxMesh { Size = Vector3.One },
        };
        Shapes[shape] = mesh;
        return mesh;
    }

    private readonly Dictionary<string, (string shape, Color col, string finish, List<Transform3D> xf)> _parts = new();

    private void Part(string shape, Color col, Transform3D frame, Vector3 localPos, Vector3 size,
                      Vector3 euler = default, string finish = "matt")
    {
        string key = shape + "|" + col.ToHtml() + "|" + finish;
        if (!_parts.TryGetValue(key, out var group))
        {
            group = (shape, col, finish, new List<Transform3D>());
            _parts[key] = group;
        }
        var basis = frame.Basis * Basis.FromEuler(euler).Scaled(size);
        group.xf.Add(new Transform3D(basis, frame * localPos));
    }

    private void BuildParts()
    {
        int groups = 0, instances = 0;
        foreach (var kv in _parts)
        {
            var group = kv.Value;
            if (group.xf.Count == 0) continue;
            var mm = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                Mesh = UnitShape(group.shape),
                InstanceCount = group.xf.Count,
            };
            for (int i = 0; i < group.xf.Count; i++) mm.SetInstanceTransform(i, group.xf[i]);
            bool metal = group.finish == "metal";
            var mat = new StandardMaterial3D
            {
                AlbedoColor = group.col,
                Roughness = metal ? 0.45f : 0.85f,
                Metallic = metal ? 0.35f : 0f,
            };
            AddChild(new MultiMeshInstance3D { Name = $"StreetParts{groups}", Multimesh = mm, MaterialOverride = mat });
            groups++;
            instances += group.xf.Count;
        }
        PartGroups = groups;
        PartInstances = instances;
    }

    // ---- parked autos ----

    private readonly List<(Vector3 pos, float yaw)> _autoSpots = new();

    private void CollectAutoSpots()
    {
        var used = new List<Vector2>();
        foreach (var w in _walks)
        {
            for (float s = 18f; s < w.Len - 18f; s += 26f)
            {
                if (_autoSpots.Count >= 14) break;
                var p = Sample(w, s, out var dir);
                if (p.Length() > 520f) continue;
                bool near = false;
                foreach (var u in used) if (u.DistanceTo(p) < 75f) { near = true; break; }
                if (near) continue;
                var across = new Vector2(dir.Y, -dir.X);          // toward the buildings
                var at = p - across * 2.1f;                        // out past the walk, at the kerb
                float y = MapImport.HeightAt(at.X, at.Y);
                if (y < WorldSettings.WaterY + 0.6f) continue;
                // angled into the kerb rather than parked square to it
                var nose = (dir * 0.82f + across * 0.57f).Normalized();   // nose angled in toward the kerb
                _autoSpots.Add((new Vector3(at.X, y, at.Y), Mathf.Atan2(nose.X, nose.Y)));
                used.Add(p);
            }
        }
    }

    /// <summary>Three autos parked at the kerb where he actually starts - his saved spot when the city resumes,
    /// not the map's default spawn - so an auto is in front of him before any traffic loop reaches him.</summary>
    private void AddSpawnAutos()
    {
        var start = Game?.PlayerNode != null ? Game.PlayerNode.Position : CityWorld.Spawn;
        if (!NearestWalk(new Vector3(start.X, 0f, start.Z), out var wp, out var wdir)) return;
        var along = new Vector3(wdir.X, 0f, wdir.Y);
        var across = new Vector3(wdir.Y, 0f, -wdir.X);
        // park on whichever side of the walk has no building behind it, so the auto stands at a kerb
        float side = 1f;
        bool plus = WallWithin(wp, across, 7f);
        bool minus = WallWithin(wp, -across, 7f);
        if (plus && !minus) side = -1f;
        foreach (float s in new[] { 8f, 15f, 22f })
        {
            foreach (float dirSign in new[] { 1f, -1f })
            {
                var at = new Vector3(wp.X, 0f, wp.Y) + along * (s * dirSign) + across * (side * 2.4f);
                float y = MapImport.HeightAt(at.X, at.Z);
                if (y < WorldSettings.WaterY + 0.6f) continue;
                bool near = false;
                foreach (var a in _autoSpots)
                    if (new Vector2(a.pos.X - at.X, a.pos.Z - at.Z).Length() < 5f) { near = true; break; }
                if (near) continue;
                var nose = (along * (dirSign * 0.8f) - across * (side * 0.6f)).Normalized();
                _autoSpots.Add((new Vector3(at.X, y, at.Z), Mathf.Atan2(nose.X, nose.Z)));
                break;
            }
        }
        GD.Print($"OWSSTREET start=({start.X:F1},{start.Z:F1}) walk=({wp.X:F1},{wp.Y:F1}) side={side:F0} " +
                 $"wallPlus={plus} wallMinus={minus} autos={_autoSpots.Count}");
    }

    private bool WallWithin(Vector2 p, Vector3 dir, float range)
    {
        for (float d = 1.5f; d <= range; d += 1.5f)
        {
            var x = p.X + dir.X * d;
            var z = p.Y + dir.Z * d;
            if (WallAt(x, z)) return true;
        }
        return false;
    }

    private bool WallAt(float x, float z)
    {
        if (_wall == null) return false;
        int i = Mathf.FloorToInt((x - _gridOrigin) / _gridCell);
        int j = Mathf.FloorToInt((z - _gridOrigin) / _gridCell);
        if (i < 0 || j < 0 || i >= _gridN || j >= _gridN) return false;
        return _wall[j * _gridN + i] != 0;
    }

    /// <summary>His save is restored a few frames after the city is built, so the autos that wait for him where he
    /// actually stands are placed once the resume has happened, not at the map's default spawn.</summary>
    private int _frames;
    private bool _resumeDone;

    public override void _Process(double delta)
    {
        if (_resumeDone) return;
        _frames++;
        if (_frames < 20) return;
        _resumeDone = true;
        PlaceResumeAutos();
    }

    private void PlaceResumeAutos()
    {
        var p = Game?.PlayerNode;
        if (p == null) return;
        var start = p.Position;
        float nearest = 1e9f;
        foreach (var a in AutoPositions)
        {
            float d = new Vector2(a.X - start.X, a.Z - start.Z).Length();
            if (d < nearest) nearest = d;
        }
        if (nearest < 25f) return;
        // he can resume anywhere on his map, so the row is parked in the open direction closest to the way he is
        // looking: never inside a wall, never on water, and always in his view when the city opens
        var fwd = new Vector3(-Mathf.Sin(p.Yaw), 0f, -Mathf.Cos(p.Yaw));
        Vector3 bestDir = Vector3.Zero;
        float bestScore = -2f;
        for (int k = 0; k < 16; k++)
        {
            float ang = k * Mathf.Pi / 8f;
            var dirv = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
            var at = start + dirv * 5.5f;
            float y = MapImport.HeightAt(at.X, at.Z);
            if (y < WorldSettings.WaterY + 0.6f) continue;
            if (WallAt(at.X, at.Z)) continue;
            float score = dirv.Dot(fwd);
            if (score > bestScore) { bestScore = score; bestDir = dirv; }
        }
        var added = new List<(Vector3 pos, float yaw)>();
        if (bestScore > -1.5f)
        {
            float yawToPlayer = Mathf.Atan2(-bestDir.X, -bestDir.Z);
            foreach (float d in new[] { 5.5f, 9.5f, 14f })
            {
                var at = start + bestDir * d;
                float y = MapImport.HeightAt(at.X, at.Z);
                if (y < WorldSettings.WaterY + 0.6f || WallAt(at.X, at.Z)) continue;
                added.Add((new Vector3(at.X, y, at.Z), yawToPlayer));
            }
        }
        var art = VehicleArt.GetLow("rickshaw", 0.03f);
        if (art == null || added.Count == 0)
        {
            GD.Print($"OWSSTREET resume=({start.X:F1},{start.Z:F1}) nearestAuto={nearest:F1}m could not park an auto");
            return;
        }
        var mm = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            Mesh = art.Mesh,
            InstanceCount = added.Count,
        };
        for (int i = 0; i < added.Count; i++)
        {
            var (pos, yaw) = added[i];
            mm.SetInstanceTransform(i, new Transform3D(new Basis(Vector3.Up, yaw), pos - new Vector3(0f, art.Box.Position.Y, 0f)));
            AutoPositions.Add(pos);
        }
        AddChild(new MultiMeshInstance3D { Name = "ResumeAutos", Multimesh = mm });
        ParkedAutos += added.Count;
        GD.Print($"OWSSTREET resume=({start.X:F1},{start.Z:F1}) yaw={p.Yaw:F2} nearestAuto={nearest:F1}m " +
                 $"parked={added.Count} open={bestScore:F2} autos={AutoPositions.Count}");
    }

    private void BuildAutos()
    {
        if (_autoSpots.Count == 0) return;
        var art = VehicleArt.GetLow("rickshaw", 0.03f);
        if (art == null) { GD.Print("OWSSTREET rickshaw model did not load"); return; }
        var mm = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            Mesh = art.Mesh,
            InstanceCount = _autoSpots.Count,
        };
        for (int i = 0; i < _autoSpots.Count; i++)
        {
            var (pos, yaw) = _autoSpots[i];
            var basis = new Basis(Vector3.Up, yaw);
            mm.SetInstanceTransform(i, new Transform3D(basis, pos - new Vector3(0f, art.Box.Position.Y, 0f)));
            AutoPositions.Add(pos);
        }
        AddChild(new MultiMeshInstance3D { Name = "ParkedAutos", Multimesh = mm });
        ParkedAutos = _autoSpots.Count;
    }

    // ---- tea stalls ----

    private void PlaceStalls()
    {
        var shops = Game.GetNodeOrNull<CityShops>("CityShops");
        if (shops == null) return;
        var used = new List<Vector2>();
        foreach (var front in shops.OpenFronts)
        {
            if (StallCount >= 4) break;
            // stand the stall on the pavement itself, a few metres along from the shop it belongs to
            if (!NearestWalk(front.pos, out var wp, out var wdir)) continue;
            var alongWalk = new Vector3(wdir.X, 0f, wdir.Y);
            var pos = new Vector3(wp.X, 0f, wp.Y) + alongWalk * 5.5f;
            var other = new Vector3(wp.X, 0f, wp.Y) - alongWalk * 5.5f;
            if (NearestAuto(other) > NearestAuto(pos) + 0.5f) pos = other;
            bool near = false;
            foreach (var u in used)
                if (new Vector2(u.X - pos.X, u.Y - pos.Z).Length() < 140f) { near = true; break; }
            if (near) continue;
            foreach (var a in _autoSpots)                    // never stand a stall where an auto is parked
                if (new Vector2(a.pos.X - pos.X, a.pos.Z - pos.Z).Length() < 3.2f) { near = true; break; }
            if (near) continue;
            float y = MapImport.HeightAt(pos.X, pos.Z);
            if (y < WorldSettings.WaterY + 0.6f) continue;
            var frame = new Transform3D(new Basis(Vector3.Up, Mathf.Atan2(front.face.X, front.face.Z)), new Vector3(pos.X, y, pos.Z));
            BuildStall(frame);
            Stalls.Add((new Vector3(pos.X, y, pos.Z), front.face, front.along));
            StallShops.Add(front.pos);
            // an auto of its own at the kerb beside the stall, nose angled in toward the pavement
            var kerb = new Vector3(pos.X, 0f, pos.Z) + front.face * 3.2f;
            float ky = MapImport.HeightAt(kerb.X, kerb.Z);
            if (ky > WorldSettings.WaterY + 0.6f)
            {
                var nose = (front.along * 0.8f - front.face * 0.6f).Normalized();
                _autoSpots.Add((new Vector3(kerb.X, ky, kerb.Z), Mathf.Atan2(nose.X, nose.Z)));
            }
            used.Add(new Vector2(pos.X, pos.Z));
            StallCount++;
        }
    }

    /// <summary>The pavement point nearest a place, with the way the pavement runs there.</summary>
    private bool NearestWalk(Vector3 target, out Vector2 p, out Vector2 dir)
    {
        p = Vector2.Zero; dir = Vector2.Zero;
        float best = 1e9f;
        bool found = false;
        var want = new Vector2(target.X, target.Z);
        foreach (var w in _walks)
            for (float s = 0f; s < w.Len; s += 2f)
            {
                var q = Sample(w, s, out var d);
                float dd = q.DistanceTo(want);
                if (dd < best) { best = dd; p = q; dir = d; found = true; }
            }
        return found && best < 14f;
    }

    private float NearestAuto(Vector3 at)
    {
        float best = 1e9f;
        foreach (var a in AutoPositions)
        {
            float d = new Vector2(a.X - at.X, a.Z - at.Z).Length();
            if (d < best) best = d;
        }
        return best;
    }

    private void BuildStall(Transform3D frame)
    {
        var wood = new Color("6b4b2c");
        var steel = new Color("9aa0a6");
        var plastic = new[] { new Color("2f6fb3"), new Color("c0392b"), new Color("2f8a4f") };
        _seed = _seed * 1103515245 + 12345;
        int noise = Math.Abs(_seed >> 16);

        // the table the tea is served from
        Part("box", wood, frame, new Vector3(0f, 0.76f, 0f), new Vector3(1.1f, 0.06f, 0.55f));
        foreach (float side in new[] { -1f, 1f })
            Part("box", wood.Lerp(Colors.Black, 0.2f), frame, new Vector3(side * 0.48f, 0.38f, 0f), new Vector3(0.06f, 0.76f, 0.5f));
        // the kettle, a row of glasses and a small stove
        Part("cyl", steel, frame, new Vector3(-0.22f, 0.9f, 0f), new Vector3(0.22f, 0.24f, 0.22f), default, "metal");
        Part("cone", steel, frame, new Vector3(-0.22f, 1.05f, 0f), new Vector3(0.12f, 0.07f, 0.12f), default, "metal");
        Part("cyl", steel, frame, new Vector3(-0.1f, 0.98f, 0.02f), new Vector3(0.045f, 0.16f, 0.045f),
             new Vector3(0f, 0f, Mathf.Pi * 0.32f), "metal");
        for (int i = 0; i < 3; i++)
            Part("cyl", new Color("dfe6e2"), frame, new Vector3(0.16f + i * 0.13f, 0.83f, 0.1f), new Vector3(0.06f, 0.08f, 0.06f));
        Part("box", new Color("4a4a4a"), frame, new Vector3(0.34f, 0.83f, -0.12f), new Vector3(0.3f, 0.1f, 0.28f), default, "metal");

        // the bench along the wall and three plastic chairs round the front
        Part("box", wood, frame, new Vector3(-1.35f, 0.44f, -0.1f), new Vector3(1.5f, 0.07f, 0.36f));
        Part("box", wood, frame, new Vector3(-1.35f, 0.66f, -0.28f), new Vector3(1.5f, 0.34f, 0.06f));
        foreach (float side in new[] { -1f, 1f })
            Part("box", wood.Lerp(Colors.Black, 0.2f), frame, new Vector3(-1.35f + side * 0.66f, 0.22f, -0.1f), new Vector3(0.07f, 0.44f, 0.32f));
        var seatSpots = new[] { new Vector3(0.55f, 0f, 0.85f), new Vector3(-0.25f, 0f, 1.0f), new Vector3(1.1f, 0f, 0.3f) };
        for (int i = 0; i < seatSpots.Length; i++)
        {
            var s = seatSpots[i];
            float yaw = i == 2 ? -0.9f : 3.14f + (i == 0 ? 0.25f : -0.2f);
            var chair = frame * new Transform3D(new Basis(Vector3.Up, yaw), s);
            var col = plastic[(noise + i) % plastic.Length];
            Part("box", col, chair, new Vector3(0f, 0.45f, 0f), new Vector3(0.42f, 0.05f, 0.42f));
            Part("box", col, chair, new Vector3(0f, 0.66f, -0.19f), new Vector3(0.42f, 0.4f, 0.05f));
            foreach (float side in new[] { -1f, 1f })
                Part("box", col.Lerp(Colors.Black, 0.25f), chair, new Vector3(side * 0.17f, 0.22f, 0f), new Vector3(0.05f, 0.45f, 0.36f));
            ChairCount++;
        }

        // the man standing at the table, facing it
        var man = frame * new Transform3D(new Basis(Vector3.Up, -1.9f), new Vector3(0.62f, 0f, -0.62f));
        var shirt = new Color(noise % 2 == 0 ? "e8e4d8" : "3a5f7d");
        var skin = new Color("8a5a3a");
        var dhoti = new Color("efe9dc");
        Part("box", shirt, man, new Vector3(0f, 1.06f, 0f), new Vector3(0.44f, 0.62f, 0.26f));
        Part("box", skin, man, new Vector3(0f, 1.5f, 0f), new Vector3(0.24f, 0.26f, 0.24f));
        Part("box", new Color("221c17"), man, new Vector3(0f, 1.63f, 0f), new Vector3(0.26f, 0.06f, 0.26f));
        foreach (float side in new[] { -1f, 1f })
        {
            Part("box", dhoti, man, new Vector3(side * 0.11f, 0.38f, 0f), new Vector3(0.15f, 0.75f, 0.17f));
            Part("box", shirt, man, new Vector3(side * 0.28f, 1.05f, 0f), new Vector3(0.12f, 0.55f, 0.14f));
        }
    }

    // ---- street dogs ----

    private void PlaceDogs()
    {
        var coats = new[] { new Color("b58a5a"), new Color("8a6a45"), new Color("d8c3a0"), new Color("5f4a35") };
        var used = new List<Vector2>();
        int placed = 0;
        foreach (var stall in Stalls)
        {
            if (placed >= 4) break;
            var at = stall.pos + stall.along * 1.6f + stall.face * 0.9f;
            float y = MapImport.HeightAt(at.X, at.Z);
            var frame = new Transform3D(new Basis(Vector3.Up, Mathf.Atan2(stall.along.X, stall.along.Z)), new Vector3(at.X, y, at.Z));
            Dog(frame, coats[placed % coats.Length]);
            used.Add(new Vector2(at.X, at.Z));
            placed++;
        }
        foreach (var w in _walks)
        {
            for (float s = 40f; s < w.Len - 20f; s += 60f)
            {
                if (placed >= 8) break;
                var p = Sample(w, s, out var dir);
                if (p.Length() > 480f) continue;
                bool near = false;
                foreach (var u in used) if (u.DistanceTo(p) < 45f) { near = true; break; }
                if (near) continue;
                float y = MapImport.HeightAt(p.X, p.Y);
                if (y < WorldSettings.WaterY + 0.6f) continue;
                var frame = new Transform3D(new Basis(Vector3.Up, Mathf.Atan2(dir.X, dir.Y) + 1.2f), new Vector3(p.X, y, p.Y));
                Dog(frame, coats[placed % coats.Length]);
                used.Add(p);
                placed++;
            }
        }
        DogCount = placed;
    }

    /// <summary>A dog lying down in the shade: body along the pavement, head up, tail flat.</summary>
    private void Dog(Transform3D frame, Color coat)
    {
        Part("box", coat, frame, new Vector3(0f, 0.16f, 0f), new Vector3(0.26f, 0.22f, 0.6f));
        Part("box", coat, frame, new Vector3(0f, 0.24f, 0.34f), new Vector3(0.19f, 0.19f, 0.2f));
        Part("box", coat.Lerp(Colors.Black, 0.15f), frame, new Vector3(0f, 0.26f, 0.46f), new Vector3(0.11f, 0.1f, 0.12f));
        foreach (float side in new[] { -1f, 1f })
            Part("box", coat.Lerp(Colors.Black, 0.3f), frame, new Vector3(side * 0.07f, 0.36f, 0.32f), new Vector3(0.05f, 0.1f, 0.06f));
        Part("box", coat.Lerp(Colors.Black, 0.2f), frame, new Vector3(0f, 0.12f, -0.34f), new Vector3(0.06f, 0.06f, 0.24f));
        foreach (float side in new[] { -1f, 1f })
            Part("box", coat, frame, new Vector3(side * 0.13f, 0.07f, 0.22f), new Vector3(0.07f, 0.09f, 0.3f));
    }
}
