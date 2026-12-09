using Godot;
using System.Collections.Generic;
using System.Linq;

namespace OpenWorldSeries;

/// <summary>b74: the straight answer on persistence for a felled STREAMED tree, in one short run.
/// (1) save data written, in-memory state wiped, chunk unloaded, state reloaded, chunk rebuilt;
/// (2) same tree after a real floating-origin rebase (7 km out and back). All positions are
/// LOGICAL: local coordinates move when the origin shifts, which is what broke the b73 check.</summary>
public partial class ReloadProbe : Node
{
    public Main Game;
    FarTerrainStreamer Streamer => Game.World.Chunks.MainChunk.GetNode<FarTerrainStreamer>("TerrainFar");
    static bool Streamed(ResourceGenerator t) => t.GetParent() is MeshInstance3D;

    async System.Threading.Tasks.Task Settle(int max = 600)
    {
        var st = Streamer;
        for (int i = 0; i < max; i++)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            if (st.Settled && st.HasCompleteCoverage(new Vector2(Game.PlayerNode.X, Game.PlayerNode.Z))) break;
        }
        for (int i = 0; i < 30; i++)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (!Game.WaitingForSpawnTerrain) break;
        }
        for (int i = 0; i < 4; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    void Stand(float x, float z)
    {
        var p = Game.PlayerNode;
        p.Position = new Vector3(x, TerrainNoise.HeightAtFar(x, z) + WorldSettings.EyeHeight, z);
    }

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
        Stand(fx, fz);
        await Settle();

        var tree = Game.World.Vegetation.Trees
            .Where(t => GodotObject.IsInstanceValid(t) && Streamed(t) && !t.Registry && t.Hp > 0)
            .OrderBy(t => new Vector2(t.X - fx, t.Z - fz).LengthSquared()).FirstOrDefault();
        if (tree == null) { GD.Print("OWSRELOADFAIL notree"); GetTree().Quit(); return; }

        float th = TerrainNoise.HeightAtFar(tree.X, tree.Z);
        Stand(tree.X + 1.1f, tree.Z + 0.8f);
        p.Cam.LookAt(new Vector3(tree.X, th + 1.6f, tree.Z));
        for (int i = 0; i < 6; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        int guard = 0;
        while (tree.Hp > 0 && guard++ < 12)
        {
            Game.Health = WorldRules.MaxHealth;
            Game.Chop();
            for (int i = 0; i < 2; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Game.Strike();
            for (int i = 0; i < 3; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
        int tid = tree.Id;
        float lx = tree.X + (float)WorldOrigin.X, lz = tree.Z + (float)WorldOrigin.Z;
        GD.Print($"OWSRELOAD felled id={tid} hp={tree.Hp} visible={tree.Visible} swings={guard} logical=({lx:F0},{lz:F0})");

        var saved = new WorldSaveManager.SaveData();
        Streamer.WriteResourceSave(saved);
        GD.Print($"OWSRELOAD save chopped={saved.chopped.Count} thisTree={saved.chopped.Contains(tid)}");

        // (1) wipe the in-memory state as a fresh session would, unload the chunk, reload the save
        Streamer.ReadResourceSave(new WorldSaveManager.SaveData());
        Stand(lx - (float)WorldOrigin.X + 700f, lz - (float)WorldOrigin.Z + 500f);
        await Settle();
        Streamer.ReadResourceSave(saved);
        float bx = lx - (float)WorldOrigin.X, bz = lz - (float)WorldOrigin.Z;
        Stand(bx + 1.1f, bz + 0.8f);
        await Settle();
        var again = Game.World.Vegetation.Trees.FirstOrDefault(t => GodotObject.IsInstanceValid(t) && t.Id == tid);
        GD.Print($"OWSRELOAD reload found={again != null} felled={again != null && again.Hp <= 0} visible={again?.Visible} collision={again?.SolidTrunk.CollisionLayer}");

        // (2) the same tree across a real floating-origin rebase
        Stand(lx - (float)WorldOrigin.X + 7000f, lz - (float)WorldOrigin.Z);
        await Settle();
        int reb = Game.RebaseCount;
        // A teleport can trigger more than one rebase, and each one moves the player's LOCAL
        // coordinates. The target's local position is therefore recomputed here, after the outward
        // trip has settled, and recomputed again if the origin moves while settling. That stale
        // conversion is what made the b73 and b74 runs report no tree at the return point.
        for (int attempt = 0; attempt < 4; attempt++)
        {
            double ox0 = WorldOrigin.X, oz0 = WorldOrigin.Z;
            float tx = lx - (float)WorldOrigin.X, tz = lz - (float)WorldOrigin.Z;
            Stand(tx + 1.1f, tz + 0.8f);
            p.Cam.LookAt(new Vector3(tx, TerrainNoise.HeightAtFar(tx, tz) + 1.6f, tz));
            await Settle();
            float plx = Game.PlayerNode.X + (float)WorldOrigin.X, plz = Game.PlayerNode.Z + (float)WorldOrigin.Z;
            GD.Print($"OWSRELOAD rebaseAttempt attempt={attempt} originMoved={(ox0 != WorldOrigin.X || oz0 != WorldOrigin.Z)} " +
                     $"playerLogical=({plx:F0},{plz:F0}) target=({lx:F0},{lz:F0}) origin=({WorldOrigin.X:F0},{WorldOrigin.Z:F0})");
            if (ox0 == WorldOrigin.X && oz0 == WorldOrigin.Z) break;
        }
        var st2 = Streamer;
        var here = new Vector2(Game.PlayerNode.X, Game.PlayerNode.Z);
        int streamedTrees = Game.World.Vegetation.Trees.Count(t => GodotObject.IsInstanceValid(t) && Streamed(t));
        GD.Print($"OWSRELOAD rebaseState settled={st2.Settled} coverage={st2.HasCompleteCoverage(here)} tiles={st2.LiveCount} streamedTrees={streamedTrees}");
        float cx = lx - (float)WorldOrigin.X, cz = lz - (float)WorldOrigin.Z;
        var again2 = Game.World.Vegetation.Trees.FirstOrDefault(t => GodotObject.IsInstanceValid(t) && t.Id == tid);
        int near = Game.World.Vegetation.Trees.Count(t => GodotObject.IsInstanceValid(t) && Streamed(t) && new Vector2(t.X - cx, t.Z - cz).LengthSquared() < 900f);
        GD.Print($"OWSRELOAD rebase rebases={reb} near={near} found={again2 != null} felled={again2 != null && again2.Hp <= 0} visible={again2?.Visible} origin=({WorldOrigin.X:F0},{WorldOrigin.Z:F0})");
        GD.Print("OWSRELOADDONE");
        GetTree().Quit();
    }
}
