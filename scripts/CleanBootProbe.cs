using Godot;
using System;

namespace OpenWorldSeries;

/// <summary>--owscleanboot: the shipped boot path with nothing forced. Prints which world opened, the map that
/// is under it, the player's coordinates and which HUD widgets are on screen, then photographs it.</summary>
public partial class CleanBootProbe : Node
{
    public OpenWorldSeries.Main Game;
    private int _frames;
    private bool _shot;
    private Vector3 _keep;

    public override void _Process(double delta)
    {
        _frames++;
        if (_frames == 30 || _frames == 90)
        {
            var p = Game.PlayerNode;
            var city = Game.GetNodeOrNull<CityTiles>("World/City");
            var w = Game.CurrentWorld;
            GD.Print($"OWSCLEAN f={_frames} state={Game.State} cityActive={CityWorld.Active} mapActive={MapImport.Active} " +
                     $"mapPath='{(w != null ? w.mapPath : "")}' world='{w?.name}' id='{w?.id}' gen={w?.generator} seed={w?.seed} " +
                     $"spawnVersion={w?.spawnVersion} spawn=({w?.spawnX:F1},{w?.spawnZ:F1}) " +
                     $"player=({p.Position.X:F1},{p.Position.Y:F1},{p.Position.Z:F1}) " +
                     $"tiles={city?.VisiblePieces} tris={city?.VisibleTriangles} totalTiles={city?.TriangleCount} " +
                     $"car={Game.GetNodeOrNull<CityCar>("CityCar") != null} traffic={Game.GetNodeOrNull<CityTraffic>("CityTraffic") != null} " +
                     $"people={Game.GetNodeOrNull<CityPeople>("CityPeople") != null}");
            var probe = new Vector2[]{ new(-186f,-20f), new(-186f,-14f), new(-180f,-11.5f), new(-300f,0f), new(0f,0f), new(-190f,0f), new(-200f,10f) };
            var sb = new System.Text.StringBuilder();
            foreach (var v in probe) sb.Append($"({v.X:F0},{v.Y:F0})={MapImport.HeightAt(v.X, v.Y):F1} ");
            var car = Game.GetNodeOrNull<CityCar>("CityCar");
            if (car != null && Game.PlayerNode != null)
            {
                float d0 = new Vector2(car.CarX - Game.PlayerNode.Position.X, car.CarZ - Game.PlayerNode.Position.Z).Length();
                GD.Print($"OWSCLEAN car far d={d0:F1}m enter={car.EnterVisible} getout={car.GetOutVisible}");
            }
            GD.Print($"OWSCLEAN heights mapActive={MapImport.Active} {sb} playerY={Game.PlayerNode.Position.Y:F2}");
            var ui = Game.Ui;
            if (ui != null)
                GD.Print($"OWSCLEAN ui menu={ui.MenuRoot?.Visible} worlds={ui.WorldsRoot?.Visible} chop={ui.ChopBtn?.Visible} " +
                         $"hotbar={ui.Hotbar?.Visible} health={ui.Health?.Visible} hunger={ui.Hunger?.Visible} " +
                         $"wood={ui.WoodLabel?.Visible} craft={ui.CraftBtn?.Visible}");
        }
        if (_frames == 60)
        {
            var car2 = Game.GetNodeOrNull<CityCar>("CityCar");
            if (car2 != null) { _keep = Game.PlayerNode.Position; Game.PlayerNode.Position = new Vector3(car2.CarX + 5f, _keep.Y, car2.CarZ); }
        }
        if (_frames == 70)
        {
            var car2 = Game.GetNodeOrNull<CityCar>("CityCar");
            GD.Print($"OWSCLEAN car near d=5.0m enter={car2?.EnterVisible} getout={car2?.GetOutVisible}");
        }
        if (_frames == 80) Game.PlayerNode.Position = _keep;
        if (!_shot && _frames >= 90)
        {
            _shot = true;
            using var im = GetViewport().GetTexture().GetImage();
            im.SavePng("/downloads/city-cleanboot.png");
            GD.Print("OWSCLEAN saved /downloads/city-cleanboot.png");
            GetTree().Quit();
        }
        if (_frames > 130) GetTree().Quit();
    }
}
