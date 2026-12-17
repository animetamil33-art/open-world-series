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
        if (_f == 10)
        {
            // on the carriageway of the east-west street at z = 250, at eye height, looking down the street
            float g = MapImport.HeightAt(0f, 250f);
            pl.Position = new Vector3(0f, g + WorldSettings.EyeHeight + 0.02f, 250f);
            pl.Yaw = -Mathf.Pi * 0.5f;   // looking along +x
            pl.Pitch = -0.04f;
            GD.Print($"OWSMAPSHOT street pos=({pl.Position.X:F1},{pl.Position.Y:F2},{pl.Position.Z:F1}) ground={g:F2}");
        }
        if (_f == 14) { using var im2 = Game.GetViewport().GetTexture().GetImage(); im2.SavePng("/downloads/map2-street.png"); GD.Print("OWSMAPSHOT saved street"); }
        if (_f == 18) GetTree().Quit();
    }
}
