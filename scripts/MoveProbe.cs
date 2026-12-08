using Godot;
using System;
using System.Linq;
namespace OpenWorldSeries;
public partial class MoveProbe:Node
{
 public Main Game;int pass,fail;
 void Check(bool ok,string n){GD.Print($"OWSMOVE {(ok?"PASS":"FAIL")} {n}");if(ok)pass++;else fail++;}
 async System.Threading.Tasks.Task Frames(int n=3){for(int i=0;i<n;i++)await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);}
 async System.Threading.Tasks.Task Draw(){for(int i=0;i<4;i++)await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);}
 void Shot(string name){using var im=GetViewport().GetTexture().GetImage();im.SavePng("/downloads/"+name+".png");}
 Vector2 C(Control c)=>c.GetGlobalRect().GetCenter();
 void Ev(bool press,Vector2 p,bool motion=false){if(motion)Input.ParseInputEvent(new InputEventMouseMotion{Position=p,GlobalPosition=p});else Input.ParseInputEvent(new InputEventMouseButton{ButtonIndex=MouseButton.Left,Pressed=press,Position=p,GlobalPosition=p});}
 async System.Threading.Tasks.Task Drag(Control from,Control to){var a=C(from);var b=C(to);Ev(true,a);await Frames();Ev(false,a+(b-a)*.3f,true);await Frames();Ev(false,a+(b-a)*.7f,true);await Frames();Ev(false,b,true);await Frames();Ev(false,b);await Frames(4);}
 int Count(string item)=>Game.HotbarItems.Count(x=>x==item)+Game.InventoryItems.Count(x=>x==item);
 public override async void _Ready()
 {
  await Frames(12);Game.SetState(GameState.Game);Game.PlayerNode.SetProcess(false);Game.World.Vegetation.SwayEnabled=false;
  string sp=Game.CurrentSavePath;byte[] orig=sp!=null&&FileAccess.FileExists(sp)?FileAccess.GetFileAsBytes(sp):null;
  var ui=Game.Ui.BackpackRoot;
  Game.Wood=8;Game.HasAxe=true;Game.PackedCampfires=0;Game.InventoryItems=new string[33];Game.HotbarItems=new[]{"","","","","","","","",""};Game.InventoryItems[0]="wood";Game.InventoryItems[1]="axe";
  Game.NormalizeItems();ui.Open();ui.Tab(0);ui.Refresh();await Frames(6);
  await Drag(ui.Cells[0],ui.Bar.Slots[3]);
  Check(Game.HotbarItems[3]=="wood"&&Game.InventoryItems[0]==null&&Count("wood")==1,"inventory->hotbar moves wood (no clone)");
  await Drag(ui.Bar.Slots[3],ui.Bar.Slots[5]);
  Check(Game.HotbarItems[5]=="wood"&&Game.HotbarItems[3]==""&&Count("wood")==1,"slot->slot moves wood");
  await Drag(ui.Bar.Slots[5],ui.Cells[4]);
  Check(Game.InventoryItems[4]=="wood"&&Game.HotbarItems[5]==""&&Count("wood")==1,"hotbar->inventory moves wood back");
  await Drag(ui.Cells[4],ui.Bar.Slots[0]);await Drag(ui.Cells[1],ui.Bar.Slots[0]);
  Check(Game.HotbarItems[0]=="axe"&&Game.InventoryItems[1]=="wood"&&Count("wood")==1&&Count("axe")==1,"drop on occupied slot swaps with source");
  await Drag(ui.Bar.Slots[0],ui.Cells[1]);
  Check(Game.HotbarItems[0]=="wood"&&Game.InventoryItems[1]=="axe"&&Count("wood")==1&&Count("axe")==1,"hotbar->occupied cell swaps");
  await Frames(4);await Draw();Shot("b52-move-after");
  Check(Game.SaveGame(),"save after moves");var d=WorldSaveManager.Load(Game.CurrentSavePath);
  Check(d.hotbarItems[0]=="wood"&&d.inventoryItems[1]=="axe"&&d.inventoryItems.Count(x=>x=="wood")==0,"moved positions saved exactly");
  Game.HotbarItems=new[]{"","","","","","","","",""};Game.InventoryItems=new string[33];Game.ApplySave(d,true);
  Check(Game.HotbarItems[0]=="wood"&&Game.InventoryItems[1]=="axe"&&Count("wood")==1&&Count("axe")==1,"moved positions restored on load");
  // b51 cloned-state save
  var cl=new WorldSaveManager.SaveData{wood=6,axe=true,hotbarItems=new[]{"wood","wood","axe","","","","","",""},inventoryItems=new string[33],selectedSlot=0};cl.inventoryItems[0]="wood";cl.inventoryItems[1]="axe";
  Game.ApplySave(cl,true);
  Check(Count("wood")==1&&Count("axe")==1&&Game.HotbarItems[0]=="wood"&&Game.HotbarItems[1]==""&&Game.HotbarItems[2]=="axe"&&Game.InventoryItems.All(x=>x==null),"b51 cloned save migrates: keep first hotbar copy, drop duplicates");
  Check(Game.Wood==6&&Game.HasAxe,"migration keeps wood count and axe");
  // plain old save: wood only in inventory stays there
  var os=new WorldSaveManager.SaveData{wood=3,hotbarItems=new string[9],inventoryItems=new string[33]};os.inventoryItems[2]="wood";Game.ApplySave(os,true);
  Check(Game.InventoryItems[2]=="wood"&&Count("wood")==1,"old inventory-only save unchanged");
  // wood gained with nowhere listed gets one cell
  Game.InventoryItems=new string[33];Game.HotbarItems=new[]{"","","","","","","","",""};Game.RefreshHud();
  Check(Count("wood")==1,"carried wood always shown in exactly one place");
  // tap-assign flow also moves
  Game.InventoryItems=new string[33];Game.HotbarItems=new[]{"","","","","","","","",""};Game.InventoryItems[0]="wood";Game.NormalizeItems();ui.Refresh();
  ui.PlaceInSlot("wood",2);Check(Game.HotbarItems[2]=="wood"&&Count("wood")==1,"tap-assign path moves");
  ui.ClearSlot(2);Check(Count("wood")==1&&Game.HotbarItems[2]=="","clearing a shortcut returns item to bag");
  // first-person axe view
  ui.Visible=false;Game.Ui.BackpackRoot.Visible=false;Game.HasAxe=true;Game.HotbarItems=new[]{"axe","","","","","","","",""};Game.SelectedSlot=0;Game.Wood=3;Game.RefreshHud();
  Check(Game.PlayerNode.AxeView.Visible,"axe view shown when axe equipped");
  var tree=Game.World.Vegetation.Trees.OrderBy(t=>t.Position.DistanceSquaredTo(new Vector3(6,0,6))).First();var p=tree.GlobalPosition;
  tree.Basis=Basis.Identity;tree.Hp=ResourceGenerator.MaxHp;tree.Visible=true;Game.PlayerNode.Position=p+new Vector3(0,1.65f,3);Game.PlayerNode.Cam.LookAt(p+Vector3.Up*1.2f);await Frames(35);await Draw();Shot("b52-axe-idle");
  Game.Chop();Game.PlayerNode.UpdateAxe(0.15f);await Frames(2);await Draw();Shot("b52-axe-swing");
  await Frames(30);
  Game.SelectedSlot=1;Game.RefreshHud();Check(!Game.PlayerNode.AxeView.Visible,"axe view hidden when another slot selected");
  if(orig!=null){using var rf=FileAccess.Open(sp,FileAccess.ModeFlags.Write);rf.StoreBuffer(orig);}
  GD.Print($"OWSMOVEDONE pass={pass} fail={fail}");GetTree().Quit(fail==0?0:1);
 }
}
