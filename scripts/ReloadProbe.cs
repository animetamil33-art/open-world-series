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
        float cx = lx - (float)WorldOrigin.X, cz = lz - (float)WorldOrigin.Z;
        Stand(cx + 1.1f, cz + 0.8f);
        await Settle();
        // Coverage is the thing to distinguish here: no streamed trees at the return point means
        // either the chunk never rebuilt (probe timing) or the tree is genuinely gone (a real gap).
        for (int round = 0; round < 6; round++)
        {
            var st = Streamer;
            var here = new Vector2(Game.PlayerNode.X, Game.PlayerNode.Z);
            int streamedTrees = Game.World.Vegetation.Trees.Count(t => GodotObject.IsInstanceValid(t) && Streamed(t));
            GD.Print($"OWSRELOAD rebaseState round={round} settled={st.Settled} building={st.CoverageBuilding} " +
                     $"coverage={st.HasCompleteCoverage(here)} tiles={st.LiveCount} streamedTrees={streamedTrees} origin=({WorldOrigin.X:F0},{WorldOrigin.Z:F0})");
            if (st.HasCompleteCoverage(here) && streamedTrees > 0) break;
            for (int i = 0; i < 200; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        }
        var again2 = Game.World.Vegetation.Trees.FirstOrDefault(t => GodotObject.IsInstanceValid(t) && t.Id == tid);
        int near = Game.World.Vegetation.Trees.Count(t => GodotObject.IsInstanceValid(t) && Streamed(t) && new Vector2(t.X - cx, t.Z - cz).LengthSquared() < 900f);
        GD.Print($"OWSRELOAD rebase rebases={reb} near={near} found={again2 != null} felled={again2 != null && again2.Hp <= 0} visible={again2?.Visible} origin=({WorldOrigin.X:F0},{WorldOrigin.Z:F0})");
        GD.Print("OWSRELOADDONE");
        GetTree().Quit();
    }
}
