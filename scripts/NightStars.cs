using Godot;
namespace OpenWorldSeries;
/// <summary>Decorative night stars. Camera-centered, fades with the night factor. No gameplay or save state.</summary>
public partial class NightStars:MultiMeshInstance3D
{
 public const int Count=260;
 public override void _Ready()
 {
  CastShadow=GeometryInstance3D.ShadowCastingSetting.Off;ExtraCullMargin=900;
  var mat=new ShaderMaterial{Shader=new Shader{Code=@"shader_type spatial;
render_mode unshaded,fog_disabled,depth_draw_never,cull_disabled;
uniform float alpha=0.0;
void fragment(){float d=length(UV-vec2(0.5))*2.0;float a=1.0-smoothstep(0.35,1.0,d);ALBEDO=vec3(1.0,0.98,0.88);EMISSION=vec3(1.0,0.98,0.88);ALPHA=a*alpha;}
"}};
  MaterialOverride=mat;
  var mm=new MultiMesh{TransformFormat=MultiMesh.TransformFormatEnum.Transform3D,Mesh=new QuadMesh{Size=new Vector2(1,1)},InstanceCount=Count};
  for(int i=0;i<Count;i++)
  {
   float u=(float)TerrainNoise.Hash2(i,7001),v=(float)TerrainNoise.Hash2(i,7013);
   float y=0.08f+0.92f*u;float a=v*Mathf.Tau;float r=Mathf.Sqrt(1-y*y);
   var dir=new Vector3(Mathf.Cos(a)*r,y,Mathf.Sin(a)*r);var pos=dir*520f;
   float s=2.4f+2.4f*(float)TerrainNoise.Hash2(i,7027);
   var basis=Basis.LookingAt(-dir,Vector3.Up).Scaled(new Vector3(s,s,s));
   mm.SetInstanceTransform(i,new Transform3D(basis,pos));
  }
  Multimesh=mm;Visible=false;
 }
 public void SetNight(float n){((ShaderMaterial)MaterialOverride).SetShaderParameter("alpha",n);Visible=n>0.02f;}
 public override void _Process(double dt){var cam=GetViewport().GetCamera3D();if(cam==null)return;Position=cam.GlobalPosition;}
}
