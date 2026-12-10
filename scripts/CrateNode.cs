using Godot;

namespace OpenWorldSeries;

/// <summary>b88: a wooden crate standing inside a ruin. It is a solid body, so the player cannot walk
/// through it, and one hit opens it and hands over its loot. What it holds is fixed by the world seed
/// and the square it stands in, and the ruin rebuilds it in the same state for the rest of the session.</summary>
public partial class CrateNode : StaticBody3D
{
    public bool Opened;
    public int LootWood, LootStone, LootStick;
    public Node3D Lid;
    public string Key = "";

    /// <summary>Lid swings open, so an emptied crate still reads as emptied when the player comes back.</summary>
    public void SetOpened()
    {
        Opened = true;
        if (Lid == null || !GodotObject.IsInstanceValid(Lid)) return;
        Lid.Position = new Vector3(0, 0.70f, -0.40f);
        Lid.Rotation = new Vector3(-1.9f, 0, 0);
    }
}
