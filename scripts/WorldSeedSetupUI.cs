using Godot;
namespace OpenWorldSeries;
/// <summary>Read-only current-world seed, never a reroll action.</summary>
public partial class WorldSeedSetupUI:HBoxContainer
{
 private Label _value;
 public WorldSeedSetupUI(){CustomMinimumSize=new Vector2(0,58);AddThemeConstantOverride("separation",12);var name=new Label{Text="World Seed",SizeFlagsHorizontal=SizeFlags.ExpandFill};name.AddThemeFontSizeOverride("font_size",20);AddChild(name);var box=new PanelContainer();box.AddThemeStyleboxOverride("panel",GameUI.BtnStyle(new Color("123d53"),16,2,new Color("6195ae")));AddChild(box);var row=new HBoxContainer();row.AddThemeConstantOverride("separation",12);box.AddChild(row);_value=new Label{Text=WorldSeedManager.Description};_value.AddThemeFontSizeOverride("font_size",18);row.AddChild(_value);row.AddChild(new SeedDiceIcon{CustomMinimumSize=new Vector2(25,25),MouseFilter=MouseFilterEnum.Ignore});TooltipText="Fixed for this world. Choose a seed when creating a new world.";}
 public override void _Process(double dt){if(IsVisibleInTree())_value.Text=WorldSeedManager.Description;}
}
public partial class SeedDiceIcon:Control
{
 public override void _Draw(){var p=Size/2;DrawRect(new Rect2(p-new Vector2(11,11),new Vector2(22,22)),new Color("e9f8f3"));foreach(var o in new[]{new Vector2(-6,-6),new Vector2(6,-6),Vector2.Zero,new Vector2(-6,6),new Vector2(6,6)})DrawCircle(p+o,2,new Color("17465d"));}
}
