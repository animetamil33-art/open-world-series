using Godot;

namespace OpenWorldSeries;

/// <summary>One harvestable tree: slot id, hp and wood yield. Logic port of the JS game.</summary>
public partial class ResourceGenerator : Node3D
{
    public int Id;
    public const int MaxHp = 8;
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

    // ---- generator 9: apple fruit (only apple trees from the spawn registry have these) ----
    /// <summary>How many fruit have been taken from this tree, oldest first.</summary>
    public bool ImportedVisual;
    public bool Registry;          // true for spawn-registry assets (apple trees), false for ordinary trees
    public int PickedApples;
    /// <summary>UTC ms when the next fruit comes back, 0 when nothing is regrowing.</summary>
    public long RegrowAtMs;
    /// <summary>The fruit meshes, in a fixed order derived from the tree id, so apple #k is the same
    /// apple after any reload.</summary>
    public System.Collections.Generic.List<MeshInstance3D> Apples;
    public int AppleTotal => Apples?.Count ?? 0;
    public int ApplesLeft => Mathf.Max(0, AppleTotal - PickedApples);

    /// <summary>Show exactly the fruit that has not been picked.</summary>
    public void RefreshApples()
    {
        if (Apples == null) return;
        for (int i = 0; i < Apples.Count; i++)
        {
            var m = Apples[i];
            if (m != null && GodotObject.IsInstanceValid(m)) m.Visible = i >= PickedApples;
        }
    }
}
