using Godot;

namespace OpenWorldSeries;

/// <summary>Read-only: where is the steepest ground, and is it a river bank or a wall in the beach?</summary>
public partial class SteepProbe : Node
{
    public Main Game;
    static int Arg(string n){ foreach(var a in OS.GetCmdlineUserArgs()) if(a.StartsWith("--"+n+"=")) return int.Parse(a.Substring(n.Length+3)); return 0; }
    static string ArgS(string n){ foreach(var a in OS.GetCmdlineUserArgs()) if(a.StartsWith("--"+n+"=")) return a.Substring(n.Length+3); return ""; }

    public override void _Ready()
    {
        int gen = Arg("owsgen"); if (gen == 0) gen = 13;
        float sx = -96f, sz = -2842f;
        var parts = ArgS("owsspawn").Split(','); if (parts.Length == 2) { sx = float.Parse(parts[0]); sz = float.Parse(parts[1]); }
        WorldSeedManager.SetWorld(424242, gen); WorldOrigin.Reset();
        float best = 0, bx = 0, bz = 0, bh = 0; double bmask = 0;
        int steepCount = 0, nearSea = 0;
        const float step = 5f; const int half = 200;
        for (int i = -half; i < half; i++)
            for (int j = -half; j < half; j++)
            {
                float x = sx + i * step, z = sz + j * step;
                float h = Gen10Terrain.Height(x, z);
                float hx = Gen10Terrain.Height(x + 1f, z), hz = Gen10Terrain.Height(x, z + 1f);
                float s = new Vector2(hx - h, hz - h).Length();
                if (s > 1.8f) { steepCount++; if (Gen10Terrain.Height(x + 25f, z) < WorldSettings.WaterY || Gen10Terrain.Height(x - 25f, z) < WorldSettings.WaterY) nearSea++; }
                if (s > best) { best = s; bx = x; bz = z; bh = h; bmask = Gen10Terrain.Mask(x, z); }
            }
        GD.Print($"OWSSTEEP gen={gen} seed=424242 steepest={best:F2} at={bx:F0},{bz:F0} h={bh:F2} mask={bmask:F2} samplesOver18={steepCount} of which seaWithin25m={nearSea}");
        string prof = "";
        for (int k = -4; k <= 4; k++) prof += $"{Gen10Terrain.Height(bx + k * 3f, bz):F1} ";
        GD.Print($"OWSPROF gen={gen} across={prof}");
        if (ArgS("owsat") != "")
        {
            var q = ArgS("owsat").Split(',');
            float ax = float.Parse(q[0]), az = float.Parse(q[1]);
            for (int k = -4; k <= 4; k++)
            {
                float x = ax + k * 3f;
                GD.Print($"OWSCOL gen={gen} x={x:F0} h={Gen10Terrain.Height(x, az):F2} ground={Gen10Terrain.SiteGroundPublic(x, az):F2} mask={Gen10Terrain.Mask(x, az):F2} surf={Gen10Terrain.SurfaceLevel(x, az):F2}");
            }
        }
        GetTree().Quit(0);
    }
}
