using System;

namespace OpenWorldSeries;

/// <summary>Deterministic value noise, exact port of the JS hash2/vnoise/heightAt.</summary>
public static class TerrainNoise
{
    public static double Hash2(double x, double y)
    {
        double s = Math.Sin(x * WorldSeedManager.SeedA + y * WorldSeedManager.SeedB) * WorldSeedManager.SeedC;
        return s - Math.Floor(s);
    }

    private static double Smooth(double t) => t * t * (3 - 2 * t);

    public static double VNoise(double x, double y)
    {
        double xi = Math.Floor(x), yi = Math.Floor(y);
        double xf = x - xi, yf = y - yi;
        double a = Hash2(xi, yi), b = Hash2(xi + 1, yi), c = Hash2(xi, yi + 1), d = Hash2(xi + 1, yi + 1);
        double u = Smooth(xf), v = Smooth(yf);
        return a + (b - a) * u + (c - a) * v + (a - b - c + d) * u * v;
    }

    // ---- expanding terrain profile ----
    // The original square (max(|x|,|z|) <= 210) is untouched: HeightAtFar equals
    // HeightAt everywhere inside it, so existing terrain, trees and saves are
    // unaffected. Outside the square the ground dips into an ocean belt (so the
    // island keeps a sea horizon) and rises back to the original profile beyond
    // it. Two corridors (east and west) stay dry as land bridges. Terrain
    // continues outside the belt; streamed tiles have a numerical safety bound.
    public const float FarInner = 210f;    // existing square half-size
    public const float FarOuter = 588f;    // legacy prototype extent, not the streaming boundary

    private static double Smooth01(double t) => t <= 0 ? 0 : t >= 1 ? 1 : t * t * (3 - 2 * t);

    /// <summary>Ocean-belt factor: 0 at the old square edge, 1 inside the belt, 0 again beyond it.</summary>
    private static double BeltShape(double m)
        => Smooth01((m - 210.0) / 50.0) * (1.0 - Smooth01((m - 330.0) / 90.0));

    /// <summary>Land bridges: angular falloff around the east and west directions.</summary>
    private static double BridgeMask(double x, double z)
    {
        double th = Math.Atan2(z, x);
        double dEast = th, dWest = Math.Abs(Math.Abs(th) - Math.PI);
        double g = Math.Exp(-(dEast * dEast) / (2 * 0.20 * 0.20)) + Math.Exp(-(dWest * dWest) / (2 * 0.20 * 0.20));
        return g > 1 ? 1 : g;
    }

    /// <summary>
    /// Height for the expanded world. Byte-identical to HeightAt inside the
    /// original square; shaped (ocean belt + land bridges) only outside it.
    /// </summary>
    public static float HeightAtFar(float x, float z)
    {
        if(WorldSeedManager.GeneratorVersion>=2)return NewWorldTerrain.Height(x,z);
        float h = HeightAt(x, z);
        double m = Math.Max(Math.Abs((double)x), Math.Abs((double)z));
        if (m <= FarInner) return h;
        double s = BeltShape(m) * (1.0 - 0.85 * BridgeMask(x, z));
        return (float)(h * (1.0 - s) + (-4.5) * s);
    }

    /// <summary>World height. Same formula as the JS version: same seed, same world.</summary>
    public static float HeightAt(float x, float z)
    {
        if(WorldSeedManager.GeneratorVersion>=2)return NewWorldTerrain.Height(x,z);
        double h = 0;
        h += VNoise(x * 0.012, z * 0.012) * 14.0;
        h += VNoise(x * 0.045 + 37, z * 0.045 + 91) * 3.2;
        h += VNoise(x * 0.14 + 11, z * 0.14 + 53) * 0.8;
        double d = Math.Sqrt((double)x * x + (double)z * z);
        double flat = Math.Max(0, 1 - d / 26);
        return (float)(h * (1 - flat) + 0.4 * flat);
    }
}
