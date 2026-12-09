using Godot;

namespace OpenWorldSeries;

/// <summary>
/// Picks the visible biome from height, slope and a moisture noise field.
/// Visual only: it never changes terrain height, tree slots or saves.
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

    public static double MoistureAt(float x, float z)
    {
        return TerrainNoise.VNoise(x * 0.02 + 501, z * 0.02 + 907);
    }

    public static Biome BiomeAt(float x, float z, float h, float slope)
    {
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
        _ => Grass,
    };

    public static bool IsPine(Biome b) => b is Biome.PineForest or Biome.Rocky;
}
