using Godot;
using System.Collections.Generic;
using System.Linq;

namespace OpenWorldSeries;

/// <summary>Read-only: what a player actually meets walking out of spawn.</summary>
public partial class BiomeMixProbe : Node
{
    public Main Game;
    static int ArgGen(){ foreach(var a in OS.GetCmdlineUserArgs()) if(a.StartsWith("--owsgen=")) return int.Parse(a.Substring(9)); return 10; }

    public override void _Ready()
    {
        foreach (var (seed, sx, sz) in new[] { (424242, -96f, -2842f), (7777, 2330f, -3156f), (33333, -2551f, 551f) })
        {
            var origin = new Vector2(sx, sz);   // spawn reported by the game's own create flow
            int gen = ArgGen();
            WorldSeedManager.SetWorld(seed, gen);

            const float step = 10f, length = 3000f;
            var segs = new List<(string biome, float from, float to)>();
            string cur = null; float segStart = 0; float hMin = 999f, hMax = -999f, slopeMax = 0f; int wet = 0, steps = 0;
            for (float d = 0; d <= length; d += step)
            {
                float x = origin.X + d, z = origin.Y;
                float h = Gen10Terrain.Height(x, z);
                float hx = Gen10Terrain.Height(x + 1f, z), hz = Gen10Terrain.Height(x, z + 1f);
                float slope = new Vector2(hx - h, hz - h).Length();
                var b = BiomeGenerator.BiomeAt(x, z, h, slope).ToString();
                hMin = Mathf.Min(hMin, h); hMax = Mathf.Max(hMax, h); slopeMax = Mathf.Max(slopeMax, slope);
                if (h < WorldSettings.WaterY) wet++;
                steps++;
                if (b != cur) { if (cur != null) segs.Add((cur, segStart, d)); cur = b; segStart = d; }
            }
            segs.Add((cur, segStart, length));
            GD.Print($"OWSMIX gen={gen} seed={seed} spawnHeight={Gen10Terrain.Height(origin.X,origin.Y):F1} spawn=({origin.X:F0},{origin.Y:F0}) steps={steps} segments={segs.Count} hMin={hMin:F1} hMax={hMax:F1} slopeMax={slopeMax:F2} waterSteps={wet}");
            foreach (var s in segs.Take(14)) GD.Print($"OWSMIX seed={seed} seg {s.biome} {s.from:F0}m..{s.to:F0}m");
            var firstChange = segs.Count > 1 ? segs[1].from : -1f;
            GD.Print($"OWSMIX seed={seed} firstChangeAt={firstChange:F0}m walkSecondsAt7mps={(firstChange / 7f):F0}s");
        }
        GetTree().Quit(0);
    }
}
