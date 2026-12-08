using Godot;
using System;
using System.Linq;
namespace OpenWorldSeries;
public partial class AxeProbe:Node
{
 public Main Game;int pass,fail;
 void Check(bool ok,string n){GD.Print($"OWSAXE {(ok?"PASS":"FAIL")} {n}");if(ok)pass++;else fail++;}
 async System.Threading.Tasks.Task Frames(int n=4){for(int i=0;i<n;i++)await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);}
 async System.Threading.Tasks.Task Draw(){for(int i=0;i<4;i++)await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);}
 void Shot(string name){using var im=GetViewport().GetTexture().GetImage();im.SavePng("/downloads/axe-"+name+".png");}
 public override async void _Ready()
 {
  await Frames(12);Game.SetState(GameState.Game);Game.PlayerNode.SetProcess(false);Game.World.Vegetation.SwayEnabled=false;
  string sp=Game.CurrentSavePath;byte[] orig=sp!=null&&FileAccess.FileExists(sp)?FileAccess.GetFileAsBytes(sp):null;
  Game.HasAxe=false;Game.Stone=Game.AxeStoneCost;Game.Wood=Game.AxeCost-1;
  if(Game.AxeCost>0)Check(!Game.CraftAxe()&&!Game.HasAxe,"cannot craft without enough wood");
  Game.Wood=9;Game.Stone=Game.AxeStoneCost-1;Game.HasAxe=false;for(int i=0;i<9;i++)Game.HotbarItems[i]="";
  if(Game.AxeStoneCost>0)Check(!Game.CraftAxe()&&!Game.HasAxe,"cannot craft with wood but not enough stone");
  Game.Stone=Game.AxeStoneCost+1;
  var ui=Game.Ui.BackpackRoot;ui.Open();ui.Tab(1);await Frames(6);await Draw();Shot("1-blueprints");
  ui.AxeChoice.EmitSignal(Button.SignalName.Pressed);await Frames(6);await Draw();Shot("2-axe-recipe");
  Check(!ui.CraftAxeBtn.Disabled,"craft button enabled with wood");
  ui.CraftAxeBtn.EmitSignal(Button.SignalName.Pressed);await Frames(6);
  Check(Game.HasAxe&&Game.Wood==9-Game.AxeCost&&Game.Stone==1,"axe crafted, wood and stone spent");
  Check(Game.HotbarItems[Game.SelectedSlot]=="axe"&&Game.AxeEquipped,"axe on first free shortcut and equipped");
  Check(ui.CraftAxeBtn.Disabled,"cannot craft a second axe");
  ui.Tab(0);ui.Refresh();await Frames(6);await Draw();Shot("3-satchel");
  Check(Game.InventoryItems.Count(x=>x=="axe")+Game.HotbarItems.Count(x=>x=="axe")==1,"axe appears in exactly one place");
  ui.Hide();Game.Ui.BackpackRoot.Visible=false;await Frames(4);
  var tree=Game.World.Vegetation.Trees.OrderBy(t=>t.Position.DistanceSquaredTo(new Vector3(6,0,6))).First();
  var p=tree.GlobalPosition;tree.Basis=Basis.Identity;tree.Hp=ResourceGenerator.MaxHp;tree.Visible=true;Game.PlayerNode.Position=p+new Vector3(0,1.65f,2.0f);Game.PlayerNode.Cam.LookAt(p+Vector3.Up*1.2f);await Frames(35);
  int hp0=tree.Hp;Game.Chop();int withAxe=hp0-tree.Hp;
  tree.Hp=hp0;Game.SelectedSlot=8;Game.RefreshHud();Check(!Game.AxeEquipped,"axe not equipped on another slot");Game.Chop();int without=hp0-tree.Hp;
  GD.Print($"OWSAXE damage without={without} with={withAxe}");
  Check(without>=1&&withAxe==without+WorldRules.AxeBonus,"axe adds exactly the bonus damage");
  tree.Hp=hp0;Game.SelectedSlot=Array.IndexOf(Game.HotbarItems,"axe");
  Check(Game.SaveGame(),"save with axe");var d=WorldSaveManager.Load(Game.CurrentSavePath);
  Check(d.axe==true&&d.inventoryItems.Count(x=>x=="axe")+d.hotbarItems.Count(x=>x=="axe")==1,"axe round-trips in save");
  Game.HasAxe=false;Game.ApplySave(d,true);Check(Game.HasAxe&&Game.AxeEquipped,"axe restored on load");
  var old=new WorldSaveManager.SaveData{wood=4,hotbarItems=new string[9],inventoryItems=new string[33]};
  string path="user://probe_axe_old.json";
  { using var f=FileAccess.Open(path,FileAccess.ModeFlags.Write);f.StoreString("{\"v\":1,\"t\":1,\"x\":3,\"z\":4,\"flying\":false,\"yaw\":0,\"pitch\":0,\"wood\":6,\"won\":false,\"packedCampfires\":0,\"hotbarItems\":[\"wood\",\"\",\"\",\"\",\"\",\"\",\"\",\"\",\"\"],\"inventoryItems\":[\"wood\"],\"selectedSlot\":0}"); }
  var before=FileAccess.GetFileAsBytes(path);var o=WorldSaveManager.Load(path);
  Check(o!=null&&!o.axe.HasValue&&before.SequenceEqual(FileAccess.GetFileAsBytes(path)),"old save loads without axe, bytes unchanged");
  Game.ApplySave(o,true);Check(!Game.HasAxe&&!Game.InventoryItems.Contains("axe"),"old save gives no axe");
  Game.PlayerNode.Position=p+new Vector3(3.5f,1.7f,4.5f);
  if(orig!=null){using var rf=FileAccess.Open(sp,FileAccess.ModeFlags.Write);rf.StoreBuffer(orig);}else if(sp!=null&&FileAccess.FileExists(sp))DirAccess.RemoveAbsolute(sp);
  GD.Print($"OWSAXEDONE pass={pass} fail={fail}");DirAccess.RemoveAbsolute(path);GetTree().Quit(fail==0?0:1);
 }
}
