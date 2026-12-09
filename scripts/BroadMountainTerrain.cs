using System;
namespace OpenWorldSeries;
/// <summary>Generator4 (and 5: same layout with lower, proportional peaks), new worlds only. Broad smooth massifs, existing generator1-3 untouched.</summary>
public static class BroadMountainTerrain
{
 private static double S(double t){t=Math.Clamp(t,0,1);return t*t*(3-2*t);}
 public static float Height(float x,float z)
 {
  int ci=(int)Math.Floor((x+1700)/3400),cj=(int)Math.Floor((z+1700)/3400);double best=-22;
  for(int j=cj-1;j<=cj+1;j++)for(int i=ci-1;i<=ci+1;i++)
  {
   if(Math.Abs(x-i*3400.0)>2210||Math.Abs(z-j*3400.0)>2210)continue;
   double cx=i*3400+(NewWorldTerrain.Noise(i*13+7,j*19+3,811)-.5)*480,cz=j*3400+(NewWorldTerrain.Noise(i*17+5,j*11+9,823)-.5)*480;
   double dx=x-cx,dz=z-cz,angle=Math.Atan2(dz,dx),radius=1100+NewWorldTerrain.Noise(i*7+3,j*5+1,839)*180;
   double coast=1+.08*Math.Sin(angle*3+i)+.04*Math.Cos(angle*5+j),d=Math.Sqrt(dx*dx+dz*dz)/(radius*coast);if(d>1.20)continue;
   double land=S((1.12-d)/.38),interior=S((.94-d)/.70);
   // Raised-cosine humps, no absolute-value ridge cusp or high-frequency detail.
   double n=NewWorldTerrain.Noise((x+160)/650.0,(z-70)/650.0,901);
   double summit=.5-.5*Math.Cos(Math.PI*n),shoulder=NewWorldTerrain.Noise(x/390.0,z/390.0,911);
   double mountain=WorldSeedManager.GeneratorVersion>=5?interior*(38+105*summit+22*shoulder):interior*(65+240*summit+45*shoulder);
   double hills=(NewWorldTerrain.Noise(x/240.0,z/240.0,929)-.5)*8*land;
   double h=-22+land*39+mountain+hills;
   // Very broad shallow shore channels, attenuated before mountain foothills.
   double channel=Math.Abs(NewWorldTerrain.Noise(x/520.0,z/520.0,937)-.5);
   double cut=(1-S((channel-.01)/.11))*land*(1-S((h-8)/15));
   h+=(Math.Min(h,-2.2)-h)*cut;best=Math.Max(best,h);
  }
  return (float)best;
 }
}
