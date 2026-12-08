using Godot;
using System.Linq;
namespace OpenWorldSeries;
public partial class HeadProbe:Node
{
 public Main Game;
 async System.Threading.Tasks.Task Frames(int n=3){for(int i=0;i<n;i++)await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);}
 async System.Threading.Tasks.Task Draw(){for(int i=0;i<4;i++)await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);}
 public override async void _Ready()
 {
  await Frames(12);Game.SetState(GameState.Game);Game.PlayerNode.SetProcess(false);
  string tag=System.Environment.GetEnvironmentVariable("HEADTAG")??"x";
  var body=Game.PlayerNode.Body;body.Visible=false;
  var m=new ExplorerModel{FirstPerson=false};Game.AddChild(m);
  var o=Game.PlayerNode.Position+new Vector3(0,70f,0);m.Position=o;m.Rotation=new Vector3(0,Mathf.Pi,0);
  var cam=new Camera3D{Fov=28,Current=true};Game.AddChild(cam);
  string[] names={"front","side","back","full"};
  var head=o+new Vector3(0,1.55f,0);
  Vector3[] pos={head+new Vector3(0,.05f,1.5f),head+new Vector3(1.4f,.05f,.5f),head+new Vector3(0,.15f,-1.5f),o+new Vector3(0,.95f,3.2f)};
  for(int i=0;i<4;i++){cam.Position=pos[i];cam.LookAt(i==3?o+new Vector3(0,.95f,0):head);cam.Fov=i==3?40:28;await Frames(5);await Draw();using var im=GetViewport().GetTexture().GetImage();im.SavePng($"/downloads/head-{tag}-{names[i]}.png");}
  GetTree().Quit();
 }
}
