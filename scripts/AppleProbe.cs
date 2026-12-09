using Godot;
using System.Collections.Generic;
using System.Linq;

namespace OpenWorldSeries;

/// <summary>b70 evidence: the data-driven spawn registry and Apple Tree as its first asset.
/// Proves (1) placement is a pure function of the LOGICAL chunk, so it is identical at any
/// floating origin, (2) orchard clustering really happens, and (3) the streamed apples survive
/// an unload and reload at the same place with the same ids.</summary>
public partial class AppleProbe : Node
{
    public Main Game;
    readonly List<SpawnRegistry.Hit> _hits = new();
    readonly List<(int id, float wx, float wz)> _spawns = new();
    FarTerrainStreamer Streamer => Game.World.Chunks.MainChunk.GetNode<FarTerrainStreamer>("TerrainFar");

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

    void Shot(string n)
    {
        using var im = Game.GetViewport().GetTexture().GetImage();
        im.SavePng("/downloads/b70-" + n + ".png");
    }

    static string Sig(List<(int id, float wx, float wz)> l) =>
        string.Join(";", l.Select(s => $"{s.id}@{s.wx:F0},{s.wz:F0}"));

    public override async void _Ready()
    {
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        WorldSeedManager.SetWorld(7, 9);

        // ---- 1. origin invariance: same LOGICAL chunk from two different floating origins
        // Use a chunk that actually grows trees, found by a quick scan near the origin.
        int ti = 0, tj = 0;
        for (int r = 0; r < 200 && ti == 0 && tj == 0; r++)
            for (int k = 0; k < 16; k++)
            {
                float ang = k * Mathf.Tau / 16f;
                int ci = Mathf.RoundToInt(Mathf.Cos(ang) * r), cj = Mathf.RoundToInt(Mathf.Sin(ang) * r);
                _hits.Clear(); SpawnRegistry.Fill(ci, cj, _hits);
                if (_hits.Count >= 4) { ti = ci; tj = cj; break; }
            }
        WorldOrigin.Set(0, 0);
        var a = new List<SpawnRegistry.Hit>(); SpawnRegistry.Fill(ti, tj, a);
        var aWorld = a.Select(h => $"{h.Id}@{h.X:F1},{h.Z:F1}").ToList();
        aWorld.Sort();
        WorldOrigin.Set(4200, -4200);   // one rebase step east, one south
        var b = new List<SpawnRegistry.Hit>(); SpawnRegistry.Fill(ti - 100, tj + 100, b);
        var bWorld = b.Select(h => $"{h.Id}@{h.X + 4200f:F1},{h.Z - 4200f:F1}").ToList();
        bWorld.Sort();
        bool same = aWorld.Count == bWorld.Count && aWorld.SequenceEqual(bWorld);
        int moved = 0; float worst = 0f;
        if (aWorld.Count == bWorld.Count)
            for (int i = 0; i < aWorld.Count; i++)
            {
                var pa = aWorld[i].Split('@'); var pb = bWorld[i].Split('@');
                var va = pa[1].Split(','); var vb = pb[1].Split(',');
                float d = new Vector2(float.Parse(va[0]) - float.Parse(vb[0]), float.Parse(va[1]) - float.Parse(vb[1])).Length();
                if (d > 0.01f) moved++;
                worst = Mathf.Max(worst, d);
            }
        GD.Print($"OWSAPPLE origin counts a={aWorld.Count} b={bWorld.Count}");
        if (aWorld.Count != bWorld.Count)
        {
            GD.Print($"OWSAPPLE originA {string.Join(" | ", aWorld)}");
            GD.Print($"OWSAPPLE originB {string.Join(" | ", bWorld)}");
        }
        GD.Print($"OWSAPPLE origin chunk=({ti},{tj}) identical={moved == 0 && aWorld.Count == bWorld.Count} " +
                 $"n={aWorld.Count} moved={moved} worst={worst:F3}m first={(aWorld.Count > 0 ? aWorld[0] : "none")}");
        WorldOrigin.Reset();

        // ---- 2. density over a wide window, so orchard clustering is a measured fact
        var biomeCounts = new Dictionary<Biome, int>();
        var all = new List<SpawnRegistry.Hit>();
        int chunks = 0;
        for (int cj = -40; cj <= 40; cj += 2)
            for (int ci = -40; ci <= 40; ci += 2)
            {
                _hits.Clear(); SpawnRegistry.Fill(ci, cj, _hits);
                if (_hits.Count == 0) continue;
                chunks++;
                foreach (var h in _hits)
                {
                    all.Add(h);
                    var bi = BiomeGenerator.BiomeAt(h.X, h.Z, h.Ground, 0.2f);
                    biomeCounts[bi] = biomeCounts.GetValueOrDefault(bi) + 1;
                }
            }
        var perChunk = all.GroupBy(h => (int)(h.Z / 42f) * 1000 + (int)(h.X / 42f)).ToList();
        int clustered = 0, singles = 0;
        foreach (var g in perChunk) { if (g.Count() >= 3) clustered++; else singles++; }
        var nn = new List<float>();
        foreach (var h in all)
        {
            float best = 1e9f;
            foreach (var o in all) if (o.Id != h.Id) best = Mathf.Min(best, new Vector2(o.X - h.X, o.Z - h.Z).Length());
            if (best < 1e8f) nn.Add(best);
        }
        nn.Sort();
        var biomes = string.Join(" ", biomeCounts.OrderByDescending(k => k.Value).Select(k => $"{k.Key}={k.Value}"));
        GD.Print($"OWSAPPLE window chunksWithSpawns={chunks} spawns={all.Count} perChunk={all.Count / 81.0:F1} " +
                 $"clusteredChunks={clustered} singleChunks={singles} " +
                 $"nnMin={nn[0]:F1} nnMedian={nn[nn.Count / 2]:F1} " +
                 $"hMin={all.Min(h => h.Ground):F1} hMax={all.Max(h => h.Ground):F1}");
        GD.Print($"OWSAPPLE biomes {biomes}");
        all.Clear();
        if (System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--owsapplefast") >= 0) { GD.Print("OWSAPPLEDONE"); GetTree().Quit(); return; }

        // ---- 3. live world: densest orchard near spawn, then shots
        Game.SetState(GameState.Game);
        var p = Game.PlayerNode; p.SetProcess(false); Game.World.Vegetation.SwayEnabled = false;
        await Settle();
        int pci = Mathf.FloorToInt(p.Position.X / 42f), pcj = Mathf.FloorToInt(p.Position.Z / 42f);
        int bestN = 0, bestI = pci, bestJ = pcj;
        for (int r = 1; r <= 24; r++)
            for (int k = 0; k < 32; k++)
            {
                float ang = k * Mathf.Tau / 32f;
                int ci = pci + Mathf.RoundToInt(Mathf.Cos(ang) * r), cj = pcj + Mathf.RoundToInt(Mathf.Sin(ang) * r);
                _hits.Clear(); SpawnRegistry.Fill(ci, cj, _hits);
                if (_hits.Count > bestN) { bestN = _hits.Count; bestI = ci; bestJ = cj; }
                if (bestN >= SpawnRegistry.AppleTree.ClusterMax) break;
            }
        _hits.Clear(); SpawnRegistry.Fill(bestI, bestJ, _hits);
        var anchor = _hits.Count > 0 ? _hits[0] : default;
        float ax = anchor.X, az = anchor.Z, ah = TerrainNoise.HeightAtFar(ax, az);
        GD.Print($"OWSAPPLE orchard chunk=({bestI},{bestJ}) trees={_hits.Count} at=({ax:F0},{az:F0}) h={ah:F1} " +
                 $"biome={BiomeGenerator.BiomeAt(ax, az, ah, 0.2f)}");
        var ids = string.Join(",", _hits.Select(h => h.Id));
        GD.Print($"OWSAPPLE orchardIds {ids}");

        p.Position = new Vector3(ax, ah + WorldSettings.EyeHeight, az);
        await Settle();
        Streamer.RegistrySpawns(_spawns);
        GD.Print($"OWSAPPLE streamed spawns={_spawns.Count} onFirstTile=" +
                 _spawns.Count(s => Mathf.Abs(s.wx - ax) < 21f && Mathf.Abs(s.wz - az) < 21f));

        // close: stand 4 m off the anchor tree and look at the fruit
        p.Position = new Vector3(ax + 4.2f, ah + WorldSettings.EyeHeight, az + 3.1f);
        p.Pitch = -0.16f; p.Cam.Rotation = new Vector3(p.Pitch, p.Yaw, 0);
        p.Cam.LookAt(new Vector3(ax, ah + 2.0f, az));
        for (int i = 0; i < 10; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Shot("apple-close");

        // wide: 18 m up, looking down over the orchard so the clustering reads
        p.Position = new Vector3(ax + 22f, ah + 19f, az + 26f);
        p.Cam.LookAt(new Vector3(ax, ah + 1f, az));
        for (int i = 0; i < 10; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Shot("apple-orchard");

        // ---- 4. unload and reload: leave, come back, ids and places must match
        var before = Sig(_spawns);
        var beforeList = _spawns.Select(x => (x.id, x.wx, x.wz)).ToList();
        int beforeN = _spawns.Count;
        p.Position = new Vector3(ax + 7000f, TerrainNoise.HeightAtFar(ax + 7000f, az) + WorldSettings.EyeHeight, az);
        await Settle();
        Streamer.RegistrySpawns(_spawns);
        int awayN = _spawns.Count;
        p.Position = new Vector3(ax, TerrainNoise.HeightAtFar(ax, az) + WorldSettings.EyeHeight, az);
        await Settle();
        Streamer.RegistrySpawns(_spawns);
        var after = Sig(_spawns);
        var idsSame = beforeList.Select(x => x.id).SequenceEqual(_spawns.Select(x => x.id));
        int movers = 0;
        float maxMove = 0f;
        if (idsSame)
            for (int i = 0; i < beforeList.Count; i++)
                maxMove = Mathf.Max(maxMove, new Vector2(beforeList[i].wx - _spawns[i].wx, beforeList[i].wz - _spawns[i].wz).Length());
        if (idsSame)
            for (int i = 0; i < beforeList.Count; i++)
            {
                float d = new Vector2(beforeList[i].wx - _spawns[i].wx, beforeList[i].wz - _spawns[i].wz).Length();
                if (d > 0.5f) movers++;
            }
        GD.Print($"OWSAPPLE reload movers={movers}");
        GD.Print($"OWSAPPLE dupes before={beforeList.Count - beforeList.Select(x => x.id).Distinct().Count()} " +
                 $"after={_spawns.Count - _spawns.Select(x => x.id).Distinct().Count()}");
        GD.Print($"OWSAPPLE reload before={beforeN} away={awayN} after={_spawns.Count} idsSame={idsSame} " +
                 $"maxMove={maxMove:F2}m origin=({WorldOrigin.X:F0},{WorldOrigin.Z:F0}) " +
                 $"hash={System.Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(after))).Substring(0, 16)}");
        GD.Print("OWSAPPLEDONE");
        GetTree().Quit();
    }
}
