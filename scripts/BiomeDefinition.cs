using Godot;

namespace OpenWorldSeries;

public enum Biome { Beach, Grassland, Forest, PineForest, DryPlains, Rocky, SnowPeaks, Desert, Woodland, Wetlands, SnowRegion }

/// <summary>Colors and vegetation mood for one biome.</summary>
public sealed class BiomeDefinition
{
    public Biome Kind;
    public Color GroundColor;
    public bool TreesArePine;

    public BiomeDefinition(Biome kind, Color ground, bool pine)
    {
        Kind = kind; GroundColor = ground; TreesArePine = pine;
    }
}
