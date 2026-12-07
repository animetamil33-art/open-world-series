using Godot;
using System.Collections.Generic;
namespace OpenWorldSeries;
/// <summary>Single decorative cloud batch, camera-centered. No weather, physics or save state.</summary>
public partial class AnimeClouds:MultiMeshInstance3D
{
 public const int ClusterCount=18,LobesPerCluster=6;public bool Frozen;private double _elapsed;public float Drift=>(float)_elapsed*1.1f;
 public override void _Ready(){CastShadow=GeometryInstance3D.ShadowCastingSetting.Off;ExtraCullMargin=80;var mat=new ShaderMaterial{Shader=new Shader{Code=@"shader_type spatial;
render_mode unshaded,fog_disabled;
uniform vec3 sky_tint = vec3(1.0);
varying vec3 local_normal;
void vertex(){local_normal=NORMAL;}
void fragment(){float lit=smoothstep(-0.35,0.55,local_normal.y);vec3 shade=mix(vec3(0.58,0.76,0.88),vec3(1.0,0.97,0.86),lit);ALBEDO=shade*COLOR.rgb*sky_tint;}
"}};MaterialOverride=mat;
 var mesh=new SphereMesh{Radius=1,Height=2,RadialSegments=12,Rings=6};var mm=new MultiMesh{TransformFormat=MultiMesh.TransformFormatEnum.Transform3D,UseColors=true,Mesh=mesh,InstanceCount=ClusterCount*LobesPerCluster};int n=0;
 for(int i=0;i<ClusterCount;i++){float a=i*Mathf.Tau/ClusterCount+.17f*(float)TerrainNoise.Hash2(i,2311);float r=420+420*(float)TerrainNoise.Hash2(i,2317);var center=new Vector3(Mathf.Cos(a)*r,150+65*(float)TerrainNoise.Hash2(i,2321),Mathf.Sin(a)*r);float size=28+20*(float)TerrainNoise.Hash2(i,2333);for(int k=0;k<LobesPerCluster;k++){float ka=k*Mathf.Tau/LobesPerCluster;float s=k==0?1.2f:.65f+.28f*(float)TerrainNoise.Hash2(i,k+2341);var pos=center+new Vector3(Mathf.Cos(ka)*size*.8f,(k==0?size*.24f:Mathf.Sin(ka)*size*.07f),Mathf.Sin(ka)*size*.36f);mm.SetInstanceTransform(n,new Transform3D(Basis.Identity.Scaled(new Vector3(size*s,size*s*.60f,size*s*.65f)),pos));mm.SetInstanceColor(n++,Colors.White);}}
 Multimesh=mm;
 }
 public void SetSkyTint(Color c){((ShaderMaterial)MaterialOverride).SetShaderParameter("sky_tint",new Vector3(c.R,c.G,c.B));}
 public override void _Process(double dt){var cam=GetViewport().GetCamera3D();if(cam==null)return;if(!Frozen)_elapsed+=dt;var p=cam.GlobalPosition;Position=new Vector3(p.X,0,p.Z);Rotation=new Vector3(0,Drift*.00065f,0);Visible=p.Y>=WorldSettings.WaterY-.1f;}
}
