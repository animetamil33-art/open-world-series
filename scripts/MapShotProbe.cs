using Godot;

namespace OpenWorldSeries;

/// <summary>--owsnewmap: two stills of the new map from the air, one across the street grid and one toward the sea,
/// so the world can be judged as a whole rather than from one street corner.</summary>
public partial class MapShotProbe : Node
{
    public OpenWorldSeries.Main Game;
    private int _f;

    public override void _Process(double delta)
    {
        _f++;
        var pl = Game?.PlayerNode;
        if (pl == null) { if (_f > 60) GetTree().Quit(); return; }
        if (_f == 3)
        {
            pl.Position = new Vector3(0f, 240f, -300f);
            pl.Yaw = Mathf.Pi;   // looking north up the grid, city centre within the cull range
            pl.Pitch = -0.34f;
            pl.MoveX = 0f; pl.MoveY = 0f;
            GD.Print($"OWSMAPSHOT grid pos=({pl.Position.X:F0},{pl.Position.Y:F0},{pl.Position.Z:F0})");
        }
        if (_f == 5)
        {
            using var im = Game.GetViewport().GetTexture().GetImage();
            im.SavePng("/downloads/map2-grid.png");
            GD.Print("OWSMAPSHOT saved grid");
        }
        if (_f == 6)
        {
            pl.Position = new Vector3(-300f, 210f, 620f);
            pl.Yaw = Mathf.Atan2(-0.15f, -1f);
            pl.Pitch = -0.22f;
            GD.Print($"OWSMAPSHOT sea pos=({pl.Position.X:F0},{pl.Position.Y:F0},{pl.Position.Z:F0})");
        }
        if (_f == 8)
        {
            using var im = Game.GetViewport().GetTexture().GetImage();
            im.SavePng("/downloads/map2-sea.png");
            GD.Print("OWSMAPSHOT saved sea");
        }
        if (_f == 10) GetTree().Quit();
    }
}
