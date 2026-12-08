using Godot;
using System;
using System.Linq;
namespace OpenWorldSeries;
public partial class TreeTargetProbe:Node
{
 public Main Game;int pass,fail;ResourceGenerator tree;Player p;
 void Check(bool ok,string name){GD.Print($"OWSAIM {(ok?"PASS":"FAIL")} {name}");if(ok)pass++;else fail++;}
 async System.Threading.Tasks.Task Frames(int n=4){for(int i=0;i<n;i++)await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);}
 void Aim(float yaw=0,float pitch=0){tree.Basis=Basis.Identity;p.Rotation=Vector3.Zero;p.Yaw=0;p.Pitch=pitch;p.Cam.Position=Vector3.Zero;p.Cam.Rotation=new Vector3(pitch,yaw,0);}
 ResourceGenerator Target()=>p.NearestTreeInView(Game.World.Vegetation.Trees);
 void Shot(string name)=>Game.GetViewport().GetTexture().GetImage().SavePng("/downloads/b42-aim-"+name+".png");
 public override async void _Ready()
 {
  await Frames(12);Game.SetState(GameState.Game);p=Game.PlayerNode;p.SetProcess(false);
  tree=Game.World.Vegetation.Trees.Where(t=>t.Hp>0).OrderBy(t=>t.Position.LengthSquared()).First();
  p.Position=tree.GlobalPosition+new Vector3(0,1.65f,2.0f);tree.Hp=ResourceGenerator.MaxHp;Aim();await Frames();
  Check(Target()==tree,"center ray on visible trunk targets tree");Shot("trunk");
  var data=FileAccess.FileExists(Game.CurrentSavePath)?FileAccess.GetFileAsBytes(Game.CurrentSavePath):Array.Empty<byte>();
  Aim(.4f);await Frames();Check(Target()==null&&!Game.Ui.Reticle.Target,"off-trunk grass aim does not highlight");Shot("grass");
  int hp=tree.Hp,wood=Game.Wood;Game.Chop();Check(tree.Hp==hp&&Game.Wood==wood,"CHOP while aiming beside tree does no damage");
  Aim(0,-1f);await Frames();Check(Target()==null,"ground below trunk is not a target");
  Aim(0,1.1f);await Frames();Check(Target()==null,"sky or canopy above trunk is not a target");
  p.Position=tree.GlobalPosition+new Vector3(0,1.65f,WorldSettings.Reach+1);Aim();await Frames();Check(Target()==null,"trunk beyond reach is not a target");
  p.Position=tree.GlobalPosition+new Vector3(0,1.65f,2.0f);Aim();await Frames();
  var at=GetViewport().GetVisibleRect().Size*new Vector2(.65f,.42f);
  Input.ParseInputEvent(new InputEventScreenTouch{Index=7,Position=at,Pressed=true});await Frames();Input.ParseInputEvent(new InputEventScreenTouch{Index=7,Position=at,Pressed=false});await Frames();Check(tree.Hp==hp&&Game.Wood==wood,"ordinary look tap never chops a targeted tree");
  string mode=Game.CurrentWorld.mode,difficulty=Game.CurrentWorld.difficulty;Game.CurrentWorld.mode="survival";Game.CurrentWorld.difficulty="normal";
  Game.Health=WorldRules.MaxHealth;int hits=0,h0=(int)Game.Health;bool leftStanding=true;
  for(;hits<30&&tree.Hp>0;hits++){await Frames(hits==0?1:35);Aim();await Frames();int before=tree.Hp;Game.Ui.ChopBtn.EmitSignal(BaseButton.SignalName.Pressed);if(tree.Hp<=0&&hits<ResourceGenerator.MaxHp-1)leftStanding=false;if(tree.Hp!=before-1)leftStanding=false;}
  Check(hits==ResourceGenerator.MaxHp&&tree.Hp<=0&&leftStanding,$"normal survival bare hands need exactly {ResourceGenerator.MaxHp} hits (took {hits})");
  Check(Game.Wood>=wood+hits&&Game.Wood<=wood+3*hits,$"bare-hand wood is 1-3 per hit (got {Game.Wood-wood} in {hits} hits)");
  Check(Game.Health<h0-15,$"bare-hand hits cost health (100 -> {Game.Health:0.0})");
  await Frames(35);tree.Basis=Basis.Identity;tree.Hp=ResourceGenerator.MaxHp;tree.Visible=true;Game.CurrentWorld.mode="creative";Aim();await Frames();Game.Chop();Check(tree.Hp<=0,"existing creative instant-harvest rule retained");
  Game.CurrentWorld.mode=mode;Game.CurrentWorld.difficulty=difficulty;
  Check(data.Length==0?!FileAccess.FileExists(Game.CurrentSavePath):data.SequenceEqual(FileAccess.GetFileAsBytes(Game.CurrentSavePath)),"aim and action checks do not write saved gameplay");
  GD.Print($"OWSAIMDONE pass={pass} fail={fail}");GetTree().Quit(fail==0?0:1);
 }
}
