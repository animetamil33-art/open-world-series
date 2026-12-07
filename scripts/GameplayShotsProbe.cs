using Godot;
using System;
namespace OpenWorldSeries;
public partial class GameplayShotsProbe:Node
{
 public Main Game;
 async System.Threading.Tasks.Task Frames(int n=4){for(int i=0;i<n;i++)await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);}
 void Shot(string name)=>Game.GetViewport().GetTexture().GetImage().SavePng("/downloads/ows-feature-"+name+".png");
 public override async void _Ready()
 {
  await Frames(12);Game.SetState(GameState.Game);
  var p=Game.PlayerNode;p.SetProcess(false);
  p.Position=new Vector3(0,TerrainNoise.HeightAt(0,0)+WorldSettings.EyeHeight,0);
  p.Yaw=0;p.Pitch=-0.05f;p.Rotation=Vector3.Zero;p.Cam.Position=Vector3.Zero;p.Cam.Rotation=new Vector3(p.Pitch,p.Yaw,0);
  await Frames();
  Game.Wood=7;Game.InventoryItems[0]="wood";Game.RefreshHud();
  Game.Ui.BackpackRoot.Open();await Frames(6);Shot("backpack");
  Game.Ui.BackpackRoot.Visible=false;await Frames(2);
  Game.Craft();await Frames(6);
  p.Pitch=-0.35f;p.Cam.Rotation=new Vector3(p.Pitch,p.Yaw,0);await Frames();Shot("campfire");
  Game.SetState(GameState.Menu);await Frames(6);Shot("menu");
  GD.Print("OWSSHOTSDONE");GetTree().Quit(0);
 }
}
