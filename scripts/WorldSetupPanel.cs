using Godot;
namespace OpenWorldSeries;
/// <summary>Non-destructive world configuration, only supported functional options.</summary>
public partial class WorldSetupPanel:Control
{
 public LineEdit WorldName,Seed;public InlineChoice Mode,Difficulty;public CheckButton Regrowth,Clock,Coordinates;public Button Save,Back,RandomSeed,General,Options,DuplicateButton;public Label Error,Title,Hint;public TextureRect Preview;
 private VBoxContainer _general,_options;private PanelContainer _panel;private HBoxContainer _body;
 private Button Btn(string text,string color="15506b"){var b=new Button{Text=text,CustomMinimumSize=new Vector2(0,52)};b.AddThemeStyleboxOverride("normal",GameUI.BtnStyle(new Color(color),14,2,new Color("39a5bd")));b.AddThemeFontSizeOverride("font_size",21);return b;}
 public override void _Ready()
 {
  SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);MouseFilter=MouseFilterEnum.Stop;
  var scrim=new ColorRect{Color=new Color(.01f,.07f,.1f,.83f)};scrim.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);AddChild(scrim);
  _panel=new PanelContainer();_panel.AddThemeStyleboxOverride("panel",GameUI.BtnStyle(new Color("07314b"),26,3,new Color("48dfe9")));AddChild(_panel);
  var all=new VBoxContainer();all.AddThemeConstantOverride("separation",12);_panel.AddChild(all);
  var header=new HBoxContainer();all.AddChild(header);Back=Btn("< BACK");header.AddChild(Back);Title=new Label{Text="EDIT WORLD",SizeFlagsHorizontal=SizeFlags.ExpandFill};Title.AddThemeFontSizeOverride("font_size",30);header.AddChild(Title);
  _body=new HBoxContainer{SizeFlagsVertical=SizeFlags.ExpandFill};_body.AddThemeConstantOverride("separation",18);all.AddChild(_body);
  var tabs=new VBoxContainer{CustomMinimumSize=new Vector2(205,0)};_body.AddChild(tabs);General=Btn("General");Options=Btn("World Options");tabs.AddChild(General);tabs.AddChild(Options);
  var scroll=new ScrollContainer{SizeFlagsHorizontal=SizeFlags.ExpandFill,SizeFlagsVertical=SizeFlags.ExpandFill,HorizontalScrollMode=ScrollContainer.ScrollMode.Disabled};_body.AddChild(scroll);
  var content=new VBoxContainer{SizeFlagsHorizontal=SizeFlags.ExpandFill};scroll.AddChild(content);
  Preview=new TextureRect{CustomMinimumSize=new Vector2(0,135),ExpandMode=TextureRect.ExpandModeEnum.IgnoreSize,StretchMode=TextureRect.StretchModeEnum.KeepAspectCentered};content.AddChild(Preview);
  _general=new VBoxContainer();_general.AddThemeConstantOverride("separation",9);content.AddChild(_general);
  WorldName=new LineEdit{MaxLength=40};Row(_general,"World Name",WorldName);
  Mode=new InlineChoice();Mode.AddItem("Survival");Mode.AddItem("Creative");Row(_general,"Game Mode",Mode);
  Difficulty=new InlineChoice();foreach(var t in new[]{"Easy","Normal","Hard"})Difficulty.AddItem(t);Row(_general,"Difficulty",Difficulty);
  var seedRow=new HBoxContainer();Seed=new LineEdit{PlaceholderText="Seed number",MaxLength=11,SizeFlagsHorizontal=SizeFlags.ExpandFill};RandomSeed=Btn("Random");seedRow.AddChild(Seed);seedRow.AddChild(RandomSeed);Row(_general,"World Seed",seedRow);
  Hint=new Label{AutowrapMode=TextServer.AutowrapMode.WordSmart};Hint.AddThemeFontSizeOverride("font_size",17);_general.AddChild(Hint);
  _options=new VBoxContainer{Visible=false};_options.AddThemeConstantOverride("separation",14);content.AddChild(_options);
  Regrowth=new CheckButton{Text="Trees grow back after harvesting"};Clock=new CheckButton{Text="Run the on-screen game clock"};_options.AddChild(Regrowth);_options.AddChild(Clock);Coordinates=new CheckButton{Text="Show player coordinates"};_options.AddChild(Coordinates);
  var note=new Label{Text="Clock is a display, not a day/night lighting cycle.\nTree regrowth takes about 2.5 minutes.\nWorld streams to the existing +/-32700 safety limit.\nNo enemies, hunger or block-building system yet.",AutowrapMode=TextServer.AutowrapMode.WordSmart};note.AddThemeFontSizeOverride("font_size",18);_options.AddChild(note);
  Error=new Label{AutowrapMode=TextServer.AutowrapMode.WordSmart};Error.Modulate=new Color("ffd693");all.AddChild(Error);var footer=new HBoxContainer();footer.AddThemeConstantOverride("separation",14);all.AddChild(footer);DuplicateButton=Btn("DUPLICATE SAVED");DuplicateButton.SizeFlagsHorizontal=SizeFlags.ExpandFill;DuplicateButton.TooltipText="Copies the last saved progress. Unsaved play is not included.";footer.AddChild(DuplicateButton);Save=Btn("SAVE CHANGES","087d2b");Save.SizeFlagsHorizontal=SizeFlags.ExpandFill;footer.AddChild(Save);
  WorldName.TextChanged+=_=>Error.Text="";Seed.TextChanged+=_=>Error.Text="";
  General.Pressed+=()=>Tab(false);Options.Pressed+=()=>Tab(true);RandomSeed.Pressed+=()=>Seed.Text=System.Random.Shared.Next(int.MinValue,int.MaxValue).ToString();Mode.ItemSelected+=_=>Describe();Difficulty.ItemSelected+=_=>Describe();Resized+=Layout;Layout();Visible=false;
 }
 private void Row(VBoxContainer v,string label,Control value){var row=new HBoxContainer();row.AddThemeConstantOverride("separation",12);var l=new Label{Text=label,CustomMinimumSize=new Vector2(205,48)};l.AddThemeFontSizeOverride("font_size",21);row.AddChild(l);value.SizeFlagsHorizontal=SizeFlags.ExpandFill;value.CustomMinimumSize=new Vector2(0,48);row.AddChild(value);v.AddChild(row);}
 private void Layout(){var s=GetViewportRect().Size;_panel.Position=new Vector2(26,20);_panel.Size=new Vector2(s.X-52,s.Y-40);}
 private void Tab(bool options){_general.Visible=!options;_options.Visible=options;General.Modulate=options?new Color(.65f,.8f,.85f):Colors.White;Options.Modulate=options?Colors.White:new Color(.65f,.8f,.85f);}
 public void Describe(){Difficulty.Disabled=Mode.Selected==1;Hint.Text=Mode.Selected==1?"Creative: free campfire, instant harvest, flight controls. No block building yet.":"Survival: gather wood and build a campfire. No health, hunger or enemies yet.";if(Mode.Selected!=1)Hint.Text+="\n"+(Difficulty.Selected==0?"Easy: 2 hits/tree, 3 wood/tree, campfire costs 3.":Difficulty.Selected==2?"Hard: 3 hits/tree, 2 wood/tree, campfire costs 8.":"Normal: 3 hits/tree, 3 wood/tree, campfire costs 5.");if(Mode.Selected==1)Hint.Text+=" Resource difficulty does not apply in Creative.";if(!Seed.Editable)Hint.Text+="\nSeed is locked to protect this existing world's terrain and saves. Duplicate copies saved progress only, not unsaved play or edits.";}
 public void Open(WorldStore.WorldEntry w,bool fresh)
 {
  DuplicateButton.Visible=!fresh;Title.Text=fresh?"CREATE WORLD":"EDIT WORLD";WorldName.Text=w.name;Seed.Text=fresh?System.Random.Shared.Next(1,int.MaxValue).ToString():w.seed.ToString();Seed.Editable=fresh;RandomSeed.Visible=fresh;Mode.Select(w.mode=="creative"?1:0);Difficulty.Select(w.difficulty=="easy"?0:w.difficulty=="hard"?2:1);Regrowth.ButtonPressed=w.treeRegrowth;Clock.ButtonPressed=w.clockRunning;Coordinates.ButtonPressed=w.showCoordinates;Preview.Texture=fresh?null:WorldPreview.Load(w);Preview.Visible=!fresh;Save.Text=fresh?"CREATE & PLAY":"SAVE CHANGES";Error.Text="";Tab(false);Describe();Visible=true;
 }
}
