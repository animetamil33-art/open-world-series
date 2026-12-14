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
            var want = Local(lx + dir.X * dist, lvl + height, lz + dir.Y * dist);
            var aim = Local(lx, lvl, lz);
            // b147: a teleport into an unloaded area drops the player through the missing ground, and the
            // spawn logic then moves it elsewhere, so hold the spot every frame and wait until the ground
            // actually exists here before aiming. The shot is refused if either check fails.
            bool wasFlying = p.Flying;
            p.Flying = true;
            // the terrain has no colliders at all, so a raycast can only prove a prop is there. The tile
            // test is the honest one: is a drawn terrain tile covering this point?
            bool TileDrawn(float wx, float wz, float ground)
            {
                var tf = GetTree().Root.FindChild("TerrainFar", true, false) as Node;
                if (tf == null) return false;
                foreach (var ch in tf.GetChildren())
                {
                    if (ch is not MeshInstance3D mi || !GodotObject.IsInstanceValid(mi) || !mi.IsVisibleInTree()) continue;
                    var box = mi.GlobalTransform * mi.GetAabb();
                    if (wx >= box.Position.X && wx <= box.End.X && wz >= box.Position.Z && wz <= box.End.Z
                        && ground >= box.Position.Y - 0.5f && ground <= box.End.Y + 0.5f) return true;
                }
                return false;
            }
            bool ready = false;
            for (int attempt = 0; attempt < 3 && !ready; attempt++)
            {
                p.Position = want; p.VelY = 0f;
                Game.DropSpawnCover();
                await Settle();
                for (int i = 0; i < 400; i++)
                {
                    p.Position = want; p.VelY = 0f;
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                    p.Position = want; p.VelY = 0f;
                    float gx = want.X + (float)WorldOrigin.X, gz = want.Z + (float)WorldOrigin.Z;
                    if (TileDrawn(gx, gz, Gen10Terrain.Height(gx, gz))) { ready = true; break; }
                }
            }
            p.Cam.LookAt(aim);
            await Frames(45);
            p.Position = want; p.VelY = 0f;
            float camDist = p.Position.DistanceTo(aim);
            bool aimOk = camDist < dist * 2f + 8f;
            float camWx = p.Position.X + (float)WorldOrigin.X, camWz = p.Position.Z + (float)WorldOrigin.Z;
            float groundHere = Gen10Terrain.Height(camWx, camWz);
            float levelHere = Gen10Terrain.WaterLevel(camWx, camWz);
            bool groundOk = TileDrawn(camWx, camWz, groundHere);
            // b148: a tile whose bounds cover the point can still have no geometry there. Count the real
            // terrain vertices within 30 m, so a hole cannot pass the gate.
            int nearVerts = 0; float nearMinY = 0f, nearMaxY = 0f;
            {
                var tf = GetTree().Root.FindChild("TerrainFar", true, false) as Node;
                if (tf != null)
                    foreach (var ch in tf.GetChildren())
                    {
                        if (ch is not MeshInstance3D mi || mi.Mesh is not ArrayMesh am || am.GetSurfaceCount() == 0) continue;
                        var verts = (Vector3[])am.SurfaceGetArrays(0)[(int)Mesh.ArrayType.Vertex];
                        var gt = mi.GlobalTransform;
                        for (int i = 0; i < verts.Length; i += 3)
                        {
                            var w = gt * verts[i];
                            float dx = w.X - (float)(camWx - WorldOrigin.X), dz = w.Z - (float)(camWz - WorldOrigin.Z);
                            if (dx * dx + dz * dz < 900f) { nearVerts++; if (nearVerts == 1 || w.Y < nearMinY) nearMinY = w.Y; if (nearVerts == 1 || w.Y > nearMaxY) nearMaxY = w.Y; }
                        }
                    }
            }
            groundOk = groundOk && nearVerts > 0;
            GD.Print($"OWSSHOT {name} ready={ready} cam=({camWx:F1},{p.Position.Y:F2},{camWz:F1}) aimDist={camDist:F1}m aimOk={aimOk} ground={groundHere:F2} level={levelHere:F2} tileDrawn={groundOk} nearTerrainVerts={nearVerts} nearY={nearMinY:F2}..{nearMaxY:F2} biome={BiomeGenerator.BiomeAt(camWx, camWz, groundHere, 0.2f)} groundColour=#{BiomeGenerator.GroundColorAt(camWx, camWz, groundHere, 0.2f).ToHtml(false)}");
            p.Flying = wasFlying;
            if (!aimOk || !groundOk)
            {
                GD.Print($"OWSSHOT FAIL {name} aimOk={aimOk} groundOk={groundOk} file=notwritten");
                return;
            }
            using var im = Game.GetViewport().GetTexture().GetImage();
            im.SavePng("/downloads/b147-" + name + ".png");
            // b148: name the mesh that owns each sampled point, so a colour is never argued about without the
            // material that painted it. Highest geometry at the point wins, since that is nearest the camera.
            void Owner(string label, float wx, float wz)
            {
                float gh = Gen10Terrain.Height(wx, wz), lvl2 = Gen10Terrain.WaterLevel(wx, wz);
                float probeY = Mathf.Max(gh, lvl2) + 0.05f;
                string bestName = "none", bestMat = "none"; float bestY = -1e9f;
                void Walk2(Node n)
                {
                    if (n is MeshInstance3D mi && GodotObject.IsInstanceValid(mi) && mi.IsVisibleInTree() && mi.Mesh is ArrayMesh am2 && am2.GetSurfaceCount() > 0)
                    {
                        var box = mi.GlobalTransform * mi.GetAabb();
                        if (wx >= box.Position.X - 1f && wx <= box.End.X + 1f && wz >= box.Position.Z - 1f && wz <= box.End.Z + 1f)
                        {
                            var vs = (Vector3[])am2.SurfaceGetArrays(0)[(int)Mesh.ArrayType.Vertex];
                            var gt2 = mi.GlobalTransform;
                            for (int i = 0; i < vs.Length; i += 2)
                            {
                                var w = gt2 * vs[i];
                                float dx = w.X - wx, dz = w.Z - wz;
                                if (dx * dx + dz * dz > 4f || w.Y > probeY + 0.6f || w.Y <= bestY) continue;
                                bestY = w.Y;
                                string chain = mi.Name;
                                for (var q3 = mi.GetParent(); q3 != null && q3 != GetTree().Root && chain.Length < 70; q3 = q3.GetParent()) chain = q3.Name + "/" + chain;
                                bestName = chain;
                                var code = (mi.MaterialOverride as ShaderMaterial)?.Shader?.Code ?? "";
                                bestMat = code.Contains("snowAmt") ? "TerrainShader"
                                        : code.Contains("debug_green") ? "OceanShader"
                                        : code.Contains("debug_red") ? "CarveShader"
                                        : mi.MaterialOverride is StandardMaterial3D st2 ? $"Standard#{st2.AlbedoColor.ToHtml(false)}"
                                        : mi.MaterialOverride == null ? "vertexColour" : "ShaderMaterial";
                            }
                        }
                    }
                    foreach (var ch in n.GetChildren()) Walk2(ch);
                }
                foreach (var ch in GetTree().Root.GetChildren()) Walk2(ch);
                if (bestName == "none")
                {
                    void Walk3(Node n)
                    {
                        if (n is MeshInstance3D mi && GodotObject.IsInstanceValid(mi) && mi.IsVisibleInTree())
                        {
                            var box = mi.GlobalTransform * mi.GetAabb();
                            bool terrainish = mi.Name.ToString().StartsWith("Far_") || mi.Name.ToString().StartsWith("Water");
                            if (terrainish && wx >= box.Position.X && wx <= box.End.X && wz >= box.Position.Z && wz <= box.End.Z
                                && probeY >= box.Position.Y - 3f && probeY <= box.End.Y + 3f)
                            {
                                string chain = mi.Name;
                                for (var q4 = mi.GetParent(); q4 != null && q4 != GetTree().Root && chain.Length < 70; q4 = q4.GetParent()) chain = q4.Name + "/" + chain;
                                bestName = chain + "(tileFallback)"; bestMat = "vertexColour"; bestY = box.Position.Y;
                            }
                        }
                        foreach (var ch in n.GetChildren()) Walk3(ch);
                    }
                    foreach (var ch in GetTree().Root.GetChildren()) Walk3(ch);
                }
                GD.Print($"OWSOWNER {name}/{label} at=({wx:F0},{wz:F0}) ground={gh:F2} level={lvl2:F2} owner={bestName} mat={bestMat} y={bestY:F2}");
            }
            var dir2 = (aim - p.Position).Normalized();
            Owner("target", lx, lz);
            Owner("ahead10", lx + dir2.X * 10f, lz + dir2.Z * 10f);
            Owner("behind5", lx - dir2.X * 5f, lz - dir2.Z * 5f);
        }
        bool all = System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--owsphase2all") >= 0;
        if (bestRiver < 9f) await Look(riverX, riverZ, 11f, 4.0f, "river");
        // b148 ownership in one frame: carved sheet flat red, sea plane flat green, then one shot.
        if (System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--owsown") >= 0 && bestRiver < 9f)
        {
            WaterGenerator.All.RemoveAll(g => !GodotObject.IsInstanceValid(g));
            var plane = WaterGenerator.All.Count > 0 ? WaterGenerator.All[^1] : null;
            WaterSurface.SetDebugRed(true);
            WaterGenerator.SetDebugGreen(true);
            await Frames(20);
            using (var im = Game.GetViewport().GetTexture().GetImage()) im.SavePng("/downloads/b148-river-own.png");
            WaterSurface.SetDebugRed(false);
            WaterGenerator.SetDebugGreen(false);
            GD.Print("OWSOWN shot saved /downloads/b148-river-own.png");
            if (plane != null)
            {
                var cam = p.Position;
                float mn = 1e9f, mx = -1e9f; int n = 0;
                if (plane.Mesh is ArrayMesh am && am.GetSurfaceCount() > 0)
                {
                    var vs = (Vector3[])am.SurfaceGetArrays(0)[(int)Mesh.ArrayType.Vertex];
                    var gt = plane.GlobalTransform;
                    foreach (var v in vs)
                    {
                        var w = gt * v;
                        float dx = w.X - cam.X, dz = w.Z - cam.Z;
                        if (dx * dx + dz * dz < 40000f) { n++; mn = Mathf.Min(mn, w.Y); mx = Mathf.Max(mx, w.Y); }
                    }
                }
                var box = plane.GlobalTransform * plane.GetAabb();
                GD.Print($"OWSOWN plane pos=({plane.Position.X:F0},{plane.Position.Y:F2},{plane.Position.Z:F0}) boxY={box.Position.Y:F2}..{box.End.Y:F2} nearVerts={n} nearY={mn:F2}..{mx:F2} layers={plane.Layers} viewport={plane.GetViewport().GetType().Name} {plane.MaterialReport}");
            }
            GD.Print("OWSOWN carve material=ShaderMaterial(inline) render_mode=blend_mix,cull_disabled priority=0 depth=on");
        }
        // b147: what is actually sitting in and around the river near the shot. Small meshes only, nearest
        // first, each with whether the ground under it is a wet cell.
        if (System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--owsfloats") >= 0)
        {
            var cam = p.Position;
            var rows = new System.Collections.Generic.List<(float d, string chain, float y, float size, bool wet)>();
            void Scan(Node n)
            {
                if (n is MeshInstance3D mi && GodotObject.IsInstanceValid(mi) && mi.IsVisibleInTree() && !mi.Name.ToString().StartsWith("Far_"))
                {
                    var c = mi.GlobalPosition;
                    var sz = mi.GetAabb().Size;
                    float d = cam.DistanceTo(c);
                    if (d < 150f && sz.Length() < 14f && sz.Length() > 0.2f)
                    {
                        string chain = mi.Name;
                        for (var q2 = mi.GetParent(); q2 != null && q2 != GetTree().Root && chain.Length < 90; q2 = q2.GetParent()) chain = q2.Name + "/" + chain;
                        if (chain.Contains("Player/") || chain.StartsWith("Player")) return;
                        float wx = c.X + (float)WorldOrigin.X, wz = c.Z + (float)WorldOrigin.Z;
                        rows.Add((d, chain, c.Y, sz.Length(), Gen10Terrain.WetD(wx, wz)));
                    }
                }
                foreach (var ch in n.GetChildren()) Scan(ch);
            }
            foreach (var ch in GetTree().Root.GetChildren()) Scan(ch);
            rows.Sort((a, b) => a.d.CompareTo(b.d));
            int wetCount = rows.FindAll(r => r.wet).Count;
            GD.Print($"OWSFLOAT near={rows.Count} wet={wetCount} radius=150m");
            for (int i = 0; i < Mathf.Min(18, rows.Count); i++)
                GD.Print($"OWSFLOAT d={rows[i].d:F1}m wet={rows[i].wet} y={rows[i].y:F2} size={rows[i].size:F2} {rows[i].chain}");
            var groups = new System.Collections.Generic.Dictionary<string, int>();
            foreach (var r in rows)
            {
                var parts = r.chain.Split('/');
                string g = parts.Length >= 2 ? parts[0] + "/" + parts[1] : parts[0];
                groups[g] = groups.TryGetValue(g, out var v) ? v + 1 : 1;
            }
            foreach (var kv in groups) if (kv.Value >= 3) GD.Print($"OWSFLOAT group {kv.Key} count={kv.Value}");
        }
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
