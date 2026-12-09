using Godot;
namespace OpenWorldSeries;
/// <summary>Visual-only hearth. No collision, gameplay or save state.</summary>
public static class CampfireArt
{
 public static MeshInstance3D Build(Node3D parent)
 {
  var stoneMat=new ShaderMaterial{Shader=new Shader{Code=Stone}};
  var bark=new ShaderMaterial{Shader=new Shader{Code=Bark}};
  var end=new StandardMaterial3D{AlbedoColor=new Color("a48053"),Roughness=.96f};
  var charMat=new StandardMaterial3D{AlbedoColor=new Color("302723"),Roughness=1};
  var coal=new StandardMaterial3D{AlbedoColor=new Color("5e241b"),Roughness=.9f,EmissionEnabled=true,Emission=new Color("bd461c"),EmissionEnergyMultiplier=1.1f};
  for(int i=0;i<11;i++){float a=i*Mathf.Tau/11;var st=new MeshInstance3D{Mesh=new SphereMesh{Radius=.225f,Height=.34f,RadialSegments=9,Rings=5},MaterialOverride=stoneMat,Position=new Vector3(Mathf.Cos(a)*.91f,.13f,Mathf.Sin(a)*.91f),Rotation=new Vector3(i*.27f,i*1.7f,i*.31f),Scale=new Vector3(1+i%3*.09f,.9f+i%2*.14f,1.12f)};parent.AddChild(st);}
  var ash=new MeshInstance3D{Mesh=new CylinderMesh{TopRadius=.72f,BottomRadius=.74f,Height=.035f,RadialSegments=24},MaterialOverride=charMat,Position=new Vector3(0,.02f,0)};parent.AddChild(ash);
  for(int i=0;i<13;i++){float a=i*2.39996f,r=.15f+(i%4)*.12f;var ember=new MeshInstance3D{Mesh=new SphereMesh{Radius=.075f,Height=.065f,RadialSegments=6,Rings=3},MaterialOverride=i%3==0?charMat:coal,Position=new Vector3(Mathf.Cos(a)*r,.065f,Mathf.Sin(a)*r),Scale=new Vector3(1.2f,1,.8f)};parent.AddChild(ember);}
  for(int j=0;j<4;j++){
   var pivot=new Node3D{Position=new Vector3(0,.14f+j*.055f,0),Rotation=new Vector3(Mathf.Pi/2,j*Mathf.Pi/2+.3f,0)};parent.AddChild(pivot);
   pivot.AddChild(new MeshInstance3D{Mesh=new CylinderMesh{TopRadius=.105f,BottomRadius=.13f,Height=1.22f,RadialSegments=10,Rings=2},MaterialOverride=bark});
   foreach(int sign in new[]{-1,1}){pivot.AddChild(new MeshInstance3D{Mesh=new CylinderMesh{TopRadius=.092f,BottomRadius=.092f,Height=.007f,RadialSegments=12},MaterialOverride=end,Position=new Vector3(0,sign*.613f,0)});for(int k=1;k<4;k++)pivot.AddChild(new MeshInstance3D{Mesh=new TorusMesh{InnerRadius=k*.022f-.003f,OuterRadius=k*.022f+.003f,Rings=16,RingSegments=4},MaterialOverride=bark,Position=new Vector3(0,sign*.618f,0)});}
  }
  var animator=new CampfireFlameAnimator();parent.AddChild(animator);
  var flameMat=new ShaderMaterial{Shader=new Shader{Code=Flame}};
  animator.Materials.Add(flameMat);
  var flame=new MeshInstance3D{Mesh=Tongue(.26f,1.03f,.10f),MaterialOverride=flameMat,Position=new Vector3(0,.25f,0),CastShadow=GeometryInstance3D.ShadowCastingSetting.Off};parent.AddChild(flame);
  for(int i=0;i<5;i++){float a=i*Mathf.Tau/5;var m=new ShaderMaterial{Shader=flameMat.Shader};animator.Materials.Add(m);m.SetShaderParameter("phase",i*1.83f+.5f);m.SetShaderParameter("hot",i%2*.18f);var tongue=new MeshInstance3D{Mesh=Tongue(.13f,.5f+i%3*.13f,.05f),MaterialOverride=m,Position=new Vector3(Mathf.Cos(a)*.23f,.01f,Mathf.Sin(a)*.23f),Rotation=new Vector3(0,a,0),CastShadow=GeometryInstance3D.ShadowCastingSetting.Off};flame.AddChild(tongue);}
  return flame;
 }
 private static ArrayMesh Tongue(float radius,float height,float bend){var st=new SurfaceTool();st.Begin(Mesh.PrimitiveType.Triangles);const int rings=12,sides=12;Vector3 P(int j,int k){float t=(float)j/rings,a=k*Mathf.Tau/sides;float r=radius*Mathf.Pow(1-t,.72f)*(1+Mathf.Sin(t*Mathf.Pi)*.18f);return new Vector3(Mathf.Cos(a)*r+bend*t*t,t*height,Mathf.Sin(a)*r);}for(int j=0;j<rings;j++)for(int k=0;k<sides;k++){void V(int y,int a){st.SetUV(new Vector2((float)a/sides,(float)y/rings));st.AddVertex(P(y,a));}V(j,k);V(j+1,k);V(j,k+1);V(j,k+1);V(j+1,k);V(j+1,k+1);}st.GenerateNormals();return st.Commit();}
 private const string Flame=@"shader_type spatial;
render_mode unshaded,cull_disabled;
uniform float clock=0.0;uniform float phase=0.0;uniform float hot=0.0;uniform vec3 tint=vec3(1.0,1.0,1.0);uniform float dye=0.0;
varying float height;
void vertex(){height=UV.y;float t=clock*3.4+phase;float h=UV.y;VERTEX.x+=sin(t+h*8.0)*h*h*.12;VERTEX.z+=cos(t*1.37+h*7.0)*h*h*.09;VERTEX.y*=1.0+sin(t*1.9)*h*.09;}
void fragment(){float h=height;vec3 core=vec3(1.0,.82,.34);vec3 mid=vec3(1.0,.37,.055);vec3 tip=vec3(.67,.10,.018);vec3 col=mix(core,mid,smoothstep(.08,.6,h));col=mix(col,tip,smoothstep(.62,1.0,h));float wave=.9+.1*sin(clock*7.0+h*17.0+phase);if(dye>.5){float lum=max(max(col.r,col.g),col.b);col=mix(col,tint*(.45+1.5*lum),.9);ALBEDO=col;EMISSION=col*(1.4+hot)*wave;}else{ALBEDO=col*tint;EMISSION=col*tint*(1.4+hot)*wave;}}
";
 private const string Bark=@"shader_type spatial;
varying vec3 p;
void vertex(){p=VERTEX;}
void fragment(){float grain=sin(p.y*14.0+sin(atan(p.z,p.x)*17.0)*3.0)*.5+.5;float ridge=pow(abs(sin(atan(p.z,p.x)*13.0+p.y*3.0)),8.0);vec3 c=mix(vec3(.16,.095,.05),vec3(.31,.20,.105),grain);c*=1.0-ridge*.45;ALBEDO=c;ROUGHNESS=.98;}
";
 private const string Stone=@"shader_type spatial;
varying vec3 p;
void vertex(){p=VERTEX;}
void fragment(){float n=sin(p.x*27.0+p.y*19.0)*sin(p.z*23.0-p.y*13.0);float seam=smoothstep(.86,.98,abs(sin(p.x*12.0+p.y*19.0+p.z*8.0)));ALBEDO=mix(vec3(.26,.28,.26),vec3(.42,.43,.39),n*.5+.5)*(1.0-seam*.16);ROUGHNESS=.97;}
";
}

public partial class CampfireFlameAnimator:Node3D
{
 public readonly System.Collections.Generic.List<ShaderMaterial> Materials=new();private float _clock;public override void _Process(double dt){_clock=(float)((_clock+dt)%3600);foreach(var mat in Materials)mat.SetShaderParameter("clock",_clock);}
}
