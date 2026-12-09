using Godot;
using System.Collections.Generic;
using System.Linq;

namespace OpenWorldSeries;

/// <summary>b74 evidence: flowers, mushrooms and bushes are registry entries, not generator code.
/// Proves they land in the right biomes, cluster naturally, are identical after an unload and
/// reload, and are decoration only: no collision, not in the tree list, so the axe cannot target
/// one. Also reports how many plant nodes the streamed area carries.</summary>
public partial class PlantProbe : Node
{
    public Main Game;
    readonly List<(int kind, float lx, float lz, float wx, float wz)> _plants = new();
    readonly List<SpawnRegistry.Hit> _hits = new();
    FarTerrainStreamer Streamer => Game.World.Chunks.MainChunk.GetNode<FarTerrainStreamer>("TerrainFar");
    void Shot(string n) { using var im = Game.GetViewport().GetTexture().GetImage(); im.SavePng("/downloads/b74-" + n + ".png"); }

    async System.Threading.Tasks.Task Settle()
    {
        var st = Streamer;
        for (int i = 0; i < 900; i++)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            if (st.Settled && st.HasCompleteCoverage(new Vector2(Game.PlayerNode.X, Game.PlayerNode.Z))) break;
        }
        for (int i = 0; i < 40; i++)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (!Game.WaitingForSpawnTerrain) break;
        }
        for (int i = 0; i < 6; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    static string KindName(int k) => k == (int)SpawnKind.Flower ? "flower"
        : k == (int)SpawnKind.Mushroom ? "mushroom"
        : k == (int)SpawnKind.Bush ? "bush" : "apple";

    static string Sig(List<(int kind, float lx, float lz, float wx, float wz)> l, float x, float z, float r)
    {
        var items = l.Where(a => new Vector2(a.wx - x, a.wz - z).LengthSquared() <= r * r)
            .Select(a => $"{a.kind}@{a.wx:F0},{a.wz:F0}").OrderBy(s => s, System.StringComparer.Ordinal).ToArray();
        ulong h = 1469598103934665603UL;
        foreach (char c in string.Join("|", items)) { h ^= c; h *= 1099511628211UL; }
        return $"{items.Length}/{h & 0xFFFFFFFF:x8}";
    }

    public override async void _Ready()
    {
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        WorldSeedManager.SetWorld(7, 9);
        Game.SetState(GameState.Game);
        var p = Game.PlayerNode; p.SetProcess(false); Game.World.Vegetation.SwayEnabled = false;

        // Pick the chunk with the most flowers over a wide block of chunks. Placement is a pure hash,
        // so this reads exactly the numbers the streamer will build.
        int bi = 40, bj = 40, bestF = -1, bestM = -1, chunksWithFlowers = 0, totalFlowers = 0, scanned = 0;
        for (int j = -40; j <= 100; j += 2)
        for (int i = -40; i <= 100; i += 2)
        {
            _hits.Clear(); SpawnRegistry.Fill(i, j, _hits);
            int f = _hits.Count(h => h.Def.Kind == SpawnKind.Flower);
            int m = _hits.Count(h => h.Def.Kind == SpawnKind.Mushroom);
            scanned++; totalFlowers += f; if (f > 0) chunksWithFlowers++;
            if (f > bestF || (f == bestF && m > bestM)) { bestF = f; bestM = m; bi = i; bj = j; }
        }
        GD.Print($"OWSPLANT scan chunks={scanned} withFlowers={chunksWithFlowers} totalFlowers={totalFlowers} best=({bi},{bj}) bestFlowers={bestF} bestMushrooms={bestM}");
        float sx = bi * 42f + 21f, sz = bj * 42f + 21f;
        GD.Print($"OWSPLANT site=({sx:F0},{sz:F0}) chunk=({bi},{bj}) hashFlowers={bestF} hashMushrooms={bestM} " +
                 $"biome={BiomeGenerator.BiomeAt(sx, sz, TerrainNoise.HeightAtFar(sx, sz), 0.2f)} origin=({WorldOrigin.X:F0},{WorldOrigin.Z:F0})");
        p.Position = new Vector3(sx, TerrainNoise.HeightAtFar(sx, sz) + WorldSettings.EyeHeight, sz);
        await Settle();

        void Census(string tag)
        {
            Streamer.RegistryPlants(_plants);
            var byKind = _plants.GroupBy(a => a.kind).OrderBy(g => g.Key).Select(g => $"{KindName(g.Key)}={g.Count()}").ToArray();
            GD.Print($"OWSPLANT {tag} total={_plants.Count} {string.Join(" ", byKind)} trees={Game.World.Vegetation.Trees.Count} tiles={Streamer.LiveCount}");
            foreach (var g in _plants.GroupBy(a => a.kind).OrderBy(g => g.Key))
            {
                var hs = g.Select(a => TerrainNoise.HeightAtFar(a.lx, a.lz)).ToArray();
                var biomes = g.GroupBy(a => BiomeGenerator.BiomeAt(a.lx, a.lz, TerrainNoise.HeightAtFar(a.lx, a.lz), 0.2f))
                    .OrderByDescending(x => x.Count()).Select(x => $"{x.Key}:{x.Count()}").ToArray();
                int wet = hs.Count(h => h < WorldSettings.WaterY + 0.35f);
                GD.Print($"OWSPLANT {tag} {KindName(g.Key)} n={hs.Length} h=[{hs.Min():F1}..{hs.Max():F1}] inWater={wet} biomes={string.Join(",", biomes)}");
            }
        }
        Census("cover");

        // Apple trees must be unaffected by the three new entries: same count, same first id.
        var apples = new List<(int id, float wx, float wz)>();
        Streamer.RegistrySpawns(apples);
        GD.Print($"OWSPLANT appletrees={apples.Count} firstId={(apples.Count > 0 ? apples[0].id.ToString() : "none")}");

        // Aim check: with a flower right in front, the axe must not find a target.
        var flower = _plants.Where(a => a.kind == (int)SpawnKind.Flower)
            .OrderBy(a => new Vector2(a.wx - sx, a.wz - sz).LengthSquared()).FirstOrDefault();
        if (flower.wx != 0f || flower.wz != 0f)
        {
            float fx = flower.lx, fz = flower.lz, fh = TerrainNoise.HeightAtFar(fx, fz);
            p.Position = new Vector3(fx + 1.5f, fh + WorldSettings.EyeHeight, fz + 0.9f);
            p.Cam.LookAt(new Vector3(fx, fh + 0.22f, fz));
            for (int i = 0; i < 12; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            var aim = p.NearestTreeInView(Game.World.Vegetation.Trees, WorldSettings.Reach);
            GD.Print($"OWSPLANT aimAtFlower target={(aim == null ? "null" : aim.Id.ToString())} reach={WorldSettings.Reach}");
            Shot("plants-flower");
        }

        void FaceKind(SpawnKind kind, string shot)
        {
            var a = _plants.Where(x => x.kind == (int)kind)
                .OrderBy(x => new Vector2(x.wx - sx, x.wz - sz).LengthSquared()).FirstOrDefault();
            if (a.kind != (int)kind) { GD.Print($"OWSPLANT nophoto {shot}"); return; }
            float x = a.lx, z = a.lz, h = TerrainNoise.HeightAtFar(x, z);
            float d = kind == SpawnKind.Bush ? 2.4f : 1.5f;
            p.Position = new Vector3(x + d * 0.8f, h + WorldSettings.EyeHeight, z + d * 0.6f);
            p.Cam.LookAt(new Vector3(x, h + (kind == SpawnKind.Bush ? 0.5f : 0.2f), z));
            GD.Print($"OWSPLANT photo {shot} at=({a.wx:F0},{a.wz:F0}) biome={BiomeGenerator.BiomeAt(x, z, h, 0.2f)}");
        }

        FaceKind(SpawnKind.Mushroom, "plants-mushroom");
        for (int i = 0; i < 12; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Shot("plants-mushroom");

        FaceKind(SpawnKind.Bush, "plants-bush");
        for (int i = 0; i < 12; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Shot("plants-bush");

        // Wide view across the meadow from eye height.
        p.Position = new Vector3(sx, TerrainNoise.HeightAtFar(sx, sz) + WorldSettings.EyeHeight, sz);
        p.Cam.LookAt(new Vector3(sx + 6f, TerrainNoise.HeightAtFar(sx + 6f, sz + 2f) + 1.0f, sz + 2f));
        for (int i = 0; i < 12; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Shot("plants-wide");

        // Same plants after the chunk unloads and rebuilds.
        var sig0 = Sig(_plants, sx, sz, 60f);
        p.Position = new Vector3(sx + 700f, TerrainNoise.HeightAtFar(sx + 700f, sz + 500f) + WorldSettings.EyeHeight, sz + 500f);
        await Settle();
        p.Position = new Vector3(sx, TerrainNoise.HeightAtFar(sx, sz) + WorldSettings.EyeHeight, sz);
        await Settle();
        Streamer.RegistryPlants(_plants);
        var sig1 = Sig(_plants, sx, sz, 60f);
        GD.Print($"OWSPLANT reload before={sig0} after={sig1} same={sig0 == sig1}");

        GD.Print($"OWSPLANT cost tileMsMax={Streamer.MaxTileBuildMs:F2} batchMsMax={Streamer.MaxBuildBatchMs:F2} tiles={Streamer.LiveCount}");

        // Where the per-tile build time goes: registry placement (all four assets) against the
        // terrain mesh itself, measured here rather than guessed.
        ulong t0 = Time.GetTicksUsec();
        for (int k = 0; k < 300; k++) { _hits.Clear(); SpawnRegistry.Fill(bi + k % 17, bj + k / 17, _hits); }
        double fillUs = (Time.GetTicksUsec() - t0) / 300.0;
        t0 = Time.GetTicksUsec();
        for (int k = 0; k < 5; k++) { var m = TerrainGenerator.BuildChunk(bi + 3 + k, bj + 3); m.Dispose(); }
        double chunkUs = (Time.GetTicksUsec() - t0) / 5.0;
        GD.Print($"OWSPLANT cost registryFillUs={fillUs:F0} terrainChunkUs={chunkUs:F0} perTileBudgetMs=2.0");
        GD.Print("OWSPLANTDONE");
        GetTree().Quit();
    }
}
