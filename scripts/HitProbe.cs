using Godot;
using System;
using System.Linq;
namespace OpenWorldSeries;
public partial class HitProbe:Node
{
 public Main Game;int pass,fail;
 void Check(bool ok,string n){GD.Print($"OWSHIT {(ok?"PASS":"FAIL")} {n}");if(ok)pass++;else fail++;}
 async System.Threading.Tasks.Task Frames(int n=4){for(int i=0;i<n;i++)await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);}
 async System.Threading.Tasks.Task Draw(){for(int i=0;i<4;i++)await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);}
 void Shot(string name){using var im=GetViewport().GetTexture().GetImage();im.SavePng("/downloads/"+name+".png");}
 void Look(Vector3 target,float dist,float eye=1.65f){var p=Game.PlayerNode;p.Position=target+new Vector3(0,eye-1.1f,dist);p.Cam.LookAt(target);}
 async System.Threading.Tasks.Task Wait(double s){double t=Time.GetTicksMsec()/1000.0+s;while(Time.GetTicksMsec()/1000.0<t)await Frames(2);}
 public override async void _Ready()
 {
  await Frames(12);Game.SetState(GameState.Game);var pl=Game.PlayerNode;pl.SetProcess(false);Game.World.Vegetation.SwayEnabled=false;
  string sp=Game.CurrentSavePath;byte[] orig=sp!=null&&FileAccess.FileExists(sp)?FileAccess.GetFileAsBytes(sp):null;
  string mode=Game.CurrentWorld.mode,diff=Game.CurrentWorld.difficulty;Game.CurrentWorld.mode="survival";Game.CurrentWorld.difficulty="normal";
  Game.Stone=0;Game.Stick=0;Game.Wood=0;Game.HasAxe=false;Game.HasPickaxe=false;Game.HotbarItems=new[]{"","","","","","","","",""};Game.InventoryItems=new string[33];Game.Health=WorldRules.MaxHealth;Game.Pickups.Reset(null);
  Check(Game.StrikeDelay>0.05f,"strike has a real swing delay in normal play");
  var tree=Game.World.Vegetation.Trees.OrderBy(t=>t.Position.DistanceSquaredTo(new Vector3(6,0,6))).First();
  var tc=tree.GlobalPosition+Vector3.Up*1.1f;
  void Reset(){tree.Basis=Basis.Identity;tree.Hp=ResourceGenerator.MaxHp;tree.Visible=true;}
  // hands
  Reset();Look(tc,2.0f);await Frames(35);
  Game.Chop();Check(tree.Hp==ResourceGenerator.MaxHp&&Game.StrikePending,"damage waits for the swing to reach the tree");
  await Wait(1.0);Check(tree.Hp==ResourceGenerator.MaxHp-1,"bare hand in reach: tree takes damage on contact");
  Game.Chop();Game.Chop();Game.Chop();await Wait(1.0);Check(tree.Hp==ResourceGenerator.MaxHp-2,"extra presses during a swing and its cooldown are ignored (3 presses, 1 hit)");
  await Wait(1.0);Reset();Look(tc,2.7f);await Frames(10);int w=Game.Wood,hp=Game.Health>0?(int)Game.Health:0;
  Game.Chop();await Wait(1.0);Check(tree.Hp==ResourceGenerator.MaxHp&&Game.Wood==w,"bare hand from too far: no damage, no wood");
  Check((int)Game.Health==hp,"missing costs no health");
  // air
  await Wait(1.0);Look(tc,2.0f);pl.Cam.LookAt(tc+new Vector3(0,40,-1));await Frames(10);Game.Chop();await Wait(1.0);Check(tree.Hp==ResourceGenerator.MaxHp,"swinging at air does nothing");
  // axe
  Game.HasAxe=true;Game.HotbarItems[0]="axe";Game.SelectedSlot=0;Game.RefreshHud();
  await Wait(1.0);Look(tc,2.7f);await Frames(10);Game.Chop();await Wait(1.0);Check(tree.Hp<ResourceGenerator.MaxHp,"axe reaches further than bare hands");
  await Wait(1.0);Reset();Look(tc,3.4f);await Frames(10);Game.Chop();await Wait(1.0);Check(tree.Hp==ResourceGenerator.MaxHp,"axe from too far: no damage");
  Check(Game.Ui.ChopBtn!=null,"button present");
  await Wait(1.0);Look(tc,2.0f);await Frames(10);Game.Chop();await Wait(0.18);await Draw();Shot("b60-hit-tree");
  // pickaxe and boulders
  Game.Pickups.Reset(null);pl.Position=new Vector3(0,TerrainNoise.HeightAtFar(0,0)+1.65f,0);Game.Pickups.Tick(pl.Position,5);await Frames(4);
  var rock=Game.Pickups.Nearby().Where(i=>i.Kind=="boulder").OrderBy(i=>i.Pos.DistanceSquaredTo(pl.Position)).First();var rc=rock.Pos+Vector3.Up*rock.Radius*0.55f;
  Game.HasAxe=false;Game.HasPickaxe=true;Game.HotbarItems=new[]{"pickaxe","","","","","","","",""};Game.SelectedSlot=0;Game.RefreshHud();
  pl.Position=rc+new Vector3(0,1.55f-rock.Radius*0.55f,3.6f+rock.Radius);pl.Cam.LookAt(rc);await Frames(8);
  await Wait(1.0);Game.Chop();await Wait(1.0);Check(rock.Hits==0&&Game.Stone==0,"pickaxe from too far: stone untouched");
  pl.Position=rc+new Vector3(0,1.55f-rock.Radius*0.55f,1.6f+rock.Radius);pl.Cam.LookAt(rc);await Frames(8);
  await Wait(1.0);Game.Chop();await Frames(2);Check(rock.Hits==0,"pickaxe damage waits for contact");await Wait(1.0);Check(rock.Hits==1&&Game.Stone>=1&&Game.Stone<=3,"pickaxe in reach: stone breaks a little on contact");
  await Wait(1.0);pl.Cam.LookAt(rc+new Vector3(0,5,-6));await Frames(6);int st=Game.Stone;Game.Chop();await Wait(1.0);Check(rock.Hits==1&&Game.Stone==st,"pickaxe swung at air: nothing");
  pl.Cam.LookAt(rc);await Frames(6);await Wait(1.0);Game.Chop();await Wait(0.18);await Draw();Shot("b60-hit-stone");
  Game.CurrentWorld.mode=mode;Game.CurrentWorld.difficulty=diff;
  if(orig!=null){using var rf=FileAccess.Open(sp,FileAccess.ModeFlags.Write);rf.StoreBuffer(orig);}else if(sp!=null&&FileAccess.FileExists(sp))DirAccess.RemoveAbsolute(sp);
  GD.Print($"OWSHITDONE pass={pass} fail={fail}");GetTree().Quit(fail==0?0:1);
 }
}
