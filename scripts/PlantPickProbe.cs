using Godot;
using System.Collections.Generic;
using System.Linq;

namespace OpenWorldSeries;

/// <summary>b75 evidence: a flower and a mushroom can be collected into the bag by pointing at one
/// and pressing the action button, the plant disappears, the pick is written to the save, and the
/// plant stays collected after its chunk unloads and rebuilds.</summary>
public partial class PlantPickProbe : Node
{
    public Main Game;
    readonly List<(int kind, float lx, float lz, float wx, float wz)> _plants = new();
    readonly List<(int kind, int id, bool visible, float wx, float wz)> _state = new();
    readonly List<int> _picked = new();
    FarTerrainStreamer Streamer => Game.World.Chunks.MainChunk.GetNode<FarTerrainStreamer>("TerrainFar");
    void Shot(string n) { using var im = Game.GetViewport().GetTexture().GetImage(); im.SavePng("/downloads/b75-" + n + ".png"); }

    async System.Threading.Tasks.Task Settle()
    {
        var st = Streamer;
        for (int i = 0; i < 600; i++)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            if (st.Settled && st.HasCompleteCoverage(new Vector2(Game.PlayerNode.X, Game.PlayerNode.Z))) break;
        }
        for (int i = 0; i < 30; i++)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (!Game.WaitingForSpawnTerrain) break;
        }
        for (int i = 0; i < 6; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    async System.Threading.Tasks.Task<bool> PickOne(SpawnKind kind, string tag)
    {
        var p = Game.PlayerNode;
        Streamer.RegistryPlants(_plants);
        var t = _plants.Where(a => a.kind == (int)kind)
            .OrderBy(a => new Vector2(a.wx - p.X, a.wz - p.Z).LengthSquared()).FirstOrDefault();
        if (t.kind != (int)kind) { GD.Print($"OWSPICKPLANT noplant {tag}"); return false; }
        float x = t.lx, z = t.lz, h = TerrainNoise.HeightAtFar(x, z);
        p.Position = new Vector3(x + 1.1f, h + WorldSettings.EyeHeight, z + 0.7f);
        p.Cam.LookAt(new Vector3(x, h + 0.22f, z));
        for (int i = 0; i < 10; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        var aim = Streamer.NearestPlant(p.Cam, Game.StrikeReach);
        int aimId = aim != null && aim.HasMeta("plantId") ? (int)aim.GetMeta("plantId") : 0;
        GD.Print($"OWSPICKPLANT aim {tag} found={aim != null} id={aimId} button=\"{Game.Ui.ChopBtn.Text}\"");
        Shot(tag + "-before");
        int before = kind == SpawnKind.Flower ? Game.Flowers : Game.Mushrooms;
        Game.Chop();
        for (int i = 0; i < 10; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        int after = kind == SpawnKind.Flower ? Game.Flowers : Game.Mushrooms;
        bool hidden = aim != null && GodotObject.IsInstanceValid(aim) && !aim.Visible;
        string item = kind == SpawnKind.Flower ? "flower" : "mushroom";
        bool slotted = Game.HotbarItems.Contains(item);
        if (aimId != 0) _picked.Add(aimId);
        GD.Print($"OWSPICKPLANT pick {tag} before={before} after={after} hidden={hidden} slotted={slotted}");
        Shot(tag + "-after");
        return after == before + 1 && hidden && slotted;
    }

    public override async void _Ready()
    {
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        WorldSeedManager.SetWorld(7, 9);
        Game.SetState(GameState.Game);
        var p = Game.PlayerNode; p.SetProcess(false); Game.World.Vegetation.SwayEnabled = false;
        float sx = -1491f, sz = -1491f;
        p.Position = new Vector3(sx, TerrainNoise.HeightAtFar(sx, sz) + WorldSettings.EyeHeight, sz);
        await Settle();

        bool flower = await PickOne(SpawnKind.Flower, "flower");
        bool mushroom = await PickOne(SpawnKind.Mushroom, "mushroom");

        var d = new WorldSaveManager.SaveData();
        Streamer.WriteResourceSave(d);
        int inSave = d.pickedPlants?.Count ?? 0;
        GD.Print($"OWSPICKPLANT save picked={inSave} flowers={Game.Flowers} mushrooms={Game.Mushrooms} ids={string.Join(",", _picked)}");

        // Unload the chunk and come back: the picked plants must stay picked, keyed by their id.
        p.Position = new Vector3(sx + 700f, TerrainNoise.HeightAtFar(sx + 700f, sz + 500f) + WorldSettings.EyeHeight, sz + 500f);
        await Settle();
        p.Position = new Vector3(sx, TerrainNoise.HeightAtFar(sx, sz) + WorldSettings.EyeHeight, sz);
        await Settle();
        Streamer.RegistryPlantState(_state);
        int stillThere = 0, stillVisible = 0;
        foreach (int id in _picked)
        {
            var hit = _state.FirstOrDefault(s => s.id == id);
            if (hit.id == id) { stillThere++; if (hit.visible) stillVisible++; }
        }
        GD.Print($"OWSPICKPLANT reload pickedIds={_picked.Count} presentAfterReload={stillThere} stillVisible={stillVisible} plants={_state.Count} flowers={Game.Flowers} mushrooms={Game.Mushrooms}");
        GD.Print(flower && mushroom && stillThere == _picked.Count && stillVisible == 0 ? "OWSPICKPLANT PASS" : "OWSPICKPLANT FAIL");
        GD.Print("OWSPICKPLANTDONE");
        GetTree().Quit();
    }
}
