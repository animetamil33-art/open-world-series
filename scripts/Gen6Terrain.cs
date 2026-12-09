using System;
namespace OpenWorldSeries;
/// <summary>Generator6, new worlds only. Multi-scale seeded noise: continents (3.5 km), connected mountain belts (4 km zones, 1.4 km ridge chains),
/// hills (240 m) and small detail (60 m). Pure function of (seed, x, z): no stored state, no chunk seams. Gens 1-5 are untouched.</summary>
public static class Gen6Terrain
{
 private static double S(double t){t=Math.Clamp(t,0,1);return t*t*(3-2*t);}
 private static double Fbm(double x,double z,int ch)=>(NewWorldTerrain.Noise(x,z,ch)*.62+NewWorldTerrain.Noise(x*2.07+17,z*2.07-9,ch+1)*.26+NewWorldTerrain.Noise(x*4.3-5,z*4.3+31,ch+2)*.12);
 public static float Height(float x,float z)=>HeightD(x+WorldOrigin.X,z+WorldOrigin.Z);
 public static float HeightD(double x,double z)
 {
  // Continents: large smooth land masses with coast wobble.
  double cont=Fbm(x/3500.0,z/3500.0,1101)+(NewWorldTerrain.Noise(x/420.0,z/420.0,1109)-.5)*.05;
  double land=S((cont-.47)/.16),inland=S((cont-.52)/.20);
  double h=-24+land*34+inland*4;
  // Mountain belts: zones where ranges may form, ridge chains inside them, raised-cosine summits (no cusps).
  double zone=S((Fbm(x/4200.0,z/4200.0,1121)-.42)/.16);
  double ridgeN=Fbm(x/2300.0,z/2300.0,1131),ridge=1-Math.Abs(ridgeN*2-1);
  double chain=S((ridge-.64)/.30);
  double nSum=NewWorldTerrain.Noise(x/520.0,z/520.0,1141),summit=.5-.5*Math.Cos(Math.PI*nSum);
  double mountain=inland*zone*chain*(48+85*(.35+.65*summit)+12*NewWorldTerrain.Noise(x/260.0,z/260.0,1151));
  double hills=((Fbm(x/240.0,z/240.0,1161)-.5)*16+(NewWorldTerrain.Noise(x/60.0,z/60.0,1171)-.5)*3)*land*(1-.5*S(mountain/60));
  h+=mountain+hills;
  // Broad river channels in lowland, never cutting mountain flanks.
  double channel=Math.Abs(NewWorldTerrain.Noise(x/700.0,z/700.0,1181)-.5);
  double cut=(1-S((channel-.012)/.07))*land*(1-S((h-9)/14));
  h+=(Math.Min(h,-2.4)-h)*cut;
  return (float)h;
 }
}
