using Godot;
using System.Collections.Generic;

namespace OpenWorldSeries;

public enum SpawnKind { AppleTree, Flower, Mushroom, Bush }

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

    /// <summary>b74: ground cover plants. Same data, same hash placement as the apple tree, so they
    /// grow back in the same place after any rebase or reload. Decoration: no collision, no harvest.</summary>
    public static readonly SpawnDef Flower = new SpawnDef
    {
        Id = "wild_flower",
        Kind = SpawnKind.Flower,
        Biomes = new[] { Biome.Grassland, Biome.Woodland, Biome.Forest, Biome.Wetlands, Biome.DryPlains },
        Density = 2.4f,
        MinSpacing = 1.5f,
        MaxSpacing = 4f,
        ClusterChance = 0.78f,
        ClusterMin = 3,
        ClusterMax = 6,
        ScaleMin = 0.9f,
        ScaleMax = 1.35f,
        RandomYaw = true,
        MinElevation = 1.6f,
        MaxElevation = 30f,
        MaxSlope = 0.45f,
        MinWaterDistance = 0f,
        AlignToGround = true,
        CollisionRadius = 0f,
        CollisionHeight = 0f,
        RegrowSeconds = 0f,
        Priority = 20,
    };

    public static readonly SpawnDef Mushroom = new SpawnDef
    {
        Id = "forest_mushroom",
        Kind = SpawnKind.Mushroom,
        Biomes = new[] { Biome.Forest, Biome.PineForest, Biome.Wetlands, Biome.Woodland },
        Density = 1.5f,
        MinSpacing = 1.4f,
        MaxSpacing = 3.5f,
        ClusterChance = 0.62f,
        ClusterMin = 2,
        ClusterMax = 5,
        ScaleMin = 0.8f,
        ScaleMax = 1.3f,
        RandomYaw = true,
        MinElevation = 2f,
        MaxElevation = 40f,
        MaxSlope = 0.50f,
        MinWaterDistance = 0f,
        AlignToGround = true,
        CollisionRadius = 0f,
        CollisionHeight = 0f,
        RegrowSeconds = 0f,
        Priority = 25,
    };

    public static readonly SpawnDef Bush = new SpawnDef
    {
        Id = "wild_bush",
        Kind = SpawnKind.Bush,
        Biomes = new[] { Biome.Grassland, Biome.Woodland, Biome.DryPlains, Biome.Forest, Biome.PineForest, Biome.Rocky },
        Density = 1.2f,
        MinSpacing = 5f,
        MaxSpacing = 11f,
        ClusterChance = 0.5f,
        ClusterMin = 1,
        ClusterMax = 3,
        ScaleMin = 0.7f,
        ScaleMax = 1.2f,
        RandomYaw = true,
        MinElevation = 1.8f,
        MaxElevation = 44f,
        MaxSlope = 0.42f,
        MinWaterDistance = 6f,
        AlignToGround = true,
        CollisionRadius = 0f,
        CollisionHeight = 0f,
        RegrowSeconds = 0f,
        Priority = 15,
    };

    /// <summary>AppleTree must stay first: its slot salts and ids come from its index here, so
    /// reordering would move every existing orchard.</summary>
    public static readonly SpawnDef[] All = { AppleTree, Flower, Mushroom, Bush };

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
                    float h = GroundAt(x, z);
                    if (h < def.MinElevation || h > def.MaxElevation) continue;
                    float hx = GroundAt(x + 2f, z) - GroundAt(x - 2f, z);
                    float hz = GroundAt(x, z + 2f) - GroundAt(x, z - 2f);
                    float slope = 1f - 1f / Mathf.Sqrt(1f + (hx / 4f) * (hx / 4f) + (hz / 4f) * (hz / 4f));
                    if (slope > def.MaxSlope) continue;
                    var biome = BiomeGenerator.BiomeAt(x, z, h, slope);
                    if (def.Biomes.Length > 0 && System.Array.IndexOf(def.Biomes, biome) < 0) continue;
                    if (def.MinWaterDistance > 0f && !DryAround(x, z, def.MinWaterDistance)) continue;
                    // Generator 10 carves rivers into the ground, so nothing may stand in the water:
                    // every spawn keeps clear of it, whether or not its definition asked for a margin.
                    if (WorldSeedManager.GeneratorVersion >= 10 && !DryAround(x, z, Mathf.Max(def.MinWaterDistance, 1.5f))) continue;

                    // Spacing is measured in logical metres: stored hits are local to the caller's
                    // origin, so they are shifted back before the comparison.
                    bool tooClose = false;
                    for (int k = 0; k < hits.Count; k++)
                        if (hits[k].Def == def &&
                            new Vector2(hits[k].X + (float)ox - x, hits[k].Z + (float)oz - z).Length() < def.MinSpacing)
                        { tooClose = true; break; }
                    if (tooClose) continue;

                    // Plants keep clear of orchard trees: a flower growing inside a trunk reads as a bug.
                    if (def.Kind != SpawnKind.AppleTree)
                    {
                        bool onTree = false;
                        for (int k = 0; k < hits.Count; k++)
                            if (hits[k].Def.Kind == SpawnKind.AppleTree &&
                                new Vector2(hits[k].X + (float)ox - x, hits[k].Z + (float)oz - z).Length() < 1.8f)
                            { onTree = true; break; }
                        if (onTree) continue;
                    }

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

    /// <summary>Ground height for placement: generator 10 carves its river beds, so the placement
    /// height has to come from the carved height field, not the uncarved base terrain.</summary>
    static float GroundAt(float x, float z)
        => WorldSeedManager.GeneratorVersion >= 10 ? Gen10Terrain.HeightD(x, z) : TerrainNoise.HeightAtFar(x, z);

    /// <summary>All eight samples at the required distance must be dry land.</summary>
    static bool DryAround(float x, float z, float r)
    {
        float floor = WorldSettings.WaterY + 0.35f;
        for (int k = 0; k < 8; k++)
        {
            float a = k * Mathf.Tau / 8f;
            float px = x + Mathf.Cos(a) * r, pz = z + Mathf.Sin(a) * r;
            if (GroundAt(px, pz) < floor) return false;
            if (WorldSeedManager.GeneratorVersion >= 10 && Gen10Terrain.WetD(px, pz)) return false;
        }
        return !(WorldSeedManager.GeneratorVersion >= 10 && Gen10Terrain.WetD(x, z));
    }
}
