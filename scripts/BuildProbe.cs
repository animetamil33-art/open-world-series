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
 static float CellTop(int ix,int iz){float m=-1e9f;for(int i=0;i<=4;i++)for(int j=0;j<=4;j++)m=Math.Max(m,TerrainNoise.HeightAtFar(ix*3f+i*.75f,iz*3f+j*.75f));return m+BuildSystem.WallH+.12f;}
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
  // ---- b62: window, door, stairs, levels ----
  B.Reset(null);Game.Wood=200;Game.Stick=100;
  int w0=Game.Wood,s0=Game.Stick;B.TryPlace(4,40,40,0);Check(w0-Game.Wood==3&&s0-Game.Stick==2,"window costs 3 wood + 2 sticks");
  w0=Game.Wood;s0=Game.Stick;B.TryPlace(5,41,40,0);Check(w0-Game.Wood==6&&s0-Game.Stick==4,"stairs cost 6 wood + 4 sticks");
  w0=Game.Wood;s0=Game.Stick;B.TryPlace(6,42,40,0);Check(w0-Game.Wood==5&&s0-Game.Stick==3,"door costs 5 wood + 3 sticks");
  Check(B.TryPlace(0,10,10,0,1)!=null,"upper floor needs something below it");
  B.TryPlace(0,10,10,0,0);Check(B.TryPlace(0,10,10,0,1)==null,"upper floor works over a built floor");
  Check(B.TryPlace(0,10,10,0,3)!=null,"no fourth level");
  B.Reset(null);Game.Wood=300;Game.Stick=200;
  // door
  B.TryPlace(6,20,20,0);await Frames(6);var door=B.At("w:x:20:20:0");var dp=Game.PlayerNode;
  float dgy=TerrainNoise.HeightAtFar(61.5f,59);var dtf=new Transform3D(Basis.Identity,new Vector3(61.5f,dgy+1.65f,58.8f));
  Check(pl.TestMove(dtf,new Vector3(0,0,2.4f)),"closed door blocks the player");
  pl.Position=new Vector3(61.5f,dgy+1.65f,63f);pl.Cam.LookAt(new Vector3(61.5f,dgy+1.2f,60));await Frames(6);
  Check(B.AimedDoor(pl.Cam,3.0f)==door,"crosshair on a door aims it");
  pl.Position=new Vector3(61.5f,dgy+1.65f,66f);await Frames(2);Check(B.AimedDoor(pl.Cam,3.0f)==null,"door too far is not aimed");
  pl.Position=new Vector3(61.5f,dgy+1.65f,63f);await Frames(2);Game.StrikeDelay=0;Game.Chop();Check(door.Open,"action button opens the aimed door");
  await Frames(4);Check(!pl.TestMove(dtf,new Vector3(0,0,2.4f)),"open door lets the player through");
  pl.Position=new Vector3(60.4f,dgy+1.65f,62.4f);pl.Cam.LookAt(new Vector3(61.5f,dgy+1.2f,60));await Frames(6);await Draw();Shot("b62-door-open");
  Game.Chop();Check(!door.Open,"action button closes it again");Game.StrikeDelay=0.14f;
  // stairs and upper floor
  int qx=30,qz=30;bool FlatCell(int a,int b){float mx=-1e9f,mn=1e9f;for(int i=0;i<=4;i++)for(int j=0;j<=4;j++){float h=TerrainNoise.HeightAtFar(a*3f+i*.75f,b*3f+j*.75f);mx=Math.Max(mx,h);mn=Math.Min(mn,h);}return mx-mn<.12f&&mn>1f;}
  for(int a=-30;a<30;a++)for(int b=-30;b<30;b++)if(qx==30&&qz==30&&FlatCell(a,b)&&FlatCell(a,b-1)&&FlatCell(a,b+1)){qx=a;qz=b;}
  GD.Print($"OWSBUILD info flatcell={qx},{qz}");
  B.Reset(null);B.TryPlace(5,qx,qz,0);B.TryPlace(0,qx,qz-1,0,1);await Frames(4);
  float sx=qx*3+1.5f,zBottom=qz*3+2.9f;float baseY=TerrainNoise.HeightAtFar(sx,zBottom);
  pl.Position=new Vector3(sx,baseY+1.65f,zBottom);float z=zBottom;
  for(int i=0;i<60;i++){z-=.15f;var lim=TerrainWalk.Limit(new Vector2(sx,pl.Position.Z),new Vector2(sx,z),pl.GroundHeight);z=lim.Y;pl.Position=new Vector3(sx,pl.GroundHeight(sx,z)+1.65f,z);if(z<(qz-1)*3+1.5f)break;}
  float cl=0;
  GD.Print($"OWSBUILD info walkedZ={z:0.00} y={pl.Position.Y:0.00}");
  Check(z<qz*3-1.0f&&pl.Position.Y>baseY+2.2f,"player climbs the stairs onto the upper floor");
  var under=new Vector3(qx*3+1.5f,0,(qz-1)*3+1.5f);pl.Position=new Vector3(under.X,TerrainNoise.HeightAtFar(under.X,under.Z)+1.65f,under.Z);
  Check(Mathf.Abs(pl.GroundHeight(under.X,under.Z)-TerrainNoise.HeightAtFar(under.X,under.Z))<.001f,"walking under an upper floor stays on the ground");
  Check(!B.Surface(sx+4.6f,zBottom,baseY+1,out _),"no surface outside the stairs");
  Check(B.Serialize().Count==2&&B.Serialize().Any(x=>x.EndsWith(",1")),"levels are saved");
  B.Reset(new[]{"1,0,0,0"});Check(B.Count==1,"old four-field saves still load");
  // two-storey house for screenshots
  B.Reset(null);Game.Wood=500;Game.Stick=300;
  foreach(var c in new[]{(4,1),(5,1),(4,0)})B.TryPlace(0,c.Item1,c.Item2,0);B.TryPlace(5,5,0,3);
  B.TryPlace(6,4,1,2);B.TryPlace(4,5,1,2);B.TryPlace(4,4,0,0);B.TryPlace(1,5,0,0);B.TryPlace(1,4,0,3);B.TryPlace(4,4,1,3);B.TryPlace(1,5,0,1);B.TryPlace(4,5,1,1);
  B.TryPlace(0,4,0,0,1);B.TryPlace(4,4,0,0,1);B.TryPlace(1,4,0,3,1);B.TryPlace(1,4,0,2,1);B.TryPlace(1,4,0,1,1);B.TryPlace(3,4,0,0,1);
  B.TryPlace(3,5,0,0);B.TryPlace(3,4,1,0);B.TryPlace(3,5,1,0);
  GD.Print($"OWSBUILD info twostoreyPieces={B.Count}");Check(B.Count>=20,"two-storey house with window, door, stairs and upper floor builds");
  await Frames(6);var houseDoor=B.At("w:x:4:2:0");
  float hy(float x,float zz)=>TerrainNoise.HeightAtFar(x,zz);
  pl.Position=new Vector3(25,hy(25,12)+1.65f,12);pl.Cam.LookAt(new Vector3(15,hy(15,3)+2.5f,3));await Frames(6);await Draw();Shot("b62-house-two-storey");
  B.ToggleDoor(houseDoor);pl.Position=new Vector3(11,hy(11,13)+1.65f,13);pl.Cam.LookAt(new Vector3(13.5f,hy(13.5f,6)+1.2f,6));await Frames(6);await Draw();Shot("b62-house-front");
  float upY=CellTop(4,0)+1.65f;pl.Position=new Vector3(13.5f,upY,2.2f);pl.Cam.LookAt(new Vector3(13.5f,upY-.2f,-3));await Frames(6);await Draw();Shot("b62-house-upstairs");
  pl.Position=new Vector3(16.8f,hy(16.8f,4.3f)+1.65f,4.3f);pl.Cam.LookAt(new Vector3(13.5f,hy(13.5f,3.5f)+2.4f,1.5f));await Frames(6);await Draw();Shot("b62-house-stairs");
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
