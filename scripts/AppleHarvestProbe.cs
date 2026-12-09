using Godot;
using System.Collections.Generic;
using System.Linq;

namespace OpenWorldSeries;

/// <summary>b71 evidence: apple harvest. Picks fruit through the same path the action button uses,
/// checks the bag, checks the fruit meshes disappear in a stable order, checks the picked state
/// survives an unload and rebuild, and checks one apple regrows on its timer.</summary>
public partial class AppleHarvestProbe : Node
{
    public Main Game;
    readonly List<SpawnRegistry.Hit> _hits = new();
    readonly List<(int id, float wx, float wz)> _spawns = new();
    FarTerrainStreamer Streamer => Game.World.Chunks.MainChunk.GetNode<FarTerrainStreamer>("TerrainFar");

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

    void Shot(string n)
    {
        using var im = Game.GetViewport().GetTexture().GetImage();
        im.SavePng("/downloads/b71-" + n + ".png");
    }

    static int Hidden(ResourceGenerator t) => t.Apples == null ? 0 : t.Apples.Count(a => a != null && GodotObject.IsInstanceValid(a) && !a.Visible);

    ResourceGenerator TreeAt(float x, float z) =>
        Game.World.Vegetation.Trees.Where(t => GodotObject.IsInstanceValid(t) && t.Id >= SpawnRegistry.IdBase)
            .OrderBy(t => new Vector2(t.X - x, t.Z - z).LengthSquared()).FirstOrDefault();

    public override async void _Ready()
    {
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        WorldSeedManager.SetWorld(7, 9);
        Game.SetState(GameState.Game);
        var p = Game.PlayerNode; p.SetProcess(false); Game.World.Vegetation.SwayEnabled = false;

        // find an orchard near spawn
        await Settle();
        int pci = Mathf.FloorToInt(p.Position.X / 42f), pcj = Mathf.FloorToInt(p.Position.Z / 42f);
        int bestN = 0, bi = pci, bj = pcj;
        for (int r = 1; r <= 24; r++)
            for (int k = 0; k < 32; k++)
            {
                float ang = k * Mathf.Tau / 32f;
                int ci = pci + Mathf.RoundToInt(Mathf.Cos(ang) * r), cj = pcj + Mathf.RoundToInt(Mathf.Sin(ang) * r);
                _hits.Clear(); SpawnRegistry.Fill(ci, cj, _hits);
                if (_hits.Count > bestN) { bestN = _hits.Count; bi = ci; bj = cj; }
            }
        _hits.Clear(); SpawnRegistry.Fill(bi, bj, _hits);
        var anchor = _hits.Count > 0 ? _hits[0] : default;
        float ax = anchor.X, az = anchor.Z;
        float ah = TerrainNoise.HeightAtFar(ax, az);
        p.Position = new Vector3(ax + 4.0f, ah + WorldSettings.EyeHeight, az + 3.0f);
        p.Cam.LookAt(new Vector3(ax, ah + 2.0f, az));
        await Settle();
        var tree = TreeAt(ax, az);
        if (tree == null) { GD.Print("OWSPICKFAIL no apple tree in reach of the orchard anchor"); GetTree().Quit(); return; }
        GD.Print($"OWSPICK tree id={tree.Id} total={tree.AppleTotal} left={tree.ApplesLeft} hidden={Hidden(tree)} inTrees={Game.World.Vegetation.Trees.Contains(tree)}");

        // render before
        for (int i = 0; i < 8; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Shot("harvest-before");

        // pick three through the real action
        int bag0 = Game.Apples;
        for (int i = 0; i < 3; i++) { Game.PickApple(tree); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
        GD.Print($"OWSPICK picked=3 bag={Game.Apples} (was {bag0}) left={tree.ApplesLeft} hidden={Hidden(tree)} regrowInMs={tree.RegrowAtMs - (long)Time.GetTicksMsec()}");
        Shot("harvest-after");

        // save payload carries the picked state
        var d = new WorldSaveManager.SaveData();
        Streamer.WriteResourceSave(d);
        int saved = d.applesPicked?.Count ?? 0;
        bool savedThis = d.applesPicked != null && d.applesPicked.ContainsKey(tree.Id.ToString());
        GD.Print($"OWSPICK save applesPicked={saved} thisTree={savedThis} bagSaved={d.apples}");

        // unload and rebuild: the same tree must come back with the same three apples gone
        var beforeHidden = tree.Apples.Select(a => a.Visible).ToArray();
        p.Position = new Vector3(ax + 7000f, TerrainNoise.HeightAtFar(ax + 7000f, az) + WorldSettings.EyeHeight, az);
        await Settle();
        p.Position = new Vector3(ax + 4.0f, TerrainNoise.HeightAtFar(ax, az) + WorldSettings.EyeHeight, az + 3.0f);
        p.Cam.LookAt(new Vector3(ax, TerrainNoise.HeightAtFar(ax, az) + 2.0f, az));
        await Settle();
        var again = TreeAt(ax, az);
        bool sameId = again != null && again.Id == tree.Id;
        int hiddenAfter = again == null ? -1 : Hidden(again);
        bool samePattern = again != null && again.Apples != null && beforeHidden.Length == again.Apples.Count &&
                           beforeHidden.Select((v, i) => v == again.Apples[i].Visible).All(x => x);
        GD.Print($"OWSPICK reload sameId={sameId} hidden={hiddenAfter} pattern={samePattern} left={again?.ApplesLeft}");

        // one apple regrows when its timer is due
        if (again != null)
        {
            int leftBefore = again.ApplesLeft;
            again.RegrowAtMs = (long)Time.GetTicksMsec() - 1;
            for (int i = 0; i < 6; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            GD.Print($"OWSPICK regrow leftBefore={leftBefore} leftAfter={again.ApplesLeft} hidden={Hidden(again)} nextInMs={again.RegrowAtMs - (long)Time.GetTicksMsec()}");
            Shot("harvest-regrow");
        }
        GD.Print("OWSPICKDONE");
        GetTree().Quit();
    }
}
