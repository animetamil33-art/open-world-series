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
    public const double DryBelow = 0.20;   // water surface sits this far under the smoothed ground
    public const double BankDrop = 2.60;    // and this far under the surrounding bank, so the water lies in a dug channel
    public const double BedDepth = 1.60;    // bed depth at the middle of a channel or lake
    const double Lattice = 40.0;           // smoothing lattice for the water level

    static double S(double t) { t = Math.Clamp(t, 0, 1); return t * t * (3 - 2 * t); }
    static double Mix(double a, double b, double t) => a + (b - a) * t;
    static double Base(double x, double z) => Gen6Terrain.HeightD(x, z);

    /// <summary>Smoothed ground level: bilinear over the base terrain sampled on a 96 m lattice.
    /// Continuous everywhere and it follows the land down toward the coast, so a river's surface
    /// descends with it.</summary>
    [ThreadStatic] static int _ci, _cj;
    [ThreadStatic] static double _ca, _cb, _cc, _cd;
    [ThreadStatic] static bool _cached;

    public static double Level(double x, double z)
    {
        double gx = x / Lattice, gz = z / Lattice;
        int i = (int)Math.Floor(gx), j = (int)Math.Floor(gz);
        if (!_cached || i != _ci || j != _cj)
        {
            _ci = i; _cj = j; _cached = true;
            _ca = Base(i * Lattice, j * Lattice); _cb = Base((i + 1) * Lattice, j * Lattice);
            _cc = Base(i * Lattice, (j + 1) * Lattice); _cd = Base((i + 1) * Lattice, (j + 1) * Lattice);
        }
        double u = S(gx - i), v = S(gz - j);
        return Mix(Mix(_ca, _cb, u), Mix(_cc, _cd, u), v);
    }

    static double N(double x, double z, double scale, int ch) => NewWorldTerrain.Noise(x / scale, z / scale, ch);

    /// <summary>1 on a channel centre line, 0 beyond its width. The channel is the 0.5 contour of a slow
    /// noise field, and the distance to that contour is measured in METRES by dividing by the field's
    /// gradient, so the width is the width asked for rather than whatever the noise slope happens to give.
    /// A short-wavelength wobble on the same distance roughens the shoreline.</summary>
    static double Channel(double x, double z, double scale, int ch, double halfWidth)
    {
        const double e = 6.0;
        double n0 = N(x, z, scale, ch);
        double gx = (N(x + e, z, scale, ch) - n0) / e, gz = (N(x, z + e, scale, ch) - n0) / e;
        double g = Math.Sqrt(gx * gx + gz * gz);
        if (g < 2e-5) return 0;                        // flat spot: no well-defined contour, so no channel
        double dist = Math.Abs(n0 - 0.5) / g;          // metres to the contour
        dist += (N(x, z, 45.0, 2221) - 0.5) * 7.0;     // wobble the shoreline so it is not a clean cut
        dist += (N(x, z, 150.0, 2223) - 0.5) * 26.0;   // and bend the course, so a river is not a canal
        return 1 - S((dist - halfWidth * 0.62) / (halfWidth * 0.38));
    }

    /// <summary>Where water may stand: river channels and lake basins in lowland, never on the coast
    /// shelf or up in the snow.</summary>
    public static double Mask(double x, double z) => MaskWith(x, z, SiteGround(x, z));

    /// <summary>The mask, given the un-carved ground at this point so it is not computed twice.</summary>
    public static double MaskWith(double x, double z, double groundKnown)
    {
        double lvl = Level(x, z);
        // b132: from gen 13 a channel survives the beach band and dies only where the ground is
        // under the sea plane, so a river can reach the sea instead of stopping short of it
        bool mouth = WorldSeedManager.GeneratorVersion >= Gen13Mouth;
        // b132: from gen 13 the gate is the ground under this point, not the smoothed land, so a channel
        // survives the beach and dies only where the ground is actually under the sea plane
        double ground = mouth ? groundKnown : lvl;
        double land = mouth ? S((ground - WorldSettings.WaterY - 0.1) / 1.2) : S((lvl - 1.4) / 3.0);
        double pond = PondCover(x, z);
        if (land <= 0) return pond;
        // and the channel opens out as it nears the sea, so it ends as a mouth and not a pipe
        double open = mouth ? 1.0 + 0.5 * S((0.9 - (ground - WorldSettings.WaterY)) / 0.9) : 1.0;
        double big = Channel(x, z, 1150, 2201, 20.0 * open);
        double small = Channel(x, z, 410, 2207, 12.0 * open) * 0.85;
        double lake = S((N(x, z, 380.0, 2213) - 0.760) / 0.012) * S((14 - lvl) / 5);
        double ch = Math.Max(Math.Max(big, small), lake) * land;
        return Math.Max(ch, pond);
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

    /// <summary>The water surface height at a world position: the smoothed land level for channels and
    /// lakes, or the pond's own surface inside a bowl.</summary>
    /// <summary>b132: a channel's water surface follows the land down and stops at the sea plane, but it
    /// never sits more than 0.4 m under the ground beside it, so a channel near the coast cannot be cut
    /// into a well with walls. At the water's edge the surface is the sea, so the two meet at one height.</summary>
    static double CoastSurface(double lvl, double ground)
    {
        double sea = WorldSettings.WaterY;
        lvl = Math.Max(lvl, sea);
        if (lvl > ground - 0.4) lvl = ground - 0.4;
        if (lvl < ground - 2.6) lvl = ground - 2.6;
        return Math.Max(lvl, sea);
    }

    public static double SurfaceLevel(double x, double z)
    {
        double cover = PondAt(x, z, out double surface);
        if (cover > 0) return surface;
        double lvl = Level(x, z) - DryBelow - BankDrop;
        if (WorldSeedManager.GeneratorVersion >= Gen13Mouth) lvl = CoastSurface(lvl, SiteGround(x, z));
        return lvl;
    }

    public static float WaterLevel(float x, float z)
        => MapImport.Active ? MapImport.WaterY : (float)SurfaceLevel(x + WorldOrigin.X, z + WorldOrigin.Z);

    /// <summary>Signed water depth in metres: positive where water stands, negative where the ground is
    /// above it. The mask enters as a 2 m penalty rather than a hard cutoff, so the shoreline is the smooth
    /// contour where the carved bed meets the surface instead of a straight cut at the mask edge.</summary>
    public static double Signed(double x, double z)
        => MapImport.Active ? MapImport.WaterY - MapImport.HeightAt((float)x, (float)z)
                            : SignedD(x + WorldOrigin.X, z + WorldOrigin.Z);

    /// <summary>The same test in world coordinates, for callers that already hold them.</summary>
    public static double SignedD(double x, double z)
        => SurfaceLevel(x, z) - HeightD(x, z) - 2.0 * (1.0 - Mask(x, z));

    /// <summary>Water test in world coordinates.</summary>
    public static bool WetD(double x, double z) => SignedD(x, z) > 0.03;

    /// <summary>True where water stands at (logical) x,z, with its surface level.</summary>
    public static bool Wet(double x, double z, out double level, out double depth)
    {
        double wx = x + WorldOrigin.X, wz = z + WorldOrigin.Z;
        level = SurfaceLevel(wx, wz);
        depth = Signed(x, z);
        return depth > 0.03;
    }

    public static float Height(float x, float z)
        => MapImport.Active ? MapImport.HeightAt(x, z) : HeightD(x + WorldOrigin.X, z + WorldOrigin.Z);

    /// <summary>Coast shaping, generator 10 only: near sea level the land flattens into a wider beach and
    /// the seabed just under the waterline becomes a shallow shelf instead of dropping straight off, so the
    /// ocean meets the land as a coast rather than an edge. Deeper water is left exactly as it was.</summary>
    static double Coast(double b)
    {
        double sea = WorldSettings.WaterY;
        if (b >= sea + 3.0) return b;                 // inland: untouched
        if (b >= sea)
        {
            double above = b - sea;                   // 0..3 m of beach
            return sea + above * (0.50 + 0.50 * (above / 3.0));
        }
        double depth = sea - b;                       // below the plane
        double f = 0.28 + 0.72 * Math.Min(1.0, depth / 6.0);
        return sea - depth * f;
    }

    /// <summary>Generator 11: the same land and the same biome map, lifted so most of it sits above the
    /// waterline and the coast is a band you cross rather than the place you live. Generator 10 and older
    /// are untouched, so saved worlds keep exactly the terrain they were built on.</summary>
    public const double Gen11LandLift = 24.0;
    /// <summary>Base heights at or below this keep their water; above it the lift comes in over the ramp.</summary>
    public const double Gen11KeepBelow = -23.5;
    public const double Gen11KeepRamp = 1.0;
    /// <summary>Lift only the low ground: full lift at the seabed, fading to nothing a few metres above the
    /// waterline, so basins come up and hills and peaks keep exactly the height they had.</summary>
    static double LiftLow(double b)
    {
        double sea = WorldSettings.WaterY;
        double t = Math.Clamp((sea + 5.0 - b) / 14.0, 0.0, 1.0);
        // only the deepest basins keep their water, so a sea survives the lift
        double keep = Math.Clamp((b - Gen11KeepBelow) / Gen11KeepRamp, 0.0, 1.0);
        return b + Gen11LandLift * t * keep;
    }

    // ---- Generator 12: ponds. Water you find on land, away from the sea. ----
    public const double Gen12PondCell = 640.0;
    public const double Gen12PondChance = 0.5;
    public const double Gen12PondMinR = 15.0;
    public const double Gen12PondMaxR = 34.0;
    public const int Gen13Mouth = 13;
    public const double Gen12PondRimDrop = 0.6;
    public const double Gen12PondDeep = 1.8;
    public const double Gen12PondDryAbove = 2.5;
    public const double Gen12PondLowLand = 9.0;

    public static double Hash01(long a, long b, long salt)
    {
        unchecked
        {
            ulong h = (ulong)(a * 374761393L + b * 668265263L + salt * 1442695040888963407L);
            h ^= h >> 33; h *= 0xff51afd7ed558ccdUL; h ^= h >> 33;
            return (h & 0xFFFFFFUL) / (double)0x1000000UL;
        }
    }

    /// <summary>The pond site this cell would place, if any. Shared by the height field and the probes.</summary>
    public static bool PondSite(long cx, long cz, out double px, out double pz, out double r)
    {
        long seed = WorldSeedManager.Current;
        px = pz = r = 0;
        if (Hash01(cx, cz, seed + 7) > Gen12PondChance) return false;
        px = (cx + 0.15 + 0.7 * Hash01(cx, cz, seed + 11)) * Gen12PondCell;
        pz = (cz + 0.15 + 0.7 * Hash01(cx, cz, seed + 13)) * Gen12PondCell;
        r = Gen12PondMinR + (Gen12PondMaxR - Gen12PondMinR) * Hash01(cx, cz, seed + 17);
        return true;
    }

    static float ApplyPonds(float h, double x, double z)
    {
        if (WorldSeedManager.GeneratorVersion < 12) return h;
        double sea = WorldSettings.WaterY;
        double cellX = Math.Floor(x / Gen12PondCell), cellZ = Math.Floor(z / Gen12PondCell);
        float result = h;
        for (int dx = -1; dx <= 1; dx++)
            for (int dz = -1; dz <= 1; dz++)
            {
                long cx = (long)cellX + dx, cz = (long)cellZ + dz;
                if (!PondSite(cx, cz, out double px, out double pz, out double r)) continue;
                double ddx = x - px, ddz = z - pz;
                double d = Math.Sqrt(ddx * ddx + ddz * ddz);
                if (d >= r) continue;
                float site = SiteGround(px, pz);
                if (site < sea + Gen12PondDryAbove || site > sea + Gen12PondLowLand) continue;
                double bottom = site - Gen12PondRimDrop - Gen12PondDeep;
                double t = 1.0 - d / r;
                double sm = t * t * (3.0 - 2.0 * t);
                double carved = result - (result - bottom) * sm;
                if (carved < result) result = (float)carved;
            }
        return result;
    }

    /// <summary>The pond covering this world position: cover 0..1 (1 at the middle) and its surface height.
    /// Zero unless generator 12 and the site is low, dry land away from the coast.</summary>
    public static double PondAt(double x, double z, out double surface)
    {
        surface = 0;
        if (WorldSeedManager.GeneratorVersion < 12) return 0;
        double sea = WorldSettings.WaterY;
        double cellX = Math.Floor(x / Gen12PondCell), cellZ = Math.Floor(z / Gen12PondCell);
        double best = 0;
        for (int dx = -1; dx <= 1; dx++)
            for (int dz = -1; dz <= 1; dz++)
            {
                long cx = (long)cellX + dx, cz = (long)cellZ + dz;
                if (!PondSite(cx, cz, out double px, out double pz, out double r)) continue;
                double ddx = x - px, ddz = z - pz;
                double d = Math.Sqrt(ddx * ddx + ddz * ddz);
                if (d >= r) continue;
                float site = SiteGround(px, pz);
                if (site < sea + Gen12PondDryAbove || site > sea + Gen12PondLowLand) continue;
                double t = 1.0 - d / r;
                double sm = t * t * (3.0 - 2.0 * t);
                if (sm > best) { best = sm; surface = site - Gen12PondRimDrop; }
            }
        return best;
    }

    public static double PondCover(double x, double z) => PondAt(x, z, out _);

    /// <summary>The ground without any water carving, used to qualify a pond site. Never calls Mask,
    /// so a pond can be asked about from inside Mask without recursing.</summary>
    static float SiteGround(double x, double z)
    {
        double b = Base(x, z);
        if (WorldSeedManager.GeneratorVersion >= 11) b = LiftLow(b);
        return (float)Coast(b);
    }

    public static float SiteGroundPublic(double x, double z) => SiteGround(x, z);

    public static float HeightD(double x, double z) => ApplyPonds(HeightNoPond(x, z), x, z);

    public static float HeightNoPondPublic(double x, double z) => HeightNoPond(x, z);

    static float HeightNoPond(double x, double z)
    {
        double baseHeight = Base(x, z);
        if (WorldSeedManager.GeneratorVersion >= 11) baseHeight = LiftLow(baseHeight);
        double b = Coast(baseHeight);
        double m = MaskWith(x, z, b);
        if (m <= 0) return (float)b;
        double w = Level(x, z) - DryBelow - BankDrop;
        double bed = BedDepth * m;
        if (WorldSeedManager.GeneratorVersion >= Gen13Mouth)
        {
            w = CoastSurface(w, b);
            bed *= S((b - WorldSettings.WaterY - 0.5) / 3.0);
        }
        return (float)Mix(b, w - bed, m);
    }
}
