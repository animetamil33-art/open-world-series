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
  // an imported world is placed on its own map, whichever path gets here: the map knows where the dry land is
  if (MapImport.Active)
  {
    // a map world that names its own spawn keeps it, standing on the map's own ground
    if (w.spawnVersion > 0)
    {
      _point = new Vector3(w.spawnX, MapImport.HeightAt(w.spawnX, w.spawnZ) + WorldSettings.EyeHeight, w.spawnZ);
      _yaw = w.spawnYaw;
      return;
    }
    _point = MapSpawn(); _yaw = 0f; return;
  }
  float x=w.spawnVersion>0?w.spawnX:0,z=w.spawnVersion>0?w.spawnZ:0;
  // Generator 7: the spawn is a LOGICAL point; the scene position is local to the origin.
  float lx=x-(float)WorldOrigin.X,lz=z-(float)WorldOrigin.Z;
  _point=new Vector3(lx,TerrainNoise.HeightAtFar(lx,lz)+WorldSettings.EyeHeight,lz);_yaw=w.spawnVersion>0?w.spawnYaw:0;
 }
 /// <summary>Dry land near the map centre: 38 percent of his map is sea and the exact centre may be water.</summary>
 public static Vector3 MapSpawn()
 {
  float bx = 0f, bz = 0f; bool found = false;
  for (float r = 0f; r <= 600f && !found; r += 25f)
   for (int a = 0; a < 16 && !found; a++)
   {
    float ang = a * Mathf.Pi / 8f;
    float x = Mathf.Cos(ang) * r, z = Mathf.Sin(ang) * r;
    if (Gen10Terrain.Height(x, z) > MapImport.WaterY + 2f) { bx = x; bz = z; found = true; }
   }
  float gh = Gen10Terrain.Height(bx, bz);
  GD.Print($"OWSMAPSPAWN spawn=({bx:F0},{bz:F0}) ground={gh:F2}m water={MapImport.WaterY:F2}m " +
           $"distanceFromCentre={Mathf.Sqrt(bx * bx + bz * bz):F0}m dry={gh > MapImport.WaterY + 1f} found={found}");
  return new Vector3(bx, gh + WorldSettings.EyeHeight, bz);
 }

 public static void ChooseFor(WorldStore.WorldEntry w)
 {
  if (MapImport.Active)
  {
    // a map world that names its own spawn keeps it, standing on the map's own ground
    if (w.spawnVersion > 0)
    {
      _point = new Vector3(w.spawnX, MapImport.HeightAt(w.spawnX, w.spawnZ) + WorldSettings.EyeHeight, w.spawnZ);
      _yaw = w.spawnYaw;
      return;
    }
    _point = MapSpawn(); _yaw = 0f; return;
  }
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
