using Godot;
using System;
namespace OpenWorldSeries;
/// <summary>Persist new-world starting points. Old entries keep the historical origin.</summary>
public static class WorldSpawnManager
{
 private static Vector3 _point;
 private static float _yaw;
 public static Vector3 SpawnPoint=>_point;
 public static float SpawnYaw=>_yaw;
 public static void Configure(WorldStore.WorldEntry w)
 {
  float x=w.spawnVersion>0?w.spawnX:0,z=w.spawnVersion>0?w.spawnZ:0;
  // Generator 7: the spawn is a LOGICAL point; the scene position is local to the origin.
  float lx=x-(float)WorldOrigin.X,lz=z-(float)WorldOrigin.Z;
  _point=new Vector3(lx,TerrainNoise.HeightAtFar(lx,lz)+WorldSettings.EyeHeight,lz);_yaw=w.spawnVersion>0?w.spawnYaw:0;
 }
 public static void ChooseFor(WorldStore.WorldEntry w)
 {
  int prior=WorldSeedManager.Current,pv=WorldSeedManager.GeneratorVersion;
  double ox=WorldOrigin.X,oz=WorldOrigin.Z;
  WorldSeedManager.SetWorld(w.seed,w.generator);
  WorldOrigin.Reset(); // spawn search is in LOGICAL coordinates
  try
  {
   var rng=new Random(w.seed^0x19ab73);var targets=new[]{Biome.Grassland,Biome.Forest,Biome.PineForest,Biome.Desert,Biome.SnowPeaks,Biome.Rocky,Biome.DryPlains};var want=targets[(int)((uint)w.seed%7)];
   Vector2 best=Vector2.Zero;double bestScore=double.NegativeInfinity;
   for(int k=0;k<6144;k++)
   {
    float x=rng.Next(-3200,3201),z=rng.Next(-3200,3201);if(x*x+z*z<14400)continue;
    float h=TerrainNoise.HeightAtFar(x,z);if(h<2.2f)continue;
    if(WorldSeedManager.GeneratorVersion>=10){bool wet=false;for(int j=-1;j<=1&&!wet;j++)for(int i=-1;i<=1&&!wet;i++)if(Gen10Terrain.Wet(x+i*8,z+j*8,out _,out _))wet=true;if(wet)continue;}
    float range=0;bool dry=true;
    for(int j=-1;j<=1;j++)for(int i=-1;i<=1;i++){float near=TerrainNoise.HeightAtFar(x+i*6,z+j*6);range=Math.Max(range,Math.Abs(near-h));if(near<1.2f)dry=false;}
    if(!dry||range>3.5f)continue;
    bool clear=true;int ti=Mathf.FloorToInt(x/42),tj=Mathf.FloorToInt(z/42);
    for(int j=tj-1;j<=tj+1&&clear;j++)for(int i=ti-1;i<=ti+1&&clear;i++)for(int slot=0;slot<9;slot++)if(NewWorldTerrain.TreePosition(i,j,slot,out var p)&&p.DistanceSquaredTo(new Vector2(x,z))<9)clear=false;
    if(!clear)continue;
    var biome=BiomeGenerator.BiomeAt(x,z,h,.2f);bool preferred=biome==want&&(want!=Biome.Rocky||h>80);double score=(preferred?1000:0)-range;
    if(score>bestScore){bestScore=score;best=new Vector2(x,z);}
    if(preferred&&range<1.5f)break;
   }
   // If no supported dry candidate was found, abort creation rather than save an unsafe spawn.
   if(double.IsNegativeInfinity(bestScore))throw new InvalidOperationException("No safe starting point found for this seed");
   w.spawnX=best.X;w.spawnZ=best.Y;
   float view=float.PositiveInfinity;w.spawnYaw=0;
   for(int k=0;k<16;k++){float a=(float)(k*Math.PI/8),h=TerrainNoise.HeightAtFar(best.X-Mathf.Sin(a)*25,best.Y-Mathf.Cos(a)*25);if(h<view){view=h;w.spawnYaw=a;}}
   w.spawnVersion=1;
  }
  finally{WorldSeedManager.SetWorld(prior,pv);WorldOrigin.Set(ox,oz);}
 }
}
