using Godot;
using System.Collections.Generic;
using System.Linq;
namespace OpenWorldSeries;
/// <summary>b68 evidence: generator 7 floating origin. Streamed content must be identical in LOGICAL
/// coordinates across an origin shift, and the player must keep moving far past the old 119.7 km cap.</summary>
public partial class RebaseProbe : Node
{
    public Main Game;

    async System.Threading.Tasks.Task Settle()
    {
        var st = Game.World.Chunks.MainChunk.GetNode<FarTerrainStreamer>("TerrainFar");
        for (int i = 0; i < 900; i++)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            if (st.Settled && st.HasCompleteCoverage(new Vector2(Game.PlayerNode.X, Game.PlayerNode.Z))) break;
        }
    }
    void Shot(string n) => Game.GetViewport().GetTexture().GetImage().SavePng("/downloads/b68-" + n + ".png");
    /// <summary>Wait for the spawn cover to clear and a few frames to render before capturing.</summary>
    async System.Threading.Tasks.Task ShotReady(string n)
    {
        for (int i = 0; i < 40; i++)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (!Game.WaitingForSpawnTerrain) break;
        }
        for (int i = 0; i < 6; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Shot(n);
    }

    List<string> TreeSig()
    {
        var l = new List<string>();
        foreach (var t in Game.World.Vegetation.Trees)
        {
            if (!GodotObject.IsInstanceValid(t)) continue;
            l.Add($"{t.Id}@{t.Position.X + (float)WorldOrigin.X:F0},{t.Position.Z + (float)WorldOrigin.Z:F0}");
        }
        l.Sort(); return l;
    }
    List<string> PickSig()
    {
        var l = new List<string>();
        if (Game.Pickups == null) return l;
        foreach (var it in Game.Pickups.Nearby()) l.Add($"{it.Id}@{it.LPos.X:F0},{it.LPos.Z:F0}");
        l.Sort(); return l;
    }

    public override async void _Ready()
    {
        var args = OS.GetCmdlineUserArgs();
        if (System.Array.IndexOf(args, "--owsrbsave") >= 0) { await PhaseSave(); return; }
        if (System.Array.IndexOf(args, "--owsrbload") >= 0) { await PhaseLoad(); return; }
        await PhaseFull();
    }

    /// <summary>Phase A: chop a streamed tree and place a floor piece at a moved origin, then save.</summary>
    async System.Threading.Tasks.Task PhaseSave()
    {
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        Game.SetState(GameState.Game);
        var p = Game.PlayerNode; p.SetProcess(false); Game.World.Vegetation.SwayEnabled = false;
        await Settle();
        p.Position = new Vector3(4000f, TerrainNoise.HeightAtFar(4000f, 0f) + WorldSettings.EyeHeight, 0f);
        await Settle();
        Game.Rebase(4200, 0);
        await Settle();
        ResourceGenerator target = null; float best = 1e9f;
        foreach (var t in Game.World.Vegetation.Trees)
        {
            if (!GodotObject.IsInstanceValid(t)) continue;
            float d = t.Position.DistanceTo(p.Position);
            if (d < best) { best = d; target = t; }
        }
        if (target != null) { target.Hp = 0; target.Visible = false; }
        int ix = Mathf.FloorToInt(p.Position.X / BuildSystem.Cell), iz = Mathf.FloorToInt(p.Position.Z / BuildSystem.Cell);
        string placed = Game.Build.TryPlace(BuildSystem.Floor, ix, iz, 0, 0);
        bool ok = Game.SaveGame();
        GD.Print($"OWSRBSAVE ok={ok} treeId={target?.Id} treeDist={best:F1} piece={(placed ?? "placed")} cell=({ix},{iz}) origin=({WorldOrigin.X:F0},{WorldOrigin.Z:F0}) local=({p.Position.X:F0},{p.Position.Z:F0}) logical=({p.Position.X + (float)WorldOrigin.X:F0},{p.Position.Z + (float)WorldOrigin.Z:F0})");
        GD.Print("OWSRBDONE");
        GetTree().Quit();
    }

    /// <summary>Phase B: fresh run that loaded that save. Origin, player, chopped id and the house must all be back.</summary>
    async System.Threading.Tasks.Task PhaseLoad()
    {
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        Game.SetState(GameState.Game);
        var p = Game.PlayerNode; p.SetProcess(false); Game.World.Vegetation.SwayEnabled = false;
        await Settle();
        var d = WorldSaveManager.Load(Game.CurrentSavePath);
        int chopped = d?.chopped != null && d.chopped.Count > 0 ? d.chopped[0] : -1;
        bool hidden = false, found = false;
        foreach (var t in Game.World.Vegetation.Trees)
            if (GodotObject.IsInstanceValid(t) && t.Id == chopped) { found = true; hidden = !t.Visible || t.Hp <= 0; }
        GD.Print($"OWSRBLOAD origin=({WorldOrigin.X:F0},{WorldOrigin.Z:F0}) savedOrigin=({d?.originX},{d?.originZ}) local=({p.Position.X:F0},{p.Position.Z:F0}) logical=({p.Position.X + (float)WorldOrigin.X:F0},{p.Position.Z + (float)WorldOrigin.Z:F0})");
        GD.Print($"OWSRBLOAD choppedId={chopped} choppedCount={d?.chopped?.Count} streamed={found} stillFelled={hidden} pieces={Game.Build.Count} structures={d?.structures?.Count ?? 0}");
        Shot("gen7-reload");
        GD.Print("OWSRBDONE");
        GetTree().Quit();
    }

    /// <summary>Full run: invariance across a shift, then the automatic trigger out past 119.7 km, then the save.</summary>
    async System.Threading.Tasks.Task PhaseFull()
    {
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        Game.SetState(GameState.Game);
        var p = Game.PlayerNode; p.SetProcess(false); Game.World.Vegetation.SwayEnabled = false;
        GD.Print($"OWSRB cap gen6PlayLimit={WorldSettings.Gen6PlayLimit:F0} generator={WorldSeedManager.GeneratorVersion}");

        await Settle(); await ShotReady("gen7-spawn");
        GD.Print($"OWSRB spawn local=({p.Position.X:F0},{p.Position.Z:F0}) origin=({WorldOrigin.X:F0},{WorldOrigin.Z:F0})");

        p.Position = new Vector3(4000f, TerrainNoise.HeightAtFar(4000f, 0f) + WorldSettings.EyeHeight, 0f);
        await Settle(); await ShotReady("gen7-before-rebase");
        var t0 = TreeSig(); var k0 = PickSig();
        GD.Print($"OWSRB before trees={t0.Count} picks={k0.Count} origin=({WorldOrigin.X:F0},{WorldOrigin.Z:F0}) local=({p.Position.X:F0},{p.Position.Z:F0})");
        Game.Rebase(4200, 0);
        await Settle(); await ShotReady("gen7-after-rebase");
        var t1 = TreeSig(); var k1 = PickSig();
        GD.Print($"OWSRB after trees={t1.Count} picks={k1.Count} origin=({WorldOrigin.X:F0},{WorldOrigin.Z:F0}) local=({p.Position.X:F0},{p.Position.Z:F0})");
        GD.Print($"OWSRB invariance treesIdentical={t0.SequenceEqual(t1)} picksIdentical={k0.SequenceEqual(k1)} rebaseCount={Game.RebaseCount}");

        int guard = 0;
        while (p.Position.X + (float)WorldOrigin.X < 130000f && guard++ < 400)
        {
            p.Position = new Vector3(5000f, TerrainNoise.HeightAtFar(5000f, 0f) + WorldSettings.EyeHeight, 0f);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
        await Settle();
        // find land near the far point so the shot is not open ocean
        float bx = p.Position.X, bz = p.Position.Z, bh = -1e9f;
        for (int k = 0; k < 5000; k++)
        {
            float dx = (k % 71 - 35) * 90f, dz = (k / 71 - 35) * 90f;
            float hh = TerrainNoise.HeightAtFar(p.Position.X + dx, p.Position.Z + dz);
            if (hh > 6f && hh < 90f) { bx = p.Position.X + dx; bz = p.Position.Z + dz; bh = hh; break; }
        }
        if (bh > 0) { p.Position = new Vector3(bx, bh + WorldSettings.EyeHeight, bz); await Settle(); }
        await ShotReady("gen7-far");
        p.Position = new Vector3(p.Position.X, p.Position.Y + 45f, p.Position.Z); p.Pitch = -.12f; p.Cam.Rotation = new Vector3(p.Pitch, p.Yaw, 0);
        await ShotReady("gen7-far-overview");
        var st = Game.World.Chunks.MainChunk.GetNode<FarTerrainStreamer>("TerrainFar");
        bool cov = st.HasCompleteCoverage(new Vector2(p.Position.X, p.Position.Z));
        GD.Print($"OWSRB far logical=({p.Position.X + (float)WorldOrigin.X:F0},{p.Position.Z + (float)WorldOrigin.Z:F0}) origin=({WorldOrigin.X:F0},{WorldOrigin.Z:F0}) local=({p.Position.X:F0},{p.Position.Z:F0}) coverage={cov} groundH={TerrainNoise.HeightAtFar(p.Position.X, p.Position.Z):F1} playerY={p.Position.Y:F1} rebaseCount={Game.RebaseCount}");

        float x0 = p.Position.X;
        for (int i = 0; i < 25; i++)
        {
            p.Position = new Vector3(p.Position.X + 1f, TerrainNoise.HeightAtFar(p.Position.X + 1f, p.Position.Z) + WorldSettings.EyeHeight, p.Position.Z);
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        }
        GD.Print($"OWSRB walk step={p.Position.X - x0:F1} logicalX={p.Position.X + (float)WorldOrigin.X:F0} grounded={p.Grounded}");

        var d = Game.CollectSave();
        bool ok = WorldSaveManager.Save(d, "user://b68probe.json");
        var back = WorldSaveManager.Load("user://b68probe.json");
        GD.Print($"OWSRB save ok={ok} origin=({back?.originX},{back?.originZ}) x={back?.x:F1} z={back?.z:F1} chopped={back?.chopped.Count} structures={(back?.structures?.Count ?? 0)}");
        GD.Print("OWSRBDONE");
        GetTree().Quit();
    }
}
