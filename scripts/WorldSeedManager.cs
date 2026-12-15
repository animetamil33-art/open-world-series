namespace OpenWorldSeries;

/// <summary>
/// World seed. Seed 0 is the original world: its hash constants never change,
/// so existing worlds and saves always generate the same terrain and trees.
/// Any other seed derives its constants deterministically, so each new world
/// is different but stable across sessions.
/// </summary>
public static class WorldSeedManager
{
    public const int LegacySeed = 0;
    public static int Current = LegacySeed;
    public static int GeneratorVersion = 1;
    public static void SetWorld(int seed,int version){SetSeed(seed);GeneratorVersion=version>=14?14:version>=13?13:version>=12?12:version>=11?11:version>=10?10:version>=9?9:version>=8?8:version>=7?7:version>=6?6:version>=5?5:version>=4?4:version>=3?3:version>=2?2:1;}
    public static double SeedA = 127.1;
    public static double SeedB = 311.7;
    public const double SeedC = 43758.5453;
    public static string Description => Current == LegacySeed ? "fixed (127.1 / 311.7)" : $"seed {Current}";

    public static void SetSeed(int seed)
    {
        Current = seed;
        GeneratorVersion = 1;
        if (seed == LegacySeed) { SeedA = 127.1; SeedB = 311.7; return; }
        SeedA = 90.0 + Hash(seed, 11) * 400.0;
        SeedB = 90.0 + Hash(seed, 23) * 400.0;
    }

    private static double Hash(int s, int k)
    {
        double x = System.Math.Sin(s * 12.9898 + k * 78.233) * SeedC;
        return x - System.Math.Floor(x);
    }
}
