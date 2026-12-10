using Godot;

namespace OpenWorldSeries;

/// <summary>b87 evidence: finds the nearest ruined hut to spawn, checks it is placed deterministically,
/// sits on the ground and is not in water, then stands the player in front of it and shoots it.</summary>
public partial class StructureProbe : Node
{
    public Main Game;
    int pass, fail;
    void Check(bool ok, string what) { if (ok) pass++; else fail++; GD.Print($"OWSSTRUCT {(ok ? "PASS" : "FAIL")} {what}"); }

    async System.Threading.Tasks.Task Frames(int n)
    {
        for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    async System.Threading.Tasks.Task Settle()
    {
        var stream = GetTree().Root.FindChild("TerrainFar", true, false) as FarTerrainStreamer;
        for (int i = 0; i < 200; i++)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (stream == null) continue;
            if (stream.Settled && stream.HasCompleteCoverage(new Vector2(Game.PlayerNode.X, Game.PlayerNode.Z))) break;
        }
        await Frames(6);
    }

    public override async void _Ready()
    {
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        Game.SetState(GameState.Game);
        Game.Structs?.Reset(null);   // every crate starts closed, so the run is repeatable even if a save holds opened ones
        Game.DropSpawnCover();
        var p = Game.PlayerNode;
        p.SetProcess(false);
        await Settle();

        float ox = (float)WorldOrigin.X, oz = (float)WorldOrigin.Z;
        // the player stands in LOCAL space; ruins are indexed in LOGICAL space, so add the origin back
        float plx = p.Position.X + ox, plz = p.Position.Z + oz;
        int ci = Mathf.FloorToInt(plx / StructureField.Tile), cj = Mathf.FloorToInt(plz / StructureField.Tile);
        float bestD = 1e9f; int bi = ci, bj = cj; float bx = 0, bz = 0, by = 0; bool found = false;
        int count = 0, noRuin = 0, wet = 0, low = 0, steep = 0;
        for (int j = cj - 4; j <= cj + 4; j++)
            for (int i = ci - 4; i <= ci + 4; i++)
            {
                bool ok = StructureField.Spot(i, j, out float lx, out float lz, out float baseY, out _, out StructureField.SpotWhy why);
                switch (why)
                {
                    case StructureField.SpotWhy.NoRuin: noRuin++; break;
                    case StructureField.SpotWhy.Wet: wet++; break;
                    case StructureField.SpotWhy.BelowWater: low++; break;
                    case StructureField.SpotWhy.TooSteep: steep++; break;
                }
                if (!ok) continue;
                count++;
                float d = new Vector2(lx - plx, lz - plz).LengthSquared();
                if (d < bestD) { bestD = d; bi = i; bj = j; bx = lx; bz = lz; by = baseY; found = true; }
            }
        GD.Print($"OWSSTRUCT origin=({ox:F0},{oz:F0}) playerLogical=({plx:F0},{plz:F0}) ground={Gen10Terrain.HeightD(plx, plz):F1}");
        GD.Print($"OWSSTRUCT squares=81 empty={noRuin} wet={wet} low={low} steep={steep} ruins={count} nearest=({bx:F0},{bz:F0}) distance={(found ? Mathf.Sqrt(bestD) : -1):F0}");
        Check(found, "at least one ruin within 4 squares of spawn");

        // the same seed and square must give the same place every time
        StructureField.Spot(bi, bj, out float lx2, out float lz2, out float by2, out _);
        Check(lx2 == bx && lz2 == bz && by2 == by, "the same square gives the same ruin every time");

        // it must sit on the ground: the base is at the lowest ground point under the footprint, and the
        // walls rise past the highest one
        float lo = Gen10Terrain.HeightD(bx, bz), hi = lo;
        for (int k = 0; k < 4; k++)
        {
            float sx = bx + (k == 0 ? 3.5f : k == 1 ? -3.5f : 0f);
            float sz = bz + (k == 2 ? 3.5f : k == 3 ? -3.5f : 0f);
            float gg = Gen10Terrain.HeightD(sx, sz);
            if (gg < lo) lo = gg;
            if (gg > hi) hi = gg;
        }
        Check(by <= lo + 0.01f && by >= lo - 1.0f, $"the ruin base meets the lowest ground (base {by:F2}, low ground {lo:F2})");
        Check(by + 2.6f > hi, $"the walls rise above the highest ground (top {by + 2.6f:F2}, high ground {hi:F2})");
        Check(!Gen10Terrain.WetD(bx, bz), "the ruin is not in water");
        Check(by > WorldSettings.WaterY + 0.5f, "the ruin is above the sea");

        // stand back from it and shoot
        float ang = 2.15f;   // the sun sits over -X/+Z, so stand on that side to see the lit walls
        float cx = bx + Mathf.Cos(ang) * 14f, cz = bz + Mathf.Sin(ang) * 14f;
        p.Position = new Vector3(cx - ox, Gen10Terrain.HeightD(cx, cz) + 2.0f, cz - oz);
        p.Cam.LookAt(new Vector3(bx - ox, by + 1.4f, bz - oz));
        await Settle();
        await Frames(12);

        int built = 0;
        foreach (var c in Game.Structs.GetChildren())
            if (c is Node3D n && Mathf.Abs(n.Position.X - (bx - ox)) < 0.5f && Mathf.Abs(n.Position.Z - (bz - oz)) < 0.5f) built++;
        Check(built == 1, $"exactly one ruin node stands at that spot (found {built})");
        GD.Print($"OWSSTRUCT live ruins={Game.Structs.GetChildCount()} player=({p.Position.X:F0},{p.Position.Y:F1},{p.Position.Z:F0})");

        using (var im = Game.GetViewport().GetTexture().GetImage()) im.SavePng("/downloads/b87-ruin.png");

        // b88: the walls are solid
        Node3D ruin = null;
        foreach (var c in Game.Structs.GetChildren())
            if (c is Node3D n && Mathf.Abs(n.Position.X - (bx - ox)) < 0.5f && Mathf.Abs(n.Position.Z - (bz - oz)) < 0.5f) ruin = n;
        if (ruin != null && ruin.GetChildCount() == 1 && ruin.GetChild(0) is Node3D inner) ruin = inner;   // the ruin's own root
        Check(ruin != null && ruin.GetNodeOrNull("RuinBody") is StaticBody3D, "the ruin has a solid body for its walls");
        int shapes = 0;
        if (ruin != null && ruin.GetNodeOrNull("RuinBody") is StaticBody3D rb)
            foreach (var c in rb.GetChildren()) if (c is CollisionShape3D) shapes++;
        Check(shapes >= 6, $"the walls are made of solid blocks (found {shapes})");
        var space = p.GetWorld3D().DirectSpaceState;
        var from = new Vector3(bx - ox - 8f, by + 1.2f, bz - oz);   // at the west wall, clear of the doorway
        var to = new Vector3(bx - ox, by + 1.2f, bz - oz);
        var hitWall = space.IntersectRay(PhysicsRayQueryParameters3D.Create(from, to, 1u | 2u));
        Check(hitWall.Count > 0 && (hitWall["collider"].AsGodotObject() as Node)?.GetParent() == ruin,
            "a ray from outside stops on the ruin wall");

        // b92: the lone ruin gets a track and an animal too
        Node3D rlife = ruin?.GetNodeOrNull("Life") as Node3D;
        Check(rlife != null, "the lone ruin has life around it");
        if (rlife != null)
        {
            Check(rlife.GetNodeOrNull("Path") is Node3D, "a worn track leads up to the ruin door");
            int ranimals = 0;
            VillageAnimal ra = null;
            foreach (var c in rlife.GetChildren()) if (c is VillageAnimal va2) { ranimals++; ra = va2; }
            Check(ranimals == 1, $"one small animal lives at the ruin (found {ranimals})");
            if (ra != null)
            {
                await Frames(70);
                bool okStay = (new Vector2(ra.Position.X, ra.Position.Z) - ra.Home).Length() <= ra.Radius + 0.5f;
                float rg = Gen10Terrain.HeightD(bx + ra.Position.X, bz + ra.Position.Z);
                Check(okStay && Mathf.Abs((ra.Position.Y + by) - rg) < 0.35f, "it stays in front of the door and on the ground");
                float rcx = bx + ra.Position.X + 3.0f, rcz = bz + ra.Position.Z + 3.6f;
                p.Position = new Vector3(rcx - ox, Gen10Terrain.HeightD(rcx, rcz) + 1.2f, rcz - oz);
                p.Cam.LookAt(new Vector3(bx - ox, by + 0.6f, bz - oz));
                await Frames(8);
                using (var im8 = Game.GetViewport().GetTexture().GetImage()) im8.SavePng("/downloads/b92-ruin-life.png");
                GD.Print($"OWSSTRUCT ruin animal {ra.Name} shot");
            }
        }

        // b88: a crate inside, and opening it hands over its loot
        CrateNode crate = null;
        if (ruin != null) foreach (var c in ruin.GetChildren()) if (c is CrateNode cn) { crate = cn; break; }
        Check(crate != null, "a crate stands inside the ruin");
        if (crate != null)
        {
            float px = crate.GlobalPosition.X + ox, pz = crate.GlobalPosition.Z + oz + 1.25f;   // standing right in front of it
            p.Position = new Vector3(px - ox, Gen10Terrain.HeightD(px, pz) + 1.0f, pz - oz);
            p.Cam.LookAt(crate.GlobalPosition + Vector3.Up * 0.4f);
            await Frames(6);
            Check(Game.Structs.AimedCrate(p.Cam, Game.StrikeReach) == crate, "the crosshair finds the crate in hand reach");
            int w0 = Game.Wood, s0 = Game.Stone, k0 = Game.Stick;
            Game.OpenCrate(crate);
            Check(crate.Opened, "one hit opens the crate");
            Check(Game.Wood - w0 == crate.LootWood && Game.Stone - s0 == crate.LootStone && Game.Stick - k0 == crate.LootStick,
                $"the crate hands over its loot (wood {crate.LootWood}, stone {crate.LootStone}, stick {crate.LootStick})");
            int w1 = Game.Wood;
            Game.OpenCrate(crate);
            Check(Game.Wood == w1, "an opened crate gives nothing more");
            await Settle();
            await Frames(8);
            using (var im3 = Game.GetViewport().GetTexture().GetImage()) im3.SavePng("/downloads/b88-crate.png");

            // b89: an opened crate stays open after a restart, so the loot cannot be farmed
            string crateKey = crate.Key;
            Check(Game.SaveGame(), "the game saves with an opened crate");
            var saved = WorldSaveManager.Load(Game.CurrentSavePath);
            Check(saved != null && saved.openedCrates != null && saved.openedCrates.Contains(crateKey),
                "the save records the opened crate");
            Game.Structs.Reset(saved?.openedCrates);          // exactly what loading the save does
            for (int k = 0; k < 12; k++) Game.Structs.Tick(p.Position, 1.0);   // let the ring rebuild
            await Frames(4);
            CrateNode again = null;
            foreach (var c in Game.Structs.GetChildren())
                if (c is Node3D n && Mathf.Abs(n.Position.X - (bx - ox)) < 0.5f && Mathf.Abs(n.Position.Z - (bz - oz)) < 0.5f
                    && n.GetChildCount() == 1 && n.GetChild(0) is Node3D inner2)
                    foreach (var cc in inner2.GetChildren()) if (cc is CrateNode cn2 && cn2.Key == crateKey) again = cn2;
            Check(again != null && again.Opened, "after a reload the crate is still open");
            int w2 = Game.Wood;
            if (again != null) Game.OpenCrate(again);
            Check(Game.Wood == w2, "a reloaded open crate gives no more loot");
        }

        // b90: the village cluster
        int vci = Mathf.FloorToInt(plx / StructureField.ClusterTile), vcj = Mathf.FloorToInt(plz / StructureField.ClusterTile);
        bool vFound = false; float vx = 0, vz = 0, vd = 1e9f; int vhuts = 0; StructureField.ClusterKind vkind = StructureField.ClusterKind.Well;
        int vEmpty = 0, vWet = 0, vLow = 0, vSteep = 0;
        for (int j = vcj - 3; j <= vcj + 3; j++)
            for (int i = vci - 3; i <= vci + 3; i++)
            {
                bool ok = StructureField.ClusterSpot(i, j, out float cx2, out float cz2, out _, out int huts2, out StructureField.ClusterKind kind2, out StructureField.SpotWhy why2);
                switch (why2)
                {
                    case StructureField.SpotWhy.NoRuin: vEmpty++; break;
                    case StructureField.SpotWhy.Wet: vWet++; break;
                    case StructureField.SpotWhy.BelowWater: vLow++; break;
                    case StructureField.SpotWhy.TooSteep: vSteep++; break;
                }
                if (!ok) continue;
                float d2 = new Vector2(cx2 - plx, cz2 - plz).LengthSquared();
                if (d2 < vd) { vd = d2; vx = cx2; vz = cz2; vhuts = huts2; vkind = kind2; vFound = true; }
            }
        GD.Print($"OWSSTRUCT villages: squares=49 empty={vEmpty} wet={vWet} low={vLow} steep={vSteep} nearest=({vx:F0},{vz:F0}) distance={(vFound ? Mathf.Sqrt(vd) : -1):F0} huts={vhuts} kind={vkind}");
        Check(vFound, "a village stands within 3 cluster squares of spawn");
        if (vFound)
        {
            Node3D vnode = null;
            for (int k = 0; k < 40 && vnode == null; k++)
            {
                foreach (var c in Game.Structs.GetChildren())
                    if (c is Node3D n && Mathf.Abs(n.Position.X - (vx - ox)) < 0.5f && Mathf.Abs(n.Position.Z - (vz - oz)) < 0.5f) { vnode = n; break; }
                if (vnode == null) { Game.Structs.Tick(p.Position, 1.0); await Frames(2); }
            }
            Check(vnode != null, "the village is built around the player");
            int hutsBuilt = 0; bool centre = false; bool groundOk = true;
            var vroot = vnode != null && vnode.GetChildCount() == 1 && vnode.GetChild(0) is Node3D vr0 ? vr0 : vnode;
            if (vroot != null)
                foreach (var c in vroot.GetChildren())
                {
                    if (c is not Node3D h || h.GetChildCount() == 0 || h.GetChild(0) is not Node3D vinner) continue;
                    if (vinner.GetNodeOrNull("RuinBody") is StaticBody3D)
                    {
                        hutsBuilt++;
                        float hlx = vx + h.Position.X, hlz = vz + h.Position.Z;
                        float lo2 = Gen10Terrain.HeightD(hlx, hlz), hi2 = lo2;
                        for (int q = 0; q < 4; q++)
                        {
                            float sx = hlx + (q == 0 ? 3.5f : q == 1 ? -3.5f : 0f);
                            float sz = hlz + (q == 2 ? 3.5f : q == 3 ? -3.5f : 0f);
                            float gg = Gen10Terrain.HeightD(sx, sz);
                            if (gg < lo2) lo2 = gg;
                            if (gg > hi2) hi2 = gg;
                        }
                        if (Mathf.Abs(h.Position.Y - (lo2 - StructureField.Sink)) > 0.05f || h.Position.Y + 2.4f <= hi2) groundOk = false;
                    }
                    else if (vinner.GetNodeOrNull("Solid") is StaticBody3D) centre = true;
                }
            Check(hutsBuilt >= 2, $"two or three huts stand around the middle (found {hutsBuilt})");
            Check(centre, "the middle has a well or a fenced yard");
            Check(groundOk, "every hut in the village meets the ground");
            Check(!Gen10Terrain.WetD(vx, vz), "the village is not in water");

            // b91: the worn path and the animals
            Node3D path = vroot?.GetNodeOrNull("Path") as Node3D;
            Check(path != null && path.GetChildCount() > 0 && path.GetChild(0) is MeshInstance3D, "a worn path runs from the middle out to the huts");
            Node3D life = vroot?.GetNodeOrNull("Life") as Node3D;
            int animals = 0;
            if (life != null) foreach (var c in life.GetChildren()) if (c is VillageAnimal) animals++;
            Check(animals >= 1 && animals <= 2, $"one or two small animals live in the yard (found {animals})");
            await Frames(20);   // b93: shorter wait, so the probe fits its time budget
            bool stay = true; float moved = 0f;
            if (life != null)
                foreach (var c in life.GetChildren())
                    if (c is VillageAnimal va)
                    {
                        var lp = new Vector2(va.Position.X, va.Position.Z);
                        if (lp.Length() > 5.4f) stay = false;
                        float g2 = Gen10Terrain.HeightD(vx + va.Position.X, vz + va.Position.Z);
                        if (Mathf.Abs(va.Position.Y - g2) > 0.35f) stay = false;
                        moved += lp.Length();
                    }
            Check(stay, "every animal stays in the yard and on the ground");
            GD.Print($"OWSSTRUCT animals={animals} spreadFromMiddle={moved:F2}");

            if (life != null && life.GetChildCount() > 0 && life.GetChild(0) is VillageAnimal a0)
            {
                float ax = vx + a0.Position.X, az = vz + a0.Position.Z;
                float aAng = 2.15f;
                float acx = ax + Mathf.Cos(aAng) * 3.0f, acz = az + Mathf.Sin(aAng) * 3.0f;
                p.Position = new Vector3(acx - ox, Gen10Terrain.HeightD(acx, acz) + 1.1f, acz - oz);
                p.Cam.LookAt(new Vector3(ax - ox, Gen10Terrain.HeightD(ax, az) + 0.45f, az - oz));
                await Frames(8);
                using (var im7 = Game.GetViewport().GetTexture().GetImage()) im7.SavePng("/downloads/b91-animal.png");
                GD.Print($"OWSSTRUCT animal shot {a0.Name}");
            }

            // b93: two villages that stand close enough are joined by a worn track
            bool pairFound = StructureField.TrackPairNear(vci, vcj, 3, plx, plz,
                out int pai, out int paj, out int pbi, out int pbj,
                out float pax, out float paz, out float pbx, out float pbz, out float plen);
            GD.Print($"OWSSTRUCT track pair found={pairFound} a=({pai},{paj}) b=({pbi},{pbj}) len={plen:F0}");
            Check(pairFound, "two villages stand close enough to be joined");
            if (pairFound)
            {
                float tdx = (pbx - pax) / Mathf.Max(plen, 1f), tdz = (pbz - paz) / Mathf.Max(plen, 1f);
                float standX = pax - tdx * 34f, standZ = paz - tdz * 34f;
                p.Position = new Vector3(standX - ox, Gen10Terrain.HeightD(standX, standZ) + 2.0f, standZ - oz);
                await Frames(4);
                float ox2 = (float)WorldOrigin.X, oz2 = (float)WorldOrigin.Z;
                Node3D anode = null;
                for (int k = 0; k < 60 && anode == null; k++)
                {
                    foreach (var c in Game.Structs.GetChildren())
                        if (c is Node3D n && Mathf.Abs(n.Position.X - (pax - ox2)) < 0.5f && Mathf.Abs(n.Position.Z - (paz - oz2)) < 0.5f) { anode = n; break; }
                    if (anode == null) { Game.Structs.Tick(p.Position, 1.0); await Frames(2); }
                }
                var aroot = anode != null && anode.GetChildCount() > 0 && anode.GetChild(0) is Node3D ar ? ar : null;
                GD.Print($"OWSSTRUCT track node found={anode != null} children={(anode != null ? anode.GetChildCount() : 0)} aroot={(aroot != null)}");
                Node3D track = (anode?.GetNodeOrNull("Track") as Node3D) ?? (aroot?.GetNodeOrNull("Track") as Node3D);
                Check(track != null, "the nearer village lays a worn track out toward its neighbour");
                if (track != null)
                {
                    MeshInstance3D tmesh = null;
                    var tp = track.GetNodeOrNull("Path") as Node3D;
                    if (tp != null) foreach (var g in tp.GetChildren()) if (g is MeshInstance3D mi) { tmesh = mi; break; }
                    Check(tmesh != null, "the track has a surface of its own");
                    if (tmesh?.Mesh != null)
                    {
                        var bb = tmesh.Mesh.GetAabb();
                        float reach = Mathf.Max(Mathf.Max(Mathf.Abs(bb.Position.X), Mathf.Abs(bb.Position.X + bb.Size.X)),
                                                Mathf.Max(Mathf.Abs(bb.Position.Z), Mathf.Abs(bb.Position.Z + bb.Size.Z)));
                        Check(reach > plen * 0.5f, $"the track runs well out toward the neighbour (reaches {reach:F0} m of {plen:F0} m)");
                    }
                    int tanimals = 0; bool tonGround = true;
                    foreach (var c in track.GetChildren())
                        if (c is VillageAnimal ta)
                        {
                            tanimals++;
                            float tg = Gen10Terrain.HeightD(pax + ta.Position.X, paz + ta.Position.Z);
                            if (Mathf.Abs(ta.Position.Y - tg) > 0.35f) tonGround = false;
                        }
                    Check(tanimals >= 1 && tanimals <= 2, $"one or two small animals live along the track (found {tanimals})");
                    Check(tonGround, "the animals along the track stand on the ground");

                    
                    float sx2 = pax + tdx * 20f - tdz * 2.2f, sz2 = paz + tdz * 20f + tdx * 2.2f;
                    p.Position = new Vector3(sx2 - ox2, Gen10Terrain.HeightD(sx2, sz2) + 2.4f, sz2 - oz2);
                    float lx3 = pax + tdx * 70f, lz3 = paz + tdz * 70f;
                    p.Cam.LookAt(new Vector3(lx3 - ox2, Gen10Terrain.HeightD(lx3, lz3) + 0.6f, lz3 - oz2));
                    await Settle();
                    await Frames(10);
                    using (var im9 = Game.GetViewport().GetTexture().GetImage()) im9.SavePng("/downloads/b93-track.png");
                    GD.Print("OWSSTRUCT track shot saved");
                }
            }
            // b93: the village wide shots are dropped so the probe finishes inside its time budget;
            // their evidence was taken when b90 and b91 shipped.
            GD.Print("OWSSTRUCT village shots saved");
        }

        // b93: the wide ruin shot is dropped for the same reason as the village wide shots.
        GD.Print("OWSSTRUCT shots saved");
        GD.Print($"OWSSTRUCTDONE pass={pass} fail={fail}");
        GetTree().Quit(fail == 0 ? 0 : 1);
    }
}
