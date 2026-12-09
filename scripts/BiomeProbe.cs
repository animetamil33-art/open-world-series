using Godot;
namespace OpenWorldSeries;
/// <summary>b69 evidence: biome regions for generator 7 (hard thresholds) against generator 8
/// (blended climate). Same seed, same window. Reports how much of the map sits in a single
/// biome, how often neighbours disagree, and how large the colour jump at a boundary is.</summary>
public partial class BiomeProbe : Node
{
    public Main Game;
    const int W = 500, H = 250;
    const float Step = 40f, X0 = -10000f, Z0 = -5000f;

    public override void _Ready()
    {
        Run(7);
        Run(8);
        GD.Print("OWSBIOMEDONE");
        GetTree().Quit();
    }

    void Run(int gv)
    {
        WorldSeedManager.SetWorld(7, gv);
        var h = new float[W, H];
        var slope = new float[W, H];
        for (int z = 0; z < H; z++)
            for (int x = 0; x < W; x++)
                h[x, z] = NewWorldTerrain.Height(X0 + x * Step, Z0 + z * Step);
        for (int z = 0; z < H; z++)
            for (int x = 0; x < W; x++)
            {
                float hx = (h[System.Math.Min(x + 1, W - 1), z] - h[System.Math.Max(x - 1, 0), z]) / (2f * Step);
                float hz = (h[x, System.Math.Min(z + 1, H - 1)] - h[x, System.Math.Max(z - 1, 0)]) / (2f * Step);
                slope[x, z] = 1f - 1f / Mathf.Sqrt(1f + hx * hx + hz * hz);
            }

        var biome = new Biome[W, H];
        var col = new Color[W, H];
        var counts = new int[BiomeGenerator.BiomeCount];
        for (int z = 0; z < H; z++)
            for (int x = 0; x < W; x++)
            {
                float wx = X0 + x * Step, wz = Z0 + z * Step;
                biome[x, z] = BiomeGenerator.BiomeAt(wx, wz, h[x, z], slope[x, z]);
                counts[(int)biome[x, z]]++;
                col[x, z] = gv >= 8 ? BiomeGenerator.GroundColorAt(wx, wz, h[x, z], slope[x, z])
                                    : BiomeGenerator.PaletteFor(biome[x, z]);
            }

        // coherence: land cells whose four neighbours are the same biome (water and beach excluded)
        int same = 0, interior = 0, edges = 0;
        double sumDelta = 0; int nDelta = 0; double maxDelta = 0;
        bool Land(int x, int z) => h[x, z] >= 1.6f;
        for (int z = 1; z < H - 1; z++)
            for (int x = 1; x < W - 1; x++)
            {
                if (!Land(x, z) || !Land(x + 1, z) || !Land(x, z + 1) || !Land(x - 1, z) || !Land(x, z - 1)) continue;
                interior++;
                var b = biome[x, z];
                if (biome[x - 1, z] == b && biome[x + 1, z] == b && biome[x, z - 1] == b && biome[x, z + 1] == b) same++;
                var c0 = col[x, z]; var c1 = col[x + 1, z];
                double d = System.Math.Abs(c0.R - c1.R) + System.Math.Abs(c0.G - c1.G) + System.Math.Abs(c0.B - c1.B);
                if (biome[x + 1, z] != b) edges++;
                sumDelta += d; nDelta++; if (d > maxDelta) maxDelta = d;
            }

        var names = new System.Text.StringBuilder();
        for (int i = 0; i < BiomeGenerator.BiomeCount; i++)
            if (counts[i] > 0) names.Append($"{(Biome)i}={counts[i]} ");
        GD.Print($"OWSBIOME gen{gv} land={interior} kinds={System.Array.FindAll(counts, c => c > 0).Length} coherent={(double)same / interior:F3} edges={(double)edges / interior:F3} meanEdgeDelta={sumDelta / nDelta:F4} maxDelta={maxDelta:F3}");
        GD.Print($"OWSBIOME gen{gv} counts {names}");

        using var im = Image.CreateEmpty(W, H, false, Image.Format.Rgb8);
        for (int z = 0; z < H; z++)
            for (int x = 0; x < W; x++)
            {
                float sh = Mathf.Clamp(0.85f + (h[x, z] - h[System.Math.Max(x - 1, 0), z]) * 0.006f, 0.45f, 1.25f);
                var c = h[x, z] < WorldSettings.WaterY ? new Color("1679aa") : col[x, z];
                im.SetPixel(x, z, new Color(Mathf.Clamp(c.R * sh, 0, 1), Mathf.Clamp(c.G * sh, 0, 1), Mathf.Clamp(c.B * sh, 0, 1)));
            }
        im.SavePng($"/downloads/b69-biomes-gen{gv}.png");
    }
}
