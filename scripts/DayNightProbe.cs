using Godot;
using System;
namespace OpenWorldSeries;
public partial class DayNightProbe:Node
{
 public Main Game;
 async System.Threading.Tasks.Task Frames(int n=4){for(int i=0;i<n;i++)await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);}
 void Shot(string name)=>Game.GetViewport().GetTexture().GetImage().SavePng("/downloads/ows-b47-"+name+".png");
 public override async void _Ready()
 {
  await Frames(12);Game.SetState(GameState.Game);
  var p=Game.PlayerNode;p.SetProcess(false);
  p.Position=new Vector3(6,TerrainNoise.HeightAt(6,6)+WorldSettings.EyeHeight,6);
  p.Yaw=-0.6f;p.Pitch=0.03f;p.Rotation=Vector3.Zero;p.Cam.Position=Vector3.Zero;p.Cam.Rotation=new Vector3(p.Pitch,p.Yaw,0);
  Game.CurrentWorld.clockRunning=false; // hold the clock so each shot keeps its minute
  foreach(var kv in new[]{Tuple.Create(390,"day"),Tuple.Create(340,"dawn"),Tuple.Create(1100,"dusk"),Tuple.Create(1300,"night")})
  {
   Game.GameMinutes=kv.Item1;await Frames(6);Shot(kv.Item2);
  }
  Game.GameMinutes=1300;p.Pitch=0.55f;p.Cam.Rotation=new Vector3(p.Pitch,p.Yaw,0);await Frames(6);Shot("nightup");
  GD.Print("OWSDAYNIGHTDONE");GetTree().Quit(0);
 }
}
