using Godot;
using System.Linq;
using System.Threading.Tasks;

namespace OpenWorldSeries;

/// <summary>b127: frames whatever the game opens on, then the path back to the title menu.</summary>
public partial class BootProbe : Node
{
    public Main Game;
    async Task F() => await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    static string Arg(string n){ foreach(var a in OS.GetCmdlineUserArgs()) if(a.StartsWith("--"+n+"=")) return a.Substring(n.Length+3); return ""; }

    public override async void _Ready()
    {
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        var ui = Game.Ui; string tag = Arg("owstag");
        for(int i=0;i<25;i++)await F();
        var cards = ui.WorldsList.GetChildren().OfType<WorldCard>().ToArray();
        GD.Print($"OWSBOOT tag={tag} worlds={ui.WorldsRoot.Visible} menu={ui.MenuRoot.Visible} cards={cards.Length} ids={string.Join(",",cards.Select(c=>c.GetMeta("world_id").AsString()))} current={WorldStore.LoadIndex().current}");
        Game.DropSpawnCover();
        for(int i=0;i<20;i++)await F();
        using(var img=Game.GetViewport().GetTexture().GetImage()) img.SavePng($"/downloads/b127-boot-{tag}.png");
        ui.WorldsBack.EmitSignal(BaseButton.SignalName.Pressed);
        for(int i=0;i<25;i++)await F();
        GD.Print($"OWSBOOT tag={tag} afterBack menu={ui.MenuRoot.Visible} worlds={ui.WorldsRoot.Visible}");
        using(var img=Game.GetViewport().GetTexture().GetImage()) img.SavePng($"/downloads/b127-menu-{tag}.png");
        GetTree().Quit(0);
    }
}
