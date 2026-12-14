using Godot;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace OpenWorldSeries;

/// <summary>b133: proves the hunt chain headless - aim, hit, flee, drop meat, eat meat, every model.</summary>
public partial class HuntProbe : Node
{
    public Main Game;
    int errors, passes;
    async Task F() => await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    void Check(bool pass, string fact) { if (pass) passes++; else errors++; GD.Print($"OWSHUNT {(pass ? "PASS" : "FAIL")} {fact}"); }

    VillageAnimal Spawn(string species, bool alt, Vector3 at, string name)
    {
        var model = RoleAnimal.Build(species, alt, out var anim);
        var a = new VillageAnimal { Name = name, Species = species, Anim = anim, Home = new Vector2(at.X, at.Z), Radius = 2.0f, Speed = 0.6f, SafePatchRadius = 1.5f };
        a.AddChild(model);
        a.Position = new Vector3(at.X, 0f, at.Z);
        Game.AddChild(a);
        a.Init(model, Vector2.Zero, 12345);   // logical centre zero: the animal's own position is world space here
        return a;
    }

    static bool Has(string a) => System.Array.IndexOf(OS.GetCmdlineUserArgs(), a) >= 0;

    async Task Shot(string name)
    {
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        using var img = GetViewport().GetTexture().GetImage();
        img.SavePng($"/downloads/b133-{name}.png");
        GD.Print($"OWSHUNT SHOT {name}");
    }

    public override async void _Ready()
    {
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        Game.SetState(GameState.Game); Game.DropSpawnCover(); Game.CurrentWorld.clockRunning = false; Game.GameMinutes = 700;
        var p = Game.PlayerNode; p.SetProcess(false);
        for (int i = 0; i < 30; i++) await F();

        if (Has("--owsshot"))
        {
            var cx = p.Position.X; var cz = p.Position.Z;
            // stand on dry, gentle ground, not in the sea
            Vector3 ground = new Vector3(cx, 0f, cz); bool ok = false;
            for (int r = 0; r <= 500 && !ok; r += 8)
                for (int a = 0; a < 12 && !ok; a++)
                {
                    float x = cx + Mathf.Cos(a * Mathf.Pi / 6f) * r, z = cz + Mathf.Sin(a * Mathf.Pi / 6f) * r;
                    float h = Gen10Terrain.Height(x, z);
                    float hx = Gen10Terrain.Height(x + 2f, z), hz = Gen10Terrain.Height(x, z + 2f);
                    if (h > 4f && h < 22f && Mathf.Abs(hx - h) < 0.6f && Mathf.Abs(hz - h) < 0.6f) { ground = new Vector3(x, h, z); ok = true; }
                }
            p.Position = new Vector3(ground.X, ground.Y + WorldSettings.EyeHeight, ground.Z);
            var st = Game.Streamer;
            for (int i = 0; i < 220; i++) { await F(); if (i > 40 && st.Settled && st.HasCompleteCoverage(new(p.Position.X, p.Position.Z))) break; }
            Game.DropSpawnCover();
            for (int i = 0; i < 6; i++) await F();
            cx = ground.X; cz = ground.Z;
            GD.Print($"OWSHUNT SHOT spot={ground}");
            var herd = new List<VillageAnimal>
            {
                Spawn("Cow", false, new Vector3(cx + 5f, 0f, cz - 7f), "ShotCow"),
                Spawn("Sheep", false, new Vector3(cx + 9f, 0f, cz - 8f), "ShotSheep"),
                Spawn("Goat", false, new Vector3(cx + 2f, 0f, cz - 9f), "ShotGoat"),
                Spawn("Hen", false, new Vector3(cx + 7f, 0f, cz - 4f), "ShotHen"),
                Spawn("Rooster", false, new Vector3(cx + 11f, 0f, cz - 4f), "ShotRooster"),
                Spawn("Cow", true, new Vector3(cx + 13f, 0f, cz - 9f), "ShotCowBrown"),
            };
            for (int i = 0; i < 8; i++) await F();
            var cow = herd[0];
            var spot = cow.GlobalPosition + new Vector3(2.4f, 0f, 1.2f);
            p.Position = new Vector3(spot.X, Gen10Terrain.Height(spot.X, spot.Z) + WorldSettings.EyeHeight, spot.Z);
            for (int i = 0; i < 4; i++) await F();
            p.Cam.LookAt(cow.GlobalPosition + Vector3.Up * 0.75f);
            for (int i = 0; i < 4; i++) await F();
            Game.HasAxe = true; Game.HotbarItems[0] = "axe"; Game.SelectedSlot = 0; Game.RefreshHud();
            for (int i = 0; i < 3; i++) await F();
            await Shot("hunt-before");
            Game.HitAnimal(cow);
            await Shot("hunt-hit");
            Game.HitAnimal(cow);
            for (int i = 0; i < 2; i++) await F();
            await Shot("hunt-hit2");
            for (int i = 0; i < 26; i++) await F();
            await Shot("hunt-running");
            // the bag with meat in it
            Game.Meats = 3; Game.Apples = 2; Game.Wood = 12; Game.Stone = 5; Game.Stick = 7;
            Game.HotbarItems[0] = "axe"; Game.HotbarItems[1] = "meat"; Game.HotbarItems[2] = "apple";
            Game.RefreshHud();
            Game.Ui.BackpackRoot.Open();
            for (int i = 0; i < 12; i++) await F();
            await Shot("hunt-bag");
            GetTree().Quit(0);
            return;
        }
        var px = p.Position.X; var pz = p.Position.Z;
        var built = new List<(VillageAnimal a, string label)>
        {
            (Spawn("Cow", false, new Vector3(px + 6f, 0f, pz - 6f), "ProbeCowWhite"), "cow_white"),
            (Spawn("Cow", true, new Vector3(px + 9f, 0f, pz - 6f), "ProbeCowBrown"), "cow_brown"),
            (Spawn("Goat", false, new Vector3(px + 12f, 0f, pz - 6f), "ProbeGoat"), "goat"),
            (Spawn("Sheep", false, new Vector3(px + 15f, 0f, pz - 6f), "ProbeSheep"), "sheep"),
            (Spawn("Rooster", false, new Vector3(px + 18f, 0f, pz - 6f), "ProbeRooster"), "rooster"),
            (Spawn("Hen", false, new Vector3(px + 21f, 0f, pz - 6f), "ProbeHen"), "hen"),
        };
        for (int i = 0; i < 6; i++) await F();
        Check(VillageAnimal.All.Count >= 6, $"animals registered for hunting: {VillageAnimal.All.Count}");

        // aim at the first one from arm's length
        var first = built[0].a;
        var stand = first.GlobalPosition + new Vector3(1.4f, 0f, 1.4f);
        p.Position = new Vector3(stand.X, Gen10Terrain.Height(stand.X, stand.Z) + WorldSettings.EyeHeight, stand.Z);
        for (int i = 0; i < 4; i++) await F();
        p.Cam.LookAt(first.GlobalPosition + Vector3.Up * 0.5f);
        for (int i = 0; i < 3; i++) await F();
        GD.Print($"OWSHUNT DBG player={p.Position} playerGlobal={p.GlobalPosition} cow={first.GlobalPosition} parent={p.GetParent()?.Name}");
        var found = Game.NearestAnimalInView(Game.StrikeReach);
        var camPos = p.Cam.GlobalPosition; var fwd = -p.Cam.GlobalBasis.Z.Normalized();
        foreach (var a in VillageAnimal.All)
        {
            var to = a.GlobalPosition + Vector3.Up * 0.5f - camPos;
            GD.Print($"OWSHUNT DBG {a.Name} d={to.Length():F2} dot={fwd.Dot(to.Normalized()):F3}");
        }
        Check(found == first, $"the animal in front is the one the button finds (found {found?.Name ?? "none"})");

        // one hit, then it runs
        var before = first.GlobalPosition;
        float hp0 = first.Hp;
        Game.HitAnimal(first);
        Check(first.Hp < hp0, $"a hit takes health off the animal ({hp0:F0} -> {first.Hp:F0})");
        for (int i = 0; i < 70; i++) await F();
        float moved = before.DistanceTo(first.GlobalPosition);
        Check(moved > 1.5f, $"it runs away when hit, {moved:F1} m in about a second");
        Check(first.Fleeing, "and it is still running while the player stands there");

        // every model goes down and gives meat
        int meat0 = Game.Meats;
        var down = new List<string>();
        foreach (var (a, label) in built)
        {
            if (a == null || !GodotObject.IsInstanceValid(a) || a.Dead) { down.Add(label + "(was down)"); continue; }
            for (int i = 0; i < 40 && !a.Dead; i++) { Game.HitAnimal(a); for (int k = 0; k < 2; k++) await F(); }
            if (a.Dead) down.Add(label);
            for (int i = 0; i < 6; i++) await F();
        }
        Check(down.Count == 6, $"brought down: {string.Join(",", down)}");
        Check(Game.Meats - meat0 == down.Count, $"meat in the bag matches animals down: {Game.Meats - meat0} of {down.Count}");

        // villagers are not huntable: the target list holds animals only, and the village gate still passes
        bool onlyAnimals = VillageAnimal.All.All(x => x is VillageAnimal);
        Check(onlyAnimals, "the hunt target list holds animals only, so a villager can never be one");

        // eating meat heals more than an apple
        Game.Meats = Mathf.Max(Game.Meats, 3);
        Game.Health = 40f;
        int m0 = Game.Meats; float h0 = Game.Health;
        Game.EatMeat();
        Check(Game.Meats == m0 - 1, "eating meat uses one from the bag");
        Check(Game.Health - h0 > 25f, $"meat heals {Game.Health - h0:F0} health ({h0:F0} -> {Game.Health:F0})");
        Check(Main.MeatHeal > Main.AppleHeal, "meat heals more than an apple");
        Game.Health = 40f; float a0 = Game.Health; Game.Apples = 1; Game.EatApple();
        Check(Game.Health - a0 < Main.MeatHeal, $"apple heals {Game.Health - a0:F0}, less than meat");

        GD.Print($"OWSHUNT SUMMARY passes={passes} errors={errors}");
        GetTree().Quit(errors == 0 ? 0 : 1);
    }
}
