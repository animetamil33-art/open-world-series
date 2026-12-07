using Godot;
using System;
namespace OpenWorldSeries;
public partial class RiverProbe:Node
{
 public Main Game;
 async System.Threading.Tasks.Task Frames(int n=4){for(int i=0;i<n;i++)await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);}
 void Shot(string name)=>Game.GetViewport().GetTexture().GetImage().SavePng("/downloads/ows-b46-"+name+".png");
 public override async void _Ready()
 {
  await Frames(12);Game.SetState(GameState.Game);
  var p=Game.PlayerNode;p.SetProcess(false);
  // find the lowest dry-name valley point on the island (below sea level = water candidate)
  float bx=0,bz=0;float best=99;
  for(float x=-200;x<=200;x+=4)for(float z=-200;z<=200;z+=4){float h=TerrainNoise.HeightAt(x,z);if(h<best){best=h;bx=x;bz=z;}}
  GD.Print($"OWSRIVERMIN x={bx} z={bz} h={best}");
  Game.GameMinutes=600;Game.CurrentWorld.clockRunning=false;
  // camera on a rise looking at the low point
  float cx=bx+28,cz=bz+28;float ch=Mathf.Max(TerrainNoise.HeightAt(cx,cz)+WorldSettings.EyeHeight,best+6);
  p.Position=new Vector3(cx,ch,cz);
  var dir=new Vector3(bx-cx,best+0.5f-ch,bz-cz).Normalized();
  p.Yaw=Mathf.Atan2(-dir.X,-dir.Z);p.Pitch=Mathf.Asin(dir.Y);
  p.Rotation=Vector3.Zero;p.Cam.Position=Vector3.Zero;p.Cam.Rotation=new Vector3(p.Pitch,p.Yaw,0);
  await Frames(6);Shot("valley");
  GD.Print("OWSRIVERDONE");GetTree().Quit(0);
 }
}
