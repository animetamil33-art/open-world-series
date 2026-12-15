using Godot;
using System;

namespace OpenWorldSeries;

/// <summary>--owsmenuart: takes candidate stills of his own city for the home screen, HUD off.</summary>
public partial class MenuArtProbe : Node
{
    public OpenWorldSeries.Main Game;
    private int _f;

    public override void _Process(double delta)
    {
        _f++;
        var p = Game.PlayerNode;
        if (_f == 8 && Game.Ui != null) Game.Ui.Visible = false;
        if (_f >= 12 && _f <= 15)
        {
            p.Position = new Vector3(1.7f, MapImport.HeightAt(1.7f, 40f) + WorldSettings.EyeHeight, 40f);
            p.Yaw = 0f; p.Pitch = 0f;
            if (_f == 15) Shot("street");
        }
        if (_f >= 18 && _f <= 21)
        {
            p.Position = new Vector3(1.7f, 60f, 40f); p.Yaw = 0f; p.Pitch = -0.20f;
            if (_f == 21) Shot("over");
        }
        if (_f >= 24 && _f <= 27)
        {
            p.Position = new Vector3(1.7f, 46f, 200f); p.Yaw = 0f; p.Pitch = -0.14f;
            if (_f == 27) Shot("back");
        }
        if (_f > 32) GetTree().Quit();
    }

    private void Shot(string name)
    {
        using var im = Game.GetViewport().GetTexture().GetImage();
        im.SavePng("/downloads/city-art-" + name + ".png");
        GD.Print($"OWSMENUART saved /downloads/city-art-{name}.png at ({Game.PlayerNode.Position.X:F1},{Game.PlayerNode.Position.Y:F1},{Game.PlayerNode.Position.Z:F1}) yaw={Game.PlayerNode.Yaw:F2} pitch={Game.PlayerNode.Pitch:F2} size={im.GetWidth()}x{im.GetHeight()}");
    }
}
