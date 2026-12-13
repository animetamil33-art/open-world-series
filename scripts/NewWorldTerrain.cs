using System;
namespace OpenWorldSeries;

/// <summary>Version2 heightfield. Independent seeded fields, no copied Minecraft code.
/// Sea-level river valleys/lake basins, not a rainfall or fluid-flow simulation.</summary>
public static class NewWorldTerrain
{
 private static double Smooth(double t){t=Math.Clamp(t,0,1);return t*t*(3-2*t);}
 private static double Mix(double a,double b,double t)=>a+(b-a)*t;
 private static double Hash(int x,int z,int channel)
 {
  unchecked
  {
   uint h=(uint)WorldSeedManager.Current ^ ((uint)x*0x9e3779b9u) ^ ((uint)z*0x85ebca6bu) ^ ((uint)channel*0xc2b2ae35u);
   h^=h>>16;h*=0x7feb352du;h^=h>>15;h*=0x846ca68bu;h^=h>>16;return h/4294967295.0;
  }
 }
 public static double Noise(double x,double z,int ch)
 {
  int i=(int)Math.Floor(x),j=(int)Math.Floor(z);double u=Smooth(x-i),v=Smooth(z-j);
  return Mix(Mix(Hash(i,j,ch),Hash(i+1,j,ch),u),Mix(Hash(i,j+1,ch),Hash(i+1,j+1,ch),u),v);
 }
 private static void Warp(double x,double z,out double a,out double b)
 {a=x+(Noise(x/210,z/210,13)-.5)*105;b=z+(Noise(x/210,z/210,29)-.5)*105;}
 public static double Temperature(float x,float z)=>WorldSeedManager.GeneratorVersion>=6?Noise((x+WorldOrigin.X)/210.0,(z+WorldOrigin.Z)/210.0,101):Noise(x/210.0,z/210.0,101);
 public static double Moisture(float x,float z)=>WorldSeedManager.GeneratorVersion>=6?Noise((x+WorldOrigin.X)/155.0,(z+WorldOrigin.Z)/155.0,211):Noise(x/155.0,z/155.0,211);
 public static double TreeDensity(float x,float z,float h)
 {
  if(h<1.3||h>(WorldSeedManager.GeneratorVersion>=3?100:44))return 0;
  if(WorldSeedManager.GeneratorVersion>=10&&Gen10Terrain.Wet(x,z,out _,out _))return 0;
  var biome=BiomeGenerator.BiomeAt(x,z,h,.2f);
  return biome switch{Biome.Forest=>.82,Biome.PineForest=>.70,Biome.Grassland=>.16,Biome.DryPlains=>.035,_=>0};
 }
 public static int TreeId(int i,int j,int slot)
 {
  if(WorldSeedManager.GeneratorVersion==6)return 1000+((i+2850)*5700+j+2850)*9+slot; // b66/b67 worlds keep their ids
  if(WorldSeedManager.GeneratorVersion<6)return 1000+((i+780)*1560+j+780)*9+slot;
  // Generator 7: unbounded world, so ids are a 30-bit hash of the LOGICAL chunk and slot (stable across origin shifts). Collisions are possible in principle (about 1 in 10^9 per pair).
  unchecked{uint h=(uint)(i+WorldOrigin.ChunkI)*0x9e3779b1u^(uint)(j+WorldOrigin.ChunkJ)*0x85ebca77u^(uint)slot*0xc2b2ae3du^(uint)WorldSeedManager.Current*0x27d4eb2fu;h^=h>>15;h*=0x2c1b3c6du;h^=h>>12;h*=0x297a2d39u;h^=h>>15;return 1000+(int)(h&0x3FFFFFFF);}
 }
 public static bool TreePosition(int i,int j,int slot,out Godot.Vector2 p)
 {
  int oi=WorldSeedManager.GeneratorVersion>=6?WorldOrigin.ChunkI:0,oj=WorldSeedManager.GeneratorVersion>=6?WorldOrigin.ChunkJ:0;
  int I=i+oi,J=j+oj;
  float x=i*42+(slot%3)*14+3+(float)Hash(I*3+slot,J,617)*8;
  float z=j*42+(slot/3)*14+3+(float)Hash(I,J*3+slot,631)*8;
  p=new Godot.Vector2(x,z);float h=Height(x,z);
  return Hash(I*9+slot,J,653)<TreeDensity(x,z,h)*WorldRules.TreeDensityFactor;
 }
 public static float Height(float x,float z)
 {
  if(WorldSeedManager.GeneratorVersion>=10)return Gen10Terrain.Height(x,z);
  if(WorldSeedManager.GeneratorVersion>=6)return Gen6Terrain.Height(x,z);
  if(WorldSeedManager.GeneratorVersion>=4)return BroadMountainTerrain.Height(x,z);
  if(WorldSeedManager.GeneratorVersion>=3)return IslandTerrain.Height(x,z);
  Warp(x,z,out var a,out var b);
  double continent=Noise(a/410,b/410,31);
  double baseH=Mix(-10,19,Smooth((continent-.24)/.54));
  double erosion=Noise(a/185,b/185,47);
  double ridge=1-Math.Abs(Noise(a/135,b/135,61)*2-1);
  double mountain=Smooth((.65-erosion)/.40)*Math.Pow(ridge,2.6)*51*Smooth((continent-.35)/.23);
  double hill=(Noise(a/63,b/63,73)-.5)*5+(Noise(a/19,b/19,83)-.5)*1.1;
  double h=baseH+mountain+hill;
  double river=Math.Abs(Noise(a/175,b/175,307)-.5);
  double riverCut=(1-Smooth((river-.017)/.060))*Smooth((continent-.26)/.17)*(1-Smooth((h-21)/20));
  h=Mix(h,-2.8,riverCut);
  double lake=Smooth((Noise(a/150,b/150,401)-.70)/.12)*(1-Smooth((h-19)/12));
  h=Mix(h,-4.2,lake);
  // Small dry spawn clearing only, no recurring island or fixed outer ocean belt.
  double spawn=1-Smooth((Math.Sqrt((double)x*x+(double)z*z)-10)/25);
  return (float)Mix(h,3.0,spawn);
 }
}
