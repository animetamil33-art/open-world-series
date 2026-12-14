using Godot;
using System.Linq;
namespace OpenWorldSeries;
public partial class StoneShowProbe:Node
{
 public Main Game;
 async System.Threading.Tasks.Task Frames(int n=4){for(int i=0;i<n;i++)await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);}
 async System.Threading.Tasks.Task Draw(){for(int i=0;i<4;i++)await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);}
 void Shot(string name){using var im=GetViewport().GetTexture().GetImage();im.SavePng("/downloads/"+name+".png");}
 public override async void _Ready()
 {
  await Frames(12);Game.SetState(GameState.Game);var pl=Game.PlayerNode;pl.SetProcess(false);Game.World.Vegetation.SwayEnabled=false;
  var root=new Node3D();Game.AddChild(root);float bx=60,bz=60;
  for(int t=0;t<6;t++)
  {
   PickupField.ForceType=t;
   for(int k=0;k<2;k++)
   {
    float x=bx+(t-2.5f)*1.5f+k*0.5f,z=bz-(k*0.0f);float h=TerrainNoise.HeightAtFar(x,z);
    var it=new PickupField.Item{Id="p"+t+k,Kind="stone",Pos=new Vector3(x,h,z+k*0.6f+0.4f)};root.AddChild(Game.Pickups.BuildPreview(it));
   }
   float bxx=bx+(t-2.5f)*3.6f,bzz=bz-6f;float bh=TerrainNoise.HeightAtFar(bxx,bzz);
   var bi=new PickupField.Item{Id="b"+t,Kind="boulder",Pos=new Vector3(bxx,bh,bzz),Radius=0.9f};root.AddChild(Game.Pickups.BuildPreview(bi));
  }
  PickupField.ForceType=-1;
  GD.Print($"OWSSTONE verts_total_unique={PickupField.VertexTotal()}");
  for(int t=0;t<5;t++)GD.Print($"OWSSTONE {PickupField.RockTypes[t]} small={PickupField.RockVerts(PickupField.SmallMesh(t,0))}");   // b137: the big rock art is his model now, so there is no big vertex count to print
  GD.Print($"OWSSTONE crystal={PickupField.RockVerts(PickupField.SmallMesh(5,0))}");
  float gy=TerrainNoise.HeightAtFar(bx,bz);
  pl.Position=new Vector3(bx,gy+1.5f,bz+3.2f);pl.Cam.LookAt(new Vector3(bx,gy+0.2f,bz));await Frames(8);await Draw();Shot("b60-stones-small");
  pl.Position=new Vector3(bx,gy+2.4f,bz+6f);pl.Cam.LookAt(new Vector3(bx,gy+0.7f,bz-5f));await Frames(8);await Draw();Shot("b60-stones-big");
  GetTree().Quit();
 }
}
