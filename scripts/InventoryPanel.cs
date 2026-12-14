using Godot;
namespace OpenWorldSeries;
public partial class InventoryBar:HBoxContainer
{
 public readonly Button[] Slots=new Button[9];public System.Action<int> Chosen;private InventoryArt[] _art=new InventoryArt[9];private Label[] _counts=new Label[9];
 public override void _Ready(){AddThemeConstantOverride("separation",6);for(int i=0;i<9;i++){int k=i;var b=new Button{CustomMinimumSize=new Vector2(64,64),SizeFlagsHorizontal=SizeFlags.ExpandFill,ClipContents=true};b.Pressed+=()=>Chosen?.Invoke(k);Slots[i]=b;AddChild(b);b.AddChild(new SatchelFinish());var art=new InventoryArt();b.AddChild(art);art.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);art.OffsetLeft=18;art.OffsetRight=-17;art.OffsetTop=1;art.OffsetBottom=-3;_art[i]=art;var n=new Label{Text=(i+1).ToString(),Position=new Vector2(7,2),MouseFilter=MouseFilterEnum.Ignore};n.AddThemeFontSizeOverride("font_size",14);n.AddThemeColorOverride("font_color",new Color("e8f8f8"));b.AddChild(n);var count=new Label{MouseFilter=MouseFilterEnum.Ignore,HorizontalAlignment=HorizontalAlignment.Right};b.AddChild(count);count.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);count.OffsetLeft=5;count.OffsetRight=-6;count.OffsetTop=35;count.AddThemeFontSizeOverride("font_size",14);count.AddThemeColorOverride("font_color",new Color("e8f8f8"));_counts[i]=count;}}
 public void Refresh(Main game){for(int i=0;i<9;i++){string item=game.HotbarItems[i];Slots[i].Text="";Slots[i].TooltipText=$"Shortcut {i+1}: "+(item.Length>0?item:"Empty");int quantity=game.ItemCount(item);_art[i].Item=item;_art[i].Modulate=new Color(1,1,1,item.Length>0&&quantity<=0?.28f:1f);Slots[i].TooltipText+=item.Length>0&&quantity<=0?" (none carried)":"";if((item=="axe"||item=="pickaxe")&&i==game.SelectedSlot)Slots[i].TooltipText+=" (equipped)";_art[i].QueueRedraw();_counts[i].Text=item is "wood" or "campfire" or "stone" or "stick" or "apple" or "flower" or "mushroom" or "stew" or "meat" or "cookedmeat"?game.ItemCount(item).ToString():"";foreach(string state in new[]{"normal","focus"})Slots[i].AddThemeStyleboxOverride(state,InventoryPanel.Style(i==game.SelectedSlot?(item is "axe" or "pickaxe"?"8a5a0e":"348900"):"07384e",i==game.SelectedSlot?(item is "axe" or "pickaxe"?"ffd04a":"bdff36"):"4b8ea4",4));Slots[i].AddThemeStyleboxOverride("hover",InventoryPanel.Style("19556a","70ced9",4));Slots[i].AddThemeStyleboxOverride("pressed",InventoryPanel.Style("286b76","85e9e7",4));}}
}
public partial class InventoryBackdrop:Control
{
 public override void _Ready(){MouseFilter=MouseFilterEnum.Ignore;Resized+=QueueRedraw;}
 public override void _Draw(){
  var frame=InventoryPanel.Style("062b40","38e3e7",28);frame.BorderWidthLeft=frame.BorderWidthRight=frame.BorderWidthTop=frame.BorderWidthBottom=4;frame.ShadowSize=10;frame.ShadowColor=new Color(0,.7f,.8f,.24f);DrawStyleBox(frame,new Rect2(12,12,1256,696));
  var inner=InventoryPanel.Style("052a3d","174d60",24);inner.DrawCenter=false;DrawStyleBox(inner,new Rect2(20,20,1240,680));
  for(int y=24;y<100;y+=2)DrawRect(new Rect2(36,y,1208,2),new Color(.1f,.7f,.85f,.075f*(1-(y-24)/76f)));
  DrawLine(new Vector2(42,30),new Vector2(1238,30),new Color(.4f,1,1,.25f),2,true);
  DrawLine(new Vector2(36,100),new Vector2(1242,100),new Color("42ceda"),2,true);
  DrawLine(new Vector2(36,638),new Vector2(1242,638),new Color("42ceda"),2,true);

 }
}
public partial class InventoryArt:Control
{
 private static Texture2D _woodTex,_fireTex;public string Item="";public override void _Ready(){MouseFilter=MouseFilterEnum.Ignore;_woodTex??=GD.Load<Texture2D>("res://assets/inventory/wood.png");_fireTex??=GD.Load<Texture2D>("res://assets/inventory/campfire.png");}
 public override void _Draw(){
  if(Item is "wood" or "campfire"){var tex=Item=="wood"?_woodTex:_fireTex;if(tex!=null){float d=Mathf.Min(Size.X,Size.Y);DrawTextureRect(tex,new Rect2((Size-new Vector2(d,d))/2,new Vector2(d,d)),false);return;}}
  var c=Size/2;float k=Mathf.Min(Size.X/90,Size.Y/70);DrawSetTransform(c,0,Vector2.One*k);
  if(Item=="wood"){
   for(int i=0;i<3;i++){var a=new Vector2(-27+i*11,10-i*11);var b=a+new Vector2(45,-3);DrawLine(a,b,new Color("413025"),19,true);DrawLine(a+new Vector2(0,-3),b+new Vector2(0,-3),new Color(i==1?"ad8050":"825b38"),11,true);DrawLine(a+new Vector2(1,-6),b+new Vector2(-2,-6),new Color("d0a16a"),2,true);DrawCircle(b,9,new Color("d9b47c"));DrawArc(b,6,0,Mathf.Tau,24,new Color("87613b"),1,true);DrawArc(b,3,0,Mathf.Tau,18,new Color("9b7448"),1,true);}
   DrawLine(new Vector2(-3,-14),new Vector2(1,18),new Color("d5c298"),3,true);
  }else if(Item=="stone"){
   DrawColoredPolygon(new[]{new Vector2(-30,14),new Vector2(-24,-6),new Vector2(-6,-18),new Vector2(14,-14),new Vector2(28,2),new Vector2(24,18),new Vector2(0,24)},new Color("6f6c66"));DrawColoredPolygon(new[]{new Vector2(-24,8),new Vector2(-19,-4),new Vector2(-5,-13),new Vector2(11,-10),new Vector2(6,0),new Vector2(-10,6)},new Color("a7a39a"));DrawColoredPolygon(new[]{new Vector2(2,18),new Vector2(22,14),new Vector2(24,4),new Vector2(10,6)},new Color("58554f"));
  }else if(Item=="stick"){
   DrawLine(new Vector2(-30,22),new Vector2(28,-22),new Color("3f2b19"),9,true);DrawLine(new Vector2(-30,20),new Vector2(28,-24),new Color("8a603a"),5,true);DrawLine(new Vector2(-4,4),new Vector2(10,18),new Color("3f2b19"),6,true);DrawLine(new Vector2(-4,3),new Vector2(10,16),new Color("8a603a"),3,true);DrawCircle(new Vector2(28,-22),4.5f,new Color("c9a06a"));
  }else if(Item=="apple"){
   DrawCircle(new Vector2(-7,6),17,new Color("b8342a"));DrawCircle(new Vector2(9,8),14,new Color("c53f30"));
   DrawCircle(new Vector2(-11,1),6,new Color("d9534a"));DrawLine(new Vector2(2,-12),new Vector2(6,-22),new Color("4a3320"),4,true);
   DrawColoredPolygon(new[]{new Vector2(6,-21),new Vector2(20,-24),new Vector2(9,-14)},new Color("4f9a44"));
  }else if(Item=="stew"){
   DrawColoredPolygon(new[]{new Vector2(-30,4),new Vector2(30,4),new Vector2(20,26),new Vector2(-20,26)},new Color("9a6a3c"));
   DrawColoredPolygon(new[]{new Vector2(-25,2),new Vector2(25,2),new Vector2(18,20),new Vector2(-18,20)},new Color("6b4426"));
   DrawCircle(new Vector2(0,-4),24,new Color("b8763a"));
   DrawCircle(new Vector2(-8,-7),7,new Color("e0a45a"));DrawCircle(new Vector2(9,-3),5,new Color("c98a4b"));
   DrawLine(new Vector2(6,-24),new Vector2(14,-34),new Color("8a5a34"),5,true);
  }else if(Item=="meat"){
   DrawColoredPolygon(new[]{new Vector2(-26,10),new Vector2(-14,-14),new Vector2(6,-22),new Vector2(24,-12),new Vector2(28,6),new Vector2(14,22),new Vector2(-8,24)},new Color("a8452f"));
   DrawColoredPolygon(new[]{new Vector2(-18,6),new Vector2(-8,-10),new Vector2(8,-14),new Vector2(18,-6),new Vector2(14,10),new Vector2(-2,14)},new Color("c25a41"));
   DrawCircle(new Vector2(-2,-2),5,new Color("e2b7a6"));
   DrawLine(new Vector2(20,16),new Vector2(30,28),new Color("e8e2d2"),7,true);DrawCircle(new Vector2(31,29),6,new Color("f4efe2"));
  }else if(Item=="cookedmeat"){
   DrawColoredPolygon(new[]{new Vector2(-26,10),new Vector2(-14,-14),new Vector2(6,-22),new Vector2(24,-12),new Vector2(28,6),new Vector2(14,22),new Vector2(-8,24)},new Color("6d3a22"));
   DrawColoredPolygon(new[]{new Vector2(-18,6),new Vector2(-8,-10),new Vector2(8,-14),new Vector2(18,-6),new Vector2(14,10),new Vector2(-2,14)},new Color("8c4c2b"));
   DrawLine(new Vector2(-14,-2),new Vector2(10,10),new Color("4a2515"),3,true);
   DrawLine(new Vector2(-8,-10),new Vector2(14,2),new Color("4a2515"),3,true);
   DrawLine(new Vector2(20,16),new Vector2(30,28),new Color("e8e2d2"),7,true);DrawCircle(new Vector2(31,29),6,new Color("f4efe2"));
  }else if(Item=="flower"){
   DrawLine(new Vector2(0,26),new Vector2(2,-6),new Color("4c8a3c"),5,true);
   for(int q=0;q<5;q++){float ang=q*Mathf.Tau/5f-0.4f;var pc=new Vector2(2,-10)+new Vector2(Mathf.Cos(ang),Mathf.Sin(ang))*13f;DrawCircle(pc,9,new Color("f2d14b"));}
   DrawCircle(new Vector2(2,-10),7,new Color("f7e9a0"));
  }else if(Item=="mushroom"){
   DrawColoredPolygon(new[]{new Vector2(-6,26),new Vector2(6,26),new Vector2(4,-2),new Vector2(-4,-2)},new Color("efe6d2"));
   DrawArc(new Vector2(0,-2),26,Mathf.Pi,Mathf.Tau,20,new Color("c0392b"),18,true);
   DrawColoredPolygon(new[]{new Vector2(-26,-2),new Vector2(26,-2),new Vector2(24,3),new Vector2(-24,3)},new Color("8e2a20"));
   DrawCircle(new Vector2(-10,-10),4,new Color("f6ece0"));DrawCircle(new Vector2(9,-8),3,new Color("f6ece0"));
  }else if(Item=="pickaxe"){
   DrawLine(new Vector2(-24,30),new Vector2(10,-16),new Color("5a3b22"),9,true);DrawLine(new Vector2(-23,28),new Vector2(9,-15),new Color("a87a46"),5,true);
   var arc=new Vector2[]{new Vector2(-16,-20),new Vector2(-6,-30),new Vector2(8,-32),new Vector2(22,-26),new Vector2(30,-14),new Vector2(24,-18),new Vector2(10,-24),new Vector2(-4,-22),new Vector2(-12,-14)};DrawColoredPolygon(arc,new Color("6b7480"));DrawPolyline(new[]{new Vector2(-14,-22),new Vector2(-4,-29),new Vector2(9,-30),new Vector2(22,-24)},new Color("c3ccd5"),3,true);
  }else if(Item=="axe"){
   DrawLine(new Vector2(-22,28),new Vector2(14,-22),new Color("5a3b22"),9,true);DrawLine(new Vector2(-21,26),new Vector2(13,-21),new Color("a87a46"),5,true);
   DrawColoredPolygon(new[]{new Vector2(4,-30),new Vector2(24,-22),new Vector2(28,-4),new Vector2(14,-8),new Vector2(6,-14)},new Color("6b7480"));DrawColoredPolygon(new[]{new Vector2(8,-26),new Vector2(22,-20),new Vector2(25,-8),new Vector2(15,-12)},new Color("b9c3cc"));
  }else if(Item=="campfire"){
   DrawArc(new Vector2(0,21),29,0,Mathf.Tau,12,new Color("7f8176"),7,true);DrawLine(new Vector2(-24,18),new Vector2(21,28),new Color("9b673c"),8,true);DrawLine(new Vector2(-21,28),new Vector2(24,17),new Color("bb8c55"),7,true);
   DrawColoredPolygon(new[]{new Vector2(-17,17),new Vector2(-19,2),new Vector2(-8,-12),new Vector2(-7,0),new Vector2(4,-31),new Vector2(12,-13),new Vector2(20,-2),new Vector2(17,14),new Vector2(0,22)},new Color("db773e"));
   DrawColoredPolygon(new[]{new Vector2(-9,14),new Vector2(-7,1),new Vector2(0,-8),new Vector2(2,2),new Vector2(8,-4),new Vector2(11,13),new Vector2(0,19)},new Color("f4d391"));
  }else{DrawLine(new Vector2(-6,0),new Vector2(6,0),new Color("58acb9"),2,true);DrawLine(new Vector2(0,-6),new Vector2(0,6),new Color("58acb9"),2,true);}
 }
}
public partial class InventoryPanel:Control
{
 public readonly Button[] Cells=new Button[33];private InventoryArt[] _cellArt=new InventoryArt[33];private Label[] _cellText=new Label[33];private int _moveCell=-1;public Main Game;public Button CraftAxeBtn,AxeChoice,PickChoice,CraftPickBtn;public Label AxeRecipe,PickRecipe;private Control _axeDetail,_pickDetail;public Button Close,Craft,Place,WoodItem,FireItem,ClearAssignment;public Button[] Tabs=new Button[4];public InventoryBar Bar;public Label Status,Recipe,Count;public WorldTouchScroll GridScroll;// Compatibility aliases for existing tests: all 33 cells now share one scroll grid.
 public Button[] FixedSlots=new Button[5],GridSlots=new Button[28];private Control[] _pages=new Control[4];private Control _root;private string _assign="";private Label _assignLabel;private PanelContainer _left,_right;public ExplorerPreview PackPreview;private ColorRect _scrim;
 public static StyleBoxFlat Style(string bg,string border,int radius){var s=GameUI.BtnStyle(new Color(bg),radius,2,new Color(border));s.ContentMarginLeft=s.ContentMarginRight=10;s.ContentMarginTop=s.ContentMarginBottom=6;s.BorderColor=new Color(border);s.ShadowColor=new Color(0,.02f,.045f,.55f);s.ShadowSize=4;s.ShadowOffset=new Vector2(0,3);return s;}
 private Button Btn(string text,int font=22){var b=new Button{Text=text};b.AddThemeFontSizeOverride("font_size",font);foreach(string key in new[]{"font_color","font_hover_color","font_pressed_color","font_focus_color"})b.AddThemeColorOverride(key,new Color("e8f8f8"));b.AddThemeColorOverride("font_disabled_color",new Color("7798a8"));b.AddThemeStyleboxOverride("disabled",Style("183442","3d6070",5));foreach(var state in new[]{"normal","focus"})b.AddThemeStyleboxOverride(state,Style("07384e","458a9e",5));b.AddThemeStyleboxOverride("hover",Style("19556a","70ced9",5));b.AddThemeStyleboxOverride("pressed",Style("286b76","85e9e7",5));b.AddChild(new SatchelFinish());return b;}
 private Label Text(string text,int size=21){var l=new Label{Text=text,AutowrapMode=TextServer.AutowrapMode.WordSmart,MouseFilter=MouseFilterEnum.Ignore};l.AddThemeColorOverride("font_color",new Color("e8f8f8"));l.AddThemeFontSizeOverride("font_size",size);return l;}
 private void At(Control c,float x,float y,float w,float h,Node parent=null){(parent??_root).AddChild(c);c.Position=new Vector2(x,y);c.Size=new Vector2(w,h);}
 private PanelContainer Panel(string bg="052a3d"){var p=new PanelContainer();p.AddThemeStyleboxOverride("panel",Style(bg,"3bc7d5",18));p.AddChild(new SatchelFinish());return p;}
 public Button RecipeChoice;public Control CharacterPreview;private Label _pageTitle;
 public override void _Ready()
 {
  SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);MouseFilter=MouseFilterEnum.Stop;
  _scrim=new ColorRect{Color=new Color(.01f,.035f,.05f,.55f)};_scrim.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);AddChild(_scrim);
  _root=new Control();AddChild(_root);At(new InventoryBackdrop(),0,0,1280,720);
  At(new WorkshopIcon{Kind=0},48,29,58,58);At(Text("OPEN WORLD SERIES  /  ADVENTURER'S ATELIER",16),124,68,950,24);
  _pageTitle=Text("SATCHEL",34);At(_pageTitle,124,24,950,47);_pageTitle.AddThemeColorOverride("font_color",new Color("eafaff"));
  var rail=Panel("052a3d");At(rail,22,112,98,493);
  string[] names={"Pack","Make","Guide","Gear"};for(int i=0;i<4;i++){int k=i;Tabs[i]=Btn("",15);At(Tabs[i],28,123+i*112,84,84);var icon=new WorkshopIcon{Kind=i};At(icon,21,6,42,42,Tabs[i]);var caption=Text(names[i],15);caption.HorizontalAlignment=HorizontalAlignment.Center;At(caption,0,53,84,26,Tabs[i]);Tabs[i].TooltipText=new[]{"Inventory","Crafting","Materials","Equipment"}[i];Tabs[i].Pressed+=()=>Tab(k);}
  Close=Btn("X",26);At(Close,1183,35,62,52);
  for(int i=0;i<4;i++){_pages[i]=new Control();At(_pages[i],124,112,1120,493);}
  _right=Panel("052a3d");At(_right,0,0,756,493,_pages[0]);_right.MouseFilter=MouseFilterEnum.Ignore;
  At(Text("CARRIED SUPPLIES",23),18,10,440,38,_pages[0]);Count=Text("",19);At(Count,480,14,270,32,_pages[0]);
  GridScroll=new WorldTouchScroll{HorizontalScrollMode=ScrollContainer.ScrollMode.Disabled,VerticalScrollMode=ScrollContainer.ScrollMode.ShowAlways};GridScroll.BlockGesture=p=>{for(int i=0;i<33;i++)if(Cells[i].GetGlobalRect().HasPoint(p)&&!string.IsNullOrEmpty(Game.InventoryItems[i]))return true;return false;};At(GridScroll,18,57,730,344,_pages[0]);var grid=new GridContainer{Columns=5,SizeFlagsHorizontal=SizeFlags.ShrinkBegin};grid.AddThemeConstantOverride("h_separation",15);grid.AddThemeConstantOverride("v_separation",9);GridScroll.AddChild(grid);var sb=GridScroll.GetVScrollBar();sb.CustomMinimumSize=new Vector2(14,0);sb.AddThemeStyleboxOverride("scroll",Style("103b4e","326c80",3));sb.AddThemeStyleboxOverride("grabber",Style("37dce1","68f3ed",3));sb.AddThemeStyleboxOverride("grabber_highlight",Style("7afff2","9dfff2",3));
  for(int i=0;i<33;i++){var b=Cell(i,130,130);if(i<5)FixedSlots[i]=b;else GridSlots[i-5]=b;grid.AddChild(b);}
  ClearAssignment=Btn("CLEAR SHORTCUT",15);At(ClearAssignment,18,423,185,43,_pages[0]);At(Text("33 free spaces. Move items anywhere.",17),218,430,530,32,_pages[0]);
  var packCard=Panel("052a3d");At(packCard,774,0,326,493,_pages[0]);PackPreview=new ExplorerPreview{Navy=true};At(PackPreview,831,20,214,393,_pages[0]);
  for(int i=0;i<5;i++){bool bag=i==4;float x=bag?1030:784;float y=24+(bag?0:i*88);var frame=Panel("07384e");frame.AddThemeStyleboxOverride("panel",Style("07384e","3bc7d5",4));frame.MouseFilter=MouseFilterEnum.Ignore;At(frame,x,y,66,66,_pages[0]);var icon=new OutfitIcon{Kind=i};At(icon,x+9,y+9,48,48,_pages[0]);icon.TooltipText=new[]{"Head appearance","Jacket appearance","Cargo pants appearance","Boots appearance","Backpack appearance"}[i]+". Read-only, not an equipment slot.";}
  At(Text("EXPLORER",18),798,421,278,29,_pages[0]);At(Text("Outfit only. Gear not active.",15),792,454,290,30,_pages[0]);

  var recipeList=Panel("052a3d");At(recipeList,0,0,322,493,_pages[1]);At(Text("BLUEPRINTS",24),20,17,280,40,_pages[1]);At(Text("3 available recipes",17),20,61,280,30,_pages[1]);
  RecipeChoice=Btn("",20);At(RecipeChoice,16,111,290,113,_pages[1]);var recipeArt=new InventoryArt{Item="campfire"};At(recipeArt,13,10,82,82,RecipeChoice);At(Text("Campfire",23),104,18,172,37,RecipeChoice);At(Text("Camp essential",16),104,61,172,30,RecipeChoice);RecipeChoice.Pressed+=()=>{Refresh();Status.Text="Campfire blueprint selected.";};RecipeChoice.AddThemeStyleboxOverride("normal",Style("174b5e","58d8df",10));
  AxeChoice=Btn("",20);At(AxeChoice,16,236,290,113,_pages[1]);var axeListArt=new InventoryArt{Item="axe"};At(axeListArt,13,10,82,82,AxeChoice);At(Text("Wooden Axe",23),104,18,172,37,AxeChoice);At(Text("Chops faster",16),104,61,172,30,AxeChoice);AxeChoice.AddThemeStyleboxOverride("normal",Style("174b5e","58d8df",10));
  PickChoice=Btn("",20);At(PickChoice,16,361,290,113,_pages[1]);var pickListArt=new InventoryArt{Item="pickaxe"};At(pickListArt,13,10,82,82,PickChoice);At(Text("Pickaxe",23),104,18,172,37,PickChoice);At(Text("Breaks big stones",16),104,61,172,30,PickChoice);PickChoice.AddThemeStyleboxOverride("normal",Style("174b5e","58d8df",10));
  var detail=Panel("052a3d");At(detail,342,0,778,493,_pages[1]);var fireArt=new InventoryArt{Item="campfire"};At(fireArt,364,19,126,125,_pages[1]);At(Text("CAMPFIRE",32),517,29,570,48,_pages[1]);At(Text("RECIPE 01  /  CAMP ESSENTIALS",16),517,87,570,35,_pages[1]);At(Text("REQUIRED MATERIALS",19),364,156,710,31,_pages[1]);Recipe=Text("",23);At(Recipe,364,194,710,82,_pages[1]);Craft=Btn("CRAFT  /  CAMPFIRE",23);Place=Btn("PLACE PACKED CAMPFIRE",20);At(Craft,364,292,731,61,_pages[1]);Craft.AddThemeStyleboxOverride("normal",Style("398b13","b9f743",10));At(Place,364,365,731,55,_pages[1]);At(Text("Makes one carried fire. Place it 3m ahead. One placed fire per world.",17),364,436,730,40,_pages[1]);
  _axeDetail=new Control();At(_axeDetail,342,0,778,493,_pages[1]);_axeDetail.Visible=false;var axeBg=Panel("052a3d");At(axeBg,0,0,778,493,_axeDetail);var axeArt=new InventoryArt{Item="axe"};At(axeArt,22,19,126,125,_axeDetail);At(Text("WOODEN AXE",32),175,29,570,48,_axeDetail);At(Text("RECIPE 02  /  FIRST GEAR",16),175,87,570,35,_axeDetail);At(Text("REQUIRED MATERIALS",19),22,156,710,31,_axeDetail);AxeRecipe=Text("",23);At(AxeRecipe,22,194,710,82,_axeDetail);CraftAxeBtn=Btn("CRAFT  /  WOODEN AXE",23);At(CraftAxeBtn,22,312,731,61,_axeDetail);CraftAxeBtn.AddThemeStyleboxOverride("normal",Style("398b13","b9f743",10));At(Text("Select the axe on a shortcut slot, then CHOP: fewer hits, more wood, and no hand damage.",17),22,436,730,40,_axeDetail);
  _pickDetail=new Control();At(_pickDetail,342,0,778,493,_pages[1]);_pickDetail.Visible=false;var pickBg=Panel("052a3d");At(pickBg,0,0,778,493,_pickDetail);var pickArt=new InventoryArt{Item="pickaxe"};At(pickArt,22,19,126,125,_pickDetail);At(Text("PICKAXE",32),175,29,570,48,_pickDetail);At(Text("RECIPE 03  /  MINING",16),175,87,570,35,_pickDetail);At(Text("REQUIRED MATERIALS",19),22,156,710,31,_pickDetail);PickRecipe=Text("",23);At(PickRecipe,22,194,710,82,_pickDetail);CraftPickBtn=Btn("CRAFT  /  PICKAXE",23);At(CraftPickBtn,22,312,731,61,_pickDetail);CraftPickBtn.AddThemeStyleboxOverride("normal",Style("398b13","b9f743",10));At(Text("Select the pickaxe on a shortcut slot, then press MINE on a big stone. Each hit drops 1 to 3 stone. Bare hands cannot break stone.",17),22,420,730,56,_pickDetail);
  PickChoice.Pressed+=()=>{_axeDetail.Visible=false;_pickDetail.Visible=true;Refresh();Status.Text="Pickaxe blueprint selected.";};CraftPickBtn.Pressed+=()=>{if(Game.CraftPickaxe()){Status.Text="Pickaxe crafted. Select it on its shortcut slot. Save to keep.";Refresh();}};
  AxeChoice.Pressed+=()=>{_pickDetail.Visible=false;_axeDetail.Visible=true;Refresh();Status.Text="Wooden axe blueprint selected.";};RecipeChoice.Pressed+=()=>{_axeDetail.Visible=false;_pickDetail.Visible=false;};
  CraftAxeBtn.Pressed+=()=>{if(Game.CraftAxe()){Status.Text="Wooden axe crafted. Select it on its shortcut slot. Save to keep.";Refresh();}};
  var guide=Panel("052a3d");At(guide,0,0,1120,493,_pages[2]);var woodArt=new InventoryArt{Item="wood"};At(woodArt,42,60,234,225,_pages[2]);At(Text("WOOD",32),326,31,710,48,_pages[2]);At(Text("Gather from trees",22),326,97,710,40,_pages[2]);At(Text("Wood comes from trees. Bare hands take many hits and hurt a little; an axe is faster, gives more wood and costs no health.\n\nStones and sticks lie on the ground: take them by hand. Wood and stones make the axe. Campfire cost follows your world's difficulty. Creative crafting is free.\n\nAll 33 bag spaces are free. There are no reserved material cells.",23),326,161,710,280,_pages[2]);
  var gear=Panel("052a3d");At(gear,0,0,1120,493,_pages[3]);CharacterPreview=new ExplorerPreview{Navy=true};At(CharacterPreview,18,18,360,456,_pages[3]);At(Text("THE WANDERER",30),414,28,660,48,_pages[3]);At(Text("Live 3D character / gear preview",18),414,84,660,34,_pages[3]);At(Text("No armor items or protection stats yet.\n\nHealth, stamina, hunger and thirst are not active systems.\n\nYour jump, attack, gathering and saved campfires work as before.",23),414,155,650,290,_pages[3]);
  Status=Text("",17);Status.ClipText=true;Status.TextOverrunBehavior=TextServer.OverrunBehavior.TrimEllipsis;At(Status,124,609,1120,27);_assignLabel=Text("",18);At(_assignLabel,124,638,345,66);_assignLabel.Visible=false;Bar=new InventoryBar();At(Bar,328,641,624,64);Bar.Chosen+=Slot;
  ClearAssignment.Pressed+=()=>Assign("");Resized+=Layout;Layout();Tab(0);Visible=false;
 }
 private Button Cell(int i,int w,int h){var b=Btn("",18);b.CustomMinimumSize=new Vector2(w,h);b.SizeFlagsHorizontal=SizeFlags.ExpandFill;b.ClipContents=true;foreach(var state in new[]{"normal","focus","hover","pressed","hover_pressed"})b.AddThemeStyleboxOverride(state,Style("07384e","51bed0",4));Cells[i]=b;var art=new InventoryArt();_cellArt[i]=art;At(art,(w-54)/2,0,54,h-23,b);var caption=Text("",17);caption.HorizontalAlignment=HorizontalAlignment.Center;_cellText[i]=caption;At(caption,0,h-26,w,25,b);b.Pressed+=()=>CellTap(i);return b;}
 private void CellTap(int i){var item=Game.InventoryItems[i]??"";if(_moveCell>=0&&_moveCell!=i){var old=Game.InventoryItems[i];Game.InventoryItems[i]=Game.InventoryItems[_moveCell];Game.InventoryItems[_moveCell]=old;_moveCell=-1;_assign="";Status.Text="Item moved. Quantities unchanged. Save to keep.";Refresh();return;}if(item.Length>0){_moveCell=i;Assign(item);_assignLabel.Text="Tap any cell to move, or a bottom slot for a shortcut.";}else{_moveCell=-1;_assign="";Status.Text="Empty space. No item is reserved here.";}}
 private void NormalizeInventory(){Game.NormalizeItems();}
 private void Layout(){var s=GetViewportRect().Size;float k=Mathf.Min(s.X/1280,s.Y/720);_root.Scale=Vector2.One*k;_root.Position=(s-new Vector2(1280,720)*k)/2;_root.Size=new Vector2(1280,720);}
 private int _dragFinger=-2,_sourceSlot=-1,_sourceCell=-1;private string _dragItem="";private Vector2 _dragStart;private bool _dragging;private Button _dragSource;private Label _ghost;
 public override void _Input(InputEvent e)
 {
  if(!IsVisibleInTree()){CancelDrag();return;}
  Vector2 pos;bool press=false,release=false,motion=false;int finger;
  if(e is InputEventScreenTouch t){if(t.Device==-1||t.Device==InputEvent.DeviceIdEmulation)return;pos=t.Position;press=t.Pressed;release=!t.Pressed;finger=t.Index;}
  else if(e is InputEventScreenDrag d){if(d.Device==-1||d.Device==InputEvent.DeviceIdEmulation)return;pos=d.Position;motion=true;finger=d.Index;}
  else if(e is InputEventMouseButton mb&&mb.ButtonIndex==MouseButton.Left){pos=mb.Position;press=mb.Pressed;release=!mb.Pressed;finger=-1;}
  else if(e is InputEventMouseMotion mm){pos=mm.Position;motion=true;finger=-1;}
  else return;
  if(press&&_dragFinger==-2)
  {
   _sourceSlot=-1;_sourceCell=-1;_dragSource=null;_dragItem="";
   if(_pages[0].Visible)for(int i=0;i<33;i++)if(!string.IsNullOrEmpty(Game.InventoryItems[i])&&Cells[i].GetGlobalRect().HasPoint(pos)&&GridScroll.GetGlobalRect().HasPoint(pos)){_sourceCell=i;_dragItem=Game.InventoryItems[i];_dragSource=Cells[i];break;}
   if(_dragSource==null)for(int i=0;i<9;i++)if(Bar.Slots[i].GetGlobalRect().HasPoint(pos)&&Game.HotbarItems[i].Length>0){_sourceSlot=i;_dragItem=Game.HotbarItems[i];_dragSource=Bar.Slots[i];break;}
   if(_dragSource!=null){_dragFinger=finger;_dragStart=pos;_dragging=false;}
  }
  else if(finger==_dragFinger&&motion)
  {
   if(!_dragging&&pos.DistanceTo(_dragStart)>12){_moveCell=-1;_dragging=true;_dragSource.SetPressedNoSignal(false);_assign="";_ghost=new Label{Text=_dragItem.ToUpper()+"  >",MouseFilter=MouseFilterEnum.Ignore,ZIndex=100};_ghost.AddThemeFontSizeOverride("font_size",25);_ghost.AddThemeColorOverride("font_color",new Color("cf5f4d"));AddChild(_ghost);}
   if(_dragging){_ghost.Position=pos+new Vector2(12,-35);GetViewport().SetInputAsHandled();}
  }
  else if(finger==_dragFinger&&release)
  {
   if(_dragging)
   {
    int target=-1;for(int i=0;i<9;i++)if(Bar.Slots[i].GetGlobalRect().HasPoint(pos)){target=i;break;}
    _dragSource.SetPressedNoSignal(false);
    if(target>=0){PlaceInSlot(_dragItem,target);Game.SelectedSlot=target;Status.Text="Item moved to shortcut. Save game to keep.";Game.RefreshHud();Refresh();}
    else{int cell=-1;if(_pages[0].Visible)for(int i=0;i<33;i++)if(Cells[i].GetGlobalRect().HasPoint(pos)&&GridScroll.GetGlobalRect().HasPoint(pos)){cell=i;break;}if(cell>=0){var displaced=Game.InventoryItems[cell];Game.InventoryItems[cell]=_dragItem;if(_sourceCell>=0)Game.InventoryItems[_sourceCell]=displaced;else Game.HotbarItems[_sourceSlot]=displaced??"";Status.Text="Item moved. Save to keep.";Game.RefreshHud();Refresh();}else Status.Text="Drag cancelled. Drop on a bag cell or bottom shortcut.";}
    GetViewport().SetInputAsHandled();
   }
   CancelDrag();
  }
 }
 private void CancelDrag(){if(_ghost!=null){_ghost.QueueFree();_ghost=null;}_dragFinger=-2;_dragging=false;_dragSource=null;_sourceSlot=-1;_sourceCell=-1;_dragItem="";}
 private void Assign(string item){if(item.Length==0)_moveCell=-1;_assign=item.Length==0?"empty":item;_assignLabel.Text=item.Length==0?"Tap a shortcut to clear. Items are not deleted.":"Tap a bottom slot to assign "+item+".";}
 private void Slot(int slot){_moveCell=-1;if(_assign.Length>0){if(_assign=="empty")ClearSlot(slot);else PlaceInSlot(_assign,slot);_assign="";_assignLabel.Text="Item moved. Save game to keep changes.";}Game.SelectedSlot=slot;Game.RefreshHud();Refresh();}
 public void PlaceInSlot(string item,int target){if(string.IsNullOrEmpty(item)||target<0||target>8)return;if(Game.HotbarItems[target]==item)return;string displaced=Game.HotbarItems[target];int slotSrc=System.Array.IndexOf(Game.HotbarItems,item);int cellSrc=System.Array.IndexOf(Game.InventoryItems,item);Game.HotbarItems[target]=item;if(slotSrc>=0)Game.HotbarItems[slotSrc]=displaced;else if(cellSrc>=0)Game.InventoryItems[cellSrc]=displaced.Length>0?displaced:null;Game.NormalizeItems();}
 public void ClearSlot(int slot){string item=Game.HotbarItems[slot];Game.HotbarItems[slot]="";if(item.Length>0)for(int i=0;i<33;i++)if(string.IsNullOrEmpty(Game.InventoryItems[i])){Game.InventoryItems[i]=item;break;}Game.NormalizeItems();}
 public void Tab(int n){CancelDrag();_pageTitle.Text=new[]{"SATCHEL","WORKSHOP","FIELD GUIDE","THE WANDERER"}[n];for(int i=0;i<4;i++){_pages[i].Visible=i==n;Tabs[i].AddThemeStyleboxOverride("normal",Style(i==n?"348900":"07384e",i==n?"bdff36":"458a9e",4));}}
 public void Refresh(){if(Game==null)return;NormalizeInventory();Count.Text=$"Items: {(Game.Wood>0?1:0)+(Game.PackedCampfires>0?1:0)+(Game.HasAxe?1:0)+(Game.Stone>0?1:0)+(Game.Stick>0?1:0)+(Game.HasPickaxe?1:0)} / 33";WoodItem=null;FireItem=null;for(int i=0;i<33;i++){var item=Game.InventoryItems[i]??"";_cellArt[i].Item=item;_cellArt[i].QueueRedraw();_cellText[i].Text=item=="wood"?$"Wood x{Game.Wood}":item=="campfire"?$"Campfire x{Game.PackedCampfires}":item=="axe"?"Wooden Axe":item=="pickaxe"?"Pickaxe":item=="stone"?$"Stone x{Game.Stone}":item=="stick"?$"Sticks x{Game.Stick}":"";Cells[i].SetPressedNoSignal(false);Cells[i].ReleaseFocus();Cells[i].TooltipText=item.Length>0?item:"Empty space";if(item=="wood")WoodItem=Cells[i];if(item=="campfire")FireItem=Cells[i];}if(CraftAxeBtn!=null){CraftAxeBtn.Disabled=Game.HasAxe||Game.Wood<Game.AxeCost||Game.Stone<Game.AxeStoneCost;AxeRecipe.Text=$"Wood: {Game.Wood} carried  /  {Game.AxeCost} needed\nStone: {Game.Stone} carried  /  {Game.AxeStoneCost} needed\n"+(Game.HasAxe?"Crafted. Put it on a shortcut slot and select it to chop faster.":"Goes to your first free shortcut slot.");}if(CraftPickBtn!=null){CraftPickBtn.Disabled=Game.HasPickaxe||Game.Wood<Game.PickWoodCost||Game.Stone<Game.PickStoneCost;PickRecipe.Text=$"Wood: {Game.Wood} carried  /  {Game.PickWoodCost} needed\nStone: {Game.Stone} carried  /  {Game.PickStoneCost} needed\n"+(Game.HasPickaxe?"Crafted. Select it on a shortcut slot.":"Goes to your first free shortcut slot.");}Recipe.Text=$"Wood: {Game.Wood} carried  /  {Game.CraftCost} needed\n"+(Game.Campfire!=null?"Campfire already placed in this world.":Game.PackedCampfires>0?"Packed campfire ready to place.":"Craft one, then select its bottom slot to place.");Craft.Disabled=Game.Campfire!=null||Game.PackedCampfires>0||Game.Wood<Game.CraftCost;Place.Disabled=Game.PackedCampfires<=0||Game.Campfire!=null;Bar.Refresh(Game);}
 public void Open(){CancelDrag();_moveCell=-1;_assign="";Status.Text="";_assignLabel.Text="Drag items, or tap item then cell/shortcut. Save to keep.";Tab(0);Refresh();Layout();Show();}
}
