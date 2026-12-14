using Godot;
using System.Threading.Tasks;

namespace OpenWorldSeries;

/// <summary>b135: cooking at the campfire - stew from meat and a mushroom, meat cooked over time,
/// and what the fire itself does.</summary>
public partial class CookProbe : Node
{
    public Main Game;
    int errors, passes;
    async Task F() => await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    void Check(bool pass, string fact) { if (pass) passes++; else errors++; GD.Print($"OWSCOOK {(pass ? "PASS" : "FAIL")} {fact}"); }
    static bool Has(string a) => System.Array.IndexOf(OS.GetCmdlineUserArgs(), a) >= 0;

    async Task Shot(string name)
    {
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        using var img = GetViewport().GetTexture().GetImage();
        img.SavePng($"/downloads/b135-{name}.png");
        GD.Print($"OWSCOOK SHOT {name}");
    }

    public override async void _Ready()
    {
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        Game.SetState(GameState.Game); Game.DropSpawnCover();
        var p = Game.PlayerNode; p.SetProcess(false);
        var st = Game.Streamer;
        for (int i = 0; i < 220; i++) { await F(); if (i > 40 && st.Settled && st.HasCompleteCoverage(new(p.Position.X, p.Position.Z))) break; }
        Game.DropSpawnCover();
        for (int i = 0; i < 6; i++) await F();

        Game.Wood = 20; Game.Craft();
        for (int i = 0; i < 8; i++) await F();
        Check(Game.Campfire != null, "a campfire stands in front of the player");
        Check(Game.NearCampfire, "and he is close enough to use it");

        Game.Meats = 2; Game.Mushrooms = 1; Game.Stews = 0;
        bool stew = Game.CookStew();
        Check(stew && Game.Stews == 1 && Game.Meats == 1 && Game.Mushrooms == 0,
              $"stew takes one meat and one mushroom: stews={Game.Stews} meat={Game.Meats} mushrooms={Game.Mushrooms}");

        Game.Meats = 1; Game.CookedMeats = 0;
        bool started = Game.CookMeat();
        Check(started && Game.Cooking, "cooking starts and is not instant");
        Check(Game.Meats == 1 && Game.CookedMeats == 0, "the raw meat is still there while it cooks");
        double t0 = Time.GetTicksMsec() / 1000.0;
        for (int i = 0; i < 400 && Game.Cooking; i++) await F();
        double took = Time.GetTicksMsec() / 1000.0 - t0;
        Check(!Game.Cooking, $"cooking finished after {took:F1} s");
        Check(Game.CookedMeats == 1 && Game.Meats == 0, $"one raw meat became one cooked meat: cooked={Game.CookedMeats} raw={Game.Meats}");
        Check(Game.ItemCount("cookedmeat") == 1 && Main.IsItemId("cookedmeat"), "cooked meat is an item the bag knows");

        Game.Health = 40f; Game.Meats = 1; Game.EatMeat();
        float rawHeal = Game.Health - 40f;
        Game.Health = 40f; Game.CookedMeats = 1; Game.EatCooked();
        float cookedHeal = Game.Health - 40f;
        GD.Print($"OWSCOOK INFO raw={rawHeal:F0} cooked={cookedHeal:F0} stew={Main.StewHeal:F0}");
        Check(cookedHeal > rawHeal, $"cooked meat heals {cookedHeal:F0} against raw meat's {rawHeal:F0}");

        Check(Game.CollectSave().fire != null, "the fire is written into the save, so it is still there after a reload");
        Check(Game.CampfireArtHasNoFuel(), "the fire has no fuel of any kind, so it burns until the world is closed");

        if (Has("--owsshot"))
        {
            Game.Meats = 2; Game.Mushrooms = 1; Game.CookedMeats = 1;
            var c = Game.Campfire.Position;
            var stand = new Vector3(c.X + 1.6f, 0f, c.Z + 2.4f);
            p.Position = new Vector3(stand.X, Gen10Terrain.Height(stand.X, stand.Z) + WorldSettings.EyeHeight, stand.Z);
            for (int i = 0; i < 6; i++) await F();
            p.Cam.LookAt(c + Vector3.Up * 0.7f);
            for (int i = 0; i < 6; i++) await F();
            Game.CookMeat();
            for (int i = 0; i < 6; i++) await F();
            await Shot("cook-fire");
            for (int i = 0; i < 120 && Game.Cooking; i++) await F();
            for (int i = 0; i < 4; i++) await F();
            await Shot("cook-done");
            Game.CookedMeats = 2; Game.HotbarItems[0] = "cookedmeat"; Game.Meats = 1; Game.HotbarItems[1] = "meat";
            Game.RefreshHud();
            Game.Ui.BackpackRoot.Open();
            for (int i = 0; i < 10; i++) await F();
            await Shot("cook-bag");
        }

        GD.Print($"OWSCOOK SUMMARY passes={passes} errors={errors}");
        GetTree().Quit(errors == 0 ? 0 : 1);
    }
}
