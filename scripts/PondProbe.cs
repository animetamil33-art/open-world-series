using Godot;
using System.Collections.Generic;

namespace OpenWorldSeries;

/// <summary>Read-only: how many ponds a seed places within 3 km of spawn, how far the first one is,
/// and whether each one is water with dry land all round.</summary>
public partial class PondProbe : Node
{
    public Main Game;
    static int Arg(string n){ foreach(var a in OS.GetCmdlineUserArgs()) if(a.StartsWith("--"+n+"=")) return int.Parse(a.Substring(n.Length+3)); return 0; }

    public override void _Ready()
    {
        int gen = Arg("owsgen"); if (gen == 0) gen = 12;
        foreach (var (seed, sx, sz) in new[] { (424242, -96f, -2842f), (7777, 2330f, -3156f), (33333, -2551f, 551f) })
        {
            WorldSeedManager.SetWorld(seed, gen);
            WorldOrigin.Reset();
            var found = new List<(double dist, double px, double pz, double r, float centre, float ring)>();
            double reach = 3000.0;
            long c0x = (long)System.Math.Floor((sx - reach) / Gen10Terrain.Gen12PondCell);
            long c1x = (long)System.Math.Floor((sx + reach) / Gen10Terrain.Gen12PondCell);
            long c0z = (long)System.Math.Floor((sz - reach) / Gen10Terrain.Gen12PondCell);
            long c1z = (long)System.Math.Floor((sz + reach) / Gen10Terrain.Gen12PondCell);
            for (long cx = c0x; cx <= c1x; cx++)
                for (long cz = c0z; cz <= c1z; cz++)
                {
                    if (!Gen10Terrain.PondSite(cx, cz, out double px, out double pz, out double r)) continue;
                    float site = Gen10Terrain.HeightNoPondPublic((float)px, (float)pz);
                    if (site < WorldSettings.WaterY + Gen10Terrain.Gen12PondDryAbove || site > WorldSettings.WaterY + Gen10Terrain.Gen12PondLowLand) continue;
                    double d = System.Math.Sqrt((px - sx) * (px - sx) + (pz - sz) * (pz - sz));
                    if (d > reach) continue;
                    float centre = Gen10Terrain.Height((float)px, (float)pz);
                    float ringMin = 999f;
                    for (int a = 0; a < 16; a++)
                    {
                        double ang = a * Mathf.Pi / 8.0;
                        float rh = Gen10Terrain.Height((float)(px + System.Math.Cos(ang) * (r + 12.0)), (float)(pz + System.Math.Sin(ang) * (r + 12.0)));
                        ringMin = Mathf.Min(ringMin, rh);
                    }
                    found.Add((d, px, pz, r, centre, ringMin));
                }
            found.Sort((a, b) => a.dist.CompareTo(b.dist));
            int wet = 0, dryRing = 0;
            foreach (var f in found) { if (f.centre < WorldSettings.WaterY) wet++; if (f.ring > WorldSettings.WaterY) dryRing++; }
            GD.Print($"OWSPOND gen={gen} seed={seed} pondsWithin3km={found.Count} nearest={(found.Count > 0 ? found[0].dist : -1):F0}m wetCentre={wet} dryRingAllRound={dryRing}");
            foreach (var f in found)
                if (f.dist < 1200) GD.Print($"OWSPOND gen={gen} seed={seed} pond at={f.px:F0},{f.pz:F0} r={f.r:F0} dist={f.dist:F0} centre={f.centre:F1} ringMin={f.ring:F1}");
        }
        GetTree().Quit(0);
    }
}
