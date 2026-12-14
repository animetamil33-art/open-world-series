using Godot;
using System.Threading.Tasks;

namespace OpenWorldSeries;

/// <summary>b134: how long a full hunger bar lasts, how fast health drains when it is empty, and that
/// creative has no hunger at all. The durations come from the same TickHunger the game runs.</summary>
public partial class HungerProbe : Node
{
    public Main Game;
    int errors, passes;
    async Task F() => await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    void Check(bool pass, string fact) { if (pass) passes++; else errors++; GD.Print($"OWSHUNGER {(pass ? "PASS" : "FAIL")} {fact}"); }
    static bool Has(string a) => System.Array.IndexOf(OS.GetCmdlineUserArgs(), a) >= 0;

    float DrainSeconds(bool moving, float actionRate)
    {
        Game.Hunger = Main.MaxHunger;
        int s = 0;
        while (Game.Hunger > 0f && s < 100000) { Game.TickHunger(1f, moving, actionRate); s++; }
        return s;
    }

    async Task Shot(string name)
    {
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        using var img = GetViewport().GetTexture().GetImage();
        img.SavePng($"/downloads/b134-{name}.png");
        GD.Print($"OWSHUNGER SHOT {name}");
    }

    public override async void _Ready()
    {
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        Game.SetState(GameState.Game); Game.DropSpawnCover();
        var p = Game.PlayerNode; p.SetProcess(false);
        var st = Game.Streamer;
        for (int i = 0; i < 220; i++) { await F(); if (i > 40 && st.Settled && st.HasCompleteCoverage(new(p.Position.X, p.Position.Z))) break; }
        Game.DropSpawnCover();
        for (int i = 0; i < 8; i++) await F();

        float idle = DrainSeconds(false, 0f);
        float walk = DrainSeconds(true, 0f);
        float chop = DrainSeconds(true, Main.HungerChop);
        float hunt = DrainSeconds(false, Main.HungerHunt);
        GD.Print($"OWSHUNGER INFO idle={idle:F0}s walking={walk:F0}s chopping={chop:F0}s hunting={hunt:F0}s");
        Check(walk >= 600f, $"a full bar lasts {walk / 60f:F0} minutes of walking");
        Check(idle > walk, $"standing still drains slower: {idle / 60f:F0} minutes");
        Check(chop < walk, $"chopping drains faster: {chop / 60f:F0} minutes of it");
        Check(hunt < chop, $"hunting drains faster still: {hunt / 60f:F0} minutes of it");

        Game.Hunger = 0f; Game.Health = WorldRules.MaxHealth;
        int s = 0;
        while (Game.Health > WorldRules.HurtFloor + 0.01f && s < 100000) { Game.TickHunger(1f, false); s++; }
        GD.Print($"OWSHUNGER INFO starve={s:F0}s from {WorldRules.MaxHealth} to {Game.Health:F1}");
        Check(s >= 180f, $"health takes {s / 60f:F1} minutes to fall from full to the floor when the bar is empty");
        float floorHealth = Game.Health;
        for (int i = 0; i < 600; i++) Game.TickHunger(1f, false);
        Check(Mathf.Abs(Game.Health - floorHealth) < 0.01f, $"and it stops at the floor, no death: {Game.Health:F1}");

        Game.Hunger = 10f; Game.Apples = 1; Game.Health = 50f; Game.EatApple();
        float afterApple = Game.Hunger;
        Game.Hunger = 10f; Game.Meats = 1; Game.EatMeat();
        float afterMeat = Game.Hunger;
        Game.Hunger = 10f; Game.Stews = 1; Game.EatStew();
        float afterStew = Game.Hunger;
        GD.Print($"OWSHUNGER INFO food apple={afterApple - 10f:F0} meat={afterMeat - 10f:F0} stew={afterStew - 10f:F0}");
        Check(afterMeat > afterApple && afterStew > afterMeat, "meat fills more than an apple, stew more than meat");

        Game.Hunger = 12f;
        Game.CurrentWorld.mode = "creative";
        Game.TickHunger(5f, true);
        Check(Game.Hunger >= Main.MaxHunger - 0.01f, "creative holds the bar full no matter what");
        Game.Ui.SetHunger(Game.Hunger / Main.MaxHunger, Game.HasHunger);
        Check(!Game.Ui.Hunger.Visible, "and the bar is hidden in creative");
        Game.CurrentWorld.mode = "survival";
        Game.Ui.SetHunger(0.8f, Game.HasHunger && Game.State == GameState.Game);
        Check(Game.Ui.Hunger.Visible, "and shown in survival");

        if (Has("--owsshot"))
        {
            Game.Hunger = Main.MaxHunger; Game.Health = WorldRules.MaxHealth;
            for (int i = 0; i < 4; i++) await F();
            await Shot("hunger-full");
            Game.Hunger = 28f; Game.Health = 62f;
            for (int i = 0; i < 4; i++) await F();
            await Shot("hunger-low");
            Game.Hunger = 20f; Game.Meats = 3; Game.Health = 62f;
            Game.EatMeat();
            for (int i = 0; i < 4; i++) await F();
            await Shot("hunger-ate");
        }

        GD.Print($"OWSHUNGER SUMMARY passes={passes} errors={errors}");
        GetTree().Quit(errors == 0 ? 0 : 1);
    }
}
