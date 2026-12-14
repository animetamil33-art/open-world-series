using Godot;
using System.Linq;
using System.Threading.Tasks;

namespace OpenWorldSeries;

/// <summary>b126: create worlds through the real UI, then prove delete removes only the chosen one.</summary>
public partial class WorldPersistProbe : Node
{
    public Main Game;
    async Task F() => await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    static string Arg(string n){ foreach(var a in OS.GetCmdlineUserArgs()) if(a.StartsWith("--"+n+"=")) return a.Substring(n.Length+3); return ""; }
    static int _stage;

    void Dump(string tag)
    {
        var idx = WorldStore.LoadIndex();
        GD.Print($"OWSPERSIST {tag} count={idx.worlds.Count} current={idx.current}");
        foreach (var w in idx.worlds)
            GD.Print($"OWSPERSIST {tag} id={w.id} name='{w.name}' seed={w.seed} save={FileAccess.FileExists(WorldStore.WorldPath(w.id))} preview={FileAccess.FileExists(WorldPreview.PathFor(w.id))}");
    }

    public override async void _Ready()
    {
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        var ui = Game.Ui; string mode = Arg("owsmode");
        for(int i=0;i<10;i++)await F();
        bool inWorld = !ui.MenuRoot.Visible && !ui.WorldsRoot.Visible;

        if(inWorld)
        {
            // scene reloaded into a world
            var p = Game.PlayerNode;
            for(int i=0;i<200;i++){await F(); if(i>40 && Game.Streamer.Settled) break;}
            Game.DropSpawnCover();
            for(int i=0;i<12;i++)await F();
            var animals = GetTree().Root.FindChildren("*","Node3D",true,false).OfType<VillageAnimal>().ToArray();
            GD.Print($"OWSPERSIST loaded id={Game.CurrentWorld.id} name='{Game.CurrentWorld.name}' seed={Game.CurrentWorld.seed} pos=({p.Position.X:F1},{p.Position.Z:F1}) animals={animals.Length}");
            if(mode=="create"){ Game.SaveGame(); GD.Print("OWSPERSIST saved"); Dump("after-create"); }
            if(mode=="verify")
            {
                using(var img=Game.GetViewport().GetTexture().GetImage()) img.SavePng("/downloads/b126-survivor.png");
            }
            GetTree().Quit(0); return;
        }

        if(mode=="create")
        {
            Dump("before-create");
            if(!ui.WorldsRoot.Visible){ ui.PlayBtn.EmitSignal(BaseButton.SignalName.Pressed); for(int i=0;i<40;i++)await F(); }
            ui.WorldsNew.EmitSignal(BaseButton.SignalName.Pressed);
            for(int i=0;i<25;i++)await F();
            var s = ui.WorldSetup;
            s.WorldName.Text = Arg("name"); s.Seed.Text = Arg("seed");
            GD.Print($"OWSPERSIST creating name={s.WorldName.Text} seed={s.Seed.Text} error='{s.Error.Text}'");
            s.Save.EmitSignal(BaseButton.SignalName.Pressed);
            for(int i=0;i<220;i++)await F();
            return;
        }

        if(mode=="deleteall")
        {
            Dump("before-deleteall");
            ui.PlayBtn.EmitSignal(BaseButton.SignalName.Pressed);
            for(int i=0;i<60;i++)await F();
            var all = ui.WorldsList.GetChildren().OfType<WorldCard>().ToArray();
            GD.Print($"OWSPERSIST deleteall cards={all.Length}");
            for(int pass=0; pass<8; pass++)
            {
                var cur = ui.WorldsList.GetChildren().OfType<WorldCard>().ToArray();
                if(cur.Length==0) break;
                string idv = cur[cur.Length-1].GetMeta("world_id").AsString();
                Game.AskDeleteWorld(idv);
                for(int i=0;i<12;i++)await F();
                Game.ConfirmDeleteWorld();
                for(int i=0;i<25;i++)await F();
                Dump("after-one-more-delete");
            }
            Dump("after-deleteall");
            GetTree().Quit(0); return;
        }
        if(mode=="delete")
        {
            Dump("before-delete");
            ui.PlayBtn.EmitSignal(BaseButton.SignalName.Pressed);
            for(int i=0;i<90;i++)await F();
            Game.DropSpawnCover();
            for(int i=0;i<20;i++)await F();
            using(var img=Game.GetViewport().GetTexture().GetImage()) img.SavePng("/downloads/b126-worlds.png");
            var cards = ui.WorldsList.GetChildren().OfType<WorldCard>().ToArray();
            GD.Print($"OWSPERSIST cards={cards.Length} order={string.Join(",",cards.Select(c=>c.GetMeta("world_id").AsString()))}");
            if(cards.Length<2){ GD.Print("OWSPERSIST ABORT fewer than two cards"); GetTree().Quit(1); return; }
            var victim = cards.FirstOrDefault(c=>c.GetMeta("world_id").AsString()!=WorldStore.LoadIndex().current) ?? cards[cards.Length-1];
            string victimId = victim.GetMeta("world_id").AsString();
            var survivor = cards[0];
            string survivorId = survivor.GetMeta("world_id").AsString();
            GD.Print($"OWSPERSIST victim={victimId} survivor={survivorId}");

            // 1. KEEP must change nothing
            Game.AskDeleteWorld(victimId);
            for(int i=0;i<20;i++)await F();
            var dlg = ui.WorldsRoot.GetChildren().OfType<ConfirmationDialog>().FirstOrDefault(d=>d.Title=="Delete world");
            GD.Print($"OWSPERSIST dialog visible={(dlg!=null&&dlg.Visible)} ok='{dlg?.OkButtonText}' cancel='{dlg?.CancelButtonText}' focusSafe={(dlg!=null&&dlg.GetCancelButton().HasFocus())}");
            GD.Print($"OWSPERSIST dialogText='{(dlg!=null?dlg.DialogText.Replace("\n"," "):"")}'");
            using(var img=Game.GetViewport().GetTexture().GetImage()) img.SavePng("/downloads/b126-delete-confirm.png");
            if(dlg!=null) dlg.EmitSignal(ConfirmationDialog.SignalName.Canceled);
            for(int i=0;i<15;i++)await F();
            Dump("after-keep");

            // 2. DELETE for real
            Game.AskDeleteWorld(victimId);
            for(int i=0;i<15;i++)await F();
            var dlg2 = ui.WorldsRoot.GetChildren().OfType<ConfirmationDialog>().FirstOrDefault(d=>d.Title=="Delete world");
            if(dlg2!=null) dlg2.GetOkButton().EmitSignal(BaseButton.SignalName.Pressed); else Game.ConfirmDeleteWorld();
            for(int i=0;i<30;i++)await F();
            Dump("after-delete");
            GD.Print($"OWSPERSIST victimSaveGone={!FileAccess.FileExists(WorldStore.WorldPath(victimId))} victimPreviewGone={!FileAccess.FileExists(WorldPreview.PathFor(victimId))}");
            using(var img=Game.GetViewport().GetTexture().GetImage()) img.SavePng("/downloads/b126-after-delete.png");
            GetTree().Quit(0); return;
        }

        if(mode=="verify")
        {
            Dump("verify-before-load");
            ui.PlayBtn.EmitSignal(BaseButton.SignalName.Pressed);
            for(int i=0;i<60;i++)await F();
            for(int i=0;i<20;i++)await F();
            Game.DropSpawnCover();
            for(int i=0;i<15;i++)await F();
            using(var img=Game.GetViewport().GetTexture().GetImage()) img.SavePng("/downloads/b126-worlds.png");
            var cards = ui.WorldsList.GetChildren().OfType<WorldCard>().ToArray();
            string want = Arg("id");
            GD.Print($"OWSPERSIST verify cards={cards.Length} order={string.Join(",",cards.Select(c=>c.GetMeta("world_id").AsString()))} want={want}");
            var pick = cards.FirstOrDefault(c=>want!="" && c.GetMeta("world_id").AsString()==want) ?? cards.FirstOrDefault();
            if(pick!=null) pick.EmitSignal(BaseButton.SignalName.Pressed);
            for(int i=0;i<220;i++)await F();
        }
    }
}
