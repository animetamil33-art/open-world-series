using Godot;
namespace OpenWorldSeries;
/// <summary>Playable evidence for generator 6: transient test world (never listed or saved to the index), screenshots at spawn, at the highest peak, and 60 km from origin.</summary>
public partial class Gen6WalkProbe:Node
{
 public Main Game;
 async System.Threading.Tasks.Task Settle(){var st=Game.World.Chunks.MainChunk.GetNode<FarTerrainStreamer>("TerrainFar");for(int i=0;i<600;i++){await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);if(i>8&&st.Settled&&st.HasCompleteCoverage(new Vector2(Game.PlayerNode.Position.X,Game.PlayerNode.Position.Z)))break;}for(int i=0;i<4;i++)await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);}
 void Shot(string n)=>Game.GetViewport().GetTexture().GetImage().SavePng("/downloads/b66-"+n+".png");
 async System.Threading.Tasks.Task Go(float x,float z,string n,float pitch)
 {
  var p=Game.PlayerNode;float h=TerrainNoise.HeightAtFar(x,z);p.Position=new Vector3(x,h+WorldSettings.EyeHeight+(n=="peak"?0:0),z);p.Pitch=pitch;p.Cam.Rotation=new Vector3(p.Pitch,p.Yaw,0);
  await Settle();Shot(n);GD.Print($"OWSGEN6WALK {n} pos=({x:F0},{z:F0}) groundH={h:F1} playerY={p.Position.Y:F1} settled=true");
 }
 public override async void _Ready()
 {
  await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);Game.SetState(GameState.Game);var p=Game.PlayerNode;p.SetProcess(false);Game.World.Vegetation.SwayEnabled=false;
  await Settle();Shot("gen6-spawn");GD.Print($"OWSGEN6WALK spawn pos=({p.Position.X:F0},{p.Position.Z:F0}) groundH={TerrainNoise.HeightAtFar(p.Position.X,p.Position.Z):F1}");
  p.Yaw=0;await Go(-7350f-60f,6750f+60f,"peak",-.12f);
  { float x=-7350f,z=6750f+650f;float h=TerrainNoise.HeightAtFar(x,z);p.Position=new Vector3(x,h+45f,z);p.Pitch=.08f;p.Cam.Rotation=new Vector3(p.Pitch,p.Yaw,0);await Settle();Shot("range-overview");GD.Print("OWSGEN6WALK overview shot");}
  await Go(60000f,60000f,"far60km",-.05f);
  GD.Print("OWSGEN6WALKDONE");GetTree().Quit();
 }
}
