using Godot;
using System;
using System.Linq;
namespace OpenWorldSeries;
public partial class BuildProbe:Node
{
 public Main Game;int pass,fail;
 void Check(bool ok,string n){GD.Print($"OWSBUILD {(ok?"PASS":"FAIL")} {n}");if(ok)pass++;else fail++;}
 async System.Threading.Tasks.Task Frames(int n=4){for(int i=0;i<n;i++)await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);}
 async System.Threading.Tasks.Task Draw(){for(int i=0;i<4;i++)await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);}
 void Shot(string name){using var im=GetViewport().GetTexture().GetImage();im.SavePng("/downloads/"+name+".png");}
 public override async void _Ready()
 {
  await Frames(12);Game.SetState(GameState.Game);var pl=Game.PlayerNode;pl.SetProcess(false);Game.World.Vegetation.SwayEnabled=false;
  string sp=Game.CurrentSavePath;byte[] orig=sp!=null&&FileAccess.FileExists(sp)?FileAccess.GetFileAsBytes(sp):null;
  string mode=Game.CurrentWorld.mode,diff=Game.CurrentWorld.difficulty;Game.CurrentWorld.mode="survival";Game.CurrentWorld.difficulty="normal";
  var B=Game.Build;B.Reset(null);Game.Wood=0;Game.Stick=0;Game.Stone=0;Game.HasAxe=false;Game.HotbarItems=new[]{"","","","","","","","",""};Game.InventoryItems=new string[33];
  Check(B.TryPlace(0,0,0,0)!=null&&B.Count==0,"cannot build without materials");
  Game.Wood=10;Game.Stick=4;
  Check(B.TryPlace(0,0,0,0)==null&&Game.Wood==6&&Game.Stick==2&&B.Count==1,"floor costs 4 wood + 2 sticks");
  Check(B.TryPlace(0,0,0,0)!=null&&Game.Wood==6,"same slot refused, nothing spent");
  Check(B.TryRemove(0,0,0,0)==null&&Game.Wood==10&&Game.Stick==4&&B.Count==0,"remove refunds full cost");
  Check(B.TryPlace(1,2,2,0)==null&&B.TryPlace(1,2,1,2)!=null,"wall edge shared by two cells counts once");
  B.Reset(null);Game.Wood=300;Game.Stick=200;
  for(int ix=0;ix<2;ix++)for(int iz=0;iz<2;iz++){B.TryPlace(0,ix,iz,0);B.TryPlace(3,ix,iz,0);}
  B.TryPlace(2,0,0,0);B.TryPlace(1,1,0,0);B.TryPlace(1,0,0,3);B.TryPlace(1,0,1,3);B.TryPlace(1,1,0,1);B.TryPlace(1,1,1,1);B.TryPlace(1,0,1,2);B.TryPlace(1,1,1,2);
  int cnt=B.Count;Check(cnt==16,$"house has 16 pieces (got {cnt})");
  int spentW=300-Game.Wood,spentS=200-Game.Stick;Check(spentW==4*4+4*4+4+3*7&&spentS==2*4+3*4+3+2*7,$"costs add up (wood {spentW}, sticks {spentS})");
  await Frames(6);
  float gy=TerrainNoise.HeightAtFar(4.5f,-1);var tf=new Transform3D(Basis.Identity,new Vector3(4.5f,gy+1.65f,-1.2f));
  Check(pl.TestMove(tf,new Vector3(0,0,2.4f)),"wall blocks the player");
  float gy2=TerrainNoise.HeightAtFar(1.5f,-1);var tf2=new Transform3D(Basis.Identity,new Vector3(1.5f,gy2+1.65f,-1.2f));
  Check(!pl.TestMove(tf2,new Vector3(0,0,2.4f)),"doorway lets the player walk in");
  // save round trip
  Check(Game.SaveGame(),"save with house");var d=WorldSaveManager.Load(Game.CurrentSavePath);
  Check(d.structures!=null&&d.structures.Count==16,"structures saved");
  var before=B.Serialize();B.Reset(null);Check(B.Count==0,"cleared");Game.ApplySave(d,true);Check(B.Count==16&&B.Serialize().SequenceEqual(before),"load restores the same house");
  // old save
  string path="user://probe_build_old.json";
  { using var f=FileAccess.Open(path,FileAccess.ModeFlags.Write);f.StoreString("{\"v\":1,\"t\":1,\"x\":3,\"z\":4,\"flying\":false,\"yaw\":0,\"pitch\":0,\"wood\":6,\"won\":false,\"packedCampfires\":0,\"hotbarItems\":[\"wood\",\"\",\"\",\"\",\"\",\"\",\"\",\"\",\"\"],\"inventoryItems\":[\"wood\"],\"selectedSlot\":0}"); }
  var bb=FileAccess.GetFileAsBytes(path);var o=WorldSaveManager.Load(path);Check(o!=null&&bb.SequenceEqual(FileAccess.GetFileAsBytes(path)),"old save loads, bytes unchanged");
  Game.ApplySave(o,true);Check(B.Count==0&&Game.Wood==6,"old save: no structures, wood kept");
  // bad entries ignored
  B.Reset(new[]{"9,0,0,0","1,x,0,0","1,0,0","0,0,0,0","0,0,0,0"});Check(B.Count==1,"invalid or duplicate saved entries ignored");
  // creative is free
  Game.CurrentWorld.mode="creative";B.Reset(null);Game.Wood=0;Game.Stick=0;Check(B.TryPlace(3,0,0,0)==null&&Game.Wood==0,"creative building is free");Game.CurrentWorld.mode="survival";
  // screenshots
  B.Reset(d.structures);await Frames(4);
  pl.Position=new Vector3(9,TerrainNoise.HeightAtFar(9,11)+1.65f,11);pl.Cam.LookAt(new Vector3(3,TerrainNoise.HeightAtFar(3,3)+1.6f,3));await Frames(6);await Draw();Shot("b60-house-outside");
  pl.Position=new Vector3(-4,TerrainNoise.HeightAtFar(-4,-2)+1.65f,-2);pl.Cam.LookAt(new Vector3(3,TerrainNoise.HeightAtFar(3,3)+1.4f,3));await Frames(6);await Draw();Shot("b60-house-door");
  pl.Position=new Vector3(4.5f,TerrainNoise.HeightAtFar(4.5f,4.5f)+1.65f,4.5f);pl.Cam.LookAt(new Vector3(1.5f,TerrainNoise.HeightAtFar(1.5f,0)+1.3f,0));await Frames(6);await Draw();Shot("b60-house-inside");
  B.Reset(null);Game.Wood=40;Game.Stick=20;Game.RefreshHud();B.SetActive(true);B.Selected=1;pl.Yaw=0;
  pl.Position=new Vector3(3,TerrainNoise.HeightAtFar(3,14)+1.65f,14);pl.Cam.Rotation=new Vector3(-0.25f,0,0);B.TryPlace(0,1,2,0);B.TryPlace(0,0,2,0);B.TryPlace(1,0,2,0);
  await Frames(8);await Draw();Shot("b60-build-menu");
  Check(B.Active&&B.Panel.Visible&&B.BuildBtn.Visible,"build button and panel show in game");
  B.SetActive(false);Check(!B.Panel.Visible,"close hides the panel");
  Game.CurrentWorld.mode=mode;Game.CurrentWorld.difficulty=diff;
  if(orig!=null){using var rf=FileAccess.Open(sp,FileAccess.ModeFlags.Write);rf.StoreBuffer(orig);}else if(sp!=null&&FileAccess.FileExists(sp))DirAccess.RemoveAbsolute(sp);
  GD.Print($"OWSBUILDDONE pass={pass} fail={fail}");DirAccess.RemoveAbsolute(path);GetTree().Quit(fail==0?0:1);
 }
}
