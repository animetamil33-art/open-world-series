using Godot;
namespace OpenWorldSeries;
/// <summary>Home-only artwork layers. Sensor use never moves the gameplay camera.</summary>
public partial class HomeParallax:Control
{
 private readonly TextureRect[] _layers=new TextureRect[5];
 private readonly float[] _depth={6,18,40,72,110};
 public bool IdleEnabled=true;private double _idleTime;
 private Vector2 _motion,_neutral,_shake;private bool _calibrated;private Vector2 _drag;private bool _dragging;
 public Vector2? ProbeTilt;public Vector3? ProbeGravity,ProbeAcceleration;public Vector2 CurrentMotion=>_motion;
 private bool _cityMode;
 public Vector2 LayerPosition(int i)=>_layers[i].Position;
 public bool PlatesCoverViewport(){foreach(var l in _layers){if(!l.Visible)continue;if(l.Position.X>0||l.Position.Y>0||l.Position.X+l.Size.X<Size.X||l.Position.Y+l.Size.Y<Size.Y)return false;}return true;}
 public override void _Ready()
 {
  MouseFilter=MouseFilterEnum.Ignore;SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);ClipContents=true;
  string[] files={"sky","sea","mountains","forest","foreground"};
  for(int i=0;i<5;i++){_layers[i]=new TextureRect{Texture=GD.Load<Texture2D>($"res://assets/home/{files[i]}.png"),ExpandMode=TextureRect.ExpandModeEnum.IgnoreSize,StretchMode=TextureRect.StretchModeEnum.Scale,MouseFilter=MouseFilterEnum.Ignore};AddChild(_layers[i]);}
  // his own city is the home picture now: one still taken in the game, drifting the same way the old layers did
  if(ResourceLoader.Exists("res://assets/home/city.png")){var city=GD.Load<Texture2D>("res://assets/home/city.png");if(city!=null){_cityMode=true;_layers[0].Texture=city;for(int i=1;i<5;i++)_layers[i].Visible=false;}}
  VisibilityChanged+=()=>{if(IsVisibleInTree()){_calibrated=false;_motion=Vector2.Zero;_shake=Vector2.Zero;_drag=Vector2.Zero;}};
 }
 public override void _Input(InputEvent e)
 {
  if(!IsVisibleInTree())return;
  if(e is InputEventScreenTouch t){_dragging=t.Pressed;_drag=Vector2.Zero;}
  if(e is InputEventScreenDrag d&&_dragging)_drag=(_drag+d.Relative/200f).Clamp(new Vector2(-1,-1),Vector2.One);
 }
 public override void _Process(double delta)
 {
  if(!IsVisibleInTree())return;Vector2 target=Vector2.Zero;
  if(ProbeTilt.HasValue)target=ProbeTilt.Value;
  else if(ProbeGravity.HasValue||OS.HasFeature("android")||OS.HasFeature("ios"))
  {
   Vector3 gravity=ProbeGravity??Input.GetGravity();Vector3 accel=ProbeAcceleration??Input.GetAccelerometer();
   if(gravity.Length()<.1f)gravity=accel;
   if(gravity.Length()>.1f)
   {
    var g=new Vector2(gravity.X,gravity.Y)/9.81f;
    if(!_calibrated){_neutral=g;_calibrated=true;}
    // Gravity catches tilt; acceleration beyond gravity adds a short shake response.
    var linear=accel.Length()>.1f?new Vector2(accel.X-gravity.X,accel.Y-gravity.Y)/9.81f:Vector2.Zero;
    _shake=_shake.Lerp(linear.Clamp(new Vector2(-1,-1),Vector2.One),1-Mathf.Exp(-12f*(float)delta));
    target=(g-_neutral)*7.2f+_shake*2.4f+_drag;
   }
   else target=_drag;
  }
  else{var p=GetViewport().GetMousePosition();var size=GetViewportRect().Size;target=(p-size/2)/(size/2);}
  if(!_dragging)_drag=_drag.Lerp(Vector2.Zero,1-Mathf.Exp(-6f*(float)delta));
  target=target.Clamp(new Vector2(-1,-1),Vector2.One);_motion=_motion.Lerp(target,1-Mathf.Exp(-13f*(float)delta));
  _idleTime+=delta;var visibleMotion=_motion;
  if(IdleEnabled&&!ProbeTilt.HasValue)visibleMotion+=new Vector2(Mathf.Sin((float)_idleTime*.7f)*.32f,Mathf.Sin((float)_idleTime*.49f)*.20f);
  Vector2 view=Size;
  if(_cityMode)
  {
   var tex=_layers[0].Texture;var t=tex!=null?new Vector2(tex.GetWidth(),tex.GetHeight()):new Vector2(1920,1080);
   float sc=Mathf.Max(view.X/t.X,view.Y/t.Y)*1.10f;var cart=t*sc;var org=(view-cart)/2;
   _layers[0].Size=cart;_layers[0].Position=org+new Vector2(visibleMotion.X*18f,visibleMotion.Y*13f);
   return;
  }
  float scale=Mathf.Max((view.X+320)/1638f,(view.Y+240)/701f);var art=new Vector2(1638,701)*scale;var origin=(view-art)/2;
  for(int i=0;i<5;i++){_layers[i].Size=art;_layers[i].Position=origin+new Vector2(visibleMotion.X*_depth[i],visibleMotion.Y*_depth[i]*.75f);}
 }
}
