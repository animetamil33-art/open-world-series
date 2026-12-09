namespace OpenWorldSeries;
/// <summary>Generator-6 origin offset (groundwork for floating origin). Local (scene) coordinates + Origin = logical world coordinates.
/// Always 0 for generators 1-5 and, until the rebase lands (b68), for generator 6 in play. Multiples of 4200 m so every 42 m / 14 m lattice stays aligned.</summary>
public static class WorldOrigin
{
 public const int Step=4200;
 public static double X,Z;
 public static int ChunkI=>(int)System.Math.Round(X/42.0);
 public static int ChunkJ=>(int)System.Math.Round(Z/42.0);
 public static bool Active=>WorldSeedManager.GeneratorVersion>=7;
 /// <summary>Rebase threshold: once the player passes this many metres from the local origin the world shifts by one Step.</summary>
 public const double Trigger=5000;
 public static void Set(double x,double z){X=x;Z=z;}
 public static void Reset(){X=0;Z=0;}
}
