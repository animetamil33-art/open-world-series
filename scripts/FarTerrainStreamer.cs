using Godot;
using System.Collections.Generic;

namespace OpenWorldSeries;

/// <summary>
/// Streams the far terrain outside the original square as fixed 42x42-unit
/// chunks on the center mesh's 3-unit lattice (42 = 14 cells, and 210
/// is a multiple of 42, so tile edges align exactly). Only chunks
/// near the player stay resident: live far geometry and draw calls stay
/// bounded no matter how far the player travels, replacing the stage-1
/// monolithic ring. Chunks are pure functions of TerrainNoise.HeightAtFar,
/// so a rebuilt chunk is identical every time and chunk borders share
/// lattice vertices (and analytic normals) with their neighbours exactly.
/// </summary>
public partial class FarTerrainStreamer : Node3D
{
    private const float Chunk = 42f;
    private const float LoadRadius = 150f;   // minimum detailed coverage; shell extends the distant view
    private const int BuildPerFrame = 2;     // limits builds per frame, not a hitch-time guarantee

    private readonly Dictionary<Vector2I, MeshInstance3D> _live = new();
    private readonly List<Vector2I> _pending = new();
    private Node3D _player;
    private VegetationGenerator _vegetation;
    private DistantTerrainShell _shell;
    private Vector2I _planTile;
    private bool _transaction;
    public int CoverageCommits { get; private set; }
    public bool CoverageBuilding => _transaction;
    public bool ProbeHoldCommit;
    public bool ProbeReadyToCommit => _shellEnabled && _shell != null && _transaction && _pending.Count == 0 && _shell.ReplacementReady && _shell.ReadyCenter == _planTile;
    private readonly System.Collections.Generic.Dictionary<Vector2I, MeshInstance3D> _water = new();
    // b96: the water sheet out past the 4-tile block, one mesh, rebuilt when the plan tile changes
    private MeshInstance3D _waterFar;
    private Vector2I _waterFarTile = new(int.MinValue, int.MinValue);
    public long FarWaterBuildMs { get; private set; }      // worst single frame the sheet cost, ms
    public long FarWaterTotalMs { get; private set; }
    public int FarWaterFrames { get; private set; }
    private System.Collections.Generic.IEnumerator<int> _farWaterJob;
    private Vector2I _farWaterJobTile = new(int.MinValue, int.MinValue);
    private Vector2I _farWaterWanted = new(int.MinValue, int.MinValue);
    public long FarWaterTris { get; private set; }
    public bool FarWaterPresent => _waterFar != null && GodotObject.IsInstanceValid(_waterFar);
    public bool FarWaterBusy => _farWaterJob != null;
    public void SetFarWaterVisible(bool v) { if (_waterFar != null && GodotObject.IsInstanceValid(_waterFar)) _waterFar.Visible = v; }
    private readonly bool _shellEnabled = System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--owsnoshell") < 0;
    public DistantTerrainShell Shell => _shell;
    private readonly Dictionary<Vector2I, List<ResourceGenerator>> _trees = new();
    private readonly Dictionary<int, (int hp, long felled)> _treeState = new();
    private readonly List<SpawnRegistry.Hit> _spawnHits = new();
    /// <summary>b75: ids of flowers and mushrooms already collected. Keyed by the stable plant id,
    /// so a picked plant stays picked after its chunk unloads, after a save and after a reload.</summary>
    private readonly HashSet<int> _pickedPlants = new();
    /// <summary>Probe support: every registry asset currently streamed, in LOGICAL world coordinates.</summary>
    /// <summary>b118: frees plain forest trunks that sit inside a village entrance band.
    /// Apple trees (Registry spawns), rocks, grass and structures are left alone.</summary>
    public int ClearTrunksNearEntrances(System.Func<Vector2,bool> near)
    {
        int removed = 0;
        foreach (var list in _trees.Values)
            for (int n = list.Count - 1; n >= 0; n--)
            {
                var tr = list[n];
                if (tr == null || !GodotObject.IsInstanceValid(tr)) { list.RemoveAt(n); continue; }
                if (tr.Registry) continue;
                var at = new Vector2(tr.X, tr.Z);
                if (!near(at)) continue;
                list.RemoveAt(n);
                _vegetation?.Trees.Remove(tr);
                int model = (int)(StructureField.Hash((ulong)(uint)WorldSeedManager.Current, tr.Id, 101) % 12UL);
                GD.Print($"OWSENTRANCETRUNK cleared id={tr.Id} model={StructureField.TrailTreeName(model)} at=({tr.X:F2},{tr.Z:F2}) band={StructureField.DistanceToEntrance(at):F2}m");
                tr.QueueFree();
                removed++;
            }
        return removed;
    }

    public List<(int id, string model, Vector2 at)> TrunkList()
    {
        var list = new List<(int, string, Vector2)>();
        foreach (var l in _trees.Values) foreach (var tr in l)
        {
            if (tr == null || !GodotObject.IsInstanceValid(tr) || tr.Registry) continue;
            int m = (int)(StructureField.Hash((ulong)(uint)WorldSeedManager.Current, tr.Id, 101) % 12UL);
            list.Add((tr.Id, StructureField.TrailTreeName(m), new Vector2(tr.X, tr.Z)));
        }
        return list;
    }

    public void ReportTrunksNear(System.Func<Vector2,float> dist, float radius)
    {
        foreach (var list in _trees.Values) foreach (var tr in list)
        {
            if (tr == null || !GodotObject.IsInstanceValid(tr) || tr.Registry) continue;
            float d = dist(new Vector2(tr.X, tr.Z));
            int model = (int)(StructureField.Hash((ulong)(uint)WorldSeedManager.Current, tr.Id, 101) % 12UL);
            if (d <= radius) GD.Print($"OWSTRUNKREPORT id={tr.Id} model={StructureField.TrailTreeName(model)} d={d:F2} at=({tr.X:F2},{tr.Z:F2})");
        }
    }

    public int TrunksNear(System.Func<Vector2,bool> near)
    {
        int n = 0;
        foreach (var list in _trees.Values) foreach (var tr in list)
            if (tr != null && GodotObject.IsInstanceValid(tr) && !tr.Registry && near(new Vector2(tr.X, tr.Z))) n++;
        return n;
    }

    public void RegistrySpawns(List<(int id, float wx, float wz)> into)
    {
        into.Clear();
        foreach (var kv in _trees)
            foreach (var tr in kv.Value)
                if (tr.Registry && GodotObject.IsInstanceValid(tr))
                    into.Add((tr.Id, tr.X + (float)WorldOrigin.X, tr.Z + (float)WorldOrigin.Z));
        into.Sort((a, b) => a.id.CompareTo(b.id));
    }
    /// <summary>Probe/report counter: registered assets built for the current coverage.</summary>
    public int SpawnedCount {get{int n=0;foreach(var list in _trees.Values)foreach(var tr in list)if(tr.Id>=SpawnRegistry.IdBase)n++;return n;}}
    /// <summary>Probe support: every registry plant currently streamed, in LOCAL and LOGICAL metres.</summary>
    public void RegistryPlants(List<(int kind, float lx, float lz, float wx, float wz)> into)
    {
        into.Clear();
        float ox = (float)WorldOrigin.X, oz = (float)WorldOrigin.Z;
        foreach (var kv in _live)
        {
            if (!GodotObject.IsInstanceValid(kv.Value)) continue;
            foreach (var c in kv.Value.GetChildren())
                if (c is Node3D n && n.HasMeta("plant"))
                    into.Add(((int)n.GetMeta("plant"), n.Position.X, n.Position.Z, n.Position.X + ox, n.Position.Z + oz));
        }
    }
    /// <summary>Probe support: id and visibility of every streamed plant, in LOGICAL metres.</summary>
    public void RegistryPlantState(List<(int kind, int id, bool visible, float wx, float wz)> into)
    {
        into.Clear();
        float ox = (float)WorldOrigin.X, oz = (float)WorldOrigin.Z;
        foreach (var kv in _live)
        {
            if (!GodotObject.IsInstanceValid(kv.Value)) continue;
            foreach (var c in kv.Value.GetChildren())
                if (c is Node3D n && n.HasMeta("plantId"))
                    into.Add(((int)n.GetMeta("plant"), (int)n.GetMeta("plantId"), n.Visible, n.Position.X + ox, n.Position.Z + oz));
        }
    }

    /// <summary>b75: collect a plant. Returns false when it was already taken.</summary>
    public bool HarvestPlant(Node3D plant)
    {
        if (plant == null || !GodotObject.IsInstanceValid(plant) || !plant.HasMeta("plantId")) return false;
        int id = (int)plant.GetMeta("plantId");
        if (!_pickedPlants.Add(id)) return false;
        plant.Visible = false;
        return true;
    }

    /// <summary>b75: the plant the player is pointing at. Plants carry no collision, so this is a
    /// ray against the plant centre rather than a physics query; it returns the nearest one whose
    /// middle is within <paramref name="aimRadius"/> of the centre ray.</summary>
    public Node3D NearestPlant(Camera3D cam, float reach, float aimRadius = 0.42f)
    {
        if (cam == null) return null;
        var origin = cam.GlobalPosition;
        var dir = -cam.GlobalBasis.Z.Normalized();
        Node3D best = null; float bestAlong = float.MaxValue;
        foreach (var kv in _live)
        {
            if (!GodotObject.IsInstanceValid(kv.Value)) continue;
            foreach (var c in kv.Value.GetChildren())
            {
                if (c is not Node3D n || !n.HasMeta("plantId") || !n.Visible) continue;
                var centre = n.GlobalPosition + Vector3.Up * 0.22f;
                var to = centre - origin;
                float along = to.Dot(dir);
                if (along <= 0.1f || along > reach || along >= bestAlong) continue;
                float perp = (to - dir * along).Length();
                if (perp > aimRadius) continue;
                best = n; bestAlong = along;
            }
        }
        return best;
    }

    public const int FarIdStart = 1000;
    public int ResourceCount {get{int n=0;foreach(var list in _trees.Values)n+=list.Count;return n;}}
    public double MaxTileBuildMs { get; private set; }
    public double MaxBuildBatchMs { get; private set; }
    public int TimedTileBuilds { get; private set; }
    public double TotalTileBuildMs { get; private set; }
    private const double BuildBudgetMs = 2.0; // soft budget, cannot preempt one tile

    public static int ResourceId(int i, int j) => FarIdStart + (i + 780) * 1560 + j + 780;
    public static bool ResourcePosition(int i, int j, out Vector2 p)
    {
        p = new Vector2(i * Chunk + 5f + (float)TerrainNoise.Hash2(i * 3 + 1, j * 7 + 2) * 32f,
            j * Chunk + 5f + (float)TerrainNoise.Hash2(i * 11 + 4, j * 5 + 9) * 32f);
        float h = TerrainNoise.HeightAtFar(p.X, p.Y);
        return IsFarTile(i, j) && TerrainNoise.Hash2(i + 731, j + 997) > 0.45 && h > 1.2f && h < 11f;
    }
    private readonly Dictionary<int, (int picked, long regrow)> _appleState = new();
    public void ReadResourceSave(WorldSaveManager.SaveData d)
    {
        _treeState.Clear();
        _appleState.Clear();
        _pickedPlants.Clear();
        if (d.pickedPlants != null)
            foreach (var ps in d.pickedPlants)
                if (int.TryParse(ps, out int pid)) _pickedPlants.Add(pid);
        if (d.applesPicked != null)
            foreach (var kv in d.applesPicked)
                if (int.TryParse(kv.Key, out int aid) && aid >= SpawnRegistry.IdBase && kv.Value > 0)
                    _appleState[aid] = (kv.Value, d.appleRegrowAt != null && d.appleRegrowAt.TryGetValue(kv.Key, out long rt) ? rt : 0);
        foreach (int id in d.chopped) if (id >= FarIdStart)
            _treeState[id] = (0, d.choppedAt.TryGetValue(id.ToString(), out long t) ? t : System.DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        foreach (var kv in d.hurt) if (int.TryParse(kv.Key, out int id) && id >= FarIdStart)
            _treeState[id] = (kv.Value, 0);
        foreach (var list in _trees.Values)foreach(var tr in list) RestoreTree(tr);
    }
    public void WriteResourceSave(WorldSaveManager.SaveData d)
    {
        foreach (var list in _trees.Values)foreach(var tr in list) RememberTree(tr);
        if (_appleState.Count > 0)
        {
            d.applesPicked = new Dictionary<string, int>();
            d.appleRegrowAt = new Dictionary<string, long>();
            foreach (var kv in _appleState)
            {
                d.applesPicked[kv.Key.ToString()] = kv.Value.picked;
                if (kv.Value.regrow > 0) d.appleRegrowAt[kv.Key.ToString()] = kv.Value.regrow;
            }
        }
        if (_pickedPlants.Count > 0)
        {
            d.pickedPlants = new List<string>();
            foreach (int pid in _pickedPlants) d.pickedPlants.Add(pid.ToString());
        }
        foreach (var kv in _treeState)
        {
            if (kv.Value.hp <= 0) {
                if (!d.chopped.Contains(kv.Key)) d.chopped.Add(kv.Key);
                d.choppedAt[kv.Key.ToString()] = kv.Value.felled;
            }
            else if (kv.Value.hp < ResourceGenerator.MaxHp) d.hurt[kv.Key.ToString()] = kv.Value.hp;
        }
    }
    private void RememberApple(ResourceGenerator tr)
    {
        if (!tr.Registry) return;
        if (tr.PickedApples <= 0) _appleState.Remove(tr.Id);
        else _appleState[tr.Id] = (tr.PickedApples, tr.RegrowAtMs);
    }
    private void RememberTree(ResourceGenerator tr)
    {
        RememberApple(tr);
        if (tr.Hp == ResourceGenerator.MaxHp) _treeState.Remove(tr.Id);
        else _treeState[tr.Id] = (tr.Hp, tr.FelledAtMs);
    }
    private void RestoreTree(ResourceGenerator tr)
    {
        if (tr.Registry && _appleState.TryGetValue(tr.Id, out var ap))
        {
            tr.PickedApples = Mathf.Clamp(ap.picked, 0, tr.AppleTotal);
            tr.RegrowAtMs = ap.regrow;
            tr.RefreshApples();
        }
        if (!_treeState.TryGetValue(tr.Id, out var s))
        {
            tr.Hp = ResourceGenerator.MaxHp; tr.FelledAtMs = 0; tr.Visible = true;
            tr.SolidTrunk.CollisionLayer = (tr.GetParent() as Node3D)?.Visible == false ? 0u : 1u;
            return;
        }
        tr.Hp = s.hp; tr.FelledAtMs = s.felled; tr.Visible = tr.ImportedVisual || s.hp > 0;
        tr.SolidTrunk.CollisionLayer = s.hp > 0 && (tr.GetParent() as Node3D)?.Visible != false ? 1u : 0u;
    }
    private readonly HashSet<Vector2I> _needed = new();
    private readonly List<Vector2I> _drop = new();
    private Vector2 _coverageCenter;
    private bool _hasCoverage;
    private const float ReplanDistance = 6f;
    // The additional margin covers travel before replanning. This is a
    // geometry coverage guarantee, not a claim about visible fog distance.
    private const float PlannedRadius = LoadRadius + ReplanDistance;
    public int PlanCount { get; private set; }
    public int BuiltCount { get; private set; }
    public int DroppedCount { get; private set; }

    public int LiveCount => _live.Count;
    /// <summary>Probe support: true when every needed chunk has been built.</summary>
    public bool Settled => _pending.Count == 0 && !_transaction && (!_shellEnabled ||
        (_player != null && _shell != null && _shell.Center == new Vector2I(
            Mathf.FloorToInt(_player.GlobalPosition.X / Chunk), Mathf.FloorToInt(_player.GlobalPosition.Z / Chunk))));

    /// <summary>Far tiles exclude the original square; numerical safety boundary is +/-32760.</summary>
    public static bool IsFarTile(int i, int j)
    {
        int tl=WorldSeedManager.GeneratorVersion>=7?100000000:WorldSeedManager.GeneratorVersion>=6?2850:780;
        if (i < -tl || i > tl-1 || j < -tl || j > tl-1) return false; // numerical safety region +/-32760
        // The preserved 420 m square keeps its LOGICAL place, so once the origin moves its local
        // chunk range moves with it (generator 7). Generators 1-6 keep the square at local 0.
        int ci = WorldSeedManager.GeneratorVersion>=7 ? WorldOrigin.ChunkI : 0;
        int cj = WorldSeedManager.GeneratorVersion>=7 ? WorldOrigin.ChunkJ : 0;
        bool center = i >= -5-ci && i <= 4-ci && j >= -5-cj && j <= 4-cj;
        return !center;
    }

    /// <summary>Origin moved by a whole number of chunks: every built tile was generated for the old
    /// origin, so drop the lot. Tree state is keyed by the stable tree id and survives.</summary>
    public void Rebase()
    {
        foreach (var kv in _live) if (GodotObject.IsInstanceValid(kv.Value)) kv.Value.QueueFree();
        _live.Clear();
        foreach (var list in _trees.Values) foreach (var tr in list)
        {
            // Save live gen-10 resource changes before discarding the old local scene.
            if (tr.ImportedVisual && GodotObject.IsInstanceValid(tr)) RememberTree(tr);
            _vegetation?.Trees.Remove(tr);
            if (GodotObject.IsInstanceValid(tr)) tr.QueueFree();
        }
        _trees.Clear();
        _pending.Clear(); _needed.Clear(); _drop.Clear();
        _transaction = false; _hasCoverage = false;
        _planTile = new Vector2I(int.MinValue / 2, int.MinValue / 2);
        if (_shell != null) { _shell.QueueFree(); _shell = null; }
    }

    /// <summary>One fruit comes back per tree when its timer is up, in pick order.</summary>
    private void TickApples(long now)
    {
        foreach (var list in _trees.Values)
            foreach (var tr in list)
            {
                if (tr.PickedApples <= 0 || tr.RegrowAtMs <= 0 || now < tr.RegrowAtMs) continue;
                tr.PickedApples--;
                tr.RegrowAtMs = tr.PickedApples > 0 ? now + (long)(SpawnRegistry.AppleTree.RegrowSeconds * 1000f) : 0;
                tr.RefreshApples();
                RememberApple(tr);
            }
    }

    /// <summary>Harvest one apple. Returns false when the tree has no fruit left.</summary>
    public bool PickApple(ResourceGenerator tr)
    {
        if (tr == null || !tr.Registry || tr.ApplesLeft <= 0) return false;
        tr.PickedApples++;
        tr.RefreshApples();
        if (tr.RegrowAtMs <= 0) tr.RegrowAtMs = (long)Time.GetTicksMsec() + (long)(SpawnRegistry.AppleTree.RegrowSeconds * 1000f);
        RememberApple(tr);
        return true;
    }

    private void TickFarWater()
    {
        if (_farWaterJob == null && _farWaterWanted != _waterFarTile && _farWaterWanted.X != int.MinValue)
        {
            _farWaterJobTile = _farWaterWanted;
            FarWaterTotalMs = 0; FarWaterFrames = 0; FarWaterBuildMs = 0;
            _farWaterJob = WaterSurface.BuildFarRingSteps(_farWaterJobTile.X, _farWaterJobTile.Y, mi =>
            {
                if (_farWaterJobTile != _farWaterWanted && _farWaterWanted.X != int.MinValue) { mi?.QueueFree(); return; }
                if (_waterFar != null && GodotObject.IsInstanceValid(_waterFar)) _waterFar.QueueFree();
                _waterFar = mi;
                _waterFarTile = _farWaterJobTile;
                FarWaterTris = 0;
                if (mi?.Mesh is ArrayMesh am2)
                    for (int si = 0; si < am2.GetSurfaceCount(); si++) FarWaterTris += am2.SurfaceGetArrayLen(si) / 3;
                if (mi != null) AddChild(mi);
            }).GetEnumerator();
        }
        if (_farWaterJob == null) return;
        ulong t0 = Time.GetTicksUsec();
        bool more = _farWaterJob.MoveNext();
        long ms = (long)((Time.GetTicksUsec() - t0) / 1000);
        FarWaterFrames++; FarWaterTotalMs += ms;
        if (ms > FarWaterBuildMs) FarWaterBuildMs = ms;
        if (!more) { _farWaterJob.Dispose(); _farWaterJob = null; }
    }

    public override void _Process(double delta)
    {
        TickFarWater();
        if (_player == null || !GodotObject.IsInstanceValid(_player))
        {
            _player = GetTree().Root.FindChild("Player", true, false) as Node3D;
            if (_player == null) return;
        }
        TickApples((long)Time.GetTicksMsec());
        _vegetation ??= GetTree().Root.FindChild("Vegetation", true, false) as VegetationGenerator;
        var p = _player.GlobalPosition;

        if (_shellEnabled && _shell == null) { _shell = new DistantTerrainShell { ExternalCommit = true }; GetParent().AddChild(_shell); }
        var current = new Vector2(p.X, p.Z);
        bool moved = !_hasCoverage || (_shellEnabled
            ? new Vector2I(Mathf.FloorToInt(current.X / Chunk), Mathf.FloorToInt(current.Y / Chunk)) != _planTile
            : current.DistanceSquaredTo(_coverageCenter) >= ReplanDistance * ReplanDistance);
        if (!_transaction && moved) Replan(current);

        int built = 0;
        ulong batchStart = Time.GetTicksUsec();
        while (built < BuildPerFrame && _pending.Count > 0)
        {
            ulong tileStart = Time.GetTicksUsec();
            var k = _pending[0];
            _pending.RemoveAt(0);
            var mi = new MeshInstance3D { Name = $"Far_{k.X}_{k.Y}", Mesh = TerrainGenerator.BuildChunk(k.X, k.Y) };
            mi.SetMeta("heightfield", true);
            mi.Visible = !_shellEnabled;
            if (WorldSeedManager.GeneratorVersion >= 10)
            {
                var wet = WaterSurface.BuildChunk(k.X, k.Y);
                if (wet != null) { AddChild(wet); _water[k] = wet; }
            }
            AddChild(mi);
            _live[k] = mi;
            if(_vegetation!=null)
            {
                var list=new List<ResourceGenerator>();
                for(int slot=0;slot<(WorldSeedManager.GeneratorVersion>=2?9:1);slot++)
                {
                    Vector2 rp;bool exists=WorldSeedManager.GeneratorVersion>=2?NewWorldTerrain.TreePosition(k.X,k.Y,slot,out rp):ResourcePosition(k.X,k.Y,out rp);
                    if(!exists)continue;
                    int id=WorldSeedManager.GeneratorVersion>=2?NewWorldTerrain.TreeId(k.X,k.Y,slot):ResourceId(k.X,k.Y);
                    // b118: no new trunk inside the trunk-free band along a village entrance link.
                    if(!StructureField.TrunkAllowed(rp))continue;
                    var tr=_vegetation.CreateFarTree(id,rp.X,rp.Y);RestoreTree(tr);mi.AddChild(tr);list.Add(tr);
                    // b73: a streamed tree is a real tree. It keeps its trunk collision and joins the
                    // near tree list, so it can be aimed at, chopped, saved and regrown anywhere in the
                    // streamed world - the same treatment apple trees got in b71.
                    tr.SolidTrunk.CollisionLayer=tr.ImportedVisual ? (tr.Hp>0 && mi.Visible ? 1u : 0u) : 1u;if(!_vegetation.Trees.Contains(tr))_vegetation.Trees.Add(tr);
                }
                if(WorldSeedManager.GeneratorVersion>=9)
                {
                    // Data-driven spawn registry (generator 9+): pure hash of the logical chunk, so
                    // the same orchard grows back at the same place after any rebase or reload.
                    _spawnHits.Clear();
                    SpawnRegistry.Fill(k.X,k.Y,_spawnHits);
                    foreach(var sh in _spawnHits)
                    {
                        if (sh.Def.Kind != SpawnKind.AppleTree)
                        {
                            // b74: flowers, mushrooms and bushes are decoration. They are children of
                            // the terrain chunk, so they stream in and out with it and cost no state.
                            var plant=_vegetation.CreatePlant(sh.Def.Kind,sh.Id,sh.X,sh.Z,sh.Scale,sh.Yaw);
                            plant.SetMeta("plantId", sh.Id);
                            if (_pickedPlants.Contains(sh.Id)) plant.Visible = false;
                            mi.AddChild(plant);
                            continue;
                        }
                        var tr=_vegetation.CreateAppleTree(sh.Id,sh.X,sh.Z,sh.Scale,sh.Yaw,
                            sh.Def.CollisionRadius,sh.Def.CollisionHeight);
                        RestoreTree(tr);mi.AddChild(tr);list.Add(tr);
                        // Registry assets stay interactive: they keep their collision and stay in the
                        // near tree list, so they can be aimed at and harvested far from the origin.
                        tr.SolidTrunk.CollisionLayer=tr.ImportedVisual ? (tr.Hp>0 && mi.Visible ? 1u : 0u) : 1u;if(!_vegetation.Trees.Contains(tr))_vegetation.Trees.Add(tr);
                    }
                    _spawnHits.Clear();
                }
                if(list.Count>0)_trees[k]=list;
            }
            built++;
            BuiltCount++;
            double tileMs = (Time.GetTicksUsec() - tileStart) / 1000.0;
            TimedTileBuilds++; TotalTileBuildMs += tileMs;
            MaxTileBuildMs = System.Math.Max(MaxTileBuildMs, tileMs);
            if ((Time.GetTicksUsec() - batchStart) / 1000.0 >= BuildBudgetMs) break;
        }
        if (ProbeReadyToCommit && !ProbeHoldCommit)
        {
            // All scene changes occur in this update, before the next render.
            _shell.CommitReady();
            _drop.Clear();
            foreach (var kv in _live)
            {
                if (!_needed.Contains(kv.Key)) _drop.Add(kv.Key);
                else {
                    kv.Value.Visible = true;
                    if (_trees.TryGetValue(kv.Key, out var list)) foreach(var tr in list) {
                        tr.SolidTrunk.CollisionLayer = tr.Hp > 0 ? 1u : 0u;
                        if (!_vegetation.Trees.Contains(tr)) _vegetation.Trees.Add(tr);
                    }
                }
            }
            foreach (var k in _drop) DropTile(k);
            _transaction = false; CoverageCommits++;
        }
        if (built > 0) MaxBuildBatchMs = System.Math.Max(MaxBuildBatchMs, (Time.GetTicksUsec() - batchStart) / 1000.0);
    }

    private void Replan(Vector2 p)
    {
        _coverageCenter = p;
        _hasCoverage = true;
        PlanCount++;
        _needed.Clear();
        int ci = Mathf.FloorToInt(p.X / Chunk), cj = Mathf.FloorToInt(p.Y / Chunk);
        _planTile = new Vector2I(ci, cj);
        int r = _shellEnabled ? 4 : Mathf.CeilToInt(PlannedRadius / Chunk) + 1;
        for (int j = cj - r; j <= cj + r; j++)
        for (int i = ci - r; i <= ci + r; i++)
        {
            if (!IsFarTile(i, j)) continue;
            float dx = p.X - Mathf.Clamp(p.X, i * Chunk, (i + 1) * Chunk);
            float dz = p.Y - Mathf.Clamp(p.Y, j * Chunk, (j + 1) * Chunk);
            if (_shellEnabled || dx * dx + dz * dz <= PlannedRadius * PlannedRadius) _needed.Add(new Vector2I(i, j));
        }
        if (_shellEnabled)
        {
            _transaction = true;
            _shell.Ensure(_planTile);
            // b96: water out to 8 tiles. The far shell's ground is untouched; this only adds the sheet,
            // and the sheet is built a band of rows at a time in TickFarWater so no frame pays for it whole.
            _farWaterWanted = _planTile;
        }
        else
        {
            _drop.Clear();
            foreach (var kv in _live) if (!_needed.Contains(kv.Key)) _drop.Add(kv.Key);
            foreach (var k in _drop) DropTile(k);
        }
        _pending.Clear();
        foreach (var k in _needed)
            if (!_live.ContainsKey(k)) _pending.Add(k);
        // Deterministic distance ordering once per plan, not every frame.
        _pending.Sort((a, b) => {
            int d = Dist2(a, new Vector3(p.X, 0, p.Y)).CompareTo(Dist2(b, new Vector3(p.X, 0, p.Y)));
            return d != 0 ? d : a.X != b.X ? a.X.CompareTo(b.X) : a.Y.CompareTo(b.Y);
        });
    }

    private void DropTile(Vector2I k)
    {
        if(_trees.Remove(k,out var list))foreach(var tr in list){RememberTree(tr);_vegetation.Trees.Remove(tr);tr.SolidTrunk.CollisionLayer=0;}
        _live[k].Visible=false;
        _live[k].QueueFree(); _live.Remove(k); DroppedCount++;
        if (_water.Remove(k, out var wetNode)) wetNode.QueueFree();
    }
    public bool CommittedTilesMatchShell()
    {
        if (!_shellEnabled || _shell == null || CoverageBuilding) return false;
        var c = _shell.Center;
        foreach (var kv in _live)
            if (!kv.Value.Visible || kv.Key.X < c.X - 4 || kv.Key.X > c.X + 4 || kv.Key.Y < c.Y - 4 || kv.Key.Y > c.Y + 4) return false;
        for (int j = c.Y-4; j <= c.Y+4; j++)
        for (int i = c.X-4; i <= c.X+4; i++)
            if (IsFarTile(i,j) && !_live.ContainsKey(new Vector2I(i,j))) return false;
        return true;
    }

    public bool HasCompleteCoverage(Vector2 p)
    {
        int ci = Mathf.FloorToInt(p.X / Chunk), cj = Mathf.FloorToInt(p.Y / Chunk);
        int r = Mathf.CeilToInt(LoadRadius / Chunk) + 1;
        for (int j = cj - r; j <= cj + r; j++)
        for (int i = ci - r; i <= ci + r; i++)
        {
            if (!IsFarTile(i, j)) continue;
            float dx = p.X - Mathf.Clamp(p.X, i * Chunk, (i + 1) * Chunk);
            float dz = p.Y - Mathf.Clamp(p.Y, j * Chunk, (j + 1) * Chunk);
            if (dx * dx + dz * dz <= LoadRadius * LoadRadius && !_live.ContainsKey(new Vector2I(i, j))) return false;
        }
        return true;
    }

    public bool OnlyNearby(Vector2 p)
    {
        foreach (var k in _live.Keys)
        {
            float dx = p.X - Mathf.Clamp(p.X, k.X * Chunk, (k.X + 1) * Chunk);
            float dz = p.Y - Mathf.Clamp(p.Y, k.Y * Chunk, (k.Y + 1) * Chunk);
            if (!_shellEnabled && dx * dx + dz * dz > (PlannedRadius + ReplanDistance) * (PlannedRadius + ReplanDistance) + 0.01f) return false;
        }
        return GetChildCount() == _live.Count;
    }

    private static float Dist2(Vector2I k, Vector3 p)
    {
        float cx = k.X * Chunk + Chunk * 0.5f, cz = k.Y * Chunk + Chunk * 0.5f;
        float dx = cx - p.X, dz = cz - p.Z;
        return dx * dx + dz * dz;
    }
}
