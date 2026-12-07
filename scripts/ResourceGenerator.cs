using Godot;

namespace OpenWorldSeries;

/// <summary>One harvestable tree: slot id, hp and wood yield. Logic port of the JS game.</summary>
public partial class ResourceGenerator : Node3D
{
    public int Id;
    public const int MaxHp = 3;
    /// <summary>UTC ms when the tree was felled, 0 while standing. Drives regrowth.</summary>
    public long FelledAtMs;
    private int _hp = MaxHp;
    public StaticBody3D SolidTrunk;
    public int Hp
    {
        get => _hp;
        set { _hp = value; if (SolidTrunk != null) SolidTrunk.CollisionLayer = value > 0 ? 1u : 0u; }
    }
    public float X, Z;
    public float Shake;
    public Node3D Visual;

    public const int WoodPerTree = 3;
}
