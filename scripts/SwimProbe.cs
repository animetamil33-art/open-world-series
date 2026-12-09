using Godot;
using System.Linq;

namespace OpenWorldSeries;

/// <summary>b82 evidence: in a generator-10 river the player swims at the surface instead of walking on the
/// riverbed or on the old ground height above the water. Checks that he floats with his eye just above the
/// surface, that he does not sink over time, that he can leave the water onto the bank, and that walking on
/// dry land is unchanged.</summary>
public partial class SwimProbe : Node
{
    public Main Game;
    int pass, fail;
    void Check(bool ok, string what) { if (ok) pass++; else fail++; GD.Print($"OWSSWIM {(ok ? "PASS" : "FAIL")} {what}"); }

    async System.Threading.Tasks.Task Frames(int n)
    {
        for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    async System.Threading.Tasks.Task Settle()
    {
        var stream = GetTree().Root.FindChild("TerrainFar", true, false) as FarTerrainStreamer;
        for (int i = 0; i < 120; i++)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (stream == null) continue;
            if (stream.Settled && stream.HasCompleteCoverage(new Vector2(Game.PlayerNode.X, Game.PlayerNode.Z))) break;
        }
        await Frames(6);
    }

    public override async void _Ready()
    {
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        Game.SetState(GameState.Game);
        Game.DropSpawnCover();
        var p = Game.PlayerNode;
        await Settle();

        // nearest water with some depth to the sampled point
        float wx = 0, wz = 0; bool got = false; double best = 0;
        for (float dz = -300; dz <= 300; dz += 6)
            for (float dx = -300; dx <= 300; dx += 6)
            {
                float x = -1480f + dx, z = 240f + dz;
                if (Gen10Terrain.Wet(x, z, out _, out double d) && d > best) { best = d; wx = x; wz = z; got = true; }
            }
        if (!got) { GD.Print("OWSSWIM FAIL no water found"); GD.Print("OWSSWIMDONE pass=0 fail=1"); GetTree().Quit(1); return; }

        float wl = Gen10Terrain.WaterLevel(wx, wz);
        float bed = Gen10Terrain.Height(wx, wz);
        GD.Print($"OWSSWIM water=({wx:F0},{wz:F0}) level={wl:F2} bed={bed:F2} depth={wl - bed:F2} eyeHeight={WorldSettings.EyeHeight}");
        Check(wl - bed > 1.2f, "the test spot has water deeper than 1.2 m, so swimming is not just standing");

        // walk into the river: feet below the surface, so he should swim up to it and stay there
        p.Position = new Vector3(wx - (float)WorldOrigin.X, bed + WorldSettings.EyeHeight, wz - (float)WorldOrigin.Z);
        p.SetProcess(true);
        await Frames(50);
        using (var im = Game.GetViewport().GetTexture().GetImage()) im.SavePng("/downloads/b82-swim.png");
        float eye = p.Position.Y;
        GD.Print($"OWSSWIM swim eye={eye:F2} level={wl:F2} above={eye - wl:F2} bedEye={bed + WorldSettings.EyeHeight:F2} grounded={p.Grounded}");
        Check(eye > wl + 0.05f, "he floats above the water surface, not on the bed");
        Check(eye < wl + 1.2f, "he floats at the surface rather than being lifted out of the water");
        Check(!p.Grounded, "he is swimming, not grounded");

        await Frames(70);
        float eye2 = p.Position.Y;
        GD.Print($"OWSSWIM hold eye={eye2:F2} drift={eye2 - eye:F2}");
        Check(Mathf.Abs(eye2 - (wl + Player.SwimEye)) < 0.25f, "he holds the surface instead of sinking or climbing out");

        // get out: step him to the shore over a few frames, the way walking out does
        float shoreX = wx, shoreZ = wz;
        for (float r = 1; r < 80; r += 1f)
        {
            float x = wx + r, z = wz;
            if (!Gen10Terrain.Wet(x, z, out _, out _) && Gen10Terrain.Height(x, z) > wl) { shoreX = x; shoreZ = z; break; }
        }
        for (float t = 0; t <= 1.25f; t += 0.1f)
        {
            float x = Mathf.Lerp(wx, shoreX, t);
            p.Position = new Vector3(x - (float)WorldOrigin.X, p.Position.Y, wz - (float)WorldOrigin.Z);
            await Frames(2);
        }
        await Frames(30);
        // he ends a little past the shore, so the expected height is the ground under HIM, in world coordinates
        float hisX = p.Position.X + (float)WorldOrigin.X, hisZ = p.Position.Z + (float)WorldOrigin.Z;
        float shoreGround = Gen10Terrain.HeightD(hisX, hisZ);
        GD.Print($"OWSSWIM out at=({hisX:F0},{hisZ:F0}) eye={p.Position.Y:F2} ground+eye={shoreGround + WorldSettings.EyeHeight:F2} grounded={p.Grounded}");
        Check(p.Grounded && Mathf.Abs(p.Position.Y - (shoreGround + WorldSettings.EyeHeight)) < 0.45f, "he gets out onto the bank and stands on it");

        // dry land far from the river is unchanged
        float dx2 = shoreX + 60f;
        float g2 = Gen10Terrain.Height(dx2, shoreZ);
        p.Position = new Vector3(dx2 - (float)WorldOrigin.X, g2 + WorldSettings.EyeHeight + 0.4f, shoreZ - (float)WorldOrigin.Z);
        await Frames(45);
        GD.Print($"OWSSWIM land at=({dx2:F0},{shoreZ:F0}) eye={p.Position.Y:F2} expected={g2 + WorldSettings.EyeHeight:F2} grounded={p.Grounded}");
        Check(Mathf.Abs(p.Position.Y - (g2 + WorldSettings.EyeHeight)) < 0.35f, "walking on dry land is unchanged");

        GD.Print($"OWSSWIMDONE pass={pass} fail={fail}");
        GetTree().Quit(fail == 0 ? 0 : 1);
    }
}
