using Godot;
using System.Collections.Generic;

namespace OpenWorldSeries;

/// <summary>Read-only: how much water and how many biomes exist over a 4 km square, per generator.</summary>
public partial class AreaProbe : Node
{
    public Main Game;
    static int Arg(string n){ foreach(var a in OS.GetCmdlineUserArgs()) if(a.StartsWith("--"+n+"=")) return int.Parse(a.Substring(n.Length+3)); return 0; }

    public override void _Ready()
    {
        int gen = Arg("owsgen");
        if (System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--owsfind") >= 0) { Find(gen); GetTree().Quit(0); return; }
        if (System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--owsshore") >= 0) { Shore(gen); GetTree().Quit(0); return; }
        foreach (var (seed, sx, sz) in new[] { (424242, -96f, -2842f), (7777, 2330f, -3156f), (33333, -2551f, 551f) })
        {
            WorldSeedManager.SetWorld(seed, gen);
            WorldOrigin.Reset();
            int water = 0, beach = 0, beachDry = 0, n = 0; var counts = new Dictionary<string,int>(); var hs = new List<float>();
            float hMin = 999f, hMax = -999f, slopeMax = 0f, coastSlopeMax = 0f;
            const float step = 40f; const int half = 50;
            for (int i = -half; i < half; i++)
                for (int j = -half; j < half; j++)
                {
                    float x = sx + i * step, z = sz + j * step;
                    float h = Gen10Terrain.Height(x, z);
                    float hx = Gen10Terrain.Height(x + 1f, z), hz = Gen10Terrain.Height(x, z + 1f);
                    float slope = new Vector2(hx - h, hz - h).Length();
                    var b = BiomeGenerator.BiomeAt(x, z, h, slope).ToString();
                    counts[b] = counts.TryGetValue(b, out var c) ? c + 1 : 1;
                    if (h < WorldSettings.WaterY) water++;
                    if (b == "Beach") { beach++; if (h >= WorldSettings.WaterY) beachDry++; }
                    hs.Add(h); hMin = Mathf.Min(hMin, h); hMax = Mathf.Max(hMax, h); slopeMax = Mathf.Max(slopeMax, slope);
                    n++;
                }
            GD.Print($"OWSAREA gen={gen} seed={seed} samples={n} waterPct={(100f*water/n):F1} beachPct={(100f*beach/n):F1} beachDryPct={(100f*beachDry/n):F1} hMin={hMin:F1} hMax={hMax:F1} slopeMax={slopeMax:F2} coastSlopeMax={coastSlopeMax:F2} biomes={counts.Count}");
            hs.Sort(); string pc = ""; foreach (int q in new[]{5,10,20,25,30,40,50,70}) pc += $" p{q}={hs[hs.Count*q/100]:F1}";
            GD.Print($"OWSPCT gen={gen} seed={seed}{pc}");
            foreach (var kv in counts) if (kv.Value * 100f / n >= 1f) GD.Print($"OWSAREA gen={gen} seed={seed} {kv.Key}={(100f*kv.Value/n):F1}%");
        }
        GetTree().Quit(0);
    }

    void Shore(int gen)
    {
        foreach (var (seed, sx, sz) in new[] { (424242, -96f, -2842f), (7777, 2330f, -3156f), (33333, -2551f, 551f) })
        {
            int best = -1; double bestAng = 0;
            for (int a = 0; a < 48; a++)
            {
                double ang = a * Mathf.Pi / 24.0;
                int run = 0;
                for (int d = 100; d <= 1800; d += 20)
                {
                    float x = sx + (float)(System.Math.Cos(ang) * d), z = sz + (float)(System.Math.Sin(ang) * d);
                    WorldSeedManager.SetWorld(seed, 11); WorldOrigin.Reset();
                    if (Gen10Terrain.Height(x, z) < WorldSettings.WaterY) { run++; if (run >= 15) { if (best < 0) { best = d - 300; bestAng = ang; } break; } }
                    else run = 0;
                }
            }
            if (best < 0) { GD.Print($"OWSSHORE seed={seed} none"); continue; }
            float cx = sx + (float)(System.Math.Cos(bestAng) * best), cz = sz + (float)(System.Math.Sin(bestAng) * best);
            float tx = sx + (float)(System.Math.Cos(bestAng) * (best + 450)), tz = sz + (float)(System.Math.Sin(bestAng) * (best + 450));
            WorldSeedManager.SetWorld(seed, 10); WorldOrigin.Reset();
            float c10 = Gen10Terrain.Height(cx, cz), t10 = Gen10Terrain.Height(tx, tz);
            WorldSeedManager.SetWorld(seed, 11); WorldOrigin.Reset();
            float c11 = Gen10Terrain.Height(cx, cz), t11 = Gen10Terrain.Height(tx, tz);
            GD.Print($"OWSSHORE seed={seed} cam={cx:F0},{cz:F0} camH10={c10:F1} camH11={c11:F1} tgt={tx:F0},{tz:F0} tgtH10={t10:F1} tgtH11={t11:F1}");
        }
    }

    void Find(int gen)
    {
        foreach (var (seed, sx, sz) in new[] { (424242, -96f, -2842f), (7777, 2330f, -3156f), (33333, -2551f, 551f) })
        {
            int shown = 0;
            for (int r = 2; r <= 40 && shown < 2; r++)
                for (int a = 0; a < 24 && shown < 2; a++)
                {
                    double ang = a * Mathf.Pi / 12.0;
                    float x = sx + (float)(System.Math.Cos(ang) * r * 60.0), z = sz + (float)(System.Math.Sin(ang) * r * 60.0);
                    WorldSeedManager.SetWorld(seed, 10); WorldOrigin.Reset();
                    float h10 = Gen10Terrain.Height(x, z);
                    WorldSeedManager.SetWorld(seed, 11); WorldOrigin.Reset();
                    float h11 = Gen10Terrain.Height(x, z);
                    if (h10 < -4f && h11 > 3f)
                    {
                        GD.Print($"OWSFIND seed={seed} gen={gen} at={x:F0},{z:F0} h10={h10:F1} h11={h11:F1} dist={(r*60)}");
                        shown++;
                    }
                }
        }
    }
}
