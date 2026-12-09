using Godot;
using System.Linq;
namespace OpenWorldSeries;
/// <summary>Screenshot harness: every tree design in a row, plus the vertex cost of each design.</summary>
public partial class TreeShowProbe:Node
{
 public Main Game;
 async System.Threading.Tasks.Task Frames(int n=4){for(int i=0;i<n;i++)await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);}
 async System.Threading.Tasks.Task Draw(){for(int i=0;i<4;i++)await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);}
 void Shot(string name){using var im=GetViewport().GetTexture().GetImage();im.SavePng("/downloads/"+name+".png");}
 static int Verts(Node n){int v=0;foreach(var c in n.GetChildren()){if(c is MeshInstance3D m&&m.Mesh!=null)for(int s=0;s<m.Mesh.GetSurfaceCount();s++)v+=(m.Mesh as ArrayMesh)?.SurfaceGetArrayLen(s)??0;v+=Verts(c);}return v;}
 public override async void _Ready()
 {
  await Frames(12);Game.SetState(GameState.Game);var pl=Game.PlayerNode;pl.SetProcess(false);Game.World.Vegetation.SwayEnabled=false;
  Game.World.Vegetation.Visible=false;
  var root=new Node3D{Name="Showcase"};Game.AddChild(root);
  float baseX=40,baseZ=40;float gy=TerrainNoise.HeightAtFar(baseX,baseZ);
  var groups=new[]{new Node3D(),new Node3D()};foreach(var gn in groups)root.AddChild(gn);
  for(int d=0;d<VegetationGenerator.DesignCount;d++)
  {
   int grp=d<7?0:1,col=d<7?d:d-7;float x=baseX+(col-3)*7.5f,z=baseZ;
   var t=Game.World.Vegetation.BuildTreePreview(d,x,z);t.Position=new Vector3(x,TerrainNoise.HeightAtFar(x,z),z);groups[grp].AddChild(t);
   GD.Print($"OWSSHOW design={d} vertices={Verts(t)}");
  }
  for(int grp=0;grp<2;grp++)
  {
   groups[0].Visible=grp==0;groups[1].Visible=grp==1;
   pl.Position=new Vector3(baseX,gy+3f,baseZ+30);pl.Cam.LookAt(new Vector3(baseX,gy+3.5f,baseZ));await Frames(8);await Draw();Shot(grp==0?"b59-trees-row1":"b59-trees-row2");
  }
  groups[0].Visible=true;groups[1].Visible=false;
  float cx=baseX-3*7.5f;pl.Position=new Vector3(cx+2f,gy+3.2f,baseZ+9);pl.Cam.LookAt(new Vector3(cx,gy+4.4f,baseZ));await Frames(8);await Draw();Shot("b64-leaves-close1");
  cx=baseX+1*7.5f;pl.Position=new Vector3(cx+2f,gy+3.0f,baseZ+9);pl.Cam.LookAt(new Vector3(cx,gy+4.0f,baseZ));await Frames(8);await Draw();Shot("b64-leaves-close2");
  GD.Print("OWSSHOWDONE");GetTree().Quit();
 }
}
