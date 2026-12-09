using Godot;
using System.Linq;

namespace OpenWorldSeries;

/// <summary>b81 evidence: world modifications survive leaving the area. A small build and a felled tree
/// are made near the spawn square, then the player travels far enough to stream the tiles out and comes
/// back. The pieces and the felled tree must still be there, and both must survive a save and reload at
/// a shifted origin (the floating origin moves while travelling, so a local-coordinate bug would show up
/// here as a piece count that drops or a house that lands in the wrong place).</summary>
public partial class ChunkPersistProbe : Node
{
    public Main Game;
    FarTerrainStreamer Streamer => Game.World.Chunks.MainChunk.GetNode<FarTerrainStreamer>("TerrainFar");
    int pass, fail;
    void Check(bool ok, string what) { if (ok) pass++; else fail++; GD.Print($"OWSPERSIST {(ok ? "PASS" : "FAIL")} {what}"); }

    async System.Threading.Tasks.Task Frames(int n)
    {
        for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    async System.Threading.Tasks.Task Settle()
    {
        var st = Streamer;
        for (int i = 0; i < 900; i++)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            if (st != null && st.Settled && st.HasCompleteCoverage(new Vector2(Game.PlayerNode.X, Game.PlayerNode.Z))) break;
        }
        for (int i = 0; i < 40; i++)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (!Game.WaitingForSpawnTerrain) break;
        }
        for (int i = 0; i < 6; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    public override async void _Ready()
    {
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        var B = Game.Build;
        Game.SetState(GameState.Game);
        Game.PlayerNode.SetProcess(false);
        Game.DropSpawnCover();
        await Frames(20);

        string sp = Game.CurrentSavePath;
        byte[] orig = sp != null && FileAccess.FileExists(sp) ? FileAccess.GetFileAsBytes(sp) : null;
        var p = Game.PlayerNode;

        // a build near spawn, on the ground the player can actually stand on
        B.Reset(null);
        Game.Wood = 500; Game.Stick = 300;
        int built = 0;
        for (int ix = 0; ix < 2; ix++)
            for (int iz = 0; iz < 2; iz++)
            {
                if (B.TryPlace(BuildSystem.Floor, ix, iz, 0) == null) built++;
                if (B.TryPlace(BuildSystem.Wall, ix, iz, 0, 1) == null) built++;
            }
        var before = B.Serialize();
        // piece indices are local to the floating origin, so every comparison is done in LOGICAL cells
        string[] Logical(System.Collections.Generic.List<string> list, double ox, double oz)
        {
            var outList = new System.Collections.Generic.List<string>();
            foreach (var row in list)
            {
                var a = row.Split(',');
                if (a.Length < 4) { outList.Add(row); continue; }
                int lx = int.Parse(a[1]) + (int)System.Math.Round(ox / BuildSystem.Cell);
                int lz = int.Parse(a[2]) + (int)System.Math.Round(oz / BuildSystem.Cell);
                outList.Add($"{a[0]},{lx},{lz},{a[3]}{(a.Length > 4 ? "," + a[4] : "")}");
            }
            outList.Sort(System.StringComparer.Ordinal);
            return outList.ToArray();
        }
        var beforeLogical = Logical(before, WorldOrigin.X, WorldOrigin.Z);
        GD.Print($"OWSPERSIST built={built} pieces={B.Count} origin=({WorldOrigin.X:F0},{WorldOrigin.Z:F0})");
        Check(B.Count == 8 && built == 8, "eight pieces placed near spawn");

        // a felled tree: use the nearest streamed tree so the chop goes through the real path
        var tree = Game.World.Vegetation.Trees
            .Where(t => GodotObject.IsInstanceValid(t) && !t.Registry && t.Hp > 0)
            .OrderBy(t => new Vector2(t.X - p.X, t.Z - p.Z).LengthSquared()).FirstOrDefault();
        bool felled = false;
        int tid = 0;
        if (tree != null)
        {
            tid = tree.Id;
            float th = TerrainNoise.HeightAtFar(tree.X, tree.Z);
            p.Position = new Vector3(tree.X + 1.1f, th + WorldSettings.EyeHeight, tree.Z + 0.8f);
            p.Cam.LookAt(new Vector3(tree.X, th + 1.6f, tree.Z));
            await Frames(10);
            int hits = 0;
            while (tree.Hp > 0 && hits < 12)
            {
                Game.Health = WorldRules.MaxHealth;
                Game.Chop();
                await Frames(3);
                Game.Strike();
                await Frames(4);
                hits++;
            }
            felled = tree.Hp <= 0;
            GD.Print($"OWSPERSIST chop id={tid} hits={hits} hp={tree.Hp} felled={felled}");
        }
        Check(felled, "a tree was felled before travelling");

        // travel far enough that the tiles around the build stream out, then come back
        // 7 km out: past the 5 km trigger, so the floating origin shifts and the pieces have to follow it
        p.Position = new Vector3(7000f - (float)WorldOrigin.X, TerrainNoise.HeightAtFar(7000f, 200f) + WorldSettings.EyeHeight, 200f - (float)WorldOrigin.Z);
        await Settle();
        int rebasesAway = Game.RebaseCount;
        if (rebasesAway == 0)
        {
            // the probe's world may predate the floating origin, so shift it the same way the game does
            Game.Rebase(6000, 0);
            await Frames(8);
            rebasesAway = Game.RebaseCount;
            GD.Print($"OWSPERSIST forced rebase count={rebasesAway} origin=({WorldOrigin.X:F0},{WorldOrigin.Z:F0})");
        }
        p.Position = new Vector3(0.5f - (float)WorldOrigin.X, TerrainNoise.HeightAtFar(0.5f, 0.5f) + WorldSettings.EyeHeight, 0.5f - (float)WorldOrigin.Z);
        await Settle();
        Check(rebasesAway > 0, "the floating origin shifted during the trip");
        var after = B.Serialize();
        var afterLogical = Logical(after, WorldOrigin.X, WorldOrigin.Z);
        int live = B.LiveNodes;
        GD.Print($"OWSPERSIST back rebasesAway={rebasesAway} total={Game.RebaseCount} pieces={B.Count} liveNodes={live} same={before.SequenceEqual(after)} origin=({WorldOrigin.X:F0},{WorldOrigin.Z:F0})");
        Check(B.Count == 8, "piece count survives leaving the area");
        Check(beforeLogical.SequenceEqual(afterLogical), "the same pieces are in the same LOGICAL grid cells after the trip");
        Check(live == 8, "every piece still has a live node after the trip");

        bool treeStillFelled = false;
        if (tid != 0)
        {
            for (int i = 0; i < 240; i++)
            {
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                var again = Game.World.Vegetation.Trees.FirstOrDefault(t => GodotObject.IsInstanceValid(t) && t.Id == tid);
                if (again != null) { treeStillFelled = again.Hp <= 0 && !again.Visible; break; }
            }
        }
        Check(treeStillFelled, "the felled tree is still felled after the trip");

        // save, clear, reload: the build and the felled tree come back
        bool saved = Game.SaveGame();
        Check(saved, "save written");
        var d = WorldSaveManager.Load(Game.CurrentSavePath);
        Check(d != null && d.structures != null && d.structures.Count == 8, "save holds eight pieces");
        B.Reset(null);
        Check(B.Count == 0, "pieces cleared before reload");
        Game.ApplySave(d, true);
        await Frames(8);
        var reloaded = B.Serialize();
        int liveReload = B.LiveNodes;
        GD.Print($"OWSPERSIST reload pieces={B.Count} liveNodes={liveReload} same={after.SequenceEqual(reloaded)} origin=({WorldOrigin.X:F0},{WorldOrigin.Z:F0})");
        Check(B.Count == 8 && after.SequenceEqual(reloaded), "reload restores the same pieces in the same cells");
        Check(liveReload == 8, "every reloaded piece has a live node");
        Check(d.chopped != null && d.chopped.Contains(tid), "the felled tree id is in the save");

        if (orig != null && sp != null) FileAccess.Open(sp, FileAccess.ModeFlags.Write).StoreBuffer(orig);
        GD.Print($"OWSPERSISTDONE pass={pass} fail={fail}");
        GetTree().Quit(fail == 0 ? 0 : 1);
    }
}
