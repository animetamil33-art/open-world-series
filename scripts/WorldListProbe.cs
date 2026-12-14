using Godot;
using System.Linq;
using System.Threading.Tasks;

namespace OpenWorldSeries;

/// <summary>b128: scrolls the worlds list to the end and checks the last card clears the fixed buttons.</summary>
public partial class WorldListProbe : Node
{
    public Main Game;
    async Task F() => await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    static string Arg(string n){ foreach(var a in OS.GetCmdlineUserArgs()) if(a.StartsWith("--"+n+"=")) return a.Substring(n.Length+3); return ""; }

    public override async void _Ready()
    {
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        var ui = Game.Ui; string tag = Arg("owstag");
        for(int i=0;i<20;i++)await F();
        if(!ui.WorldsRoot.Visible){ ui.PlayBtn.EmitSignal(BaseButton.SignalName.Pressed); for(int i=0;i<40;i++)await F(); }
        var scroll = ui.WorldsRoot.FindChildren("*","ScrollContainer",true,false).OfType<ScrollContainer>().FirstOrDefault();
        var cards = ui.WorldsList.GetChildren().OfType<WorldCard>().ToArray();
        GD.Print($"OWSLIST tag={tag} cards={cards.Length} scrollMax={(scroll!=null?scroll.GetVScrollBar().MaxValue:0):F0} page={(scroll!=null?scroll.GetVScrollBar().Page:0):F0}");
        bool toTop = Arg("owstop")=="1";
        if(scroll!=null){ for(int i=0;i<10;i++)await F(); scroll.ScrollVertical = toTop?0:(int)scroll.GetVScrollBar().MaxValue; for(int i=0;i<15;i++)await F(); }
        Game.DropSpawnCover();
        for(int i=0;i<10;i++)await F();
        var last = cards.LastOrDefault();
        if(last!=null && scroll!=null)
        {
            var cardRect = last.GetGlobalRect();
            var scrollRect = scroll.GetGlobalRect();
            var backRect = ui.WorldsBack.GetGlobalRect();
            var newRect = ui.WorldsNew.GetGlobalRect();
            var delRect = last.DeleteButton.GetGlobalRect();
            GD.Print($"OWSLIST card={cardRect} scroll={scrollRect}");
            GD.Print($"OWSLIST cardInsideScroll={scrollRect.Encloses(cardRect)} cardHitsFooter={cardRect.Intersects(backRect)||cardRect.Intersects(newRect)} deleteInsideScroll={scrollRect.Encloses(delRect)} deleteHitsFooter={delRect.Intersects(backRect)||delRect.Intersects(newRect)}");
        }
        using(var img=Game.GetViewport().GetTexture().GetImage()) img.SavePng($"/downloads/b128-list-{tag}.png");
        GetTree().Quit(0);
    }
}
