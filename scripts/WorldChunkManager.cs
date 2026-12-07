using Godot;

namespace OpenWorldSeries;

/// <summary>
/// Owns the preserved original square and streamed far-terrain tiles.
/// </summary>
public partial class WorldChunkManager : Node3D
{
    public WorldChunk MainChunk { get; private set; }

    public override void _Ready()
    {
        MainChunk = new WorldChunk(new Vector2I(0, 0));
        AddChild(MainChunk);

        var terrain = new MeshInstance3D
        {
            Name = "Terrain",
            Mesh = TerrainGenerator.Build(),
        };
        terrain.SetMeta("heightfield", true);
        MainChunk.AddChild(terrain);

        // Streamed far terrain (stage 2): 42x42 chunks load around the player
        // and unload behind them, so live far geometry stays bounded. The
        // original square above is untouched and shares lattice vertices with
        // the chunks exactly.
        MainChunk.AddChild(new FarTerrainStreamer { Name = "TerrainFar" });

        MainChunk.AddChild(WaterGenerator.Create());
    }
}
