using Godot;
using System.Collections.Generic;
using System.Linq;

namespace OpenWorldSeries;

/// <summary>b73 evidence: forest trees streamed far from the spawn square are real trees - aimable,
/// choppable, saved and still felled after an unload and reload. Also reports the desktop cost of
/// keeping them in the near tree list.</summary>
public partial class ForestChopProbe : Node
{
    public Main Game;
    FarTerrainStreamer Streamer => Game.World.Chunks.MainChunk.GetNode<FarTerrainStreamer>("TerrainFar");
    void Shot(string n) { using var im = Game.GetViewport().GetTexture().GetImage(); im.SavePng("/downloads/b73-" + n + ".png"); }

    async System.Threading.Tasks.Task Settle()
    {
        var st = Streamer;
        for (int i = 0; i < 900; i++)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            if (st.Settled && st.HasCompleteCoverage(new Vector2(Game.PlayerNode.X, Game.PlayerNode.Z))) break;
        }
        for (int i = 0; i < 40; i++)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (!Game.WaitingForSpawnTerrain) break;
        }
        for (int i = 0; i < 6; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    static bool Streamed(ResourceGenerator t) => t.GetParent() is MeshInstance3D;

    public override async void _Ready()
    {
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        WorldSeedManager.SetWorld(7, 9);
        Game.SetState(GameState.Game);
        var p = Game.PlayerNode; p.SetProcess(false); Game.World.Vegetation.SwayEnabled = false;

        float fx = 3000f, fz = 1500f;
        for (int r = 0; r < 400; r++)
        {
            float h = TerrainNoise.HeightAtFar(fx, fz);
            var b = BiomeGenerator.BiomeAt(fx, fz, h, 0.2f);
            if (h > 2.5f && (b == Biome.Forest || b == Biome.Woodland || b == Biome.PineForest)) break;
            fx += 137f; fz -= 41f;
        }
        p.Position = new Vector3(fx, TerrainNoise.HeightAtFar(fx, fz) + WorldSettings.EyeHeight, fz);
        await Settle();
        int all = Game.World.Vegetation.Trees.Count, streamed = Game.World.Vegetation.Trees.Count(t => GodotObject.IsInstanceValid(t) && Streamed(t));
        GD.Print($"OWSFOREST at=({fx:F0},{fz:F0}) biome={BiomeGenerator.BiomeAt(fx, fz, TerrainNoise.HeightAtFar(fx, fz), 0.2f)} trees={all} streamed={streamed}");

        // Cost of the near tree list itself, not the software renderer: the same scan the regrow
        // pass does over every tree, timed over the current list.
        ulong t0 = Time.GetTicksUsec();
        int scans = 0; double sink = 0;
        for (int k = 0; k < 200; k++)
            foreach (var t in Game.World.Vegetation.Trees)
            {
                if (!GodotObject.IsInstanceValid(t)) continue;
                if (t.Hp > 0) continue;
                sink += t.X + t.Z; scans++;
            }
        double scanUs = (Time.GetTicksUsec() - t0) / 200.0;
        GD.Print($"OWSFOREST regrowScanUs={scanUs:F1} trees={all} touched={scans} sink={sink:F0}");

        var tree = Game.World.Vegetation.Trees.Where(t => GodotObject.IsInstanceValid(t) && Streamed(t) && !t.Registry && t.Hp > 0)
            .OrderBy(t => new Vector2(t.X - fx, t.Z - fz).LengthSquared()).FirstOrDefault();
        if (tree == null) { GD.Print("OWSFORESTFAIL no streamed tree found"); GetTree().Quit(); return; }
        float th = TerrainNoise.HeightAtFar(tree.X, tree.Z);
        p.Position = new Vector3(tree.X + 1.1f, th + WorldSettings.EyeHeight, tree.Z + 0.8f);
        p.Cam.LookAt(new Vector3(tree.X, th + 1.6f, tree.Z));
        for (int i = 0; i < 10; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Shot("forest-before");
        GD.Print($"OWSFOREST target id={tree.Id} hp={tree.Hp} collision={tree.SolidTrunk.CollisionLayer} inTrees={Game.World.Vegetation.Trees.Contains(tree)}");

        var aim0 = p.NearestTreeInView(Game.World.Vegetation.Trees, WorldSettings.Reach);
        GD.Print($"OWSFOREST diag state={Game.State} waiting={Game.WaitingForSpawnTerrain} pause={Game.Ui.PauseRoot.Visible} " +
                 $"cam={p.Cam.GlobalPosition} fwd={-p.Cam.GlobalBasis.Z} tree=({tree.X:F1},{th:F1},{tree.Z:F1}) aim={(aim0 == null ? "null" : aim0.Id.ToString())} reach={WorldSettings.Reach}");
        int wood0 = Game.Wood;
        int hits = 0;
        while (tree.Hp > 0 && hits < 12)
        {
            Game.Health = WorldRules.MaxHealth;
            int hpBefore = tree.Hp;
            Game.Chop();
            for (int i = 0; i < 3; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Game.Strike();
            int hpAfter = tree.Hp;
            for (int i = 0; i < 4; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            hits++;
            var aimNow = p.NearestTreeInView(Game.World.Vegetation.Trees, Game.StrikeReach);
            var rockNow = Game.Pickups?.AimedBoulder(p.Cam, Game.StrikeReach);
            GD.Print($"OWSFOREST hit{hits} before={hpBefore} after={hpAfter} hp={tree.Hp} health={Game.Health:F0} wood={Game.Wood} stone={Game.Stone} aim={(aimNow == null ? "null" : aimNow.Id.ToString())} rock={(rockNow == null ? "null" : "yes")} dmg={WorldRules.ChopDamage(Game.CurrentWorld)} reach={Game.StrikeReach}");
        }
        GD.Print($"OWSFOREST chopped hits={hits} hp={tree.Hp} felled={tree.Hp <= 0} visible={tree.Visible} woodGained={Game.Wood - wood0}");
        for (int i = 0; i < 10; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Shot("forest-after");

        var d = new WorldSaveManager.SaveData();
        Streamer.WriteResourceSave(d);
        GD.Print($"OWSFOREST save chopped={d.chopped.Count} thisTree={d.chopped.Contains(tree.Id)}");

        // b74 fix: the felled state is keyed by the stable tree id in LOGICAL coordinates. Local
        // positions move whenever the origin shifts, so every return trip works in logical space -
        // the b73 version compared stale local coordinates and reported reloadNear=0.
        int tid = tree.Id;
        float lx = tree.X + (float)WorldOrigin.X, lz = tree.Z + (float)WorldOrigin.Z;
        GD.Print($"OWSFOREST logical=({lx:F0},{lz:F0}) origin=({WorldOrigin.X:F0},{WorldOrigin.Z:F0})");

        async System.Threading.Tasks.Task<bool> RoundTrip(float awayX, float awayZ, string tag)
        {
            p.Position = new Vector3(awayX, TerrainNoise.HeightAtFar(awayX, awayZ) + WorldSettings.EyeHeight, awayZ);
            await Settle();
            int rebases = Game.RebaseCount;
            float bx = lx - (float)WorldOrigin.X, bz = lz - (float)WorldOrigin.Z;
            p.Position = new Vector3(bx + 1.1f, TerrainNoise.HeightAtFar(bx + 1.1f, bz + 0.8f) + WorldSettings.EyeHeight, bz + 0.8f);
            p.Cam.LookAt(new Vector3(bx, TerrainNoise.HeightAtFar(bx, bz) + 1.6f, bz));
            await Settle();
            ResourceGenerator again = null;
            for (int i = 0; i < 240 && again == null; i++)
            {
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                again = Game.World.Vegetation.Trees.FirstOrDefault(t => GodotObject.IsInstanceValid(t) && t.Id == tid);
            }
            int near = Game.World.Vegetation.Trees.Count(t => GodotObject.IsInstanceValid(t) && Streamed(t) && new Vector2(t.X - bx, t.Z - bz).LengthSquared() < 900f);
            bool ok = again != null && again.Hp <= 0 && !again.Visible;
            GD.Print($"OWSFOREST {tag} rebases={rebases} near={near} found={again != null} felled={again != null && again.Hp <= 0} visible={again?.Visible} collision={again?.SolidTrunk.CollisionLayer} ok={ok}");
            return ok;
        }

        // (1) unload and reload the chunk without any origin shift
        bool okNear = await RoundTrip(lx - (float)WorldOrigin.X + 700f, lz - (float)WorldOrigin.Z + 500f, "reload600");
        // (2) same tree after a real floating-origin rebase (7 km out and back)
        bool okFar = await RoundTrip(lx - (float)WorldOrigin.X + 7000f, lz - (float)WorldOrigin.Z + 300f, "reload7k");
        // (3) save -> in-memory state wiped -> rebuilt from the save data
        var saved = new WorldSaveManager.SaveData();
        Streamer.WriteResourceSave(saved);
        p.Position = new Vector3(lx - (float)WorldOrigin.X + 700f, TerrainNoise.HeightAtFar(lx - (float)WorldOrigin.X + 700f, lz - (float)WorldOrigin.Z) + WorldSettings.EyeHeight, lz - (float)WorldOrigin.Z);
        await Settle();
        Streamer.ReadResourceSave(saved);
        GD.Print($"OWSFOREST reloadsave chopped={saved.chopped.Count} thisTree={saved.chopped.Contains(tid)}");
        bool okSave = await RoundTrip(lx - (float)WorldOrigin.X + 700f, lz - (float)WorldOrigin.Z + 500f, "reloadsave");
        GD.Print($"OWSFOREST reloadsummary near={okNear} rebase={okFar} save={okSave}");
        GD.Print("OWSFORESTDONE");
        GetTree().Quit();
    }
}
