using Godot;
using System.Linq;
using System.Threading.Tasks;

namespace OpenWorldSeries;

/// <summary>Drives title -> WORLDS -> CREATE WORLD with real taps, then frames the world each choice spawns.</summary>
public partial class WorldSetupProbe : Node
{
    public Main Game;
    int errors, passes;
    const int CaseSeed = 424242;
    async Task F() => await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    void Check(bool pass, string fact)
    { if(pass)passes++; else errors++; GD.Print($"OWSSETUP {(pass?"PASS":"FAIL")} {fact}"); }
    static string Arg(string name)
    { foreach(var a in OS.GetCmdlineUserArgs()) if(a.StartsWith("--"+name+"=")) return a.Substring(name.Length+3); return ""; }

    public override async void _Ready()
    {
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        var ui = Game.Ui;
        string kase = Arg("owscase");
        for(int i=0;i<8;i++)await F();

        if(kase.Length>0 && Game.CurrentWorld!=null && Game.CurrentWorld.seed==CaseSeed)
        {
            var p=Game.PlayerNode;
            var st=Game.Streamer;
            for(int i=0;i<200;i++){await F(); if(i>40 && st.Settled && st.HasCompleteCoverage(new(p.Position.X,p.Position.Z)))break;}
            Game.DropSpawnCover();
            for(int i=0;i<12;i++)await F();
            var spawnW=new Vector2(p.Position.X+(float)WorldOrigin.X,p.Position.Z+(float)WorldOrigin.Z);
            var trunks=Game.Streamer.TrunkList();
            int within=trunks.Count(t=>(t.at-spawnW).Length()<=40f);
            int within20=trunks.Count(t=>(t.at-spawnW).Length()<=20f);
            GD.Print($"OWSSETUP case={kase} mode={Game.CurrentWorld.mode} difficulty={Game.CurrentWorld.difficulty} seed={Game.CurrentWorld.seed} spawn=({p.Position.X:F1},{p.Position.Y:F1},{p.Position.Z:F1}) settled={st.Settled}");
            GD.Print($"OWSSETUP case={kase} trees40={within} trees20={within20} treesStreamed={trunks.Count}");
            using(var img=Game.GetViewport().GetTexture().GetImage()) img.SavePng($"/downloads/b122-spawn-{kase}.png");
            GD.Print($"OWSSETUPDONE case={kase} pass={passes} fail={errors}");
            GetTree().Quit(errors==0?0:1);
            return;
        }

        Check(ui.WorldsRoot.Visible && !ui.MenuRoot.Visible, "game boots to the WORLDS list");
        ui.WorldsBack.EmitSignal(BaseButton.SignalName.Pressed);
        for(int i=0;i<15;i++)await F();
        Check(ui.MenuRoot.Visible && !ui.WorldsRoot.Visible, "BACK from the list reaches the title menu");
        ui.PlayBtn.EmitSignal(BaseButton.SignalName.Pressed);
        for(int i=0;i<20;i++)await F();
        Check(ui.WorldsRoot.Visible, "WORLDS opens from a tap on the menu");
        ui.WorldsNew.EmitSignal(BaseButton.SignalName.Pressed);
        for(int i=0;i<20;i++)await F();
        var s = ui.WorldSetup;
        Check(s.Visible, "CREATE WORLD opens from a tap on NEW WORLD");
        Check(!string.IsNullOrWhiteSpace(s.Seed.Text), "seed box arrives pre-filled so a tap-through accepts it");
        Check(s.Mode.Selected==0 && s.Difficulty.Selected==1, "defaults arrive on Survival and Normal");
        for(int i=0;i<6;i++)await F();
        using(var img=Game.GetViewport().GetTexture().GetImage()) img.SavePng("/downloads/b122-setup.png");

        if(kase.Length>0)
        {
            s.Seed.Text=CaseSeed.ToString();
            s.Mode.Select(kase=="creative"?1:0);
            s.Difficulty.Select(kase=="easy"?0:kase=="hard"?2:1);
            await F();
            GD.Print($"OWSSETUP creating case={kase} mode={s.Mode.Selected} difficulty={s.Difficulty.Selected} seed={s.Seed.Text} difficultyEnabled={!s.Difficulty.Disabled}");
            s.Save.EmitSignal(BaseButton.SignalName.Pressed);
            for(int i=0;i<200;i++)await F();
        }
        GD.Print($"OWSSETUPDONE pass={passes} fail={errors}");
        if(kase.Length==0)GetTree().Quit(errors==0?0:1);
    }
}
