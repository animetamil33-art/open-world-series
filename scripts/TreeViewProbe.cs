using Godot;

namespace OpenWorldSeries;

/// <summary>--owstreetrees: stand on the pavement and look along the verge, so the street trees and the verge behind
/// them are both in the frame. Also takes a frame out at a wooded stand, where the map's own trees were replaced.</summary>
public partial class TreeViewProbe : Node
{
    public OpenWorldSeries.Main Game;
    private int _f;

    public override void _Process(double delta)
    {
        _f++;
        if (_f == 24)
        {
            // on the pavement of the street at x = -120, looking up the street: trees on both verges ahead
            float px = -120f + StreetBuilder.RoadHalf + StreetBuilder.PavementWidth * 0.5f;
            float gy = StreetBuilder.SurfaceY(px, 24f) + WorldSettings.EyeHeight;
            Game.PlayerNode.Position = new Vector3(px, gy, 24f);
            Game.PlayerNode.Yaw = 0f;
            Game.PlayerNode.Pitch = -0.03f;
            GD.Print($"OWSTREEVIEW street stand=({px:F1},{gy:F2},40)");
        }
        if (_f == 46)
        {
            using var im = Game.GetViewport().GetTexture().GetImage();
            im.SavePng("/downloads/street-trees.png");
            GD.Print("OWSTREEVIEW saved street-trees");
        }
        if (_f == 50)
        {
            // out at a stand of the map's own trees, to check the replacement up close
            float x = -577f, z = 235f + 26f;
            float gy = MapImport.HeightAt(x, z) + WorldSettings.EyeHeight;
            Game.PlayerNode.Position = new Vector3(x, gy, z);
            Game.PlayerNode.Yaw = 0f;
            Game.PlayerNode.Pitch = 0.02f;
            GD.Print($"OWSTREEVIEW wood stand=({x:F1},{gy:F2},{z:F1})");
        }
        if (_f == 62)
        {
            using var im = Game.GetViewport().GetTexture().GetImage();
            im.SavePng("/downloads/wood-trees.png");
            GD.Print("OWSTREEVIEW saved wood-trees");
        }
        if (_f == 68) GetTree().Quit();
    }
}
