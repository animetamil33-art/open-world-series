using Godot;
using System.Linq;
using System.Threading.Tasks;

namespace OpenWorldSeries;

/// <summary>b137: his stone is the big mineable rock. This proves it is what the world draws, that it still blocks
/// him, that it still mines with the pickaxe for stone, and that the scatter is not one stamped shape.</summary>
public partial class StoneProbe : Node
{
    public Main Game;
    int errors, passes;
    async Task F() => await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    async Task P() => await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
    void Check(bool pass, string fact) { if (pass) passes++; else errors++; GD.Print($"OWSROCK {(pass ? "PASS" : "FAIL")} {fact}"); }
    static bool Has(string a) => System.Array.IndexOf(OS.GetCmdlineUserArgs(), a) >= 0;
    /// <summary>The scene root of his stone inside a rock's body: the node the scale and facing are set on.</summary>
    static Node3D StoneRoot(Node3D body) => body?.GetChildren().OfType<Node3D>().FirstOrDefault(n => n.FindChild("Stone", true, false) != null);
    async Task Shot(string name)
    {
        await F();
        using var img = GetViewport().GetTexture().GetImage();
        img.SavePng($"/downloads/b137-{name}.png");
        GD.Print($"OWSROCK SHOT {name}");
    }

    public override async void _Ready()
    {
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        Game.SetState(GameState.Game); Game.DropSpawnCover();
        var p = Game.PlayerNode;
        var st = Game.Streamer;
        for (int i = 0; i < 220; i++) { await F(); if (i > 40 && st.Settled && st.HasCompleteCoverage(new(p.Position.X, p.Position.Z))) break; }
        Game.DropSpawnCover();
        for (int i = 0; i < 6; i++) await F();

        Game.Pickups.Reset(null); Game.Pickups.Tick(p.Position, 34);
        for (int i = 0; i < 4; i++) await F();
        var rocks = Game.Pickups.Nearby().Where(i => i.Kind == "boulder").OrderBy(i => i.Pos.DistanceSquaredTo(p.Position)).ToList();
        Check(rocks.Count >= 3, $"big rocks are scattered around him: {rocks.Count} within 34 m");

        // every rock in range draws his stone, and none of them fell back
        int his = 0, missing = 0;
        foreach (var it in rocks)
        {
            if (it.Node == null) continue;
            if (it.Node.FindChild("Stone", true, false) != null && !HeroModels.HasMissingMarker(it.Node)) his++;
            if (HeroModels.HasMissingMarker(it.Node)) missing++;
        }
        Check(his == rocks.Count(r => r.Node != null) && missing == 0,
              $"every rock in range is his stone model: his={his} of {rocks.Count}, fallback markers={missing}");
        var sample = rocks.FirstOrDefault(r => r.Node != null);
        var stoneNode = StoneRoot(sample?.Node);
        if (stoneNode != null)
        {
            var g = stoneNode.GlobalTransform;
            GD.Print($"OWSROCK INFO rock radius={sample.Radius:F2}m modelSize=({stoneNode.Scale.X:F2},{stoneNode.Scale.Y:F2},{stoneNode.Scale.Z:F2}) scale, facing={stoneNode.RotationDegrees.Y:F0} deg, player=1.65m");
        }

        // scatter is not a stamp: facings and sizes differ from rock to rock
        var facings = rocks.Where(r => r.Node != null).Select(r => StoneRoot(r.Node)?.RotationDegrees.Y ?? 0f).ToList();
        var sizes = rocks.Where(r => r.Node != null).Select(r => StoneRoot(r.Node)?.Scale.X ?? 0f).ToList();
        Check(facings.Distinct().Count() > 1 && sizes.Distinct().Count() > 1,
              $"the rocks are not one stamped shape: {facings.Distinct().Count()} facings, {sizes.Distinct().Count()} sizes across {facings.Count} rocks");

        // the rock blocks him: walk straight at it and he stops short of the middle
        var rock = rocks.First(r => r.Node != null);
        var rc = rock.Pos;
        var approach = new Vector3(rc.X + 3.4f, 0, rc.Z + 3.4f);
        p.Position = new Vector3(approach.X, Gen10Terrain.Height(approach.X, approach.Z) + WorldSettings.EyeHeight, approach.Z);
        for (int i = 0; i < 6; i++) await P();
        p.Yaw = Mathf.Atan2(rc.X - p.Position.X, rc.Z - p.Position.Z);   // MoveY=+1 walks along (sinYaw,cosYaw)
        p.Cam.LookAt(rc + Vector3.Up * rock.Radius * 0.5f);
        float before = p.Position.DistanceTo(rc);
        p.MoveY = 1f;
        for (int i = 0; i < 90; i++) await P();
        p.MoveY = 0f;
        float after = p.Position.DistanceTo(rc);
        GD.Print($"OWSROCK INFO walk at a rock radius={rock.Radius:F2} from {before:F2} m to {after:F2} m");
        Check(after > rock.Radius * 0.8f && after < before, $"the rock stops him: he closed from {before:F2} m to {after:F2} m and no closer");
        // from here the camera is set by hand: the player's own rig would put it back on the horizon
        p.SetProcess(false);
        if (Has("--owsshot"))
        {
            p.Cam.LookAt(rc + Vector3.Up * rock.Radius * 0.6f);
            for (int i = 0; i < 6; i++) await F();
            await Shot("rock-block");
        }

        // and it still mines: pickaxe only, several hits, stone out
        Game.HasPickaxe = true; Game.HotbarItems[0] = "pickaxe"; Game.SelectedSlot = 0; Game.HasAxe = false; Game.RefreshHud();
        Game.Stone = 0;
        p.Cam.LookAt(rc + Vector3.Up * rock.Radius * 0.55f);
        for (int i = 0; i < 6; i++) await F();
        var gains = new System.Collections.Generic.List<int>();
        for (int h = 0; h < PickupField.BoulderHits; h++)
        {
            int s0 = Game.Stone;
            Game.MineBoulder(rock);
            gains.Add(Game.Stone - s0);
            if (h == 0 && Has("--owsshot"))
            {
                p.PoseSwing(0.35f);
                for (int i = 0; i < 3; i++) await F();
                await Shot("rock-mine");
            }
            for (int i = 0; i < 2; i++) await F();
        }
        Check(gains.All(g => g >= 1 && g <= 3) && rock.Node == null,
              $"his rock mines with the pickaxe: gains=[{string.Join(",", gains)}] stone={Game.Stone}, broken={rock.Node == null}");
        Check(Game.Pickups.Picked.Contains(rock.Id), "and the broken rock stays gone");
        if (Has("--owsshot"))
        {
            for (int i = 0; i < 6; i++) await F();
            await Shot("rock-broke");
        }

        // a walking-distance frame of several of them
        if (Has("--owsshot"))
        {
            // one of them from a walking distance, standing back far enough to see the whole shape
            var alive = rocks.Where(r => r.Node != null).ToList();
            var anchorRock = alive.FirstOrDefault(r => r != rock) ?? alive.FirstOrDefault();
            if (anchorRock != null)
            {
                var mid = anchorRock.Pos;
                var eye = new Vector3(mid.X + 2.4f, 0, mid.Z + 3.4f);
                p.Position = new Vector3(eye.X, Gen10Terrain.Height(eye.X, eye.Z) + WorldSettings.EyeHeight, eye.Z);
                for (int i = 0; i < 8; i++) await F();
                p.Cam.LookAt(new Vector3(mid.X, TerrainNoise.HeightAtFar(mid.X, mid.Z) + 0.6f, mid.Z));
                for (int i = 0; i < 8; i++) await F();
                await Shot("rocks");
            }
        }

        GD.Print($"OWSROCK SUMMARY passes={passes} errors={errors}");
        GetTree().Quit(errors == 0 ? 0 : 1);
    }
}
