using System;
namespace OpenWorldSeries;
/// <summary>Generator3: separated islands with broad foothills and mountain massifs.</summary>
public static class IslandTerrain
{
 private static double S(double t){t=Math.Clamp(t,0,1);return t*t*(3-2*t);}
 public static float Height(float x,float z)
 {
  int ci=(int)Math.Floor((x+1300)/2600),cj=(int)Math.Floor((z+1300)/2600);double best=-18;
  for(int j=cj-1;j<=cj+1;j++)for(int i=ci-1;i<=ci+1;i++)
  {
   // Radius<=1000, angular multiplier<=1.16 and support<=1.22,
   // center offset<=210. A1710m axis bound safely excludes unrelated islands.
   if(Math.Abs(x-i*2600.0)>1710||Math.Abs(z-j*2600.0)>1710)continue;
   double cx=i*2600+(NewWorldTerrain.Noise(i*13+7,j*19+3,811)-.5)*420,cz=j*2600+(NewWorldTerrain.Noise(i*17+5,j*11+9,823)-.5)*420;
   double dx=x-cx,dz=z-cz,angle=Math.Atan2(dz,dx);
   double radius=780+NewWorldTerrain.Noise(i*7+3,j*5+1,839)*220;
   double coast=1+.1*Math.Sin(angle*3+i)+.06*Math.Cos(angle*5+j);
   double d=Math.Sqrt(dx*dx+dz*dz)/(radius*coast);if(d>1.22)continue;
   double land=S((1.10-d)/.32),interior=S((.88-d)/.60);
   double baseH=-18+land*34;
   double n=NewWorldTerrain.Noise(x/260.0,z/260.0,857),ridge=1-Math.Abs(NewWorldTerrain.Noise(x/220.0,z/220.0,863)*2-1);
   double secondary=1-Math.Abs(NewWorldTerrain.Noise(x/95.0,z/95.0,871)*2-1);
   double mountain=interior*(32+105*Math.Pow(ridge,2.2)+28*Math.Pow(secondary,2))*(.45+.55*n);
   double hills=(NewWorldTerrain.Noise(x/105.0,z/105.0,877)-.5)*12*land;
   double h=baseH+mountain+hills;
   // Broad lowland channels, no deep slot cut through an elevated mountain flank.
   double channel=Math.Abs(NewWorldTerrain.Noise(x/310.0,z/310.0,887)-.5);
   double cut=(1-S((channel-.012)/.075))*land*(1-S((h-12)/16));
   h=h+(Math.Min(h,-2.2)-h)*cut;
   best=Math.Max(best,h);
  }
  return (float)best;
 }
}
