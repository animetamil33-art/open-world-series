using Godot;

namespace OpenWorldSeries;

/// <summary>Read-only: finds a river mouth a player can stand at, and the camera that frames it.</summary>
public partial class MouthProbe : Node
{
    public Main Game;
    static int Arg(string n){ foreach(var a in OS.GetCmdlineUserArgs()) if(a.StartsWith("--"+n+"=")) return int.Parse(a.Substring(n.Length+3)); return 0; }

    public override void _Ready()
    {
        int gen = Arg("owsgen"); if (gen == 0) gen = 13;
        foreach (var (seed, sx, sz) in new[] { (424242, -96f, -2842f), (7777, 2330f, -3156f), (33333, -2551f, 551f) })
        {
            WorldSeedManager.SetWorld(seed, gen); WorldOrigin.Reset();
            int found = 0; double bestScore = -1e9; float bx = 0, bz = 0;
            for (int r = 120; r <= 2500; r += 15)
                for (int a = 0; a < 64; a++)
                {
                    double ang = a * Mathf.Pi / 32.0;
                    float x = sx + (float)(System.Math.Cos(ang) * r), z = sz + (float)(System.Math.Sin(ang) * r);
                    float h = Gen10Terrain.Height(x, z);
                    if (h > 0.6f || h < -0.8f) continue;
                    if (Gen10Terrain.Mask(x, z) < 0.55) continue;
                    float e = 5f;
                    float gx = (Gen10Terrain.Height(x + e, z) - Gen10Terrain.Height(x - e, z)) / (2 * e);
                    float gz = (Gen10Terrain.Height(x, z + e) - Gen10Terrain.Height(x, z - e)) / (2 * e);
                    float g = Mathf.Sqrt(gx * gx + gz * gz); if (g < 1e-4f) continue;
                    float dx = -gx / g, dz = -gz / g;
                    float sea = Gen10Terrain.Height(x + dx * 45, z + dz * 45);
                    float bank = Gen10Terrain.Height(x - dx * 55, z - dz * 55);
                    if (sea > -1.5f) continue;
                    if (bank < 1.2f) continue;
                    float side = Gen10Terrain.Height(x - dz * 26, z + dx * 26);
                    if (side < 0.9f) continue;
                    found++;
                    double score = bank - sea;
                    if (score > bestScore) { bestScore = score; bx = x; bz = z; }
                }
            if (found == 0) { GD.Print($"OWSMOUTH gen={gen} seed={seed} mouths=0"); continue; }
            float e2 = 5f;
            float gx2 = (Gen10Terrain.Height(bx + e2, bz) - Gen10Terrain.Height(bx - e2, bz)) / (2 * e2);
            float gz2 = (Gen10Terrain.Height(bx, bz + e2) - Gen10Terrain.Height(bx, bz - e2)) / (2 * e2);
            float g2 = Mathf.Sqrt(gx2 * gx2 + gz2 * gz2);
            float dx2 = -gx2 / g2, dz2 = -gz2 / g2;
            float cx = bx - dx2 * 80, cz = bz - dz2 * 80;
            float lx = bx + dx2 * 60, lz = bz + dz2 * 60;
            GD.Print($"OWSMOUTH gen={gen} seed={seed} mouths={found} mouth={bx:F0},{bz:F0} mouthGround={Gen10Terrain.Height(bx, bz):F2} mouthSurf={Gen10Terrain.SurfaceLevel(bx, bz):F2} depth={Gen10Terrain.SignedD(bx, bz):F2}");
            GD.Print($"OWSCAM seed={seed} cam={cx:F0},{cz:F0} camGround={Gen10Terrain.Height(cx, cz):F1} look={lx:F0},{lz:F0} lookSurf={Gen10Terrain.SurfaceLevel(lx, lz):F2}");
        }
        GetTree().Quit(0);
    }
}
