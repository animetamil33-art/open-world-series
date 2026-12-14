using Godot;
using System.Linq;
using System.Threading.Tasks;

namespace OpenWorldSeries;

/// <summary>b136: his three models (campfire, axe, pickaxe) are in the game as replacements, with proof of each:
/// they load, they are what the world draws, their animations move them, and a world can hold more than one fire.</summary>
public partial class ModelProbe : Node
{
    public Main Game;
    int errors, passes;
    async Task F() => await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    void Check(bool pass, string fact) { if (pass) passes++; else errors++; GD.Print($"OWSMODEL {(pass ? "PASS" : "FAIL")} {fact}"); }
    static bool Has(string a) => System.Array.IndexOf(OS.GetCmdlineUserArgs(), a) >= 0;

    async Task Shot(string name)
    {
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        using var img = GetViewport().GetTexture().GetImage();
        img.SavePng($"/downloads/b136-{name}.png");
        GD.Print($"OWSMODEL SHOT {name}");
    }

    /// <summary>Count pixels that changed between two captures, so "the flame moved" is a number and not a claim.</summary>
    static int ChangedPixels(Image a, Image b)
    {
        if (a == null || b == null || a.GetWidth() != b.GetWidth() || a.GetHeight() != b.GetHeight()) return -1;
        var da = a.GetData(); var db = b.GetData();
        int n = 0;
        for (int i = 0; i + 3 < da.Length; i += 4)
            if (da[i] != db[i] || da[i + 1] != db[i + 1] || da[i + 2] != db[i + 2]) n++;
        return n;
    }

    static bool IsHisModel(Node3D fire, int expectedMeshes)
    {
        if (HeroModels.HasMissingMarker(fire)) return false;
        if (fire.FindChild("Base", true, false) == null) return false;        // his campfire's base node
        if (fire.FindChild("Flame_0", true, false) == null) return false;     // and one of his flame nodes
        int meshes = fire.FindChildren("*", "MeshInstance3D", true, false).Count;
        return meshes == expectedMeshes;
    }


    /// <summary>Score a swing pose by how much of the tool is inside the frame, so the frame that shows the tool is
    /// chosen by the projected model and not by a guess at the animation's timing.</summary>
    float PoseScore(Node3D view, Camera3D cam)
    {
        var mesh = view.FindChildren("*", "MeshInstance3D", true, false).OfType<MeshInstance3D>().FirstOrDefault();
        if (mesh?.Mesh == null) return -1f;
        var a = mesh.GlobalTransform * mesh.GetAabb();
        var size = cam.GetViewport().GetVisibleRect().Size;
        int inside = 0; float minx = 1e9f, maxx = -1e9f, miny = 1e9f, maxy = -1e9f;
        for (int i = 0; i < 8; i++)
        {
            var pt = new Vector3(i % 2 == 0 ? a.Position.X : a.End.X, (i / 2) % 2 == 0 ? a.Position.Y : a.End.Y, (i / 4) == 0 ? a.Position.Z : a.End.Z);
            var sp = cam.UnprojectPosition(pt);
            if (sp.X > 0 && sp.X < size.X && sp.Y > 0 && sp.Y < size.Y) inside++;
            minx = Mathf.Min(minx, sp.X); maxx = Mathf.Max(maxx, sp.X);
            miny = Mathf.Min(miny, sp.Y); maxy = Mathf.Max(maxy, sp.Y);
        }
        float area = Mathf.Max(0f, Mathf.Min(maxx, size.X) - Mathf.Max(minx, 0f)) * Mathf.Max(0f, Mathf.Min(maxy, size.Y) - Mathf.Max(miny, 0f));
        return inside * 1_000_000f + area;
    }

    /// <summary>The pose of the swing that puts the most of the tool on screen.</summary>
    float BestPose(Player pl, Node3D view, Camera3D cam, out float best)
    {
        float bestP = 0f; best = -1f;
        for (float t = 0.05f; t <= 0.96f; t += 0.05f)
        {
            pl.PoseSwing(t);
            float sc = PoseScore(view, cam);
            if (sc > best) { best = sc; bestP = t; }
        }
        pl.PoseSwing(bestP);
        return bestP;
    }


    /// <summary>The pose of the swing where the tool is highest on screen: the top of a swing.</summary>
    float TopPose(Player pl, Node3D view, Camera3D cam)
    {
        var mesh = view.FindChildren("*", "MeshInstance3D", true, false).OfType<MeshInstance3D>().FirstOrDefault();
        if (mesh?.Mesh == null) return 0f;
        float bestP = 0f, bestY = 1e9f;
        for (float t = 0.05f; t <= 0.96f; t += 0.05f)
        {
            pl.PoseSwing(t);
            var a = mesh.GlobalTransform * mesh.GetAabb();
            float top = 1e9f;
            for (int i = 0; i < 8; i++)
            {
                var pt = new Vector3(i % 2 == 0 ? a.Position.X : a.End.X, (i / 2) % 2 == 0 ? a.Position.Y : a.End.Y, (i / 4) == 0 ? a.Position.Z : a.End.Z);
                top = Mathf.Min(top, cam.UnprojectPosition(pt).Y);
            }
            if (top < bestY) { bestY = top; bestP = t; }
        }
        pl.PoseSwing(bestP);
        return bestP;
    }

    public override async void _Ready()
    {
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        Game.SetState(GameState.Game); Game.DropSpawnCover();
        var p = Game.PlayerNode; p.SetProcess(false); p.SetPhysicsProcess(false);   // a still camera, so two frames differ only by the world
        var st = Game.Streamer;
        for (int i = 0; i < 220; i++) { await F(); if (i > 40 && st.Settled && st.HasCompleteCoverage(new(p.Position.X, p.Position.Z))) break; }
        Game.DropSpawnCover();
        for (int i = 0; i < 6; i++) await F();

        // ---- the three files ----
        foreach (var file in HeroModels.All)
            Check(HeroModels.LoadsClean(file), $"his {file}.glb loads as a scene");

        // ---- campfire ----
        Game.Wood = 40; Game.Craft();
        for (int i = 0; i < 10; i++) await F();
        var fireInfo = CampfireArt.LastInfo;
        Check(Game.CampfireCount == 1, $"one campfire stands: count={Game.CampfireCount}");
        Check(fireInfo != null && fireInfo.Ok && fireInfo.Meshes == 25,
              $"the campfire in the world is his model: meshes={fireInfo?.Meshes} ok={fireInfo?.Ok}");
        var modelRoot = Game.NearestCampfire.GetChildren().OfType<Node3D>().FirstOrDefault(n => n.FindChildren("*", "MeshInstance3D", true, false).Count > 0);
        GD.Print($"OWSMODEL INFO fire children=[{string.Join(",", Game.NearestCampfire.GetChildren().Select(c => $"{c.Name}:{c.GetType().Name}"))}] " +
                 $"modelRoot={modelRoot?.Name} firstNodes=[{string.Join(",", (modelRoot?.GetChildren() ?? new Godot.Collections.Array<Node>()).Take(5).Select(c => c.Name.ToString()))}] " +
                 $"flameNodes={Game.NearestCampfire.FindChildren("Flame_*", "", true, false).Count} sparkNodes={Game.NearestCampfire.FindChildren("Spark_*", "", true, false).Count}");
        Check(IsHisModel(Game.NearestCampfire, 25), "and it carries his node names (Base, Flame_0) with no fallback marker");
        GD.Print($"OWSMODEL INFO campfire native=({fireInfo.Size.X:F2},{fireInfo.Size.Y:F2},{fireInfo.Size.Z:F2})m playerHeight=1.65m");
        var burn = fireInfo.Anim;
        Check(burn != null && burn.HasAnimation("Burn") && burn.IsPlaying(),
              $"his Burn animation plays: anim={(burn?.CurrentAnimation.ToString())} playing={(burn?.IsPlaying() ?? false)}");

        // flame moves: sample his flame node every frame for about a second and a half, keeping the largest move,
        // and take the two frames from the same fixed camera so they differ only by what the world is doing.
        var flame = Game.NearestCampfire.FindChild("Flame_0", true, false) as Node3D;
        var c = Game.NearestCampfire.Position;
        var stand = new Vector3(c.X + 1.5f, 0f, c.Z + 2.1f);
        p.Position = new Vector3(stand.X, Gen10Terrain.Height(stand.X, stand.Z) + WorldSettings.EyeHeight, stand.Z);
        for (int i = 0; i < 6; i++) await F();
        p.Cam.LookAt(c + Vector3.Up * 0.55f);
        for (int i = 0; i < 8; i++) await F();
        GD.Print($"OWSMODEL INFO flameNode={flame?.Name.ToString() ?? "NULL"} type={flame?.GetType().Name.ToString() ?? "-"} fireY={c.Y:F2} camY={p.Cam.GlobalPosition.Y:F2}");
        var rest = flame?.GlobalTransform ?? Transform3D.Identity;
        Image shotA = Has("--owsshot") ? GetViewport().GetTexture().GetImage() : null;
        float maxMove = 0f, maxTurn = 0f, maxScale = 0f;
        double tw = Time.GetTicksMsec() / 1000.0;
        int frames = 0;
        while (Time.GetTicksMsec() / 1000.0 - tw < 1.6 && frames < 600)
        {
            await F(); frames++;
            if (flame == null) continue;
            var now = flame.GlobalTransform;
            maxMove = Mathf.Max(maxMove, rest.Origin.DistanceTo(now.Origin));
            maxTurn = Mathf.Max(maxTurn, rest.Basis.GetRotationQuaternion().AngleTo(now.Basis.GetRotationQuaternion()) * 180f / Mathf.Pi);
            maxScale = Mathf.Max(maxScale, (now.Basis.Scale - rest.Basis.Scale).Length());
        }
        double waited = Time.GetTicksMsec() / 1000.0 - tw;
        GD.Print($"OWSMODEL INFO flame moved {maxMove:F3} m, turned {maxTurn:F1} deg, scale changed {maxScale:F3} over {waited:F1} s and {frames} frames");
        Check(maxMove > 0.01f || maxTurn > 2f || maxScale > 0.01f,
              $"his Burn animation moves the flame: {maxMove:F3} m, {maxTurn:F1} degrees, scale {maxScale:F3} over {waited:F1} s");
        if (Has("--owsshot"))
        {
            var shotB = GetViewport().GetTexture().GetImage();
            shotA?.SavePng("/downloads/b136-fire-a.png");
            shotB?.SavePng("/downloads/b136-fire-b.png");
            int changed = ChangedPixels(shotA, shotB);
            GD.Print($"OWSMODEL INFO pixels changed between the two fire frames={changed}");
            Check(changed > 2000, $"and the two frames are not the same picture: {changed} pixels differ");
        }

        // ---- a second and a third fire: no one-fire limit ----
        p.Position = new Vector3(stand.X, p.Position.Y, stand.Z);
        p.Yaw += Mathf.Pi * 0.5f;
        Game.Craft();
        for (int i = 0; i < 10; i++) await F();
        p.Yaw -= Mathf.Pi * 0.85f;
        Game.Craft();
        for (int i = 0; i < 10; i++) await F();
        Check(Game.CampfireCount == 3, $"three campfires stand in one world: count={Game.CampfireCount}");
        Check(Game.Campfires.All(f => IsHisModel(f, 25)), "every one of them is his model, not the old stone ring");
        GD.Print($"OWSMODEL INFO fires at " + string.Join(" | ", Game.Campfires.Select(f => $"({f.Position.X:F1},{f.Position.Z:F1})")));

        // ---- save round trip and an older world ----
        var d = Game.CollectSave();
        Check(d.fires != null && d.fires.Count == 3, $"all three fires are written into the save: fires={d.fires?.Count}");
        Game.ApplySave(d, true);
        for (int i = 0; i < 10; i++) await F();
        Check(Game.CampfireCount == 3 && Game.Campfires.All(f => IsHisModel(f, 25)),
              $"reloading the save brings all three back as his model: count={Game.CampfireCount}");

        var old = new WorldSaveManager.SaveData { x = p.Position.X, z = p.Position.Z, fire = new WorldSaveManager.FirePos { x = p.Position.X + 3f, z = p.Position.Z } };
        Game.ApplySave(old, true);
        for (int i = 0; i < 10; i++) await F();
        Check(Game.CampfireCount == 1 && IsHisModel(Game.Campfires[0], 25),
              $"a world saved before this build keeps its one fire, now drawn with his model: count={Game.CampfireCount}");

        // ---- axe in hand, at the moment of a chop ----
        Game.HasAxe = true; Game.HotbarItems[0] = "axe"; Game.SelectedSlot = 0; Game.RefreshHud();
        for (int i = 0; i < 4; i++) await F();
        var axeInfo = p.AxeModelInfo;
        Check(p.AxeView.Visible && p.AxeView.GetNodeOrNull("Grip") != null && p.AxeView.FindChildren("*", "MeshInstance3D", true, false).Count > 0,
              "the axe in his hand is a mesh from his file, not the old modelled axe");
        Check(axeInfo != null && axeInfo.Ok && axeInfo.Anim != null && axeInfo.Anim.HasAnimation("Chop"),
              $"his axe carries the Chop animation: anims=[{string.Join(",", axeInfo?.Animations ?? System.Array.Empty<string>())}]");
        float axeLen = Mathf.Max(axeInfo.Size.X, Mathf.Max(axeInfo.Size.Y, axeInfo.Size.Z));
        GD.Print($"OWSMODEL INFO axe native={axeLen:F2}m drawn at {Player.ToolViewScale:F2} = {axeLen * Player.ToolViewScale:F2}m in hand");

        var tree = Game.World.Vegetation.Trees.Where(t => t.Hp > 0).OrderBy(t => t.X * t.X + t.Z * t.Z).FirstOrDefault();
        var look = tree != null ? new Vector3(tree.X, TerrainNoise.HeightAtFar(tree.X, tree.Z) + 1.4f, tree.Z) : p.Position + p.Cam.GlobalTransform.Basis.Z * -2f;
        var stand2 = new Vector3(look.X + 1.7f, 0f, look.Z + 1.7f);
        p.Position = new Vector3(stand2.X, Gen10Terrain.Height(stand2.X, stand2.Z) + WorldSettings.EyeHeight, stand2.Z);
        for (int i = 0; i < 6; i++) await F();
        p.Cam.LookAt(look);
        for (int i = 0; i < 6; i++) await F();
        var axeMesh = p.AxeView.FindChildren("*", "MeshInstance3D", true, false).OfType<MeshInstance3D>().FirstOrDefault();
        var restXf = axeMesh?.GlobalTransform ?? Transform3D.Identity;
        p.PoseSwing(0.45f);
        for (int i = 0; i < 3; i++) await F();
        var swingXf = axeMesh?.GlobalTransform ?? Transform3D.Identity;
        float turned = restXf.Basis.GetRotationQuaternion().AngleTo(swingXf.Basis.GetRotationQuaternion()) * 180f / Mathf.Pi;
        Check(turned > 3f, $"his Chop animation actually turns the axe: it rotated {turned:F0} degrees from rest to mid-swing");
        if (Has("--owsshot"))
        {
            // at rest, from the angle he sees it, on open ground
            p.Cam.LookAt(new Vector3(p.Position.X, p.Position.Y - 1.0f, p.Position.Z - 6f));
            p.PoseSwing(1f); p.UpdateAxe(1f);
            for (int i = 0; i < 6; i++) await F();
            await Shot("axe-rest");
            // and at the top of a swing, at a tree
            p.Cam.LookAt(look);
            for (int i = 0; i < 4; i++) await F();
            float top = TopPose(p, p.AxeView, p.Cam);
            GD.Print($"OWSMODEL INFO axe top of swing at {top:F2}");
            for (int i = 0; i < 3; i++) await F();
            await Shot("axe-swing");
        }
        p.PoseSwing(1f); p.UpdateAxe(1f);
        for (int i = 0; i < 3; i++) await F();

        // ---- pickaxe in hand, at the moment of a mine ----
        Game.HasAxe = false; Game.HasPickaxe = true; Game.HotbarItems[0] = "pickaxe"; Game.SelectedSlot = 0; Game.RefreshHud();
        Game.Pickups.Reset(null); Game.Pickups.Tick(p.Position, 6);
        for (int i = 0; i < 4; i++) await F();
        var boulders = Game.Pickups.Nearby().Where(i => i.Kind == "boulder").OrderBy(i => i.Pos.DistanceSquaredTo(p.Position)).ToList();
        var pickInfo = p.PickModelInfo;
        Check(p.PickView.Visible && p.PickView.FindChildren("*", "MeshInstance3D", true, false).Count > 0,
              "the pickaxe in his hand is a mesh from his file");
        Check(pickInfo != null && pickInfo.Ok && pickInfo.Anim != null && pickInfo.Anim.HasAnimation("Mine"),
              $"his pickaxe carries the Mine animation: anims=[{string.Join(",", pickInfo?.Animations ?? System.Array.Empty<string>())}]");
        float pickLen = Mathf.Max(pickInfo.Size.X, Mathf.Max(pickInfo.Size.Y, pickInfo.Size.Z));
        GD.Print($"OWSMODEL INFO pickaxe native={pickLen:F2}m drawn at {Player.ToolViewScale:F2} = {pickLen * Player.ToolViewScale:F2}m in hand");
        Check(boulders.Count > 0, $"a big stone to mine is nearby: boulders={boulders.Count}");
        if (boulders.Count > 0)
        {
            var rock = boulders[0];
            var rc = rock.Pos + Vector3.Up * rock.Radius * 0.55f;
            var stand3 = rc + new Vector3(0, 0, 1.9f + rock.Radius);
            p.Position = new Vector3(stand3.X, Gen10Terrain.Height(stand3.X, stand3.Z) + WorldSettings.EyeHeight, stand3.Z);
            for (int i = 0; i < 6; i++) await F();
            p.Cam.LookAt(rc);
            for (int i = 0; i < 6; i++) await F();
            Game.Stone = 0;
            Game.MineBoulder(rock);
            for (int i = 0; i < 2; i++) await F();
            p.PoseSwing(0.35f);
            Check(Game.Stone >= 1, $"mining a big stone with his pickaxe gives stone: stone={Game.Stone} hits={rock.Hits}");
            if (Has("--owsshot"))
            {
                p.PoseSwing(1f); p.UpdateAxe(1f);
                for (int i = 0; i < 6; i++) await F();
                await Shot("pick-rest");
                p.Cam.LookAt(rc);
                for (int i = 0; i < 4; i++) await F();
                float at = BestPose(p, p.PickView, p.Cam, out float sc);
                GD.Print($"OWSMODEL INFO pickaxe swing frame at {at:F2}, score={sc:F0}");
                for (int i = 0; i < 3; i++) await F();
                await Shot("pick-swing");
            }
        }

        // ---- two campfires standing next to each other, built through the game's own placement ----
        if (Has("--owsshot"))
        {
            foreach (var f in Game.Campfires.ToList()) { f.QueueFree(); }
            Game.Campfires.Clear();
            float ax = p.Position.X, az = p.Position.Z - 8.5f;
            Game.PlaceCampfire(ax - 1.2f, az);
            Game.PlaceCampfire(ax + 1.2f, az);
            for (int i = 0; i < 12; i++) await F();
            Check(Game.CampfireCount == 2, $"two campfires stand side by side: count={Game.CampfireCount}");
            Game.HasPickaxe = false; Game.RefreshHud();
            var eye = new Vector3(ax + 0.9f, 0, az + 5.8f);
            p.Position = new Vector3(eye.X, Gen10Terrain.Height(eye.X, eye.Z) + WorldSettings.EyeHeight, eye.Z);
            for (int i = 0; i < 8; i++) await F();
            p.Cam.LookAt(new Vector3(ax, TerrainNoise.HeightAtFar(ax, az) + 0.55f, az));
            for (int i = 0; i < 10; i++) await F();
            await Shot("two-fires");
        }

        // ---- nothing anywhere fell back to the old art ----
        bool anyMarker = HeroModels.HasMissingMarker(p) || Game.Campfires.Any(f => HeroModels.HasMissingMarker(f));
        Check(!anyMarker, "no magenta fallback marker anywhere on the player or the fires");

        GD.Print($"OWSMODEL SUMMARY passes={passes} errors={errors}");
        GetTree().Quit(errors == 0 ? 0 : 1);
    }
}
