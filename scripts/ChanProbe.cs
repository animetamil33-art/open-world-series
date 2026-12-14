using Godot;

namespace OpenWorldSeries;

/// <summary>Read-only: does the height field already carry rivers and lakes above sea level?</summary>
public partial class ChanProbe : Node
{
    public Main Game;
    static int Arg(string n){ foreach(var a in OS.GetCmdlineUserArgs()) if(a.StartsWith("--"+n+"=")) return int.Parse(a.Substring(n.Length+3)); return 0; }

    public override void _Ready()
    {
        int gen = Arg("owsgen"); if (gen == 0) gen = 11;
        foreach (var (seed, sx, sz) in new[] { (424242, -96f, -2842f), (7777, 2330f, -3156f), (33333, -2551f, 551f) })
        {
            WorldSeedManager.SetWorld(seed, gen); WorldOrigin.Reset();
            int n = 0, mask = 0, wet = 0, wetInland = 0;
            float lvlMin = 999f, lvlMax = -999f;
            const float step = 10f; const int half = 150;
            for (int i = -half; i < half; i++)
                for (int j = -half; j < half; j++)
                {
                    double x = sx + i * step, z = sz + j * step;
                    n++;
                    double m = Gen10Terrain.Mask(x, z);
                    if (m > 0.02) mask++;
                    if (Gen10Terrain.SignedD(x, z) > 0.03)
                    {
                        wet++;
                        double lvl = Gen10Terrain.Level(x, z) - Gen10Terrain.DryBelow - Gen10Terrain.BankDrop;
                        if (lvl > WorldSettings.WaterY + 0.5) { wetInland++; lvlMin = Mathf.Min(lvlMin, (float)lvl); lvlMax = Mathf.Max(lvlMax, (float)lvl); }
                    }
                }
            GD.Print($"OWSCHAN gen={gen} seed={seed} samples={n} maskPct={(100f*mask/n):F2} wetPct={(100f*wet/n):F2} inlandWetPct={(100f*wetInland/n):F2} inlandLevel={(wetInland>0?$"{lvlMin:F1}..{lvlMax:F1}":"none")}");
        }
        GetTree().Quit(0);
    }
}
