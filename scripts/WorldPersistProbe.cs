using Godot;
using System.Linq;
using System.Threading.Tasks;

namespace OpenWorldSeries;

/// <summary>Creates worlds through the real UI and proves they survive a process restart.</summary>
public partial class WorldPersistProbe : Node
{
    public Main Game;
    async Task F() => await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    static string Arg(string n){ foreach(var a in OS.GetCmdlineUserArgs()) if(a.StartsWith("--"+n+"=")) return a.Substring(n.Length+3); return ""; }

    public override async void _Ready()
    {
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        var ui = Game.Ui; string mode = Arg("owsmode");
        for(int i=0;i<8;i++)await F();

        bool atMenu = ui.MenuRoot.Visible;
        if(!atMenu && Game.CurrentWorld != null)
        {
            var p = Game.PlayerNode;
            for(int i=0;i<200;i++){await F(); if(i>40 && Game.Streamer.Settled) break;}
            Game.DropSpawnCover();
            for(int i=0;i<10;i++)await F();
            var animals = GetTree().Root.FindChildren("*","Node3D",true,false).OfType<VillageAnimal>().ToArray();
            GD.Print($"OWSPERSIST inworld id={Game.CurrentWorld.id} name={Game.CurrentWorld.name} seed={Game.CurrentWorld.seed} mode={Game.CurrentWorld.mode} diff={Game.CurrentWorld.difficulty} pos=({p.Position.X:F1},{p.Position.Z:F1}) animals={animals.Length} species={string.Join("/",animals.Select(a=>a.Species).Distinct())}");
            using(var img=Game.GetViewport().GetTexture().GetImage()) img.SavePng($"/downloads/b126-inworld-{Game.CurrentWorld.seed}.png");
            if(mode=="create"){ Game.SaveGame(); GD.Print("OWSPERSIST saved"); }
            GetTree().Quit(0); return;
        }

        if(mode=="create")
        {
            if(!atMenu){ Game.SetState(GameState.Menu); for(int i=0;i<20;i++)await F(); }
            GD.Print($"OWSPERSIST menuVisible={ui.MenuRoot.Visible}");
            ui.PlayBtn.EmitSignal(BaseButton.SignalName.Pressed);
            for(int i=0;i<16;i++)await F();
            ui.WorldsNew.EmitSignal(BaseButton.SignalName.Pressed);
            for(int i=0;i<16;i++)await F();
            var s = ui.WorldSetup;
            s.WorldName.Text = Arg("name"); s.Seed.Text = Arg("seed");
            GD.Print($"OWSPERSIST creating name={s.WorldName.Text} seed={s.Seed.Text}");
            s.Save.EmitSignal(BaseButton.SignalName.Pressed);
            for(int i=0;i<20;i++)await F();
            GD.Print($"OWSPERSIST afterTap error='{s.Error.Text}' visible={s.Visible}");
            for(int i=0;i<200;i++)await F();
            return;
        }

        if(mode=="delete")
        {
            var idx0 = WorldStore.LoadIndex();
            if(idx0.worlds.Count < 3)
            {
                var a=WorldStore.CreateNew(idx0,11111,"Keep");WorldStore.SaveIndex(idx0);
                var b=WorldStore.CreateNew(idx0,22222,"Junk");WorldStore.SaveIndex(idx0);
                Game.PopulateWorldsForProbe();
                idx0 = WorldStore.LoadIndex();
                GD.Print($"OWSPERSIST seeded {a.name}#{a.seed} and {b.name}#{b.seed}");
            }
            GD.Print($"OWSPERSIST before worlds={idx0.worlds.Count} names={string.Join(",",idx0.worlds.Select(w=>w.name+"#"+w.seed))}");
            for(int i=0;i<10;i++)await F();
            ui.PlayBtn.EmitSignal(BaseButton.SignalName.Pressed);
            for(int i=0;i<45;i++)await F();
            using(var img=Game.GetViewport().GetTexture().GetImage()) img.SavePng("/downloads/b126-worlds.png");
            var cards = ui.WorldsList.GetChildren().OfType<WorldCard>().ToArray();
            GD.Print($"OWSPERSIST cards={cards.Length}");
            var junk = cards[cards.Length-1];
            string junkId = junk.GetMeta("world_id").AsString();
            GD.Print($"OWSPERSIST tapping delete on id={junkId} cardText={junk.Text}");
            Game.AskDeleteWorld(junkId);
            for(int i=0;i<25;i++)await F();
            using(var img=Game.GetViewport().GetTexture().GetImage()) img.SavePng("/downloads/b126-delete-confirm.png");
            var dlg = ui.WorldsRoot.GetChildren().OfType<ConfirmationDialog>().FirstOrDefault(d=>d.Title=="Delete world");
            GD.Print($"OWSPERSIST dialog visible={(dlg!=null && dlg.Visible)} text='{(dlg!=null?dlg.DialogText.Replace("\n"," "):"")}' focusSafe={(dlg!=null && dlg.GetCancelButton().HasFocus())}");
            if(dlg!=null) GD.Print($"OWSPERSIST dialogOk='{dlg.OkButtonText}' cancel='{dlg.CancelButtonText}'");
            Game.ConfirmDeleteWorld();
            for(int i=0;i<30;i++)await F();
            using(var img=Game.GetViewport().GetTexture().GetImage()) img.SavePng("/downloads/b126-after-delete.png");
            var idx1 = WorldStore.LoadIndex();
            GD.Print($"OWSPERSIST after worlds={idx1.worlds.Count} names={string.Join(",",idx1.worlds.Select(w=>w.name+"#"+w.seed))} junkFileGone={!FileAccess.FileExists(WorldStore.WorldPath(junkId))}");
            GetTree().Quit(0); return;
        }
        if(mode=="list")
        {
            var idx = WorldStore.LoadIndex();
            GD.Print($"OWSPERSIST index worlds={idx.worlds.Count} current={idx.current}");
            foreach(var w in idx.worlds)
                GD.Print($"OWSPERSIST world id={w.id} name='{w.name}' seed={w.seed} mode={w.mode} diff={w.difficulty} saveFile={FileAccess.FileExists(WorldStore.WorldPath(w.id))}");
            ui.PlayBtn.EmitSignal(BaseButton.SignalName.Pressed);
            for(int i=0;i<25;i++)await F();
            using(var img=Game.GetViewport().GetTexture().GetImage()) img.SavePng("/downloads/b126-worlds.png");
            var target = idx.worlds[0];
            GD.Print($"OWSPERSIST loading id={target.id} seed={target.seed}");
            var card = ui.WorldsList.GetChildren().OfType<WorldCard>().FirstOrDefault();
            GD.Print($"OWSPERSIST cards={ui.WorldsList.GetChildren().OfType<WorldCard>().Count()}");
            if(card!=null) card.EmitSignal(BaseButton.SignalName.Pressed);
            for(int i=0;i<220;i++)await F();
        }
    }
}
