using Godot;

namespace OpenWorldSeries;

/// <summary>One chunk of world geometry. v1 world is a single chunk.</summary>
public partial class WorldChunk : Node3D
{
    public Vector2I Coord { get; }
    public WorldChunk(Vector2I coord) { Coord = coord; Name = $"Chunk_{coord.X}_{coord.Y}"; }
}
