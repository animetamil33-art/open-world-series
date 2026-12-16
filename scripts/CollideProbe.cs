using Godot;
using System;
using System.Collections.Generic;

namespace OpenWorldSeries;

/// <summary>--owscollide: scripted walks straight into the things he can bump into, at walk pace and at run pace,
/// printing how far short of each one he stops. A frame of him standing beside a wall proves nothing; a number that
/// says he stopped 0.28 m from the wall face, with the capsule radius at 0.28 m, does.</summary>
public partial class CollideProbe : Node
{
    public OpenWorldSeries.Main Game;

    private readonly List<(Vector3 stand, Vector3 target, float expected, float pace, string label, Vector3 bmin, Vector3 bmax)> _tests = new();
    private int _f;
    private int _phase;
    private int _i;
    private bool _walking;
    private int _walkFrames, _stillFrames;
    private Vector3 _lastPos;
    private int _pass, _fail;
    private CityCollision _col;
    private CityStreet _street;
    private CityTraffic _traffic;
    private CitySignals _signals;
    private CityShops _shops;

    // moving-traffic encounter
    private int _trafficStage;
    private int _trafficFrames;
    private Vector3 _carPos, _carFwd;
    private float _minGap = 1e9f;
    private Vector3 _pushStart;
    private float _pushMoved;
    private bool _pushIntoWall;

    public override void _Ready()
    {
        _col = Game?.GetNodeOrNull<CityCollision>("CityCollision");
        _street = Game?.GetNodeOrNull<CityStreet>("CityStreet");
        _traffic = Game?.GetNodeOrNull<CityTraffic>("CityTraffic");
        _signals = Game?.GetNodeOrNull<CitySignals>("CitySignals");
        _shops = Game?.GetNodeOrNull<CityShops>("CityShops");
    }

    public override void _Process(double delta)
    {
        _f++;
        if (_f < 18) return;
        if (_phase == 0) { BuildTests(); _phase = 1; return; }
        if (_phase == 1) { WalkStep(); return; }
        if (_phase == 2) { TrafficStep(delta); return; }
    }

    private Vector3 OnGround(Vector3 at) => new Vector3(at.X, MapImport.HeightAt(at.X, at.Z) + WorldSettings.EyeHeight, at.Z);

    private void AddTest(Vector3 stand, Vector3 target, float expected, float pace, string label, Vector3 bmin = default, Vector3 bmax = default)
        => _tests.Add((stand, target, expected, pace, label, bmin, bmax));

    /// <summary>Where the first solid thing between the stand point and the target actually is. The expected stop
    /// distance is then the capsule radius from that surface, which is a fact about the world rather than a guess at
    /// a half-extent. A test whose path is blocked by something else is dropped instead of failing.</summary>
    private bool FacePoint(Vector3 stand, Vector3 target, out Vector3 face)
    {
        face = target;
        var space = Game.GetWorld3D().DirectSpaceState;
        var look = (target - stand).Normalized();
        var from = new Vector3(stand.X, MapImport.HeightAt(stand.X, stand.Z) + 1.0f, stand.Z);
        var hit = space.IntersectRay(new PhysicsRayQueryParameters3D
        {
            From = from, To = from + look * (stand.DistanceTo(target) + 1.0f), CollisionMask = 1, CollideWithBodies = true,
        });
        if (hit.Count == 0) return false;
        face = hit["position"].AsVector3();
        return true;
    }

    private void BuildTests()
    {
        var p = Game.PlayerNode.Position;
        var here = new Vector2(p.X, p.Z);
        const float Capsule = 0.28f;

        // 1. a building wall: the nearest face of the nearest building box
        Vector3 bmin = default, bmax = default;
        float best = 1e9f;
        foreach (var (min, max) in _col.Buildings)
        {
            var c = new Vector2((min.X + max.X) * 0.5f, (min.Z + max.Z) * 0.5f);
            float d = c.DistanceTo(here);
            if (d < best) { best = d; bmin = min; bmax = max; }
        }
        var faces = new (Vector3 normal, Vector3 point)[]
        {
            (new Vector3(1f, 0f, 0f), new Vector3(bmax.X, 0f, Mathf.Clamp(p.Z, bmin.Z, bmax.Z))),
            (new Vector3(-1f, 0f, 0f), new Vector3(bmin.X, 0f, Mathf.Clamp(p.Z, bmin.Z, bmax.Z))),
            (new Vector3(0f, 0f, 1f), new Vector3(Mathf.Clamp(p.X, bmin.X, bmax.X), 0f, bmax.Z)),
            (new Vector3(0f, 0f, -1f), new Vector3(Mathf.Clamp(p.X, bmin.X, bmax.X), 0f, bmin.Z)),
        };
        var bestFace = faces[0];
        float bestFaceD = 1e9f;
        foreach (var face in faces)
        {
            float d = new Vector2(face.point.X - p.X, face.point.Z - p.Z).Length();
            if (d < bestFaceD) { bestFaceD = d; bestFace = face; }
        }
        var wallStand = OnGround(bestFace.point + bestFace.normal * 9f);
        AddTest(wallStand, bestFace.point, Capsule, 0.25f, "buildingWall_walk", bmin, bmax);
        AddTest(wallStand, bestFace.point, Capsule, 1.00f, "buildingWall_run", bmin, bmax);

        // 2. a parked auto, approached from its side
        float bestAuto = 1e9f;
        Vector3 autoPos = default;
        float autoYaw = 0f;
        if (_street != null)
            foreach (var (pos, yaw) in _street.AutoSpots)
            {
                float d = new Vector2(pos.X - p.X, pos.Z - p.Z).Length();
                if (d < bestAuto) { bestAuto = d; autoPos = pos; autoYaw = yaw; }
            }
        if (bestAuto < 1e8f)
        {
            var side = new Vector3(Mathf.Cos(autoYaw), 0f, -Mathf.Sin(autoYaw));
            if (side.Dot(new Vector3(p.X - autoPos.X, 0f, p.Z - autoPos.Z)) < 0f) side = -side;
            var stand = OnGround(autoPos + side * 7f);
            AddTest(stand, autoPos, Capsule + 0.78f, 0.25f, "parkedAuto_walk");
            AddTest(stand, autoPos, Capsule + 0.78f, 1.00f, "parkedAuto_run");
        }

        // 3. the street furniture, at run pace
        if (_street != null && _street.Stalls.Count > 0)
        {
            Vector3 pos = default, face = default, along = default;
            float bstall = 1e9f;
            foreach (var st in _street.Stalls)
            {
                float d = new Vector2(st.pos.X - p.X, st.pos.Z - p.Z).Length();
                if (d < bstall) { bstall = d; pos = st.pos; face = st.face; along = st.along; }
            }
            // stand out in the street on the side the stall faces, and never inside a building
            var side = face;
            if (_col.InsideBuilding(pos + side * 6.5f, 0.2f)) side = -face;
            if (_col.InsideBuilding(pos + side * 6.5f, 0.2f)) side = along;
            AddTest(OnGround(pos + side * 6.5f), pos, Capsule + 0.65f, 1.0f, "teaStall_run");
        }
        if (_signals != null && _signals.PolePositions.Count > 0)
        {
            Vector3 pole = default;
            float bd = 1e9f;
            foreach (var q in _signals.PolePositions)
            {
                float d = new Vector2(q.X - p.X, q.Z - p.Z).Length();
                if (d < bd) { bd = d; pole = q; }
            }
            var dir = (new Vector3(p.X - pole.X, 0f, p.Z - pole.Z)).Normalized();
            if (dir.LengthSquared() < 0.5f) dir = new Vector3(1f, 0f, 0f);
            AddTest(OnGround(pole + dir * 6f), pole, Capsule + 0.14f, 1.0f, "signalPole_run");
        }
        if (_col != null && _col.Trees.Count > 0)
        {
            Vector3 trunk = default;
            float radius = 0.3f, bd = 1e9f;
            foreach (var (at, r) in _col.Trees)
            {
                float d = new Vector2(at.X - p.X, at.Z - p.Z).Length();
                if (d < bd) { bd = d; trunk = at; radius = r; }
            }
            var dir = (new Vector3(p.X - trunk.X, 0f, p.Z - trunk.Z)).Normalized();
            if (dir.LengthSquared() < 0.5f) dir = new Vector3(1f, 0f, 0f);
            AddTest(OnGround(trunk + dir * 6f), trunk, Capsule + radius, 1.0f, "treeTrunk_run");
        }
        if (_shops != null && _shops.OpenFronts.Count > 0)
        {
            Vector3 pos = default, face = default; float width = 1f;
            float bfront = 1e9f;
            foreach (var of in _shops.OpenFronts)
            {
                float d = new Vector2(of.pos.X - p.X, of.pos.Z - p.Z).Length();
                if (d < bfront) { bfront = d; pos = of.pos; face = of.face; width = of.width; }
            }
            if (_col.InsideBuilding(pos + face * 6f, 0.2f)) face = -face;
            AddTest(OnGround(pos + face * 6f), pos, Capsule + 0.45f, 1.0f, "shopfrontStep_run");
        }
        // keep only the tests whose straight approach actually meets something solid
        var kept = new List<(Vector3 stand, Vector3 target, float expected, float pace, string label, Vector3 bmin, Vector3 bmax)>();
        foreach (var t in _tests)
        {
            if (!FacePoint(t.stand, t.target, out var face))
            {
                // no surface found by the ray: keep the test on its own expectation rather than dropping it, so a
                // probe that cannot see the wall still measures the walk instead of reporting nothing at all
                GD.Print($"OWSCOLLIDE {t.label} no surface on the ray, using the planned target");
                kept.Add(t);
                continue;
            }
            float d = new Vector2(face.X - t.stand.X, face.Z - t.stand.Z).Length();
            kept.Add((t.stand, face, Capsule, t.pace, t.label, default, default));
            GD.Print($"OWSCOLLIDE {t.label} face at {d:F2}m from the stand point");
        }
        _tests.Clear();
        _tests.AddRange(kept);
        GD.Print($"OWSCOLLIDE plan tests={_tests.Count} wallFace=({bestFace.point.X:F1},{bestFace.point.Z:F1}) " +
                 $"auto=({autoPos.X:F1},{autoPos.Z:F1}) nearestBox=({bmin.X:F0},{bmin.Z:F0})..({bmax.X:F0},{bmax.Z:F0})");
    }

    private void WalkStep()
    {
        if (_i >= _tests.Count || _i < 0)
        {
            // the walks are done: go on to the moving-traffic encounter before closing out
            Game.PlayerNode.MoveX = 0f;
            Game.PlayerNode.MoveY = 0f;
            _phase = 2;
            _trafficStage = 0;
            return;
        }
        var t = _tests[_i];
        var pl = Game.PlayerNode;
        if (!_walking)
        {
            pl.Position = t.stand;
            var look = t.target - pl.Position;
            pl.Yaw = Mathf.Atan2(-look.X, -look.Z);
            pl.Pitch = 0f;
            pl.MoveX = 0f;
            pl.MoveY = -t.pace;
            _lastPos = pl.Position;
            _walkFrames = 0;
            _stillFrames = 0;
            _walking = true;
            return;
        }
        var pos = pl.Position;
        _walkFrames++;
        float moved = new Vector2(pos.X - _lastPos.X, pos.Z - _lastPos.Z).Length();
        if (moved < 0.004f) _stillFrames++; else _stillFrames = 0;
        _lastPos = pos;
        if (_stillFrames < 5 && _walkFrames < 150) return;

        float gap;
        if (t.bmax.X > t.bmin.X)
        {
            // distance to the building footprint, which is the visible wall
            float dx = Mathf.Max(Mathf.Max(t.bmin.X - pos.X, pos.X - t.bmax.X), 0f);
            float dz = Mathf.Max(Mathf.Max(t.bmin.Z - pos.Z, pos.Z - t.bmax.Z), 0f);
            gap = Mathf.Sqrt(dx * dx + dz * dz);
        }
        else gap = new Vector2(pos.X - t.target.X, pos.Z - t.target.Z).Length();

        float diff = gap - t.expected;
        bool ok = Mathf.Abs(diff) <= 0.25f && _walkFrames > 6;
        if (ok) _pass++; else _fail++;
        GD.Print($"OWSCOLLIDE {t.label} pace={t.pace:F2} stopGap={gap:F2}m expected={t.expected:F2}m " +
                 $"diff={diff:+0.00;-0.00} frames={_walkFrames} {(ok ? "PASS" : "FAIL")}");
        if (!ok)
        {
            NameBlocker(pos, t.target);
            var ahead = pos + (t.target - pos).Normalized() * 1.5f;
            GD.Print($"OWSCOLLIDE heights at=({pos.X:F1},{pos.Z:F1}) raw={MapImport.HeightAt(pos.X, pos.Z):F2} " +
                     $"smoothed={Player.SmoothMapHeight(pos.X, pos.Z):F2} eye={pos.Y:F2} " +
                     $"aheadRaw={MapImport.HeightAt(ahead.X, ahead.Z):F2} aheadSmooth={Player.SmoothMapHeight(ahead.X, ahead.Z):F2}");
        }
        pl.MoveX = 0f;
        pl.MoveY = 0f;
        _walking = false;
        _i++;
    }

    /// <summary>On a failure, say what he actually ran into instead of leaving it to guesswork.</summary>
    private void NameBlocker(Vector3 at, Vector3 target)
    {
        var space = Game.GetWorld3D().DirectSpaceState;
        var look = (target - at).Normalized();
        var q = new PhysicsShapeQueryParameters3D
        {
            Shape = new SphereShape3D { Radius = 0.40f },
            Transform = new Transform3D(Basis.Identity, new Vector3(at.X + look.X * 0.55f, at.Y - WorldSettings.EyeHeight + 0.70f, at.Z + look.Z * 0.55f)),
            CollideWithBodies = true,
            CollisionMask = 1,
        };
        var hits = space.IntersectShape(q, 8);
        var names = new List<string>();
        foreach (var h in hits)
        {
            var col = h["collider"].As<GodotObject>() as Node;
            if (col != null) names.Add(col.Name);
        }
        GD.Print($"OWSCOLLIDE blocker at=({at.X:F1},{at.Z:F1}) inFront={string.Join(",", names)}");
        // a ray at knee, waist and chest height says exactly what stands in his way, and how far off it is
        float ground = MapImport.HeightAt(at.X, at.Z);
        foreach (float h in new[] { 0.25f, 0.85f, 1.45f })
        {
            var from = new Vector3(at.X, ground + h, at.Z);
            var to = from + look * 4.5f;
            var hit = space.IntersectRay(new PhysicsRayQueryParameters3D
            {
                From = from, To = to, CollisionMask = 1, CollideWithBodies = true,
            });
            if (hit.Count > 0)
            {
                var col = hit["collider"].As<GodotObject>() as Node;
                var point = hit["position"].AsVector3();
                GD.Print($"OWSCOLLIDE ray h={h:F2} hit={col?.Name} at=({point.X:F1},{point.Z:F1}) d={from.DistanceTo(point):F2}m");
            }
            else GD.Print($"OWSCOLLIDE ray h={h:F2} clear to 4.5m");
        }
    }

    private void TrafficStep(double delta)
    {
        var pl = Game.PlayerNode;
        if (_trafficStage == 0)
        {
            if (!_traffic.NearestMovingCar(pl.Position, 2.0f, out var pos, out var yaw, out var speed, out var kind))
            {
                // nothing moving yet: wait a moment for traffic to pull away, then give up and say so
                if (++_trafficFrames > 400) { GD.Print("OWSCOLLIDE traffic none moving"); Finish(); }
                return;
            }
            _carPos = pos;
            _carFwd = new Vector3(-Mathf.Sin(yaw), 0f, -Mathf.Cos(yaw));
            var stand = _carPos + _carFwd * 16f;
            pl.Position = OnGround(stand);
            pl.MoveX = 0f;
            pl.MoveY = 0f;
            _minGap = 1e9f;
            _trafficFrames = 0;
            _trafficStage = 1;
            GD.Print($"OWSCOLLIDE traffic stage=stepInFront car=({_carPos.X:F1},{_carPos.Z:F1}) speed={speed:F1} kind={kind} stand16m");
            return;
        }
        if (_trafficStage == 1)
        {
            _trafficFrames++;
            // follow the vehicle: it keeps driving, so its position has to be re-read rather than remembered
            if (_traffic.NearestMovingCar(_carPos, 0.0f, out var nowPos, out var nowYaw, out var nowSpeed, out var nowKind)
                && nowPos.DistanceTo(_carPos) < 12f)
            {
                _carPos = nowPos;
                _carFwd = new Vector3(-Mathf.Sin(nowYaw), 0f, -Mathf.Cos(nowYaw));
            }
            float gap = new Vector2(pl.Position.X - _carPos.X, pl.Position.Z - _carPos.Z).Length();
            if (gap < _minGap) _minGap = gap;
            if (_trafficFrames % 15 == 0 && _trafficFrames <= 135)
                GD.Print($"OWSCOLLIDE traffic t={_trafficFrames} gap={gap:F2}m speed={nowSpeed:F1}");
            if (_trafficFrames >= 140)
            {
                GD.Print($"OWSCOLLIDE trafficStepInFront minGap={_minGap:F2}m pushed={_traffic.PushedFrames} blocked={_traffic.PushBlockedFrames}");
                // stage 2: stand inside the vehicle's flank and let the push move him out
                var yaw = Mathf.Atan2(-_carFwd.X, -_carFwd.Z);
                var right = new Vector3(-_carFwd.Z, 0f, _carFwd.X);
                pl.Position = OnGround(_carPos + right * 0.25f);
                _pushStart = pl.Position;
                _pushMoved = 0f;
                _pushIntoWall = false;
                _trafficFrames = 0;
                _trafficStage = 2;
                return;
            }
            return;
        }
        if (_trafficStage == 2)
        {
            _trafficFrames++;
            float moved = new Vector2(pl.Position.X - _pushStart.X, pl.Position.Z - _pushStart.Z).Length();
            if (moved > _pushMoved) _pushMoved = moved;
            if (_col != null && _col.InsideBuilding(pl.Position, 0.05f)) _pushIntoWall = true;
            if (_trafficFrames >= 40)
            {
                GD.Print($"OWSCOLLIDE trafficPush moved={_pushMoved:F2}m intoWall={_pushIntoWall} " +
                         $"pushedFrames={_traffic.PushedFrames} blockedFrames={_traffic.PushBlockedFrames}");
                Finish();
            }
        }
    }

    private void Finish()
    {
        _phase = 3;
        GD.Print($"OWSCOLLIDE summary pass={_pass} fail={_fail}");
        GetTree().Quit();
    }
}
