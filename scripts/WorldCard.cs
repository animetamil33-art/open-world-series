using Godot;
namespace OpenWorldSeries;
/// <summary>Saved-world card, with separate non-destructive edit/details actions.</summary>
public partial class WorldCard : Button
{
 public Button EditButton,DetailsButton,DeleteButton;
 public TextureRect PreviewImage;
 public WorldCard() { }
 public WorldCard(WorldStore.WorldEntry world,bool current,Texture2D thumbnail,string saveText)
 {
  Text=world.name;SetMeta("world_id",world.id);
  CustomMinimumSize=new Vector2(0,112);SizeFlagsHorizontal=SizeFlags.ExpandFill;
  var color=current?new Color("0a3b4d"):new Color("082b40");
  var edge=current?new Color("42eeea"):new Color("347e9d");
  var normal=GameUI.BtnStyle(color,22,2,edge);
  normal.ContentMarginLeft=normal.ContentMarginRight=12;normal.ContentMarginTop=normal.ContentMarginBottom=10;
  normal.ShadowColor=new Color(edge,current?0.35f:0.08f);normal.ShadowSize=current?6:2;
  AddThemeStyleboxOverride("normal",normal);AddThemeStyleboxOverride("focus",normal);
  AddThemeStyleboxOverride("hover",GameUI.BtnStyle(color.Lightened(.08f),22,3,edge));
  AddThemeStyleboxOverride("pressed",GameUI.BtnStyle(color.Darkened(.08f),22,3,edge));
  AddThemeColorOverride("font_color",Colors.Transparent);AddThemeColorOverride("font_hover_color",Colors.Transparent);AddThemeColorOverride("font_pressed_color",Colors.Transparent);AddThemeColorOverride("font_focus_color",Colors.Transparent);
  var margin=new MarginContainer{MouseFilter=MouseFilterEnum.Ignore};margin.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);margin.AddThemeConstantOverride("margin_left",12);margin.AddThemeConstantOverride("margin_right",14);margin.AddThemeConstantOverride("margin_top",10);margin.AddThemeConstantOverride("margin_bottom",10);AddChild(margin);
  var row=new HBoxContainer{MouseFilter=MouseFilterEnum.Ignore};row.AddThemeConstantOverride("separation",18);margin.AddChild(row);
  var thumb=new TextureRect{Texture=thumbnail,CustomMinimumSize=new Vector2(158,86),ExpandMode=TextureRect.ExpandModeEnum.IgnoreSize,StretchMode=TextureRect.StretchModeEnum.KeepAspectCovered,MouseFilter=MouseFilterEnum.Ignore};row.AddChild(thumb);PreviewImage=thumb;
  var words=new VBoxContainer{SizeFlagsHorizontal=SizeFlags.ExpandFill,SizeFlagsVertical=SizeFlags.ShrinkCenter,MouseFilter=MouseFilterEnum.Ignore};words.AddThemeConstantOverride("separation",8);row.AddChild(words);
  var title=new Label{Text=world.name+(current?"  (Current)  ✓":""),TextOverrunBehavior=TextServer.OverrunBehavior.TrimEllipsis,SizeFlagsHorizontal=SizeFlags.ExpandFill,MouseFilter=MouseFilterEnum.Ignore};title.AddThemeFontSizeOverride("font_size",25);words.AddChild(title);
  var last=new Label{Text=saveText,MouseFilter=MouseFilterEnum.Ignore};last.AddThemeFontSizeOverride("font_size",16);last.AddThemeColorOverride("font_color",new Color("d5e9ef"));words.AddChild(last);
  var actions=new HBoxContainer{SizeFlagsVertical=SizeFlags.ShrinkCenter};actions.AddThemeConstantOverride("separation",10);row.AddChild(actions);
  EditButton=IconButton(1,"Edit world settings");DetailsButton=IconButton(2,"World details");DeleteButton=DeleteIconButton();actions.AddChild(EditButton);actions.AddChild(DetailsButton);actions.AddChild(DeleteButton);
 }
private static Button DeleteIconButton()
 {
  var b=new Button{Text="X",TooltipText="Delete this world",CustomMinimumSize=new Vector2(48,50),MouseFilter=MouseFilterEnum.Stop};
  b.AddThemeFontSizeOverride("font_size",26);
  b.AddThemeColorOverride("font_color",new Color("ff9d9d"));
  b.AddThemeColorOverride("font_hover_color",Colors.White);
  foreach(var state in new[]{"normal","focus","hover","pressed"})b.AddThemeStyleboxOverride(state,GameUI.BtnStyle(new Color(.34f,.09f,.11f,.92f),13,2,new Color("c25a5a")));
  return b;
 }
  private static Button IconButton(int icon,string hint)
 {
  var b=new Button{Text="",TooltipText=hint,CustomMinimumSize=new Vector2(48,50),MouseFilter=MouseFilterEnum.Stop};b.AddThemeFontSizeOverride("font_size",30);
  foreach(var state in new[]{"normal","focus","hover","pressed"})b.AddThemeStyleboxOverride(state,GameUI.BtnStyle(new Color(.07f,.31f,.38f,.9f),13,2,new Color("3693a7")));
  b.AddChild(new WorldMenuIcon{Kind=icon,Position=new Vector2(10,10),Size=new Vector2(28,30)});return b;
 }
}
