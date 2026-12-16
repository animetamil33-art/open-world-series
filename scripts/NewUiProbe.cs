using Godot;
using System;

namespace OpenWorldSeries;

/// <summary>--owsnewui: photographs the shipped city HUD, the pause menu and the front menu, and prints which
/// Open World Series widgets still exist as nodes at all.</summary>
public partial class NewUiProbe : Node
{
    public OpenWorldSeries.Main Game;
    private int _frames;

    public override void _Process(double delta)
    {
        _frames++;
        if (_frames == 40)
        {
            var ui = Game.Ui;
            GD.Print($"OWSNEWUI nodes chop={ui.ChopBtn != null} craft={ui.CraftBtn != null} hotbar={ui.Hotbar != null} " +
                     $"health={ui.Health != null} hunger={ui.Hunger != null} reticle={ui.Reticle != null} wood={ui.WoodLabel != null} " +
                     $"coords={ui.CoordinatesLabel != null} day={ui.DayLabel != null} fly={ui.FlyBtn != null} down={ui.DownBtn != null}");
            GD.Print($"OWSNEWUI shown backpack={ui.BackpackRoot?.Visible} jump={ui.JumpBtn?.Visible} gear={ui.GearBtn?.Visible} " +
                     $"map={ui.Map?.Visible} clock={ui.ClockPanel?.Visible} time='{ui.TimeLabel?.Text}'");
            Shot("hud");
        }
        if (_frames == 50)
        {
            foreach (var q in new[] { "low", "high", "ultra" })
            {
                Game.SetQualityForProbe(q);
                GD.Print($"OWSNEWUI quality={q} scaling3d={Game.GetViewport().Scaling3DScale:F2} sunShadow={Game.Sun.ShadowEnabled} " +
                         $"shadowDist={Game.Sun.DirectionalShadowMaxDistance:F0}");
            }
            Game.SetQualityForProbe("high");
        }
        if (_frames == 60) { Game.Ui.PauseRoot.Visible = true; Game.Ui.SettingsRoot.Visible = false; }
        if (_frames == 66) Shot("pause");
        if (_frames == 70) { Game.Ui.PauseRoot.Visible = false; Game.Ui.SettingsRoot.Visible = true; }
        if (_frames == 78) Shot("settings");
        if (_frames == 82) { Game.Ui.SettingsRoot.Visible = false; Game.Ui.PauseRoot.Visible = true; }
        if (_frames == 84) { Game.Ui.GameExitDlg.Visible = true; }
        if (_frames == 88) { Shot("exitgame"); Game.Ui.GameExitDlg.Visible = false; Game.Ui.PauseRoot.Visible = false; Game.SetState(GameState.Menu); }
        if (_frames == 95) { Shot("menu"); GD.Print("OWSNEWUI done"); GetTree().Quit(); }
        if (_frames > 130) GetTree().Quit();
    }

    private void Shot(string name)
    {
        using var im = Game.GetViewport().GetTexture().GetImage();
        im.SavePng("/downloads/city-ui-" + name + ".png");
        GD.Print($"OWSNEWUI saved /downloads/city-ui-{name}.png");
    }
}
