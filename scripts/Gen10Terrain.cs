using System;
namespace OpenWorldSeries;

/// <summary>Generator 10, new worlds only: the gen6 land, plus rivers and lakes that hold their own
/// water above sea level. A river channel is carved into the ground and its water surface sits just
/// below a smoothed version of the same ground, so the water level descends with the land, the bed is
/// always under the surface, and the shoreline is exactly where the terrain crosses the level: the
/// water and the height field cannot disagree. Pure function of (seed, world x, z). Generators 1-9 are
/// untouched; NewWorldTerrain.Height only routes here at version 10.</summary>
public static class Gen10Terrain
{
    public const double DryBelow = 0.35;   // water surface sits this far under the smoothed ground
    public const double BedDepth = 2.00;    // bed depth at the middle of a channel or lake
    const double Lattice = 96.0;           // smoothing lattice for the water level

    static double S(double t) { t = Math.Clamp(t, 0, 1); return t * t * (3 - 2 * t); }
    static double Mix(double a, double b, double t) => a + (b - a) * t;
    static double Base(double x, double z) => Gen6Terrain.HeightD(x, z);

    /// <summary>Smoothed ground level: bilinear over the base terrain sampled on a 96 m lattice.
    /// Continuous everywhere and it follows the land down toward the coast, so a river's surface
    /// descends with it.</summary>
    public static double Level(double x, double z)
    {
        double gx = x / Lattice, gz = z / Lattice;
        int i = (int)Math.Floor(gx), j = (int)Math.Floor(gz);
        double u = S(gx - i), v = S(gz - j);
        double a = Base(i * Lattice, j * Lattice), b = Base((i + 1) * Lattice, j * Lattice);
        double c = Base(i * Lattice, (j + 1) * Lattice), d = Base((i + 1) * Lattice, (j + 1) * Lattice);
        return Mix(Mix(a, b, u), Mix(c, d, u), v);
    }

    /// <summary>1 on a channel centre line, 0 beyond its width.</summary>
    static double Channel(double x, double z, double scale, int ch, double width)
    {
        double n = NewWorldTerrain.Noise(x / scale, z / scale, ch);
        return 1 - S(Math.Abs(n - 0.5) / width);
    }

    /// <summary>Where water may stand: river channels and lake basins in lowland, never on the coast
    /// shelf or up in the snow.</summary>
    public static double Mask(double x, double z)
    {
        double lvl = Level(x, z);
        double land = S((lvl - 1.4) / 3.0);
        if (land <= 0) return 0;
        double big = Channel(x, z, 1150, 2201, 0.0100);
        double small = Channel(x, z, 410, 2207, 0.0120) * 0.85;
        double lake = S((NewWorldTerrain.Noise(x / 380, z / 380, 2213) - 0.735) / 0.015) * S((14 - lvl) / 5);
        return Math.Max(Math.Max(big, small), lake) * land;
    }

    /// <summary>Cheap test used before building a water mesh: could any water fall inside this logical
    /// rectangle? Samples the channel and lake masks only, never the ground, so dry tiles cost almost nothing.</summary>
    public static bool AnyWater(float x0, float z0, float x1, float z1)
    {
        for (int j = 0; j <= 4; j++)
            for (int i = 0; i <= 4; i++)
            {
                float x = x0 + (x1 - x0) * (i / 4f) + (float)WorldOrigin.X;
                float z = z0 + (z1 - z0) * (j / 4f) + (float)WorldOrigin.Z;
                if (Mask(x, z) > 0.02) return true;
            }
        return false;
    }

    public static float WaterLevel(float x, float z) => (float)(Level(x + WorldOrigin.X, z + WorldOrigin.Z) - DryBelow);

    /// <summary>True where water stands at (logical) x,z, with its surface level.</summary>
    public static bool Wet(double x, double z, out double level, out double depth)
    {
        double wx = x + WorldOrigin.X, wz = z + WorldOrigin.Z;
        level = Level(wx, wz) - DryBelow;
        depth = 0;
        if (Mask(wx, wz) <= 0.02) return false;
        double h = HeightD(wx, wz);
        depth = level - h;
        return depth > 0.03;
    }

    public static float Height(float x, float z) => HeightD(x + WorldOrigin.X, z + WorldOrigin.Z);

    public static float HeightD(double x, double z)
    {
        double b = Base(x, z);
        double m = Mask(x, z);
        if (m <= 0) return (float)b;
        double w = Level(x, z) - DryBelow;
        return (float)Mix(b, w - BedDepth * m, m);
    }
}
