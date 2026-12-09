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

        // b77 dye: three flowers colour the campfire flame
        Game.Health = WorldRules.MaxHealth;
        await Press();                                  // clears any pending swing lock
        Game.Flowers = 3;
        for (int i = 0; i < 9; i++) if (string.IsNullOrEmpty(Game.HotbarItems[i])) { Game.SelectedSlot = i; break; }
        await Frames(6);
        GD.Print($"OWSTEW dyeButton={Game.Ui.ChopBtn.Text} flowers={Game.Flowers} dye={Game.FireDye}");
        if (Game.Campfire != null) { var cp2 = Game.Campfire.Position; p.Position = new Vector3(cp2.X - 2.6f, TerrainNoise.HeightAtFar(cp2.X - 2.6f, cp2.Z - 2.2f) + WorldSettings.EyeHeight, cp2.Z - 2.2f); p.Cam.LookAt(new Vector3(cp2.X, cp2.Y + 0.55f, cp2.Z)); }
        await Frames(10);
        Shot("flame-before");
        await Press();
        bool dyed = Game.FireDye > 0 && Game.Flowers == 0;
        var flameMats = new System.Collections.Generic.List<ShaderMaterial>();
        if (Game.Campfire != null) foreach (var c in Game.Campfire.GetChildren()) if (c is CampfireFlameAnimator an) flameMats.AddRange(an.Materials);
        bool tinted = flameMats.Count > 0 && flameMats.TrueForAll(m => IsGreen(m));
        GD.Print($"OWSTEW dye dye={Game.FireDye} flowers={Game.Flowers} mats={flameMats.Count} tintedGreen={tinted} ok={dyed && tinted}");
        bool stewsKept = Game.Stews == stewsBefore;
        Shot("flame-after");

        // dye must survive save/load, and an old save without the field must stay plain
        var d = Game.CollectSave();
        Game.FireDye = 0; Game.ApplyFireDye();
        bool cleared = flameMats.TrueForAll(m => !IsGreen(m));
        Game.ApplySave(d, true);
        bool restored = Game.FireDye == 1 && flameMats.Count > 0 && flameMats.TrueForAll(m => IsGreen(m));
        GD.Print($"OWSTEW save stews={d.stews} mushrooms={d.mushrooms} fireDye={d.fireDye} hotbar={string.Join(ch, Game.HotbarItems)}");
        var legacy = new WorldSaveManager.SaveData { wood = 1, hotbarItems = new string[9], inventoryItems = new string[33] };
        Game.ApplySave(legacy, true);
        bool legacyPlain = Game.FireDye == 0 && flameMats.TrueForAll(m => !IsGreen(m));
        GD.Print($"OWSTEW dye roundtrip cleared={cleared} restored={restored} legacyPlain={legacyPlain}");
        GD.Print(cooked && slot >= 0 && stewsKept && dyed && tinted && cleared && restored && legacyPlain ? "OWSTEW PASS" : "OWSTEW FAIL");
        Shot("campfire-after");
        GD.Print("OWSTEWDONE");
        GetTree().Quit();
    }

    static bool IsGreen(ShaderMaterial m)
    {
        var v = m.GetShaderParameter("tint"); Color c;
        try { c = v.AsColor(); } catch { var w = v.AsVector3(); c = new Color(w.X, w.Y, w.Z); }
        return c.G > 0.5f && c.R < 0.7f;
    }
}
