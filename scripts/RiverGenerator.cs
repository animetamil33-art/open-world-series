using Godot;

namespace OpenWorldSeries;

/// <summary>
/// Rivers are NOT in this first playable: carving rivers needs terrain-height
/// changes, which would break save/collision parity with the delivered world.
/// This class is the documented seam where rivers will plug in later.
/// </summary>
public static class RiverGenerator
{
    public static bool HasRivers => false;
    public static Node3D Build() => new Node3D { Name = "Rivers(none yet)" };
}
