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

        // The preserved spawn square is baked once for LOGICAL 0, so it must be generated with the
        // origin temporarily cleared even when a save loads at a moved origin.
        double ox = WorldOrigin.X, oz = WorldOrigin.Z;
        WorldOrigin.Reset();
        var terrain = new MeshInstance3D
        {
            Name = "Terrain",
            Mesh = TerrainGenerator.Build(),
        };
        var water = WorldSeedManager.GeneratorVersion >= 10 ? WaterSurface.BuildMain() : null;
        WorldOrigin.Set(ox, oz);
        terrain.SetMeta("heightfield", true);
        MainChunk.AddChild(terrain);
        if (water != null) MainChunk.AddChild(water);

        // Streamed far terrain (stage 2): 42x42 chunks load around the player
        // and unload behind them, so live far geometry stays bounded. The
        // original square above is untouched and shares lattice vertices with
        // the chunks exactly.
        MainChunk.AddChild(new FarTerrainStreamer { Name = "TerrainFar" });

        MainChunk.AddChild(WaterGenerator.Create());
    }

    /// <summary>Generator 7 rebase: the spawn square moves with the logical origin and every streamed
    /// tile is rebuilt for the new origin.</summary>
    public void RebaseShift(double sx, double sz)
    {
        var terrain = MainChunk.GetNodeOrNull<Node3D>("Terrain");
        if (terrain != null) terrain.Position -= new Vector3((float)sx, 0f, (float)sz);
        MainChunk.GetNode<FarTerrainStreamer>("TerrainFar").Rebase();
    }
}
