using Godot;

namespace OpenWorldSeries;

/// <summary>
/// Picks the visible biome from height, slope and the climate fields.
/// Visual only: it never changes terrain height, tree slots or saves.
/// Generator 8 and later blend biomes with smooth weights instead of hard
/// thresholds, so climates form large regions and their borders fade instead
/// of snapping from one palette to the next. Generators 1-7 keep the exact
/// original selection and colours.
/// </summary>
public static class BiomeGenerator
{
    // Phase 4: palettes pushed apart so the five biomes that actually occur
    // in this world read as distinct places. Selection logic below unchanged.
    private static readonly Color Sand = new("f1d69d");
    private static readonly Color Grass = new("63b94c");
    private static readonly Color ForestGreen = new("32865c");
    private static readonly Color PineGreen = new("2e8b79");
    private static readonly Color Dry = new("bdba58");
    private static readonly Color Rock = new("8b97b4");
    private static readonly Color Snow = new("e5f6ff");
    private static readonly Color Woodland = new("4f9f52");
    private static readonly Color Wetland = new("4c8a55");
    private static readonly Color SnowField = new("dcebf7");
    private static readonly Color SnowTundra = new("eef6fd");

    public static int BiomeCount => 11;

    /// <summary>Which palette slot the terrain shader should use. The shader knows 8 looks,
    /// so the newer biomes borrow the closest one; their own colour still comes through
    /// the vertex colour, which the shader multiplies.</summary>
    public static int ShaderIndex(Biome b) => b switch
    {
        Biome.Woodland => 1,
        Biome.Wetlands => 2,
        Biome.SnowRegion => WorldSeedManager.GeneratorVersion>=9 ? 6 : 1,
        _ => (int)b,
    };

    public static double MoistureAt(float x, float z)
    {
        return TerrainNoise.VNoise(x * 0.02 + 501, z * 0.02 + 907);
    }

    public static Biome BiomeAt(float x, float z, float h, float slope)
    {
        if(WorldSeedManager.GeneratorVersion>=8)
        {
            if(h<1.1f)return Biome.Beach;
            var w=Buf;Weights(x,z,h,slope,w);
            int best=0;for(int i=1;i<BiomeCount;i++)if(w[i]>w[best])best=i;
            return (Biome)best;
        }
        if(WorldSeedManager.GeneratorVersion>=2)
        {
            if(h<1.1f)return Biome.Beach;
            double temp=NewWorldTerrain.Temperature(x,z),moist=NewWorldTerrain.Moisture(x,z);
            if(WorldSeedManager.GeneratorVersion>=3)
            {
                float snowH=WorldSeedManager.GeneratorVersion>=5?92f:118f,rockH=WorldSeedManager.GeneratorVersion>=5?74f:100f;
                if(h>snowH||(h>36f&&temp<.32))return Biome.SnowPeaks;
                if(slope>.68f||h>rockH)return Biome.Rocky;
                if(temp>.59&&moist<.48)return Biome.Desert;
                if(temp<.38&&moist>.4)return Biome.PineForest;
                if(moist>.56)return Biome.Forest;
                if(moist<.34)return Biome.DryPlains;
                return Biome.Grassland;
            }
            if(h>44f||(h>24f&&temp<.35))return Biome.SnowPeaks;
            if(slope>.68f||h>36f)return Biome.Rocky;
            if(temp>.59&&moist<.48)return Biome.Desert;
            if(temp<.36&&moist>.4)return Biome.PineForest;
            if(moist>.56)return Biome.Forest;
            if(moist<.34)return Biome.DryPlains;
            return Biome.Grassland;
        }
        if (h > 34f) return Biome.SnowPeaks;
        if (slope > 0.62f || h > 22f) return Biome.Rocky;
        if (h < 1.2f) return Biome.Beach;
        double m = MoistureAt(x, z);
        if (m > 0.66 && h < 10f) return Biome.Forest;
        if (m > 0.55 && h >= 10f) return Biome.PineForest;
        if (m < 0.34) return Biome.DryPlains;
        return Biome.Grassland;
    }

    [System.ThreadStatic] private static float[] _wbuf;
    private static float[] Buf => _wbuf ??= new float[BiomeCount];

    private static float Ramp(float v, float a, float b) => Mathf.Clamp((v - a) / (b - a), 0f, 1f);

    /// <summary>Generator 8 climate weights, one per biome, each 0..1 and not yet normalised.
    /// Two low-frequency fields bias temperature and moisture so the climate itself comes in
    /// large regions instead of evenly scattered patches.</summary>
    public static void Weights(float x, float z, float h, float slope, float[] w)
    {
        // Climate comes mostly from a coarse field so regions are large, with a little
        // fine detail so the inside of a region is not flat.
        // b76: the climate fields are a function of LOGICAL position. At origin 0 that is the same
        // number as before, so every existing world looks identical; after a floating-origin rebase
        // it keeps the biome (and so the trees, plants and colours) at the same place instead of
        // letting it change as the player walks far enough for the origin to shift.
        float lx = x + (float)WorldOrigin.X, lz = z + (float)WorldOrigin.Z;
        float tC = (float)TerrainNoise.VNoise(lx * 0.0013 + 311, lz * 0.0013 + 97);
        float tF = (float)TerrainNoise.VNoise(lx * 0.006 + 131, lz * 0.006 + 257);
        float mC = (float)TerrainNoise.VNoise(lx * 0.0015 + 53, lz * 0.0015 + 701);
        float mF = (float)TerrainNoise.VNoise(lx * 0.007 + 811, lz * 0.007 + 409);
        float temp = 0.78f * tC + 0.22f * tF;
        float moist = 0.78f * mC + 0.22f * mF;

        float cold = Ramp(0.42f - temp, 0f, 0.26f);
        float hot = Ramp(temp - 0.52f, 0f, 0.26f);
        float wet = Ramp(moist - 0.48f, 0f, 0.30f);
        float damp = Ramp(moist - 0.34f, 0f, 0.30f);
        float dry = Ramp(0.44f - moist, 0f, 0.26f);
        float alpine = Ramp(h, 62f, 100f);
        float high = Ramp(h, 34f, 88f);
        float steep = Ramp(slope, 0.50f, 0.85f);
        float low = Ramp(6f - h, 0f, 4f);
        float flat = Ramp(0.22f - slope, 0f, 0.14f);
        float notAlpine = 1f - alpine;

        w[(int)Biome.Beach] = Ramp(1.6f - h, 0f, 0.7f);
        w[(int)Biome.SnowPeaks] = Mathf.Max(alpine, cold * 0.85f) * (0.55f + 0.45f * high);
        w[(int)Biome.SnowRegion] = cold * notAlpine * 0.95f;
        w[(int)Biome.Rocky] = Mathf.Max(steep * 1.40f, high * 1.15f) * (1f - alpine * 0.50f);
        w[(int)Biome.Desert] = hot * dry * 1.55f;
        w[(int)Biome.DryPlains] = dry * (1f - hot * 0.5f) * 0.95f;
        w[(int)Biome.Grassland] = (1f - wet) * (1f - dry) * (1f - cold * 0.6f);
        w[(int)Biome.Woodland] = damp * (1f - Ramp(moist - 0.62f, 0f, 0.18f)) * (1f - cold * 0.7f) * 0.95f;
        w[(int)Biome.Forest] = wet * (1f - cold) * 1.10f;
        w[(int)Biome.PineForest] = wet * cold * 1.25f + damp * cold * 0.85f;
        w[(int)Biome.Wetlands] = wet * low * flat * 1.45f;

        float sum = 0f;
        for (int i = 0; i < BiomeCount; i++) sum += w[i];
        if (sum <= 1e-6f) { for (int i = 0; i < BiomeCount; i++) w[i] = 0f; w[(int)Biome.Grassland] = 1f; return; }
        for (int i = 0; i < BiomeCount; i++) w[i] /= sum;
    }

    /// <summary>Ground colour for generator 8: the palette mixed by the climate weights.
    /// Weights are sharpened so a region's middle stays its own colour and only the
    /// boundary fades.</summary>
    public static Color GroundColorAt(float x, float z, float h, float slope)
    {
        if (WorldSeedManager.GeneratorVersion < 8) return GroundColor(BiomeAt(x, z, h, slope));
        // b150: no hard cut at the beach. Below 0.9 m the beach weight already saturates to pure sand, so the
        // hard return only put a step in the colour at exactly 1.1 m, which is the hard line along the top of
        // every beach. Letting the weights carry it blends sand into grass over the band.
        if (h < 0.55f) return Sand;
        var w = Buf;
        Weights(x, z, h, slope, w);
        float r = 0f, g = 0f, b = 0f, total = 0f;
        for (int i = 0; i < BiomeCount; i++)
        {
            float k = w[i] * w[i] * w[i];
            if (k <= 0f) continue;
            var c = PaletteFor((Biome)i);
            r += c.R * k; g += c.G * k; b += c.B * k; total += k;
        }
        if (total <= 1e-6f) return Grass;
        return new Color(r / total, g / total, b / total);
    }

    /// <summary>Generator 8 palette, including the rocky tint that older generators apply on top.</summary>
    public static Color PaletteFor(Biome b) => b switch
    {
        Biome.Rocky => new Color("7c859c"),
        Biome.Woodland => Woodland,
        Biome.Wetlands => Wetland,
        Biome.SnowRegion => WorldSeedManager.GeneratorVersion>=9 ? SnowTundra : SnowField,
        _ => GroundColor(b),
    };

    public static Color GroundColor(Biome b) => b switch
    {
        Biome.Beach => Sand,
        Biome.Desert => new Color("ecc47c"),
        Biome.Grassland => Grass,
        Biome.Forest => ForestGreen,
        Biome.PineForest => PineGreen,
        Biome.DryPlains => Dry,
        Biome.Rocky => Rock,
        Biome.SnowPeaks => Snow,
        Biome.Woodland => Woodland,
        Biome.Wetlands => Wetland,
        Biome.SnowRegion => SnowField,
        _ => Grass,
    };

    public static bool IsPine(Biome b) => b is Biome.PineForest or Biome.Rocky;
}
