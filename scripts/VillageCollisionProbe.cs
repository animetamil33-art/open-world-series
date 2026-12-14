using Godot;
using System.Linq;
using System.Threading.Tasks;

namespace OpenWorldSeries;

/// <summary>b138: a village made of his buildings has to be walkable. Walls stop him, doorways let him through, the
/// well does not swallow him, the mill blades do not block the path, nothing stands inside a wall, and he can walk
/// from outside a village to the middle of it without leaving the ground.</summary>
public partial class VillageCollisionProbe : Node
{
    public Main Game;
    int passes, errors;
    async Task F() => await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    async Task P() => await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
    void Check(bool ok, string fact) { if (ok) passes++; else errors++; GD.Print($"OWSVCOL {(ok ? "PASS" : "FAIL")} {fact}"); }
    static bool Has(string a) => System.Array.IndexOf(OS.GetCmdlineUserArgs(), a) >= 0;
    async Task Shot(string name)
    {
        await F();
        using var img = GetViewport().GetTexture().GetImage();
        img.SavePng($"/downloads/b138-{name}.png");
        GD.Print($"OWSVCOL SHOT {name}");
    }

    Player P_ => Game.PlayerNode;

    /// <summary>Depth-first search by node name, so runtime-built nodes with no owner are still found.</summary>
    static Node3D FindDeep(Node root, string name)
    {
        foreach (var c in root.GetChildren())
        {
            if (c is Node3D n && n.Name == name) return n;
            var d = FindDeep(c, name);
            if (d != null) return d;
        }
        return null;
    }

    /// <summary>Walk at a world point for a fixed number of frames, so the end point is where the world stopped him.</summary>
    async Task<Vector3> WalkInto(Vector3 target, int frames)
    {
        var p = P_;
        for (int i = 0; i < frames; i++)
        {
            float dx = target.X - p.Position.X, dz = target.Z - p.Position.Z;
            if (Mathf.Sqrt(dx * dx + dz * dz) < 0.4f) break;
            p.Yaw = Mathf.Atan2(dx, dz); p.MoveY = 1f; p.MoveX = 0f;
            await P();
        }
        p.MoveY = 0f;
        return p.Position;
    }

    /// <summary>Walk at a world point until he stops making progress or gets there.</summary>
    async Task<Vector3> WalkAt(Vector3 target, int frames)
    {
        var p = P_;
        float last = 1e9f;
        for (int i = 0; i < frames; i++)
        {
            float dx = target.X - p.Position.X, dz = target.Z - p.Position.Z;
            float d = Mathf.Sqrt(dx * dx + dz * dz);
            if (d < 0.35f) break;
            p.Yaw = Mathf.Atan2(dx, dz);          // MoveY=+1 walks along (sinYaw, cosYaw)
            p.MoveY = 1f; p.MoveX = 0f;
            await P();
            if (Mathf.Abs(last - p.Position.DistanceTo(target)) < 0.004f && i > 12) break;   // stuck
            last = p.Position.DistanceTo(target);
        }
        p.MoveY = 0f;
        return p.Position;
    }

    public override async void _Ready()
    {
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        Game.SetState(GameState.Game); Game.DropSpawnCover(); Game.CurrentWorld.clockRunning = false; Game.GameMinutes = 700;
        var p = P_;

        // find a square near the origin that actually carries a village in this world
        float vx = 0, vz = 0; bool spot = false;
        for (int i = -3; i <= 3 && !spot; i++)
            for (int j = -3; j <= 3 && !spot; j++)
                if (StructureField.ClusterSpot(i, j, out vx, out vz, out _, out _, out _, out _)) spot = true;
        Check(spot, $"a village square exists near the origin: ({vx:F0},{vz:F0})");
        Vector3 L(float x, float z, float y) => new(x - (float)WorldOrigin.X, y, z - (float)WorldOrigin.Z);
        p.Position = L(vx, vz, Gen10Terrain.HeightD(vx, vz) + WorldSettings.EyeHeight);
        for (int i = 0; i < 60; i++) { Game.Structs.Tick(p.Position, 1); if (i % 8 == 0) await F(); }
        var allVillages = new System.Collections.Generic.List<Node3D>();
        void CollectVillages(Node root)
        {
            foreach (var c in root.GetChildren())
            {
                if (c is Node3D n && n.Name == "Village") allVillages.Add(n);
                CollectVillages(c);
            }
        }
        CollectVillages(Game.Structs);
        var village = allVillages.OrderBy(v => v.GlobalPosition.DistanceSquaredTo(p.Position)).FirstOrDefault();
        GD.Print($"OWSVCOL INFO structs children={Game.Structs.GetChildCount()} villages={allVillages.Count} names=[{string.Join(",", Game.Structs.GetChildren().Select(c => c.Name.ToString()))}]");
        Check(village != null, "a village streamed in at the chosen square");
        if (village == null) { GD.Print("OWSVCOL SUMMARY passes=0 errors=1"); GetTree().Quit(1); return; }

        Node3D Find(string name) => FindDeep(village, name);
        var houses = new[] { "cottage", "family_house", "inn", "bakery", "blacksmith" }
                     .Select(Find).Where(n => n != null).ToList();
        var well = Find("well"); var mill = Find("windmill"); var tower = Find("watchtower"); var stall = Find("market_stall");
        Check(houses.Count >= 2, $"his houses stand in the village: {houses.Count} of cottage, family_house, inn, bakery, blacksmith");
        Check(well != null && mill != null && tower != null && stall != null, $"well={well != null} windmill={mill != null} watchtower={tower != null} stall={stall != null}");
        Check(VillageBuildings.HasDoor("cottage") && houses.All(h => h.FindChild("Door", true, false) != null), "every house carries his door");

        // ---- 1. the doorway lets him through ----
        var house = houses[0];

        HouseInterior hiEarly = null;
        for (Node n = house; n != null && hiEarly == null; n = n.GetParent())
            foreach (var c in n.FindChildren("*", "Node3D", true, false))
                if (c is HouseInterior hh) { hiEarly = hh; break; }
        float floorTopWorldEarly = hiEarly != null ? hiEarly.ToGlobal(new Vector3(0, hiEarly.FloorTop, 0)).Y : float.MinValue;        float hw = 4.3f, hd = 4.1f;
        if (house.GetChildren().OfType<Node3D>().FirstOrDefault() is { } modelRoot)
        {
            var box = new Aabb(); bool any = false;
            foreach (var m in modelRoot.FindChildren("*", "MeshInstance3D", true, false).OfType<MeshInstance3D>())
            { if (m.Mesh == null) continue; var a = m.GetAabb(); box = any ? box.Merge(a) : a; any = true; }
            if (any) { hw = box.Size.X * modelRoot.Scale.X; hd = box.Size.Z * modelRoot.Scale.Z; }
        }
        var doorFace = house.ToGlobal(new Vector3(0, 0, hd * 0.5f));
        var outward = (doorFace - house.GlobalPosition); outward.Y = 0; outward = outward.Normalized();
        var start = doorFace + outward * 3.2f;
        p.Position = new Vector3(start.X, TerrainNoise.HeightAtFar(start.X, start.Z) + WorldSettings.EyeHeight, start.Z);
        for (int i = 0; i < 8; i++) await P();
        await WalkInto(house.GlobalPosition, 220);
        var local = house.ToLocal(p.Position);
        bool inside = Mathf.Abs(local.X) < hw * 0.5f - 0.3f && Mathf.Abs(local.Z) < hd * 0.5f - 0.3f;
        GD.Print($"OWSVCOL INFO doorway walk ended local=({local.X:F2},{local.Z:F2}) house half=({hw * 0.5f:F2},{hd * 0.5f:F2})");
        Check(inside, $"he walks in through the doorway and ends up inside the house: local=({local.X:F2},{local.Z:F2})");
        var insideSpot = p.Position;

        // ---- 2. a wall stops him ----
        var wallFace = house.ToGlobal(new Vector3(hw * 0.5f, 0, 0));
        var wallOut = (wallFace - house.GlobalPosition); wallOut.Y = 0; wallOut = wallOut.Normalized();
        var wallStart = wallFace + wallOut * 4.5f;
        p.Position = new Vector3(wallStart.X, TerrainNoise.HeightAtFar(wallStart.X, wallStart.Z) + WorldSettings.EyeHeight, wallStart.Z);
        for (int i = 0; i < 8; i++) await P();
        await WalkInto(house.GlobalPosition, 220);
        var wallLocal = house.ToLocal(p.Position);
        GD.Print($"OWSVCOL INFO wall walk ended local=({wallLocal.X:F2},{wallLocal.Z:F2}) wall at {hw * 0.5f:F2}");
        float wallGap = Mathf.Abs(wallLocal.X) - hw * 0.5f;
        Check(wallGap > 0.05f && wallGap < 1.2f,
              $"the wall stops him pressed against it: he ended {wallGap:F2} m outside a wall at {hw * 0.5f:F2} m from the middle");
        var wallSpot = p.Position;

        // ---- 3. the well does not swallow him ----
        var wc = well.GlobalPosition;
        var wStart = wc + new Vector3(4.5f, 0, 4.5f);
        p.Position = new Vector3(wStart.X, TerrainNoise.HeightAtFar(wStart.X, wStart.Z) + WorldSettings.EyeHeight, wStart.Z);
        for (int i = 0; i < 8; i++) await P();
        await WalkInto(wc, 220);
        float wellDist = new Vector2(p.Position.X - wc.X, p.Position.Z - wc.Z).Length();
        GD.Print($"OWSVCOL INFO well walk ended {wellDist:F2} m from the middle of the well");
        Check(wellDist > 1.0f && wellDist < 2.2f, $"the well stops him at its rim: {wellDist:F2} m from its middle, never inside it");

        // ---- 4. the mill blades do not block the path ----
        var mc = mill.GlobalPosition;
        var side = new Vector3(mc.X + 3.6f, 0, mc.Z - 9f);
        var sideEnd = new Vector3(mc.X + 3.6f, 0, mc.Z + 9f);
        p.Position = new Vector3(side.X, TerrainNoise.HeightAtFar(side.X, side.Z) + WorldSettings.EyeHeight, side.Z);
        for (int i = 0; i < 8; i++) await P();
        float travelled0 = p.Position.DistanceTo(side);
        await WalkAt(sideEnd, 220);
        float travelled = p.Position.DistanceTo(side);
        GD.Print($"OWSVCOL INFO mill path walked {travelled:F1} m of 18 m, ending {new Vector2(p.Position.X - mc.X, p.Position.Z - mc.Z).Length():F1} m from the mill");
        Check(travelled > 12f, $"the blades do not block the path past the mill: he walked {travelled:F1} m");

        // ---- 5. nothing stands inside a wall ----
        int actorsInside = 0, actors = 0;
        var footprints = new System.Collections.Generic.List<(Node3D Node, float HalfX, float HalfZ)>();
        foreach (var b in houses.Concat(new[] { well, mill, tower, stall }.Where(n => n != null)))
        {
            var m = b.GetChildren().OfType<Node3D>().FirstOrDefault(n => n.FindChildren("*", "MeshInstance3D", true, false).Count > 0);
            if (m == null) continue;
            var box = new Aabb(); bool any = false;
            foreach (var mi in m.FindChildren("*", "MeshInstance3D", true, false).OfType<MeshInstance3D>())
            { if (mi.Mesh == null) continue; var a = mi.GetAabb(); box = any ? box.Merge(a) : a; any = true; }
            if (any) footprints.Add((b, box.Size.X * 0.5f * m.Scale.X, box.Size.Z * 0.5f * m.Scale.Z));
        }
        foreach (var actor in village.FindChildren("*", "", true, false).OfType<Node3D>())
        {
            if (actor is not (RoleVillager or VillageAnimal)) continue;
            actors++;
            foreach (var f in footprints)
            {
                var lp = f.Node.ToLocal(actor.GlobalPosition);
                if (Mathf.Abs(lp.X) < f.HalfX && Mathf.Abs(lp.Z) < f.HalfZ) { actorsInside++; GD.Print($"OWSVCOL INFO inside {f.Node.Name} at local ({lp.X:F2},{lp.Z:F2}) half=({f.HalfX:F2},{f.HalfZ:F2})"); break; }
            }
        }
        Check(actorsInside == 0, $"no villager or animal stands inside a building: {actorsInside} of {actors}");

        // ---- 6. outside to the middle, on the ground the whole way ----
        var centreNode = village.FindChild("well", true, false) as Node3D ?? house;
        var cc = centreNode.GlobalPosition;
        var approach = cc + new Vector3(20f, 0, 20f);
        p.Position = new Vector3(approach.X, TerrainNoise.HeightAtFar(approach.X, approach.Z) + WorldSettings.EyeHeight, approach.Z);
        for (int i = 0; i < 8; i++) await P();
        bool airborne = false;
        for (int i = 0; i < 400; i++)
        {
            float dx = cc.X - p.Position.X, dz = cc.Z - p.Position.Z;
            if (Mathf.Sqrt(dx * dx + dz * dz) < 2.4f) break;
            p.Yaw = Mathf.Atan2(dx, dz); p.MoveY = 1f;
            await P();
            if (!p.Grounded) airborne = true;
        }
        p.MoveY = 0f;
        float ended = new Vector2(p.Position.X - cc.X, p.Position.Z - cc.Z).Length();
        GD.Print($"OWSVCOL INFO walk-through ended {ended:F2} m from the middle, airborne={airborne}");
        Check(ended < 3.2f && !airborne, $"he walks from outside the village to its middle without leaving the ground: {ended:F2} m from the middle");

        // ---- frames ----
        if (Has("--owsshot"))
        {
            p.SetProcess(false);
            // village from above
            var top = new Vector3(cc.X, TerrainNoise.HeightAtFar(cc.X, cc.Z) + 26f, cc.Z + 22f);
            p.Position = top;
            for (int i = 0; i < 8; i++) await F();
            p.Cam.LookAt(new Vector3(cc.X, TerrainNoise.HeightAtFar(cc.X, cc.Z) + 2f, cc.Z));
            for (int i = 0; i < 8; i++) await F();
            await Shot("village-above");

            // the centre from the ground, with his well
            var centreEye = cc + new Vector3(4.2f, 0, 4.2f);
            p.Position = new Vector3(centreEye.X, TerrainNoise.HeightAtFar(centreEye.X, centreEye.Z) + WorldSettings.EyeHeight, centreEye.Z);
            for (int i = 0; i < 8; i++) await F();
            p.Cam.LookAt(cc + Vector3.Up * 0.9f);
            for (int i = 0; i < 8; i++) await F();
            await Shot("village-centre");

            // the windmill with its blades, standing in front of the blade side, far enough back to fit the whole mill
            Node3D blades = null;
            foreach (var n in mill.FindChildren("*", "", true, false).OfType<Node3D>())
                if (n.Name.ToString().Contains("Blade")) { blades = n; break; }
            var aim = blades != null ? blades.GlobalPosition : mill.GlobalPosition + Vector3.Up * 4.62f;
            GD.Print($"OWSVCOL INFO windmill bladesNode={(blades != null)} aim={aim}");
            var bladeDir = mill.GlobalTransform.Basis.Z; bladeDir.Y = 0;
            bladeDir = bladeDir.LengthSquared() < 0.01f ? Vector3.Back : bladeDir.Normalized();
            var millEye = aim + bladeDir * 12f;
            p.Position = new Vector3(millEye.X, TerrainNoise.HeightAtFar(millEye.X, millEye.Z) + WorldSettings.EyeHeight, millEye.Z);
            for (int i = 0; i < 8; i++) await F();
            p.Cam.LookAt(aim);
            for (int i = 0; i < 8; i++) await F();
            await Shot("windmill");

            // the stall with the merchant at it
            var sc = stall.GlobalPosition;
            RoleVillager merchant = null;
        foreach (var n in village.FindChildren("*", "", true, false).OfType<RoleVillager>())
            if (n.Role == "merchant") { merchant = n; break; }
            GD.Print($"OWSVCOL INFO merchant={(merchant != null)} distance={(merchant != null ? merchant.GlobalPosition.DistanceTo(sc) : -1f):F2} m from the stall");
            // b139: the stall is 1.35x bigger, so the counter the merchant stands behind is 1.35x further out
            Check(merchant != null && merchant.GlobalPosition.DistanceTo(sc) < 3.2f * VillageBuildings.BuildScale,
                  $"the merchant stands at his stall: {(merchant == null ? "no merchant" : $"{merchant.GlobalPosition.DistanceTo(sc):F2} m away")}");
            var stallEye = sc + new Vector3(3.4f, 0, 3.4f);
            p.Position = new Vector3(stallEye.X, TerrainNoise.HeightAtFar(stallEye.X, stallEye.Z) + WorldSettings.EyeHeight, stallEye.Z);
            for (int i = 0; i < 8; i++) await F();
            p.Cam.LookAt(sc + Vector3.Up * 1.1f);
            for (int i = 0; i < 8; i++) await F();
            await Shot("stall");

            // him standing in the doorway with the door open, seen from outside so both he and the open leaf are in frame.
            // his own camera normally culls layer 2 (head and hair), so widen it for these third-person frames
            var drive = FindDeep(house, "DoorDrive") as VillageDoor;
            drive?.SetProcess(false);
            uint oldCull = p.Cam.CullMask;
            p.Cam.CullMask = 0xFFFFFFFF;
            drive?.Pose(0.9f);
            var inDoor = house.ToGlobal(new Vector3(0, 0, hd * 0.5f - 0.35f));
            p.Position = new Vector3(inDoor.X, TerrainNoise.HeightAtFar(inDoor.X, inDoor.Z) + WorldSettings.EyeHeight, inDoor.Z);
            for (int i = 0; i < 10; i++) await F();
            GD.Print($"OWSVCOL INFO house at {house.GlobalPosition} depth={hd:F2} him at {p.Position}");
            p.Cam.GlobalPosition = house.ToGlobal(new Vector3(1.35f, 1.6f, hd * 0.5f + 3.0f));
            p.Cam.LookAt(house.ToGlobal(new Vector3(0, 1.15f, hd * 0.5f - 0.2f)));
            for (int i = 0; i < 10; i++) await F();
            await Shot("doorway");

            // the same doorway with the door shut behind him, seen from inside the house
            drive?.Pose(0f);
            p.Position = new Vector3(inDoor.X, TerrainNoise.HeightAtFar(inDoor.X, inDoor.Z) + WorldSettings.EyeHeight, inDoor.Z);
            for (int i = 0; i < 6; i++) await F();
            p.Cam.GlobalPosition = house.ToGlobal(new Vector3(1.15f, 1.7f, -hd * 0.5f + 1.2f));
            p.Cam.LookAt(house.ToGlobal(new Vector3(0, 1.1f, hd * 0.5f)));
            for (int i = 0; i < 10; i++) await F();
            {
                // where his Door node actually is on screen in this frame, so the black region can be matched
                // to a node instead of assumed to be one
                var leafNode = house.FindChild("Door", true, false) as Node3D;
                if (leafNode is MeshInstance3D lm && lm.Mesh != null)
                {
                    var bb = lm.GetAabb();
                    float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
                    for (int k = 0; k < 8; k++)
                    {
                        var corner = bb.Position + new Vector3(((k & 1) != 0) ? bb.Size.X : 0f, ((k & 2) != 0) ? bb.Size.Y : 0f, ((k & 4) != 0) ? bb.Size.Z : 0f);
                        var sp2 = p.Cam.UnprojectPosition(lm.GlobalTransform * corner);
                        x0 = Mathf.Min(x0, sp2.X); x1 = Mathf.Max(x1, sp2.X); y0 = Mathf.Min(y0, sp2.Y); y1 = Mathf.Max(y1, sp2.Y);
                    }
                    GD.Print($"OWSLEAFSCREEN {house.Name} doorRect x=[{x0:F0},{x1:F0}] y=[{y0:F0},{y1:F0}] in {p.Cam.GlobalPosition}");
                }
                else GD.Print($"OWSLEAFSCREEN {house.Name} Door node is {(leafNode == null ? "missing" : leafNode.GetType().Name)}");
            }
            await Shot("door-closed");
            {
                var root = house.GetParent();
                foreach (var n in root.FindChildren("*", "MeshInstance3D", true, false))
                {
                    if (n is not MeshInstance3D m3 || m3.Mesh == null) continue;
                    var a = m3.GlobalTransform * m3.GetAabb();
                    float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
                    for (int k = 0; k < 8; k++)
                    {
                        var corner = a.Position + new Vector3(((k & 1) != 0) ? a.Size.X : 0f, ((k & 2) != 0) ? a.Size.Y : 0f, ((k & 4) != 0) ? a.Size.Z : 0f);
                        var sp3 = p.Cam.UnprojectPosition(corner);
                        x0 = Mathf.Min(x0, sp3.X); x1 = Mathf.Max(x1, sp3.X); y0 = Mathf.Min(y0, sp3.Y); y1 = Mathf.Max(y1, sp3.Y);
                    }
                    if (x1 < 560f || x0 > 810f || y1 < 80f || y0 > 490f) continue;
                    var mm = m3.Mesh.GetSurfaceCount() > 0 ? m3.Mesh.SurfaceGetMaterial(0) as StandardMaterial3D : null;
                    GD.Print($"OWSOCC {m3.Name} rect x=[{x0:F0},{x1:F0}] y=[{y0:F0},{y1:F0}] layers={m3.Layers} mat={(mm == null ? "none/other" : mm.AlbedoColor.ToHtml())} unshaded={(mm != null && mm.ShadingMode == BaseMaterial3D.ShadingModeEnum.Unshaded)} transp={(mm != null ? mm.Transparency.ToString() : "-")} prio={(mm != null ? mm.RenderPriority : 0)} shadow={m3.CastShadow}");
                }
                var img = GetViewport().GetTexture().GetImage();
                int skyish = 0, tot = 0;
                for (int yy = 300; yy < 620; yy += 2)
                    for (int xx = 400; xx < 900; xx += 2)
                    {
                        tot++;
                        var px = img.GetPixel(xx, yy);
                        if (px.B > px.R + 0.12f && px.B > 0.50f) skyish++;
                    }
                GD.Print($"OWSSKY door-closed skyish={skyish} of {tot} sampled (x400-900 y300-620)");
            }
            p.Cam.CullMask = oldCull;

            // from the middle of a house he walks at a wall and stops inside it
            p.SetProcess(true);   // the frames block turned his own processing off, and he needs it to walk
            var mid = house.ToGlobal(new Vector3(0, 0, 0.1f));
            p.Position = new Vector3(mid.X, Mathf.Max(TerrainNoise.HeightAtFar(mid.X, mid.Z), floorTopWorldEarly) + WorldSettings.EyeHeight + 0.35f, mid.Z);
            for (int i = 0; i < 6; i++) await P();
            var backDir = -house.GlobalTransform.Basis.Z; backDir.Y = 0; backDir = backDir.Normalized();
            p.Yaw = Mathf.Atan2(backDir.X, backDir.Z); p.MoveY = 1f;
            for (int i = 0; i < 90; i++) await P();
            p.MoveY = 0f;
            p.SetProcess(false);
            float insideGap = new Vector2(p.Position.X - mid.X, p.Position.Z - mid.Z).Length();
            GD.Print($"OWSVCOL INFO inside walk: stopped {insideGap:F2} m from the middle of the house, depth {hd:F2} m");
            Check(insideGap > 0.6f && insideGap < hd * 0.5f,
                  $"walking at a wall from the middle of the house, he stops inside it: {insideGap:F2} m from the middle of a {hd:F2} m deep house");

            // what he actually sees standing inside one of his houses: look at each of the four walls in turn.
            // his own body is hidden for these, so the frame is the room and not his shoulder
            p.Body.Visible = false;
            var inEye = house.ToGlobal(new Vector3(0, 1.45f, 0.1f));
            var bx = house.GlobalTransform.Basis.X; bx.Y = 0; bx = bx.Normalized();
            var bz = house.GlobalTransform.Basis.Z; bz.Y = 0; bz = bz.Normalized();
            var dirs = new (string name, Vector3 dir)[] { ("interior-n", bz), ("interior-e", bx), ("interior-s", -bz), ("interior-w", -bx) };
            foreach (var d in dirs)
            {
                p.Position = new Vector3(inEye.X, Mathf.Max(TerrainNoise.HeightAtFar(inEye.X, inEye.Z), floorTopWorldEarly) + WorldSettings.EyeHeight + 0.35f, inEye.Z);
                for (int i = 0; i < 6; i++) await F();
                p.Cam.GlobalPosition = inEye;
                p.Cam.LookAt(inEye + d.dir * 3f + Vector3.Up * 0.1f);
                for (int i = 0; i < 8; i++) await F();
                await Shot(d.name);
            }

            // straight down at the floor from the middle, to see whether the outside ground shows inside the room
            p.Position = new Vector3(inEye.X, Mathf.Max(TerrainNoise.HeightAtFar(inEye.X, inEye.Z), floorTopWorldEarly) + WorldSettings.EyeHeight + 0.35f, inEye.Z);
            for (int i = 0; i < 6; i++) await F();
            p.Cam.GlobalPosition = inEye;
            p.Cam.LookAt(inEye + new Vector3(0.25f, -3f, 0.6f));
            for (int i = 0; i < 8; i++) await F();
            {
                HouseInterior hi3 = null;
                foreach (var n in house.GetParent().FindChildren("*", "HouseInterior", true, false)) { hi3 = n as HouseInterior; break; }
                var fill = hi3?.GetNodeOrNull<OmniLight3D>("Fill");
                float ftw = hi3 != null ? hi3.ToGlobal(new Vector3(0, hi3.FloorTop, 0)).Y : -999f;
                GD.Print($"OWSFLRCAM {house.Name} lin={(hi3 != null)} camY={p.Cam.GlobalPosition.Y:F3} floorTopWorld={ftw:F3} camMinusFloor={(p.Cam.GlobalPosition.Y - ftw):F3} camCull={p.Cam.CullMask} fill={(fill != null)} energy={(fill != null ? fill.LightEnergy : 0f):F2} range={(fill != null ? fill.OmniRange : 0f):F2} fillVis={(fill != null && fill.Visible)}");
            }
            {
                // what his own geometry says about the interior floor: a downward ray from inside the room
                var sp = house.GetWorld3D().DirectSpaceState;
                var from = p.Cam.GlobalPosition;
                var rq = PhysicsRayQueryParameters3D.Create(from, from + new Vector3(0, -3.5f, 0));
                rq.Exclude = new Godot.Collections.Array<Rid> { p.GetRid() };
                var hit = sp.IntersectRay(rq);
                GD.Print($"OWSRAY floor {house.Name} from={from.Y:F3} hit={(hit.Count > 0)} hitY={(hit.Count > 0 ? ((Vector3)hit["position"]).Y : -999f):F3} normal={(hit.Count > 0 ? ((Vector3)hit["normal"]).ToString() : "none")} collider={(hit.Count > 0 ? hit["collider"].ToString() : "none")}");
            }
            {
                MeshInstance3D fl = null;
                for (Node n = house; n != null && fl == null; n = n.GetParent())
                    foreach (var c in n.FindChildren("*", "MeshInstance3D", true, false))
                        if (c is MeshInstance3D mm && mm.Name.ToString() == "Floor") { fl = mm; break; }
                var mat = fl?.Mesh?.GetSurfaceCount() > 0 ? fl.Mesh.SurfaceGetMaterial(0) as StandardMaterial3D : null;
                float ftop = fl != null && fl.Mesh is BoxMesh bm ? (fl.GlobalTransform * new Vector3(0, bm.Size.Y * 0.5f, 0)).Y : -999f;
                HouseInterior hi4 = null;
                for (Node n = house; n != null && hi4 == null; n = n.GetParent())
                    foreach (var c2 in n.FindChildren("*", "Node3D", true, false))
                        if (c2 is HouseInterior hh) { hi4 = hh; break; }
                var fill4 = hi4?.GetNodeOrNull<OmniLight3D>("Fill");
                GD.Print($"OWSFLT2 {house.Name} camY={p.Cam.GlobalPosition.Y:F3} floorTopWorld={ftop:F3} camMinusFloor={(p.Cam.GlobalPosition.Y - ftop):F3} stepRise={(hi4 != null ? hi4.StepRise : -1f):F3} steps={(hi4 != null ? hi4.StepCount : -1)} fill={(fill4 != null)} energy={(fill4 != null ? fill4.LightEnergy : 0f):F2} range={(fill4 != null ? fill4.OmniRange : 0f):F2} fillVis={(fill4 != null && fill4.Visible)} albedo={(mat != null ? mat.AlbedoColor.ToHtml() : "none")}");
            }
            await Shot("interior-floor");
            // what his own model contains, named and measured, so the floor slab is identified rather than assumed
            {
                var b = house.ToGlobal(new Vector3(0, 0, 0));
                GD.Print($"OWSHISMESH {house.Name} origin=({b.X:F2},{b.Y:F2},{b.Z:F2})");
                foreach (var n in house.FindChildren("*", "MeshInstance3D", true, false))
                {
                    if (n is not MeshInstance3D m2 || m2.Layers != 1u) continue;
                    var a = m2.GlobalTransform * m2.GetAabb();
                    GD.Print($"OWSHISMESH   {m2.Name} y=[{a.Position.Y:F2},{a.End.Y:F2}] x=[{a.Position.X:F2},{a.End.X:F2}] z=[{a.Position.Z:F2},{a.End.Z:F2}]");
                }
            }
            // lining only: his own meshes are layer 1, our panels are layer 3, so his slabs can be hidden alone
            var hidden = new System.Collections.Generic.List<MeshInstance3D>();
            foreach (var n in house.FindChildren("*", "MeshInstance3D", true, false))
                if (n is MeshInstance3D m && m.Layers == 1u) { m.Visible = false; hidden.Add(m); }
            for (int i = 0; i < 6; i++) await F();
            await Shot("interior-floor-nohis");
            foreach (var m in hidden) m.Visible = true;
            for (int i = 0; i < 4; i++) await F();

            p.Body.Visible = true;

            // from the doorway looking in, the way he sees the room walking up
            var look = house.ToGlobal(new Vector3(0.15f, 1.55f, hd * 0.5f + 2.4f));
            p.Position = new Vector3(look.X, TerrainNoise.HeightAtFar(look.X, look.Z) + WorldSettings.EyeHeight, look.Z);
            for (int i = 0; i < 8; i++) await F();
            p.Cam.GlobalPosition = look;
            p.Cam.LookAt(house.ToGlobal(new Vector3(0, 1.0f, -hd * 0.5f)));
            for (int i = 0; i < 8; i++) await F();
            await Shot("door-in");

            // a low angle across the floor, checking the base of the walls for any bright strip
            HouseInterior hiNode = hiEarly;
            float floorTopLocal = hiNode != null ? hiNode.FloorTop : 0.3f;
            float floorTopWorld = floorTopWorldEarly;   // same value, named for the code below
            var low = house.ToGlobal(new Vector3(0, floorTopLocal + 0.22f, hd - 0.45f));
            p.Position = new Vector3(inEye.X, Mathf.Max(TerrainNoise.HeightAtFar(inEye.X, inEye.Z), floorTopWorldEarly) + WorldSettings.EyeHeight + 0.35f, inEye.Z);
            for (int i = 0; i < 6; i++) await F();
            p.Cam.GlobalPosition = low;
            p.Cam.LookAt(house.ToGlobal(new Vector3(0, floorTopLocal + 0.50f, -hd + 0.30f)));
            for (int i = 0; i < 8; i++) await F();
            await Shot("interior-base");

            // b139 doorstep proof: him standing in the doorway seen from outside, then the uphill wall base
            // from inside at ankle height, where ground would show if the floor sat below the ground
            var doorG = house.ToGlobal(new Vector3(0, 0, hd - 0.6f));
            p.Position = new Vector3(doorG.X, TerrainNoise.HeightAtFar(doorG.X, doorG.Z) + WorldSettings.EyeHeight, doorG.Z);
            p.SetProcess(true);
            for (int i = 0; i < 25; i++) await F();
            p.SetProcess(false);
            p.Body.Visible = true;
            {
                var space = house.GetWorld3D().DirectSpaceState;
                var tgt = house.ToGlobal(new Vector3(0, 1.0f, hd - 0.3f));
                var tries = new (float x, float z)[]
                {
                    (0.4f, 4.0f), (-hw * 1.0f, 3.6f), (hw * 1.0f, 3.6f), (0.4f, 5.2f),
                    (-hw * 1.2f, 5.0f), (hw * 1.2f, 5.0f), (0.4f, 6.4f), (-hw * 1.6f, 6.4f), (hw * 1.6f, 6.4f),
                };
                Vector3 eye = house.ToGlobal(new Vector3(0.4f, 1.8f, hd + 4.0f)); bool clear = false;
                foreach (var tr in tries)
                {
                    var e = house.ToGlobal(new Vector3(tr.x, 1.8f, hd + tr.z));
                    var rq = PhysicsRayQueryParameters3D.Create(e, tgt);
                    rq.Exclude = new Godot.Collections.Array<Rid> { p.GetRid() };
                    if (space.IntersectRay(rq).Count == 0) { eye = e; clear = true; GD.Print($"OWSVSTEP step-outside camera clear at x={tr.x:F2} z=+{tr.z:F2}"); break; }
                }
                if (!clear) GD.Print("OWSVSTEP step-outside no clear standoff found; using the nearest one");
                p.Cam.GlobalPosition = eye;
                p.Cam.LookAt(tgt);
            }
            for (int i = 0; i < 8; i++) await F();
            await Shot("step-outside");
            p.Cam.GlobalPosition = house.ToGlobal(new Vector3(0.4f, 1.6f, hd + 2.2f));
            p.Cam.LookAt(house.ToGlobal(new Vector3(0, 1.15f, hd - 0.5f)));
            for (int i = 0; i < 8; i++) await F();
            await Shot("step-doorway");
            p.Body.Visible = false;
            var walls = new (Vector3 local, Vector3 dir)[] { (new Vector3(0, 0, -hd), bz), (new Vector3(hw, 0, 0), bx), (new Vector3(0, 0, hd), -bz), (new Vector3(-hw, 0, 0), -bx) };
            // the door wall is skipped: looking at it from inside shows the leaf, not a wall base
            var uphill = walls[0].local; float bestG = float.MinValue;
            for (int wi = 0; wi < walls.Length; wi++)
            {
                if (wi == 2) continue;
                var wp = house.ToGlobal(walls[wi].local);
                float g = TerrainNoise.HeightAtFar(wp.X, wp.Z);
                if (g > bestG) { bestG = g; uphill = walls[wi].local; }
            }
            GD.Print($"OWSVCOL INFO uphill wall local {uphill} ground {bestG:F2}");
            var upEye = house.ToGlobal(new Vector3(0, floorTopLocal + 0.45f, 0));
            p.Cam.GlobalPosition = upEye;
            p.Cam.LookAt(house.ToGlobal(new Vector3(uphill.X * 0.88f, floorTopLocal + 0.05f, uphill.Z * 0.88f)));
            for (int i = 0; i < 8; i++) await F();
            await Shot("step-uphill");
            p.Body.Visible = true;

            // the same house from outside, so the lining can be checked for leaks through his walls
            var outEye = house.ToGlobal(new Vector3(-hw - 2.6f, 1.9f, hd * 0.5f + 6.2f));
            p.Position = new Vector3(outEye.X, TerrainNoise.HeightAtFar(outEye.X, outEye.Z) + WorldSettings.EyeHeight, outEye.Z);
            for (int i = 0; i < 8; i++) await F();
            p.Cam.GlobalPosition = outEye;
            p.Cam.LookAt(house.ToGlobal(new Vector3(0, 1.5f, 0)));
            for (int i = 0; i < 8; i++) await F();
            await Shot("house-outside");

            // b139 night: the interior fill only burns in daylight, so at 21:00 his house from outside must look
            // exactly as it did before the lining existed, and the room must be dark unless he brings a light
            if (System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--owsnight") >= 0)
            {
                if (GetTree()?.Root?.FindChild("Main", true, false) is Main gm) gm.GameMinutes = 21 * 60;
                for (int i = 0; i < 20; i++) await F();
                p.Cam.GlobalPosition = outEye;
                p.Cam.LookAt(house.ToGlobal(new Vector3(0, 1.5f, 0)));
                for (int i = 0; i < 10; i++) await F();
                await Shot("house-outside-night");
                p.Body.Visible = false;
                p.Cam.GlobalPosition = inEye;
                p.Cam.LookAt(inEye + bz * 3f + Vector3.Up * 0.1f);
                for (int i = 0; i < 10; i++) await F();
                await Shot("interior-night");
                p.Body.Visible = true;
            }

            // pressed against a wall, looking along it so the wall reads as a wall
            p.Position = wallSpot;
            for (int i = 0; i < 8; i++) await F();
            var tangent = house.GlobalTransform.Basis.Z;
            p.Cam.LookAt(p.Position + tangent * 5f + Vector3.Up * -0.9f);
            for (int i = 0; i < 8; i++) await F();
            await Shot("wall");
        }

        GD.Print($"OWSVCOL SUMMARY passes={passes} errors={errors}");
        GetTree().Quit(errors == 0 ? 0 : 1);
    }
}
