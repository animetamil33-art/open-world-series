using Godot;

namespace OpenWorldSeries;

/// <summary>Orchestrates chunk, water and vegetation generation.</summary>
public partial class WorldGenerator : Node3D
{
    public WorldChunkManager Chunks { get; private set; }
    public VegetationGenerator Vegetation { get; private set; }

    public override void _Ready()
    {
        Chunks = new WorldChunkManager { Name = "Chunks" };
        AddChild(Chunks);
        Vegetation = new VegetationGenerator { Name = "Vegetation" };
        AddChild(Vegetation);
        AddChild(RiverGenerator.Build());
    }
}
