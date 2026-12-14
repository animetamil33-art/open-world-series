using Godot;
using System.Linq;
using System.Collections.Generic;
namespace OpenWorldSeries;
/// <summary>Bounded decorative groundcover around nearest resource trees. No save/physics effects.</summary>
public partial class UnderTreeMeadow:MultiMeshInstance3D
{
 public VegetationGenerator Vegetation;public Material GrassMaterial;public Mesh Tuft;private float _density=1;private Vector3 _anchor=new(99999,0,99999);private double _timer;private int _treeSignature;public int TotalCount=>Multimesh?.InstanceCount??0;public int VisibleCount=>Multimesh?.VisibleInstanceCount??0;public int Expected(float f)=>Mathf.Clamp((int)(TotalCount*f),0,TotalCount);public void SetDensity(float f){_density=f;if(Multimesh!=null)Multimesh.VisibleInstanceCount=Expected(f);}
 public override void _Ready(){MaterialOverride=GrassMaterial;CastShadow=GeometryInstance3D.ShadowCastingSetting.Off;}
 public override void _Process(double dt){_timer+=dt;if(_timer<.5)return;_timer=0;var cam=GetViewport().GetCamera3D();if(cam==null)return;var pos=cam.GlobalPosition;int signature=0;foreach(var t in Vegetation.Trees)if(GodotObject.IsInstanceValid(t))signature=unchecked(signature*31+t.Id);if(signature==_treeSignature&&new Vector2(pos.X-_anchor.X,pos.Z-_anchor.Z).Length()<12&&TotalCount>0)return;_treeSignature=signature;_anchor=pos;var ts=new List<Transform3D>();var colors=new List<Color>();foreach(var tree in Vegetation.Trees.Where(t=>GodotObject.IsInstanceValid(t)).OrderBy(t=>new Vector2(t.X-pos.X,t.Z-pos.Z).LengthSquared()).Take(40)){if(new Vector2(tree.X-pos.X,tree.Z-pos.Z).Length()>85)continue;for(int i=0;i<225;i++){float a=(float)TerrainNoise.Hash2(tree.Id*157+i,1907)*Mathf.Tau;float r=1.0f+Mathf.Sqrt((float)TerrainNoise.Hash2(tree.Id*157+i,1913))*5.6f;float x=tree.X+Mathf.Cos(a)*r,z=tree.Z+Mathf.Sin(a)*r,h=TerrainNoise.HeightAtFar(x,z);bool inHouse=false;foreach(var f in VillageBuildings.Footprints){if(Mathf.Abs(x-f.centre.X)<=f.hx+0.35f&&Mathf.Abs(z-f.centre.Y)<=f.hz+0.35f){inHouse=true;break;}}if(inHouse)continue;if(WorldSeedManager.GeneratorVersion>=10&&Gen10Terrain.WetD(x,z))continue;var biome=BiomeGenerator.BiomeAt(x,z,h,.2f);if(h<1.2f||biome is Biome.Beach or Biome.Desert or Biome.Rocky or Biome.SnowPeaks)continue;float hx=TerrainNoise.HeightAtFar(x+.5f,z)-TerrainNoise.HeightAtFar(x-.5f,z),hz=TerrainNoise.HeightAtFar(x,z+.5f)-TerrainNoise.HeightAtFar(x,z-.5f);if(hx*hx+hz*hz>1.2f)continue;float scale=.40f+(float)TerrainNoise.Hash2(i,tree.Id+1919)*.40f;ts.Add(new Transform3D(new Basis(Vector3.Up,a).Scaled(Vector3.One*scale),new Vector3(x,h-.035f,z)));colors.Add(new Color("4e9a50").Lerp(new Color("8ecb64"),(float)TerrainNoise.Hash2(tree.Id,i+1931)));}}
  // Fill some open ground as well as tree rings, with a bounded local scatter.
  for(int i=0;i<1400;i++){
   float angle=(float)TerrainNoise.Hash2(i,2309)*Mathf.Tau;
   float r=Mathf.Sqrt((float)TerrainNoise.Hash2(i,2311))*60;
   float x=Mathf.Floor(pos.X/12)*12+Mathf.Cos(angle)*r,z=Mathf.Floor(pos.Z/12)*12+Mathf.Sin(angle)*r;
   float h=TerrainNoise.HeightAtFar(x,z);
   if(WorldSeedManager.GeneratorVersion>=10&&Gen10Terrain.WetD(x,z))continue;
   var biome=BiomeGenerator.BiomeAt(x,z,h,.2f);
   if(h<1.2f||biome is Biome.Beach or Biome.Desert or Biome.Rocky or Biome.SnowPeaks)continue;
   if(WorldSeedManager.GeneratorVersion>=8&&biome==Biome.SnowRegion)continue;
   float hx=TerrainNoise.HeightAtFar(x+.5f,z)-TerrainNoise.HeightAtFar(x-.5f,z),hz=TerrainNoise.HeightAtFar(x,z+.5f)-TerrainNoise.HeightAtFar(x,z-.5f);
   if(hx*hx+hz*hz>1.2f)continue;
   float scale=.4f+(float)TerrainNoise.Hash2(i,2317)*.4f;
   ts.Add(new Transform3D(new Basis(Vector3.Up,angle).Scaled(Vector3.One*scale),new Vector3(x,h-.035f,z)));
   colors.Add(new Color("4e9a50").Lerp(new Color("8ecb64"),(float)TerrainNoise.Hash2(i,2321)));
  }
  // Stable shuffle keeps every patch represented when density truncates the list.
  var order=Enumerable.Range(0,ts.Count).OrderBy(i=>TerrainNoise.Hash2(i,1987)).ToArray();
  var mm=new MultiMesh{TransformFormat=MultiMesh.TransformFormatEnum.Transform3D,UseColors=true,Mesh=Tuft,InstanceCount=ts.Count};for(int k=0;k<ts.Count;k++){int i=order[k];mm.SetInstanceTransform(k,ts[i]);mm.SetInstanceColor(k,colors[i]);}Multimesh=mm;SetDensity(_density);
 }
}
