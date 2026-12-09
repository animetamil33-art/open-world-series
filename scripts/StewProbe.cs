using Godot;

namespace OpenWorldSeries;

/// <summary>b77 evidence: two mushrooms cooked at the player's own campfire make a stew, the stew
/// heals a real meal's worth, it refuses at full health and keeps the stew, and the count survives
/// the save.</summary>
public partial class StewProbe : Node
{
    public Main Game;
    static readonly string ch = ",";
    void Shot(string n) { using var im = Game.GetViewport().GetTexture().GetImage(); im.SavePng("/downloads/b77-" + n + ".png"); }

    /// <summary>The action button has a 0.42 s swing lock, so a press must clear it before the next.</summary>
    async System.Threading.Tasks.Task Press()
    {
        await ToSignal(GetTree().CreateTimer(0.7), SceneTreeTimer.SignalName.Timeout);
        Game.Chop();
        await ToSignal(GetTree().CreateTimer(0.7), SceneTreeTimer.SignalName.Timeout);
        await Frames(4);
    }

    async System.Threading.Tasks.Task Frames(int n)
    {
        for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    public override async void _Ready()
    {
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        WorldSeedManager.SetWorld(7, 9);
        Game.SetState(GameState.Game);
        var p = Game.PlayerNode; p.SetProcess(false);
        float sx = 2600f, sz = 1900f;
        p.Position = new Vector3(sx, TerrainNoise.HeightAtFar(sx, sz) + WorldSettings.EyeHeight, sz);
        for (int i = 0; i < 80; i++) { await Frames(1); if (!Game.WaitingForSpawnTerrain) break; }
        await Frames(10);

        Game.Wood = 20; Game.Mushrooms = 3; Game.Health = 40;
        Game.CraftPacked(); Game.PlacePacked();   // craft then place the campfire 3 m ahead
        await Frames(10);
        GD.Print($"OWSTEW campfire={Game.Campfire != null} near={Game.NearCampfire} button=\"{Game.Ui.ChopBtn.Text}\" mushrooms={Game.Mushrooms} stews={Game.Stews} health={Game.Health:F0}");
        if (Game.Campfire != null) { var cp = Game.Campfire.Position; p.Position = new Vector3(cp.X - 2.6f, TerrainNoise.HeightAtFar(cp.X - 2.6f, cp.Z - 2.2f) + WorldSettings.EyeHeight, cp.Z - 2.2f); p.Cam.LookAt(new Vector3(cp.X, cp.Y + 0.55f, cp.Z)); }
        await Frames(10);
        Shot("campfire-before");

        await Press();
        bool cooked = Game.Stews == 1 && Game.Mushrooms == 1;
        GD.Print($"OWSTEW cook stews={Game.Stews} mushrooms={Game.Mushrooms} ok={cooked}");

        int slot = -1;
        for (int i = 0; i < 9; i++) if (Game.HotbarItems[i] == "stew") slot = i;
        if (slot >= 0) { Game.SelectedSlot = slot; Game.RefreshHud(); }
        await Frames(6);
        float before = Game.Health;
        await Press();
        GD.Print($"OWSTEW eat slot={slot} before={before:F0} after={Game.Health:F0} stews={Game.Stews} button=\"{Game.Ui.ChopBtn.Text}\"");

        // full health: the stew must be kept
        Game.Mushrooms = 2; Game.Chop();      // cook another
        await Frames(10);
        Game.Health = WorldRules.MaxHealth;
        int stewsBefore = Game.Stews;
        for (int i = 0; i < 9; i++) if (Game.HotbarItems[i] == "stew") { Game.SelectedSlot = i; break; }
        await Press();
        GD.Print($"OWSTEW fullhealth before={stewsBefore} after={Game.Stews} health={Game.Health:F0}");

        var d = Game.CollectSave();
        GD.Print($"OWSTEW save stews={d.stews} mushrooms={d.mushrooms} hotbar={string.Join(ch, Game.HotbarItems)}");
        GD.Print(cooked && slot >= 0 && Game.Stews == stewsBefore ? "OWSTEW PASS" : "OWSTEW FAIL");
        Shot("campfire-after");
        GD.Print("OWSTEWDONE");
        GetTree().Quit();
    }
}
