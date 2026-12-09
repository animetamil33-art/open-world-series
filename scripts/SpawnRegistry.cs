using Godot;
using System.Collections.Generic;

namespace OpenWorldSeries;

public enum SpawnKind { AppleTree }

/// <summary>One registered spawnable asset. Every placement rule lives in the data, so a new
/// asset is a new entry here rather than new generator code.</summary>
public sealed class SpawnDef
{
    public string Id;                 // stable asset id, also the save/log name
    public SpawnKind Kind;            // which visual to build
    public Biome[] Biomes;            // allowed biomes (empty = any)
    public float Density;             // candidate slots per 42 m chunk
    public float MinSpacing;          // metres between two spawns in the same chunk
    public float MaxSpacing;          // used to jitter the slot inside the chunk
    public float ClusterChance;       // chance that a region cell is an orchard cell
    public int ClusterMin, ClusterMax;// spawns per orchard cell
    public float ScaleMin, ScaleMax;  // visual scale range
    public bool RandomYaw;            // random facing
    public float MinElevation, MaxElevation;
    public float MaxSlope;
    public float MinWaterDistance;    // metres of dry ground required around the spot
    public bool AlignToGround;        // sit on the terrain height
    public float CollisionRadius, CollisionHeight;
    public float RegrowSeconds;       // one fruit comes back this long after it was picked (0 = never)
    public int Priority;              // higher wins when two defs claim the same spot
}

/// <summary>Data-driven spawn registry (generator 9+). Placement is a pure hash of the LOGICAL
/// chunk, so it is identical at any origin and after any save/reload.</summary>
public static class SpawnRegistry
{
    /// <summary>Registry assets get their own id range so they can never collide with the
    /// forest tree ids (which start at 1000).</summary>
    public const int IdBase = 600000000;

    public const int OrchardCellChunks = 6; // 252 m regional cells

    public static readonly SpawnDef AppleTree = new SpawnDef
    {
        Id = "apple_tree",
        Kind = SpawnKind.AppleTree,
        Biomes = new[] { Biome.Grassland, Biome.Woodland, Biome.Forest },
        Density = 1.7f,
        MinSpacing = 7f,
        MaxSpacing = 15f,
        ClusterChance = 0.55f,
        ClusterMin = 3,
        ClusterMax = 7,
        ScaleMin = 0.85f,
        ScaleMax = 1.15f,
        RandomYaw = true,
        MinElevation = 1.8f,
        MaxElevation = 44f,
        MaxSlope = 0.42f,
        MinWaterDistance = 16f,
        AlignToGround = true,
        CollisionRadius = 0.34f,
        CollisionHeight = 2.6f,
        RegrowSeconds = 90f,
        Priority = 10,
    };

    public static readonly SpawnDef[] All = { AppleTree };

    public struct Hit
    {
        public SpawnDef Def;
        public int Id;
        public float X, Z, Scale, Yaw, Ground;
    }

    /// <summary>Stable 30-bit id from the logical chunk and slot. FNV-1a with an avalanche step:
    /// plain products of small integers collide (chunk 0 slot 3 vs chunk 1 slot 0), which would put
    /// two different trees in the save under one id.</summary>
    static int MakeId(int I, int J, int slot)
    {
        ulong h = 1469598103934665603UL;
        foreach (int v in new[] { I, J, slot })
        {
            h ^= (ulong)(uint)v;
            h *= 1099511628211UL;
            h ^= h >> 29;
        }
        h *= 1099511628211UL;
        return IdBase + (int)(h % 300000000UL);
    }

    static double H(int a, int b, int salt) => TerrainNoise.Hash2(a * 7919.0 + salt * 104729.0, b * 1543.0 + salt * 7919.0);

    /// <summary>Deterministic spawns for one 42 m chunk. Positions come back LOCAL to the current
    /// floating origin, but every decision is made in LOGICAL coordinates: the climate noise behind
    /// biome selection reads the coordinates it is given, so evaluating in local space would let a
    /// rebase grow or drop a tree. With the origin zeroed, a logical chunk always yields the same set.</summary>
    public static void Fill(int ci, int cj, List<Hit> hits)
    {
        if (hits == null) return;
        double ox = WorldOrigin.X, oz = WorldOrigin.Z;
        int oi = WorldOrigin.ChunkI, oj = WorldOrigin.ChunkJ;
        WorldOrigin.Reset();
        try
        {
            int I = ci + oi, J = cj + oj;
            int cellI = (int)System.Math.Floor(I / (double)OrchardCellChunks);
            int cellJ = (int)System.Math.Floor(J / (double)OrchardCellChunks);
            for (int d = 0; d < All.Length; d++)
            {
                var def = All[d];
                bool orchard = H(cellI, cellJ, 31 + d) < def.ClusterChance;
                int slots = Mathf.Max(1, Mathf.RoundToInt(def.Density));
                int cap = orchard ? def.ClusterMax : 1;
                int placed = 0;
                for (int s = 0; s < slots + def.ClusterMax && placed < cap; s++)
                {
                    float jx = (float)H(I, J, 101 + d * 17 + s * 3);
                    float jz = (float)H(I, J, 211 + d * 19 + s * 5);
                    float x = I * 42f + 3f + jx * 36f;   // logical metres
                    float z = J * 42f + 3f + jz * 36f;
                    float h = TerrainNoise.HeightAtFar(x, z);
                    if (h < def.MinElevation || h > def.MaxElevation) continue;
                    float hx = TerrainNoise.HeightAtFar(x + 2f, z) - TerrainNoise.HeightAtFar(x - 2f, z);
                    float hz = TerrainNoise.HeightAtFar(x, z + 2f) - TerrainNoise.HeightAtFar(x, z - 2f);
                    float slope = 1f - 1f / Mathf.Sqrt(1f + (hx / 4f) * (hx / 4f) + (hz / 4f) * (hz / 4f));
                    if (slope > def.MaxSlope) continue;
                    var biome = BiomeGenerator.BiomeAt(x, z, h, slope);
                    if (def.Biomes.Length > 0 && System.Array.IndexOf(def.Biomes, biome) < 0) continue;
                    if (def.MinWaterDistance > 0f && !DryAround(x, z, def.MinWaterDistance)) continue;

                    // Spacing is measured in logical metres: stored hits are local to the caller's
                    // origin, so they are shifted back before the comparison.
                    bool tooClose = false;
                    for (int k = 0; k < hits.Count; k++)
                        if (hits[k].Def == def &&
                            new Vector2(hits[k].X + (float)ox - x, hits[k].Z + (float)oz - z).Length() < def.MinSpacing)
                        { tooClose = true; break; }
                    if (tooClose) continue;

                    hits.Add(new Hit
                    {
                        Def = def,
                        Id = MakeId(I, J, d * 16 + s),
                        X = x - (float)ox,
                        Z = z - (float)oz,
                        Scale = Mathf.Lerp(def.ScaleMin, def.ScaleMax, (float)H(I, J, 601 + s + d * 7)),
                        Yaw = def.RandomYaw ? (float)(H(I, J, 701 + s + d * 11) * Mathf.Tau) : 0f,
                        Ground = h,
                    });
                    placed++;
                }
            }
        }
        finally
        {
            WorldOrigin.Set(ox, oz);
        }
    }

    /// <summary>All eight samples at the required distance must be dry land.</summary>
    static bool DryAround(float x, float z, float r)
    {
        float floor = WorldSettings.WaterY + 0.35f;
        for (int k = 0; k < 8; k++)
        {
            float a = k * Mathf.Tau / 8f;
            if (TerrainNoise.HeightAtFar(x + Mathf.Cos(a) * r, z + Mathf.Sin(a) * r) < floor) return false;
        }
        return true;
    }
}
