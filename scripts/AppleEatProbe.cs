using Godot;
using System.Linq;

namespace OpenWorldSeries;

/// <summary>b72 evidence: eating an apple restores health through the real action button path,
/// refuses when there is nothing to heal, and never eats the last apple for nothing.</summary>
public partial class AppleEatProbe : Node
{
    public Main Game;
    async System.Threading.Tasks.Task Wait() { for (int i = 0; i < 20; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
    /// <summary>Press the action button until the apple count actually drops (a press inside the swing
    /// lock is swallowed, exactly as it would be for a player).</summary>
    async System.Threading.Tasks.Task PressUntilEaten()
    {
        for (int i = 0; i < 4; i++)
        {
            int before = Game.Apples;
            Game.Chop();
            await Wait();
            if (Game.Apples != before) return;
        }
    }
    void Shot(string n) { using var im = Game.GetViewport().GetTexture().GetImage(); im.SavePng("/downloads/b72-" + n + ".png"); }

    public override async void _Ready()
    {
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        WorldSeedManager.SetWorld(7, 9);
        Game.SetState(GameState.Game);
        var p = Game.PlayerNode; p.SetProcess(false);
        for (int i = 0; i < 30; i++)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (!Game.WaitingForSpawnTerrain) break;
        }
        for (int i = 0; i < 6; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        GD.Print($"OWSEAT healthOn={Game.HasHealth} creative={Game.Creative} max={WorldRules.MaxHealth}");

        // no apples: the action does nothing
        Game.Apples = 0; Game.Health = 60f; Game.Ui.SetHealth(Game.Health / WorldRules.MaxHealth, Game.HasHealth);
        Game.Chop(); await Wait();
        GD.Print($"OWSEAT emptyBag apples={Game.Apples} health={Game.Health:F0} selected={Game.AppleSelected}");
        Shot("health-before");

        // three apples in the bag, apple selected
        Game.Apples = 3;
        for (int i = 0; i < 9; i++) if (Game.HotbarItems[i] == "apple") Game.HotbarItems[i] = "";
        Game.HotbarItems[0] = "apple"; Game.SelectedSlot = 0;
        GD.Print($"OWSEAT selected appleSelected={Game.AppleSelected} button={Game.Ui.ChopBtn.Text}");

        float h0 = Game.Health;
        await PressUntilEaten();
        GD.Print($"OWSEAT eat1 before={h0:F0} after={Game.Health:F0} delta={Game.Health - h0:F0} apples={Game.Apples}");
        await PressUntilEaten();
        GD.Print($"OWSEAT eat2 health={Game.Health:F0} apples={Game.Apples}");
        await PressUntilEaten();
        GD.Print($"OWSEAT eat3 health={Game.Health:F0} apples={Game.Apples} atMax={Game.Health >= WorldRules.MaxHealth}");
        Shot("health-after");

        // at full health the apple must not be eaten
        int before = Game.Apples;
        Game.Chop(); await Wait();
        GD.Print($"OWSEAT fullRefuse applesBefore={before} applesAfter={Game.Apples} health={Game.Health:F0}");

        // eating the last apple while hurt works, then the bag is empty
        Game.Health = 40f; Game.Apples = 1; await PressUntilEaten();
        GD.Print($"OWSEAT lastApple health={Game.Health:F0} apples={Game.Apples} appleSelected={Game.AppleSelected}");
        GD.Print("OWSEATDONE");
        GetTree().Quit();
    }
}
