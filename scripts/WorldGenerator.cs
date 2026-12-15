using Godot;

namespace OpenWorldSeries;

/// <summary>Orchestrates chunk, water and vegetation generation.</summary>
public partial class WorldGenerator : Node3D
{
    public WorldChunkManager Chunks { get; private set; }
    public VegetationGenerator Vegetation { get; private set; }

    public override void _Ready()
    {
        if (CityWorld.Active)
        {
            // his city is already modelled: no procedural terrain, no scatter, no rivers under it
            Vegetation = new VegetationGenerator { Name = "Vegetation" };
            AddChild(Vegetation);
            AddChild(new CityTiles { Name = "City" });
            return;
        }
        Chunks = new WorldChunkManager { Name = "Chunks" };
        AddChild(Chunks);
        Vegetation = new VegetationGenerator { Name = "Vegetation" };
        AddChild(Vegetation);
        AddChild(RiverGenerator.Build());
    }
}
