using Godot;
using System;
using System.Collections.Generic;

namespace OpenWorldSeries;

/// <summary>--owsshops: counts the shopfronts, then searches camera positions until at least three boards are
/// fully inside the frame and facing the camera, and photographs that. A close-up is taken as well, so the Tamil
/// lettering can be checked for shape and joining.</summary>
public partial class ShopProbe : Node
{
    public OpenWorldSeries.Main Game;
    private int _f;
    private readonly List<(Vector3 stand, float yaw, float pitch)> _candidates = new();
    private int _next;
    private bool _evaluating;
    private int _bestCount;
    private (Vector3 stand, float yaw, float pitch) _best;
    private CityShops _shops;

    public override void _Process(double delta)
    {
        _f++;
        _shops ??= Game.GetNodeOrNull<CityShops>("CityShops");
        if (_shops == null) { if (_f > 30) GetTree().Quit(); return; }

        if (_triplanar)
        {
            var city = Game.GetNodeOrNull<CityTiles>("World/City");
            var p0 = Game.PlayerNode;
            // phase 0: baseline, phase 1: three-sample triplanar, phase 2: one-sample dominant axis
            if (_f == 12) { _phaseTime = 0f; _phaseFrames = 0; }
            if (_f > 12 && _f < 18) { _phaseTime += (float)delta; _phaseFrames++; }
            if (_f == 18)
            {
                _baseMs = _phaseTime / Mathf.Max(1, _phaseFrames) * 1000f;
                var tex = BuildSurfaceTexture(256);
                var shader = GD.Load<Shader>("res://shaders/triplanar_surface.gdshader");
                var mat = new ShaderMaterial { Shader = shader };
                mat.SetShaderParameter("albedo_tex", tex);
                mat.SetShaderParameter("tiling", 0.35f);
                mat.SetShaderParameter("strength", 0.5f);
                mat.SetShaderParameter("sharpness", 6f);
                _tex = tex;
                _what3 = city != null ? $"all tiles n={city.ApplyTriplanarToAll(mat)}" : "no city";
                GD.Print($"OWSTRIPLANAR baseline={_baseMs:F1}ms applied3={_what3}");
                _phaseTime = 0f; _phaseFrames = 0;
                // look down the open street so the walls are in frame, not the inside of one
                float bestRun = -1f;
                Vector3 bestDir = new Vector3(0f, 0f, -1f);
                for (int k = 0; k < 32; k++)
                {
                    float ang = k * Mathf.Pi / 16f;
                    var dir = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                    float run = 0f;
                    for (float d = 2f; d <= 90f; d += 2f)
                    {
                        if (CityWorld.WallAt(p0.Position.X + dir.X * d, p0.Position.Z + dir.Z * d)) break;
                        run = d;
                    }
                    if (run > bestRun) { bestRun = run; bestDir = dir; }
                }
                p0.Yaw = Mathf.Atan2(-bestDir.X, -bestDir.Z);
                p0.Pitch = 0.02f;
            }
            if (_f > 20 && _f < 26) { _phaseTime += (float)delta; _phaseFrames++; }
            if (_f == 26)
            {
                _ms3 = _phaseTime / Mathf.Max(1, _phaseFrames) * 1000f;
                var shader = GD.Load<Shader>("res://shaders/triplanar_axis.gdshader");
                var mat = new ShaderMaterial { Shader = shader };
                mat.SetShaderParameter("albedo_tex", _tex);
                mat.SetShaderParameter("tiling", 0.35f);
                mat.SetShaderParameter("strength", 0.5f);
                _what1 = city != null ? $"all tiles n={city.ApplyTriplanarToAll(mat)}" : "no city";
                GD.Print($"OWSTRIPLANAR threetap={_ms3:F1}ms ({( _ms3 / Mathf.Max(1f,_baseMs)):F2}x) applied1={_what1}");
                _phaseTime = 0f; _phaseFrames = 0;
            }
            if (_f > 28 && _f < 34) { _phaseTime += (float)delta; _phaseFrames++; }
            if (_f == 34)
            {
                _ms1 = _phaseTime / Mathf.Max(1, _phaseFrames) * 1000f;
                GD.Print($"OWSTRIPLANAR oneaxis={_ms1:F1}ms ({(_ms1 / Mathf.Max(1f,_baseMs)):F2}x) " +
                         $"base={_baseMs:F1}ms three={_ms3:F1}ms");
                Shot("triplanar");
                _triplanar = false;
                GetTree().Quit();
            }
            return;
        }
        if (_portrait)
        {
            if (_f == 22)
            {
                var traffic = Game.GetNodeOrNull<CityTraffic>("CityTraffic");
                if (traffic != null && traffic.FirstOfKind(CityTraffic.KindCar, out var cpos, out float cyaw))
                {
                    var fwd = new Vector3(-Mathf.Sin(cyaw), 0f, -Mathf.Cos(cyaw));
                    var right = new Vector3(-fwd.Z, 0f, fwd.X);
                    var stand = cpos + fwd * 4.2f + right * 4.6f;
                    var p0 = Game.PlayerNode;
                    p0.Position = new Vector3(stand.X, MapImport.HeightAt(stand.X, stand.Z) + WorldSettings.EyeHeight, stand.Z);
                    var look = cpos + new Vector3(0f, 0.75f, 0f) - p0.Position;
                    p0.Yaw = Mathf.Atan2(-look.X, -look.Z);
                    p0.Pitch = Mathf.Asin(Mathf.Clamp(look.Normalized().Y, -1f, 1f));
                    GD.Print($"OWSCARPORTRAIT car=({cpos.X:F1},{cpos.Z:F1}) stand=({stand.X:F1},{stand.Z:F1}) d={p0.Position.DistanceTo(cpos):F1}m");
                }
                else GD.Print("OWSCARPORTRAIT no car found");
            }
            if (_f == 28) { Shot("car"); _portrait = false; GetTree().Quit(); }
            return;
        }
        if (_rear)
        {
            // straight up the tail of the car, then the tail of an auto: no three-quarter angle to hide behind
            var traffic = Game.GetNodeOrNull<CityTraffic>("CityTraffic");
            if (_f == 22 && traffic != null)
            {
                if (traffic.FirstOfKind(CityTraffic.KindCar, out var cpos, out float cyaw))
                    StandBehind(cpos, cyaw, 5.4f, 0.85f, "carrear");
                else GD.Print("OWSREARSHOT no car");
            }
            if (_f == 26) Shot("carrear");
            if (_f == 30 && traffic != null && traffic.FirstOfKind(CityTraffic.KindRickshaw, out var apos, out float ayaw))
                StandBehind(apos, ayaw, 4.2f, 1.05f, "autorear");
            if (_f == 34) Shot("autorear");
            if (_f == 40) { _rear = false; GetTree().Quit(); }
            return;
        }
        if (_open)
        {
            if (_f == 20)
            {
                var p0 = Game.PlayerNode;
                // look down the street that is open from here: the direction with the longest run of clear ground
                float bestRun = -1f;
                Vector3 bestDir = new Vector3(0f, 0f, -1f);
                for (int k = 0; k < 32; k++)
                {
                    float ang = k * Mathf.Pi / 16f;
                    var dir = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                    float run = 0f;
                    for (float d = 2f; d <= 90f; d += 2f)
                    {
                        if (CityWorld.WallAt(p0.Position.X + dir.X * d, p0.Position.Z + dir.Z * d)) break;
                        run = d;
                    }
                    if (run > bestRun) { bestRun = run; bestDir = dir; }
                }
                p0.Yaw = Mathf.Atan2(-bestDir.X, -bestDir.Z);
                p0.Pitch = -0.03f;
                GD.Print($"OWSOPENPROBE stand=({p0.Position.X:F1},{p0.Position.Z:F1}) clearRun={bestRun:F0}m dir=({bestDir.X:F2},{bestDir.Z:F2})");
            }
            if (_f == 24) Shot("open1");
            if (_f == 40) Shot("open2");
            if (_f == 56) Shot("open3");
            if (_f == 130) { _open = false; GetTree().Quit(); }
            return;
        }
        if (_spawn)
        {
            if (_f == 20) SpawnView();
            if (_f == 24) Shot("spawn");
            if (_f == 26) AimAtNearestAuto();
            if (_f == 30) { Shot("spawnauto"); _spawn = false; GetTree().Quit(); }
            return;
        }
        if (_street)
        {
            if (_f == 20) { StreetView(); ApplyStreet(0); }
            if (_f == 24) { Shot("pavement1"); ApplyStreet(1); }
            if (_f == 28) { Shot("pavement2"); ApplyStreet(2); }
            if (_f == 32) { Shot("pavement3"); _street = false; GetTree().Quit(); }
            return;
        }
        if (_fast)
        {
            // --owsshopclose: skip the search, stand in front of the board nearest the known street view and shoot once
            if (_f == 25)
            {
                var p0 = Game.PlayerNode;
                var anchor = new Vector3(-246.3f, 0f, -263.5f);
                // the board nearest the street view that also faces it, so the close shot lands on the lettering
                var at = _shops.BoardPositions[0];
                var face = _shops.BoardFaces[0];
                float bestScore = -9f;
                for (int i = 0; i < _shops.BoardPositions.Count; i++)
                {
                    var b = _shops.BoardPositions[i];
                    var f = _shops.BoardFaces[i];
                    var toAnchor = new Vector2(anchor.X - b.X, anchor.Z - b.Z);
                    float d = toAnchor.Length();
                    if (d < 2f || d > 28f) continue;
                    float dot = (f.X * toAnchor.X + f.Z * toAnchor.Y) / d;
                    if (dot < 0.6f) continue;
                    float score = dot - d * 0.01f;
                    if (score > bestScore) { bestScore = score; at = b; face = f; }
                }
                var stand = at + face * 6.5f;
                p0.Position = new Vector3(stand.X, MapImport.HeightAt(stand.X, stand.Z) + WorldSettings.EyeHeight, stand.Z);
                var look = at - p0.Position;
                p0.Yaw = Mathf.Atan2(-look.X, -look.Z);
                p0.Pitch = Mathf.Asin(Mathf.Clamp(look.Normalized().Y, -1f, 1f));
                GD.Print($"OWSSHOPPROBE fast close board=({at.X:F1},{at.Z:F1}) stand=({stand.X:F1},{stand.Z:F1}) d={p0.Position.DistanceTo(at):F1}m");
            }
            if (_f == 31) { Shot("close"); _fast = false; GetTree().Quit(); }
            return;
        }
        if (_f == 20)
        {
            GD.Print($"OWSSHOPPROBE shops={_shops.ShopCount} boards={_shops.BoardPositions.Count}");
            BuildCandidates();
            GD.Print($"OWSSHOPPROBE candidates={_candidates.Count}");
        }
        // one candidate per two frames: set the camera, then read where the boards land on screen
        if (_candidates.Count > 0 && _next < _candidates.Count)
        {
            if (!_evaluating)
            {
                var c = _candidates[_next];
                var p = Game.PlayerNode;
                p.Position = new Vector3(c.stand.X, MapImport.HeightAt(c.stand.X, c.stand.Z) + WorldSettings.EyeHeight, c.stand.Z);
                p.Yaw = c.yaw; p.Pitch = c.pitch;
                _evaluating = true;
            }
            else
            {
                int inFrame = CountBoardsInFrame();
                if (inFrame > _bestCount)
                {
                    _bestCount = inFrame;
                    _best = _candidates[_next];
                    GD.Print($"OWSSHOPPROBE best={_bestCount} at candidate {_next}");
                }
                _evaluating = false;
                _next++;
            }
        }
        if (_candidates.Count > 0 && _next >= _candidates.Count && _bestCount > 0 && _f % 2 == 0 && _shots == 0)
        {
            var p = Game.PlayerNode;
            p.Position = new Vector3(_best.stand.X, MapImport.HeightAt(_best.stand.X, _best.stand.Z) + WorldSettings.EyeHeight, _best.stand.Z);
            p.Yaw = _best.yaw; p.Pitch = _best.pitch;
            GD.Print($"OWSSHOPPROBE chosen boards={_bestCount} stand=({_best.stand.X:F1},{_best.stand.Z:F1}) yaw={_best.yaw:F2} pitch={_best.pitch:F2}");
            Shot("street");
            _shots = 1;
        }
        if (_shots == 1 && _f % 2 == 0 && _f > 24)
        {
            // close up on the middle board of the chosen view
            var p = Game.PlayerNode;
            var at = _shops.BoardPositions[0];
            float bestD = 1e9f;
            foreach (var b in _shops.BoardPositions)
            {
                float d = b.DistanceTo(p.Position);
                if (d < bestD) { bestD = d; at = b; }
            }
            int idx = _shops.BoardPositions.IndexOf(at);
            var face = _shops.BoardFaces[idx >= 0 ? idx : 0];
            var stand = at - face * 6.5f;
            p.Position = new Vector3(stand.X, MapImport.HeightAt(stand.X, stand.Z) + WorldSettings.EyeHeight, stand.Z);
            var look = at - p.Position;
            p.Yaw = Mathf.Atan2(-look.X, -look.Z);
            p.Pitch = Mathf.Asin(Mathf.Clamp(look.Normalized().Y, -1f, 1f));
            GD.Print($"OWSSHOPPROBE close board=({at.X:F1},{at.Z:F1}) d={p.Position.DistanceTo(at):F1}m");
            _shots = 2;
        }
        if (_shots == 2 && _f % 2 == 0)
        {
            // let the viewport draw the moved camera before shooting
            Shot("close");
            _shots = 3;
            GetTree().Quit();
        }
        if (_f > 400) GetTree().Quit();
    }

    private int _shots;
    private bool _fast;
    private bool _street;
    private bool _spawn;
    private bool _open;
    private bool _portrait;
    private bool _rear;
    private bool _triplanar;
    private float _frameBefore, _frameAfter;
    private float _phaseTime, _baseMs, _ms3, _ms1;
    private int _phaseFrames;
    private string _what3 = "", _what1 = "";
    private Texture2D _tex;

    /// <summary>A small tiling surface texture built in code: coarse blotches for wear, fine grain for tooth.</summary>
    private static ImageTexture BuildSurfaceTexture(int size)
    {
        var noise = new FastNoiseLite { NoiseType = FastNoiseLite.NoiseTypeEnum.SimplexSmooth, Frequency = 0.035f, Seed = 7 };
        var grain = new FastNoiseLite { NoiseType = FastNoiseLite.NoiseTypeEnum.Value, Frequency = 0.55f, Seed = 11 };
        var img = Image.Create(size, size, false, Image.Format.Rgb8);
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float blotch = noise.GetNoise2D(x, y) * 0.5f + 0.5f;
                float fine = grain.GetNoise2D(x, y) * 0.5f + 0.5f;
                float v = 0.78f + blotch * 0.18f + (fine - 0.5f) * 0.10f;
                v = Mathf.Clamp(v, 0f, 1f);
                img.SetPixel(x, y, new Color(v, v * 0.995f, v * 0.985f));
            }
        img.GenerateMipmaps();
        return ImageTexture.CreateFromImage(img);
    }
    private bool _openAimed;
    private int _openAimFrame;
    private float _pickDistance;
    private readonly List<Vector3> _cars = new();
    private Vector3 _nearestAuto;
    private float _nearestAutoDistance;

    public override void _Ready()
    {
        _fast = System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--owsshopclose") >= 0;
        _street = System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--owsstreet") >= 0;
        _spawn = System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--owsspawn") >= 0;
        _open = System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--owsopenshot") >= 0;
        _portrait = System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--owscarportrait") >= 0;
        _triplanar = System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--owstriplanar") >= 0;
        _rear = System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--owsrearshot") >= 0;
    }

    /// <summary>--owsspawn: what he sees the moment the city opens, and how far the nearest parked auto is.</summary>
    private void SpawnView()
    {
        var p = Game.PlayerNode;
        var street = Game.GetNodeOrNull<CityStreet>("CityStreet");
        _nearestAutoDistance = 1e9f;
        if (street != null)
            foreach (var a in street.AutoPositions)
            {
                float d = a.DistanceTo(p.Position);
                if (d < _nearestAutoDistance) { _nearestAutoDistance = d; _nearestAuto = a; }
            }
        GD.Print($"OWSSPAWNPROBE spawn=({CityWorld.Spawn.X:F1},{CityWorld.Spawn.Z:F1}) player=({p.Position.X:F1},{p.Position.Y:F2},{p.Position.Z:F1}) " +
                 $"yaw={p.Yaw:F2} autos={(street != null ? street.AutoPositions.Count : -1)} nearestAuto={_nearestAutoDistance:F1}m");
    }

    private void AimAtNearestAuto()
    {
        if (_nearestAutoDistance > 900f) return;
        var p = Game.PlayerNode;
        var look = _nearestAuto + new Vector3(0f, 1.0f, 0f) - p.Position;
        p.Yaw = Mathf.Atan2(-look.X, -look.Z);
        p.Pitch = Mathf.Asin(Mathf.Clamp(look.Normalized().Y, -1f, 1f));
        GD.Print($"OWSSPAWNPROBE turned to the auto at ({_nearestAuto.X:F1},{_nearestAuto.Z:F1})");
    }

    /// <summary>--owsstreet: find a tea stall with an auto parked at the kerb beside it and take three views from
    /// the road, so the stall, its chairs, the auto and the goods on the shop's step are all in one frame.</summary>
    private readonly List<(Vector3 eye, Vector3 target)> _streetViews = new();

    private void StreetView()
    {
        var street = Game.GetNodeOrNull<CityStreet>("CityStreet");
        if (street == null || street.Stalls.Count == 0 || street.AutoPositions.Count == 0)
        {
            GD.Print($"OWSSTREETPROBE nothing to shoot street={(street != null)} " +
                     $"stalls={(street != null ? street.Stalls.Count : -1)} autos={(street != null ? street.AutoPositions.Count : -1)}");
            return;
        }
        int best = 0;
        float bestD = 1e9f;
        for (int i = 0; i < street.Stalls.Count; i++)
            foreach (var a in street.AutoPositions)
            {
                float d = street.Stalls[i].pos.DistanceTo(a);
                if (d < bestD) { bestD = d; best = i; }
            }
        var stall = street.Stalls[best];
        var shopAt = best < street.StallShops.Count ? street.StallShops[best] : stall.pos;
        var target = (stall.pos + shopAt) * 0.5f + stall.face * 0.4f + new Vector3(0f, 1.1f, 0f);
        var space = Game.GetWorld3D().DirectSpaceState;
        foreach (float off in new[] { -3.5f, 0f, 3.5f })
        {
            foreach (float outDistance in new[] { 8f, 6.5f, 10f })
            {
                var at = stall.pos + stall.face * outDistance + stall.along * off;
                var eye = new Vector3(at.X, MapImport.HeightAt(at.X, at.Z) + WorldSettings.EyeHeight, at.Z);
                var q = PhysicsRayQueryParameters3D.Create(eye, target, 1);
                q.HitFromInside = false;
                if (space.IntersectRay(q).Count > 0) continue;
                _streetViews.Add((eye, target));
                break;
            }
        }
        GD.Print($"OWSSTREETPROBE stall=({stall.pos.X:F1},{stall.pos.Z:F1}) auto={bestD:F1}m views={_streetViews.Count} " +
                 $"stalls={street.Stalls.Count} autos={street.AutoPositions.Count}");
    }

    private void ApplyStreet(int index)
    {
        if (_streetViews.Count == 0) return;
        var view = _streetViews[Mathf.Min(index, _streetViews.Count - 1)];
        var p = Game.PlayerNode;
        p.Position = view.eye;
        var look = view.target - p.Position;
        p.Yaw = Mathf.Atan2(-look.X, -look.Z);
        p.Pitch = Mathf.Asin(Mathf.Clamp(look.Normalized().Y, -1f, 1f));
    }

    private void BuildCandidates()
    {
        // boards that have neighbours, so a view can hold three of them
        var spots = new List<int>();
        for (int i = 0; i < _shops.BoardPositions.Count; i++)
        {
            int n = 0;
            for (int j = 0; j < _shops.BoardPositions.Count; j++)
                if (i != j && _shops.BoardPositions[i].DistanceTo(_shops.BoardPositions[j]) < 30f) n++;
            if (n >= 2) spots.Add(i);
        }
        int taken = 0;
        foreach (int i in spots)
        {
            if (taken >= 6) break;
            taken++;
            var at = _shops.BoardPositions[i];
            var face = _shops.BoardFaces[i];
            // the centre of the little group this board belongs to
            var centre = at; int cnt = 1;
            for (int j = 0; j < _shops.BoardPositions.Count; j++)
            {
                if (j == i || _shops.BoardPositions[j].DistanceTo(at) > 30f) continue;
                centre += _shops.BoardPositions[j]; cnt++;
            }
            centre /= cnt;
            foreach (float dist in new[] { 9f, 12f, 15f, 18f })
                foreach (float turn in new[] { 0f, 0.22f, -0.22f, 0.42f, -0.42f })
                {
                    var dirOut = new Vector3(face.X, 0f, face.Z);
                    var rot = new Vector3(Mathf.Cos(turn) * dirOut.X - Mathf.Sin(turn) * dirOut.Z, 0f,
                                          Mathf.Sin(turn) * dirOut.X + Mathf.Cos(turn) * dirOut.Z);
                    var stand = centre + rot * dist;
                    var traffic = Game.GetNodeOrNull<CityTraffic>("CityTraffic");
                    if (traffic != null && traffic.IsWallAt(stand.X, stand.Z)) continue;
                    if (MapImport.HeightAt(stand.X, stand.Z) < WorldSettings.WaterY + 0.6f) continue;
                    var people = Game.GetNodeOrNull<CityPeople>("CityPeople");
                    if (people != null && people.NearestPersonDistance(new Vector3(stand.X, MapImport.HeightAt(stand.X, stand.Z) + WorldSettings.EyeHeight, stand.Z)) < 2f) continue;
                    var eye = new Vector3(stand.X, MapImport.HeightAt(stand.X, stand.Z) + WorldSettings.EyeHeight, stand.Z);
                    var look = centre - eye;
                    float yaw = Mathf.Atan2(-look.X, -look.Z);
                    float pitch = Mathf.Asin(Mathf.Clamp(look.Normalized().Y, -1f, 1f));
                    _candidates.Add((stand, yaw, pitch));
                }
        }
    }

    /// <summary>How many boards are fully inside the frame, facing the camera, and not too far to read.</summary>
    private int CountBoardsInFrame()
    {
        var cam = Game.PlayerNode.Cam;
        var size = Game.GetViewport().GetVisibleRect().Size;
        int n = 0;
        for (int i = 0; i < _shops.BoardPositions.Count; i++)
        {
            var at = _shops.BoardPositions[i];
            var face = _shops.BoardFaces[i];
            float d = at.DistanceTo(cam.GlobalPosition);
            if (d > 26f || d < 4f) continue;   // must be close enough to read
            var toCam = (cam.GlobalPosition - at).Normalized();
            if (face.Dot(toCam) < 0.25f) continue;                       // board must face the camera
            var screen = cam.UnprojectPosition(at);
            if (cam.IsPositionBehind(at)) continue;
            if (screen.X < size.X * 0.08f || screen.X > size.X * 0.92f) continue;
            if (screen.Y < size.Y * 0.08f || screen.Y > size.Y * 0.92f) continue;
            n++;
        }
        return n;
    }

    private string _rearShotName = "";

    /// <summary>Stand directly behind a vehicle, on its own centre line, and look at a point on its body.</summary>
    private void StandBehind(Vector3 pos, float yaw, float distance, float height, string tag)
    {
        var fwd = new Vector3(-Mathf.Sin(yaw), 0f, -Mathf.Cos(yaw));
        var stand = pos - fwd * distance;
        var p = Game.PlayerNode;
        p.Position = new Vector3(stand.X, MapImport.HeightAt(stand.X, stand.Z) + WorldSettings.EyeHeight, stand.Z);
        var look = pos + new Vector3(0f, height, 0f) - p.Position;
        p.Yaw = Mathf.Atan2(-look.X, -look.Z);
        p.Pitch = Mathf.Asin(Mathf.Clamp(look.Normalized().Y, -1f, 1f));
        // two shots per probe: the first frame settles the camera, the second is the one that is kept
        GD.Print($"OWSREARSHOT {tag} at=({pos.X:F1},{pos.Z:F1}) stand=({stand.X:F1},{stand.Z:F1}) d={distance:F1}m eye={p.Position.Y:F2}");
    }

    private void Shot(string name)
    {
        using var im = Game.GetViewport().GetTexture().GetImage();
        im.SavePng("/downloads/city-shops-" + name + ".png");
        GD.Print($"OWSSHOPPROBE saved /downloads/city-shops-{name}.png");
    }
}
