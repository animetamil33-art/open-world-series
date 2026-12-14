using Godot;
using System.Threading.Tasks;

namespace OpenWorldSeries;

/// <summary>b78 evidence: generator 10 carves rivers and lakes and gives them their own water surface.
/// The probe finds the nearest water to spawn, measures the patch (depth, level variation, shoreline),
/// counts the water meshes that actually streamed in, and takes two renders.</summary>
public partial class WaterProbe : Node
{
    public Main Game;
    void Shot(string n) { using var im = Game.GetViewport().GetTexture().GetImage(); im.SavePng("/downloads/b78-" + n + ".png"); }

    /// <summary>The far-terrain transaction commits over several frames; a render taken before that
    /// shows the sea plane instead of the ground, so every shot waits for coverage.</summary>
    async System.Threading.Tasks.Task Settle(int maxFrames = 600)
    {
        var stream = GetTree().Root.FindChild("TerrainFar", true, false) as FarTerrainStreamer;
        for (int i = 0; i < maxFrames; i++)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (stream == null) continue;
            if (stream.Settled && stream.HasCompleteCoverage(new Vector2(Game.PlayerNode.X, Game.PlayerNode.Z))) { GD.Print($"OWSWATER settled after {i} frames"); return; }
        }
        GD.Print("OWSWATER settle timeout");
    }

    async System.Threading.Tasks.Task Frames(int n)
    {
        for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    public override async void _Ready()
    {
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        Game.SetState(GameState.Game);
        Game.PlayerNode.SetProcess(false);
        Game.DropSpawnCover();
        await Frames(20);

        if (System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--owsphase2") >= 0)
        {
            await Phase2Shots();
            GetTree().Quit(0);
            return;
        }

        var p = Game.PlayerNode;
        // Everything is measured in LOGICAL coordinates; the node position is local to the floating origin.
        float sx = 0f, sz = 0f;   // scan around the LOGICAL origin: there the terrain tiles, not the far shell, are the visible geometry
        bool spawnWet = Gen10Terrain.Wet(sx, sz, out double spawnLevel, out double spawnDepth);
        GD.Print($"OWSWATER spawn logical=({sx:F0},{sz:F0}) origin=({WorldOrigin.X:F0},{WorldOrigin.Z:F0}) wet={spawnWet} level={spawnLevel:F2} depth={spawnDepth:F2}");

        // how much of the land carries water: 200 m grid over a 2 km square
        int sampleWet = 0, sampleN = 0;
        for (float dz = -600; dz <= 600; dz += 60)
            for (float dx = -600; dx <= 600; dx += 60)
            { sampleN++; if (Gen10Terrain.Wet(sx + dx, sz + dz, out _, out _)) sampleWet++; }
        GD.Print($"OWSWATER coverage wet={sampleWet}/{sampleN} = {(100.0 * sampleWet / sampleN):F1}%");

        // nearest freshwater (above sea level) in a 6 km square around the origin
        bool found = false;
        Vector2 best = Vector2.Zero;
        float bestDist = 0;
        for (float dz = -2000; dz <= 2000; dz += 80)
            for (float dx = -2000; dx <= 2000; dx += 80)
            {
                float x = dx, z = dz;
                if (!Gen10Terrain.Wet(x, z, out double lv0, out double d) || d <= 0.25 || lv0 < 2.0) continue;
                float dist = Mathf.Sqrt(x * x + z * z);
                if (dist < bestDist || !found) { best = new Vector2(x, z); bestDist = dist; found = true; }
            }
        GD.Print($"OWSWATER nearest found={found} logical=({best.X:F0},{best.Y:F0}) dist={bestDist:F0}");
        if (!found) { GD.Print("OWSWATER FAIL no water found"); GD.Print("OWSWATERDONE"); GetTree().Quit(1); return; }

        foreach (var dir in new[] { new Vector2(1, 0), new Vector2(0, 1) })
        {
            GD.Print($"OWSWATER profile dir=({dir.X:F0},{dir.Y:F0})");
            for (int k = -120; k <= 120; k += 10)
            {
                float x = best.X + dir.X * k, z = best.Y + dir.Y * k;
                double m = Gen10Terrain.Mask(x, z);
                double lv = Gen10Terrain.Level(x, z) - Gen10Terrain.DryBelow;
                double g = Gen10Terrain.HeightD(x, z);
                bool w = Gen10Terrain.Wet(x, z, out _, out _);
                double nb = NewWorldTerrain.Noise(x / 1150.0, z / 1150.0, 2201);
                GD.Print($"PROF k={k,4} nb={nb:F4} d={System.Math.Abs(nb - 0.5):F4} mask={m:F3} level={lv:F2} ground={g:F2} wet={w}");
            }
        }
        int wetCells = 0, dryCells = 0, shoreCells = 0, isolated = 0, total = 0;
        double maxDepth = 0, minLevel = 1e9, maxLevel = -1e9, levelAtBest = 0;
        for (float dz = -40; dz <= 40; dz += 2)
            for (float dx = -40; dx <= 40; dx += 2)
            {
                float x = best.X + dx, z = best.Y + dz;
                total++;
                bool wet = Gen10Terrain.Wet(x, z, out double lv, out double dp);
                if (wet)
                {
                    wetCells++;
                    maxDepth = System.Math.Max(maxDepth, dp);
                    minLevel = System.Math.Min(minLevel, lv); maxLevel = System.Math.Max(maxLevel, lv);
                    if (dx == 0 && dz == 0) levelAtBest = lv;
                    int neighbours = 0;
                    for (int k = 0; k < 4; k++)
                    {
                        float ox = k == 0 ? 2 : k == 1 ? -2 : 0, oz = k == 2 ? 2 : k == 3 ? -2 : 0;
                        if (Gen10Terrain.Wet(x + ox, z + oz, out _, out _)) neighbours++;
                    }
                    if (neighbours == 0) isolated++;
                }
                else
                {
                    dryCells++;
                    float h = Gen10Terrain.Height(x, z);
                    if (System.Math.Abs(h - lv) < 0.6f) shoreCells++;
                }
            }
        float hb = Gen10Terrain.Height(best.X, best.Y);
        GD.Print($"OWSWATER patch cells={total} wet={wetCells} dry={dryCells} shoreBand={shoreCells} isolatedWet={isolated} maxDepth={maxDepth:F2} levelRange={(maxLevel - minLevel):F2} bed={hb:F2} levelAtCentre={levelAtBest:F2}");

        double mMin = 1, mMax = 0, mSum = 0; int mN = 0;
        for (float dz = -40; dz <= 40; dz += 4) for (float dx = -40; dx <= 40; dx += 4)
        { double m = Gen10Terrain.Mask(best.X + dx + WorldOrigin.X, best.Y + dz + WorldOrigin.Z); mMin = System.Math.Min(mMin, m); mMax = System.Math.Max(mMax, m); mSum += m; mN++; }
        GD.Print($"OWSWATER mask min={mMin:F3} max={mMax:F3} mean={(mSum / mN):F3} samples={mN}");

        int waterNodes = GetTree().Root.FindChildren("Water*", "MeshInstance3D", true, false).Count;
        // nothing may sit in the water: stones and sticks come from PickupField.Generate
        int pkTotal = 0, pkWet = 0;
        for (int ti = -40; ti <= 40; ti++)
            for (int tj = -40; tj <= 40; tj++)
                foreach (var it in PickupField.Generate(ti, tj))
                {
                    pkTotal++;
                    if (Gen10Terrain.WetD(it.LPos.X, it.LPos.Z)) pkWet++;
                }
        GD.Print($"OWSWATER pickups total={pkTotal} inWater={pkWet}");

        GD.Print($"OWSWATER meshes waterNodes={waterNodes}");

        // local position for a logical point
        Vector3 Local(float lx, float ly, float lz) => new Vector3(lx - (float)WorldOrigin.X, ly, lz - (float)WorldOrigin.Z);

        float wl = Gen10Terrain.WaterLevel(best.X, best.Y);
        p.Position = Local(best.X + 16f, wl + 24f, best.Y + 22f);
        p.Cam.LookAt(Local(best.X, wl, best.Y));
        Game.DropSpawnCover();
        await Settle();
        await Frames(6);
        GD.Print($"OWSWATER cam aerial local=({p.Position.X:F0},{p.Position.Z:F0}) origin=({WorldOrigin.X:F0},{WorldOrigin.Z:F0})");
        Shot("water-aerial");
        var cam = Game.GetViewport().GetCamera3D();
        float groundUnder = TerrainNoise.HeightAtFar(cam.GlobalPosition.X, cam.GlobalPosition.Z);
        var ocean = new System.Collections.Generic.List<Node>();
        void Walk(Node n)
        {
            if (n is WaterGenerator) ocean.Add(n);
            foreach (var c in n.GetChildren()) Walk(c);
        }
        Walk(GetTree().Root);
        GD.Print($"OWSWATER cam global=({cam.GlobalPosition.X:F1},{cam.GlobalPosition.Y:F1},{cam.GlobalPosition.Z:F1}) ground={groundUnder:F2} oceanNodes={ocean.Count}");
        foreach (var o in ocean) if (o is Node3D o3) { GD.Print($"OWSWATER ocean node {o.Name} y={o3.GlobalPosition.Y:F2} visible={o3.IsVisibleInTree()}"); o3.Visible = false; }
        GD.Print($"OWSWATER ocean found={ocean.Count}");
        await Frames(6);
        Shot("water-noocean");
        var waterNodesList = GetTree().Root.FindChildren("Water*", "MeshInstance3D", true, false);
        int shown = 0;
        foreach (var n in waterNodesList)
        {
            var mi2 = n as MeshInstance3D;
            if (mi2 == null || !mi2.IsVisibleInTree()) continue;
            shown++;
            if (shown <= 3)
            {
                var box = mi2.GetAabb();
                GD.Print($"OWSWATER mesh {mi2.Name} pos=({mi2.GlobalPosition.X:F0},{mi2.GlobalPosition.Y:F2},{mi2.GlobalPosition.Z:F0}) aabb=({box.Position.X:F0},{box.Position.Y:F2},{box.Position.Z:F0})..({box.End.X:F0},{box.End.Y:F2},{box.End.Z:F0})");
            }
        }
        GD.Print($"OWSWATER visibleWaterMeshes={shown} of {waterNodesList.Count}");
        int farVisible = 0, farTotal = 0;
        foreach (var n in GetTree().Root.FindChildren("Far_*", "MeshInstance3D", true, false)) { farTotal++; if (n is MeshInstance3D fm && fm.IsVisibleInTree()) farVisible++; }
        GD.Print($"OWSWATER tiles visible={farVisible} of {farTotal}");
        int waterVisible2 = 0;
        foreach (var n in GetTree().Root.FindChildren("Water*", "MeshInstance3D", true, false)) if (n is MeshInstance3D wm && wm.IsVisibleInTree()) waterVisible2++;
        GD.Print($"OWSWATER afterTeleport waterVisible={waterVisible2}");
        foreach (var n in waterNodesList) if (n is MeshInstance3D m3) m3.Visible = false;
        await Frames(6);
        Shot("water-off");
        foreach (var n in waterNodesList) if (n is MeshInstance3D m3) m3.Visible = true;

        float shoreX = best.X, shoreZ = best.Y;
        for (float r = 3; r < 40; r += 1f)
        {
            float x = best.X + r, z = best.Y;
            if (!Gen10Terrain.Wet(x, z, out _, out _)) { shoreX = x; shoreZ = z; break; }
        }
        float sy = Gen10Terrain.Height(shoreX, shoreZ);
        p.Position = Local(shoreX, sy + WorldSettings.EyeHeight, shoreZ);
        p.Cam.LookAt(Local(best.X, Gen10Terrain.WaterLevel(best.X, best.Y), best.Y));
        Game.DropSpawnCover();
        await Settle();
        await Frames(6);
        Shot("water-shore");

        bool ok = found && wetCells > 40 && maxDepth > 0.3 && maxDepth < Gen10Terrain.BedDepth + 0.15 && isolated * 20 < wetCells && waterNodes > 0;
        GD.Print($"OWSWATER PASS checks water={found} wetCells={wetCells} depthBounded={maxDepth < Gen10Terrain.BedDepth + 0.15} connected={isolated * 20 < wetCells} meshes={waterNodes > 0} ok={ok}");
        GD.Print(ok ? "OWSWATER PASS" : "OWSWATER FAIL");
        GD.Print("OWSWATERDONE");
        GetTree().Quit(ok ? 0 : 1);
    }

    /// <summary>b147: the phase 2 frame set on its own, so the shots do not wait behind the full baseline scan.</summary>
    async System.Threading.Tasks.Task Phase2Shots()
    {
        var p = Game.PlayerNode;
        Vector3 Local(float lx, float ly, float lz) => new Vector3(lx - (float)WorldOrigin.X, ly, lz - (float)WorldOrigin.Z);
        float Extent(float lx, float lz)
        {
            int wet = 0, n = 0;
            for (float dz = -14f; dz <= 14f; dz += 7f)
                for (float dx = -14f; dx <= 14f; dx += 7f) { n++; if (Gen10Terrain.WetD(lx + dx, lz + dz)) wet++; }
            return wet / (float)n;
        }
        float bestLake = -1f, bestRiver = 9f, lakeX = 0, lakeZ = 0, riverX = 0, riverZ = 0, coastX = 0, coastZ = 0;
        bool haveCoast = false;
        for (float dz = -1700f; dz <= 1700f; dz += 40f)
            for (float dx = -1700f; dx <= 1700f; dx += 40f)
            {
                if (!Gen10Terrain.WetD(dx, dz)) continue;
                float e = Extent(dx, dz);
                if (e >= 0.9f && e > bestLake) { bestLake = e; lakeX = dx; lakeZ = dz; }
                if (e <= 0.3f && e < bestRiver) { bestRiver = e; riverX = dx; riverZ = dz; }
                float lvl = Gen10Terrain.WaterLevel(dx, dz);
                if (!haveCoast && lvl < WorldSettings.WaterY + 0.9f) { haveCoast = true; coastX = dx; coastZ = dz; }
            }
        GD.Print($"OWSWATER2 sites lake=({lakeX:F0},{lakeZ:F0}) e={bestLake:F2} river=({riverX:F0},{riverZ:F0}) e={bestRiver:F2} coast=({coastX:F0},{coastZ:F0}) found={haveCoast}");
        if (bestRiver < 9f)
        {
            int wx = 0, wz = 0;
            for (float t = -80f; t <= 80f; t += 0.5f) { if (Gen10Terrain.WetD(riverX + t, riverZ)) wx++; if (Gen10Terrain.WetD(riverX, riverZ + t)) wz++; }
            GD.Print($"OWSWATER2 width riverAt=({riverX:F0},{riverZ:F0}) wetAcrossX={wx * 0.5f:F1}m wetAcrossZ={wz * 0.5f:F1}m designedHalfWidths=20.0m/12.0m");
        }
        // b147 diag: what the sea plane thinks the bed is, and what is actually floating on it
        void Diag(float lx, float lz)
        {
            var dir = new Vector2(0.8f, 0.6f).Normalized();
            GD.Print($"OWSDIAG waterY={WorldSettings.WaterY:F2} site=({lx:F0},{lz:F0}) level={Gen10Terrain.WaterLevel(lx, lz):F2}");
            WaterGenerator.All.RemoveAll(g => !GodotObject.IsInstanceValid(g));
            foreach (var g in WaterGenerator.All)
                GD.Print($"OWSDIAG generator pos=({g.Position.X:F0},{g.Position.Y:F2},{g.Position.Z:F0}) depth_shading={g.DepthShading:F1} detail={g.DetailLevel:F1}");
            WaterGenerator live = null;
            foreach (var g in WaterGenerator.All) if (GodotObject.IsInstanceValid(g)) live = g;
            foreach (float d in new[] { 0f, 5f, 10f, 20f, 40f, 70f, 120f })
            {
                float wx = lx + dir.X * d, wz = lz + dir.Y * d;
                float h = Gen10Terrain.Height(wx, wz), lvl = Gen10Terrain.WaterLevel(wx, wz);
                string gen = live == null ? "none" : $"{live.Depth01At(wx, wz) * 12f:F2}m";
                GD.Print($"OWSDIAG ahead={d:F0}m at=({wx:F0},{wz:F0}) ground={h:F2} level={lvl:F2} depth={lvl - h:F2}m wetD={Gen10Terrain.WetD(wx, wz)} seaplaneBed={gen}");
            }
            int shown = 0;
            void Walk(Node n, int depth)
            {
                if (n is MeshInstance3D mi && GodotObject.IsInstanceValid(mi) && mi.IsVisibleInTree())
                {
                    var aabb = mi.GetAabb();
                    var c = mi.GlobalPosition;
                    float dx = c.X - (lx - (float)WorldOrigin.X), dz = c.Z - (lz - (float)WorldOrigin.Z);
                    float r = Mathf.Sqrt(dx * dx + dz * dz);
                    var size = aabb.Size;
                    float lvlHere = Gen10Terrain.WaterLevel(lx, lz);
                    if (r < 45f && size.Length() < 9f && c.Y > lvlHere - 1.5f && c.Y < lvlHere + 4.0f && shown < 40)
                    {
                        shown++;
                        string chain = n.Name;
                        for (var q = n.GetParent(); q != null && q != GetTree().Root; q = q.GetParent()) chain = q.Name + "/" + chain;
                        GD.Print($"OWSDIAG float r={r:F1}m node={chain} pos=({c.X:F1},{c.Y:F2},{c.Z:F1}) size=({size.X:F2},{size.Y:F2},{size.Z:F2})");
                    }
                }
                foreach (var ch in n.GetChildren()) Walk(ch, depth + 1);
            }
            foreach (var ch in Game.GetChildren()) Walk(ch, 0);
            GD.Print($"OWSDIAG floatshown={shown}");
        }
        async Task Look(float lx, float lz, float dist, float height, string name)
        {
            float lvl = Gen10Terrain.WaterLevel(lx, lz);
            var dir = new Vector2(0.8f, 0.6f).Normalized();
            // b147: a teleport lands before the ground mesh exists, so the sea plane shows through the hole.
            // Wait for real coverage, then place again: a floating-origin rebase during the wait moves the
            // local frame under a fixed local position, which is how a coast shot ended up 4.4 km away.
            // b147: a teleport into an unloaded area drops the player through the missing ground, and the
            // game's fall recovery lands it 4 km away. Hover for the shot, then hand control back.
            bool wasFlying = p.Flying;
            p.Flying = true;
            p.VelY = 0f;
            for (int attempt = 0; attempt < 3; attempt++)
            {
                p.Position = Local(lx + dir.X * dist, lvl + height, lz + dir.Y * dist);
                p.VelY = 0f;
                Game.DropSpawnCover();
                await Settle();
                p.Position = Local(lx + dir.X * dist, lvl + height, lz + dir.Y * dist);
                await Frames(3);
                float wx0 = p.Position.X + (float)WorldOrigin.X, wz0 = p.Position.Z + (float)WorldOrigin.Z;
                if (Mathf.Abs(wx0 - (lx + dir.X * dist)) < 25f && Mathf.Abs(wz0 - (lz + dir.Y * dist)) < 25f) break;
                GD.Print($"OWSSHOT replace {name} attempt={attempt} off=({wx0 - (lx + dir.X * dist):F0},{wz0 - (lz + dir.Y * dist):F0})m");
            }
            p.Cam.LookAt(Local(lx, lvl, lz));
            await Frames(45);
            // b147: no frame is evidence unless the harness proves the world is there and the camera is where
            // it was meant to be. Both checks print on every shot and a failure skips the file.
            var aim = Local(lx, lvl, lz);
            float camDist = p.Position.DistanceTo(aim);
            bool aimOk = camDist < dist * 2f + 8f;
            float camWx = p.Position.X + (float)WorldOrigin.X, camWz = p.Position.Z + (float)WorldOrigin.Z;
            float groundHere = Gen10Terrain.Height(camWx, camWz);
            float levelHere = Gen10Terrain.WaterLevel(camWx, camWz);
            var from = p.Position + new Vector3(0f, 60f, 0f);
            var q = PhysicsRayQueryParameters3D.Create(from, p.Position - new Vector3(0f, 400f, 0f));
            var hit = p.GetWorld3D().DirectSpaceState.IntersectRay(q);
            float hitY = hit.Count > 0 ? ((Vector3)hit["position"]).Y : float.NaN;
            bool groundOk = hit.Count > 0 && Mathf.Abs(hitY - groundHere) < 2.5f;
            GD.Print($"OWSSHOT {name} cam=({p.Position.X:F1},{p.Position.Y:F2},{p.Position.Z:F1}) world=({camWx:F1},{camWz:F1}) aimDist={camDist:F1}m aimOk={aimOk} ground={groundHere:F2} level={levelHere:F2} rayY={(float.IsNaN(hitY) ? -999f : hitY):F2} groundOk={groundOk}");
            p.Flying = wasFlying;
            if (!aimOk || !groundOk)
            {
                GD.Print($"OWSSHOT FAIL {name} aimOk={aimOk} groundOk={groundOk} file=notwritten");
                return;
            }
            using var im = Game.GetViewport().GetTexture().GetImage();
            im.SavePng("/downloads/b147-" + name + ".png");
            GD.Print($"OWSWATER2 {name} cam=({p.Position.X:F1},{p.Position.Y:F1},{p.Position.Z:F1}) target=({lx:F0},{lvl:F2},{lz:F0})");
            var fwd = (Local(lx, lvl, lz) - p.Position).Normalized();
            var line = new System.Text.StringBuilder("OWSWATER2 ground");
            foreach (float d in new[] { 0f, 10f, 30f, 60f, 120f })
            {
                float wx = lx + fwd.X * d, wz = lz + fwd.Z * d;
                line.Append($" {d:F0}m={Gen10Terrain.Height(wx, wz):F2}/{Gen10Terrain.WaterLevel(wx, wz):F2}");
            }
            WaterGenerator.All.RemoveAll(g => !GodotObject.IsInstanceValid(g));
            string gen = WaterGenerator.All.Count > 0 ? $"gen=({WaterGenerator.All[^1].Position.X:F0},{WaterGenerator.All[^1].Position.Y:F2},{WaterGenerator.All[^1].Position.Z:F0})" : "gen=none";
            GD.Print(line.ToString() + " camGround=" + Gen10Terrain.Height(lx + fwd.X * -11f, lz + fwd.Z * -11f).ToString("F2") + " " + gen);
        }
        if (System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--owsdiag") >= 0) Diag(riverX, riverZ);
        // b147: a real sea coast. WaterLevel never drops to the sea plane on this seed, so the old test found
        // nothing; search the terrain for ground that crosses WorldSettings.WaterY instead.
        if (System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--owscoast") >= 0 && !haveCoast)
        {
            float bestD = 1e9f;
            for (float z = -6000f; z <= 6000f; z += 60f)
                for (float x = -6000f; x <= 6000f; x += 60f)
                {
                    if (Gen10Terrain.Height(x, z) >= WorldSettings.WaterY - 1.0f) continue;
                    bool land = Gen10Terrain.Height(x + 60f, z) > WorldSettings.WaterY + 0.5f
                             || Gen10Terrain.Height(x - 60f, z) > WorldSettings.WaterY + 0.5f
                             || Gen10Terrain.Height(x, z + 60f) > WorldSettings.WaterY + 0.5f
                             || Gen10Terrain.Height(x, z - 60f) > WorldSettings.WaterY + 0.5f;
                    float d = Mathf.Sqrt(x * x + z * z);
                    if (land && d > 300f && d < bestD) { bestD = d; coastX = x; coastZ = z; haveCoast = true; }
                }
            GD.Print($"OWSWATER2 coastscan found={haveCoast} at=({coastX:F0},{coastZ:F0}) dist={bestD:F0}m waterY={WorldSettings.WaterY:F2}");
        }
        bool all = System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--owsphase2all") >= 0;
        if (bestRiver < 9f) await Look(riverX, riverZ, 11f, 4.0f, "river");
        if (System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--owsdiag") >= 0 && bestRiver < 9f)
        {
            WaterSurface.SetDebugRed(true);
            await Frames(30);
            using (var im = Game.GetViewport().GetTexture().GetImage()) im.SavePng("/downloads/b147-river-red.png");
            WaterSurface.SetDebugRed(false);
            GD.Print("OWSDIAG redshot done");
        }
        if (System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--owshidegen") >= 0 && bestRiver < 9f)
        {
            WaterGenerator.All.RemoveAll(g => !GodotObject.IsInstanceValid(g));
            var hidden = WaterGenerator.All.Count > 0 ? WaterGenerator.All[^1] : null;
            if (hidden != null) hidden.Visible = false;
            await Frames(30);
            using (var im = Game.GetViewport().GetTexture().GetImage()) im.SavePng("/downloads/b147-river-nogen.png");
            if (hidden != null) hidden.Visible = true;
            GD.Print($"OWSDIAG nogen shot hidden={hidden != null}");
        }
        if (all && bestLake > 0f) await Look(lakeX, lakeZ, 16f, 6.0f, "lake");
        if (all && bestLake > 0f) await Look(lakeX, lakeZ, 7f, 1.7f, "pond");
        if (all && haveCoast) await Look(coastX, coastZ, 13f, 5.0f, "coast");
        if (all && bestRiver < 9f) await Look(riverX, riverZ, 9f, 1.6f, "shore-grazing");
        GD.Print("OWSWATER2DONE");
    }
}
