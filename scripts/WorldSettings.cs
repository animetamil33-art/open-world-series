namespace OpenWorldSeries;

/// <summary>Shared world constants (port of the JS v0.4.0 values).</summary>
public static class WorldSettings
{
    public const float WorldSize = 420f;     // one mesh, edge to edge
    public const int Segments = 140;
    public const float EyeHeight = 1.7f;
    public const float Reach = 4.2f;
    public const float ToolReach = 2.6f, HandReach = 2.1f;   // how far a swing actually connects
    public const int WoodNeed = 5;
    public const float MoveSpeed = 7.0f;
    public const int TreeSlots = 170;
    public const float WaterY = -0.6f;
    public const float PlayLimit = WorldSize * 0.48f;
    public const float Gen6PlayLimit = 119700f; // generator 6 bound (2850 chunks); floating origin not implemented yet
    public const float FarPlayLimit = 32700f; // numerical safety boundary, not an endless-world claim
}
