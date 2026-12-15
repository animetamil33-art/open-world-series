using System.Collections.Generic;
using Godot;

namespace OpenWorldSeries;

/// <summary>
/// Places the 170 deterministic tree slots exactly like the JS version
/// (same hash calls, same skip rule), plus decorative bushes, rocks and logs.
/// Tree chopping/resource logic lives in ResourceGenerator + GameRules.
/// Trees are built as two merged meshes each (static trunk, swaying canopy)
/// with vertex colors, so a whole tree costs only two draw calls.
/// </summary>
public partial class VegetationGenerator : Node3D
{
    public readonly List<ResourceGenerator> Trees = new();
    private readonly List<(Node3D canopy, double phase, Vector3 pos)> _sway = new();
    public bool SwayEnabled = true;
    public float SwayDistance = 45f;   // beyond this, canopy sway updates are skipped (CPU only; visuals unchanged)
    private const int GrassSlots = 1200;

    private StandardMaterial3D _treeMat;
    private Material _grassMat;
    private Material _animeLeafMat;
    private Material _animeBarkMat;

    // Grass wind adapted from the user's Unity AnimatedGrassGPU + Custom/GrassWind
    // shader: GPU vertex sway weighted by tip height, plus a push that bends
    // tufts away from the player eye position. Placement,
    // density, colors and the MultiMesh layout are unchanged.
    private const float GrassWindStrength = 0.15f; // natural wind, quality-scaled independently of interaction
    private const float GrassPushRadius = 1.5f;
    private const float GrassPushStrength = 0.65f; // stronger response for taller tapered blades
    private const string GrassWindShaderCode = @"
shader_type spatial;
render_mode cull_disabled;
uniform vec2 wind_dir = vec2(1.0, 0.3);
uniform float wind_strength = 0.15;
uniform float wind_speed = 1.5;
uniform float wind_scale = 0.3;
uniform vec3 push_pos = vec3(0.0, -999.0, 0.0);
uniform float push_radius = 1.5;
uniform float push_strength = 0.65;
uniform float tuft_height = 1.10;

void vertex() {
    float t = clamp(VERTEX.y / tuft_height, 0.0, 1.0);
    float w = t * t; // bend toward the tip, roots stay planted
    vec3 wp = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
    vec2 d = normalize(wind_dir);
    float time = TIME * wind_speed;
    float g = 0.5
        + 0.25 * sin(dot(wp.xz, d) * wind_scale * 3.0 + time)
        + 0.25 * sin(wp.z * wind_scale * 5.0 - time * 0.7 + wp.x * wind_scale * 2.0);
    float sway = (g - 0.3) * wind_strength * 1.8 * w;
    wp.xz += d * sway;
    wp.y -= abs(sway) * 0.3 * t;
    vec2 away = wp.xz - push_pos.xz;
    float dist = length(away);
    float contact = 1.0 - smoothstep(push_radius * 0.15, push_radius, dist);
    float grounded = 1.0 - smoothstep(2.2, 3.3, abs(wp.y - push_pos.y));
    float f = contact * grounded * push_strength * w;
    wp.xz += normalize(away + vec2(0.0001)) * f;
    wp.y -= f * 0.5;
    VERTEX = (inverse(MODEL_MATRIX) * vec4(wp, 1.0)).xyz;
}

void fragment() {
    ALBEDO = COLOR.rgb * vec3(1.05, 1.12, 0.98); // vertex color x per-instance tint, as before
    ROUGHNESS = 1.0;
}
";
    /// <summary>When set, grass push bends away from this position instead of
    /// the active camera. Evidence probes only; null in normal play.</summary>
    public Vector3? GrassPushOverride;
    public Node3D GrassInteractor; // player eye position, independent of active observer/menu camera
    /// <summary>Probe-only readback of the live grass wind uniforms.</summary>
    public void GetGrassWindParams(out float wind, out Vector3 push)
    {
        wind = -1f; push = Vector3.Zero;
        if (_grassMat is ShaderMaterial gsm)
        {
            wind = gsm.GetShaderParameter("wind_strength").AsSingle();
            push = gsm.GetShaderParameter("push_pos").AsVector3();
        }
    }
    // Phase 7: four quadrant MultiMeshes instead of one island-wide one, so
    // the renderer can frustum-cull grass behind or beside the camera.
    private MultiMesh[] _grassMms;private UnderTreeMeadow _meadow;public UnderTreeMeadow MeadowForProbe=>_meadow;
    private readonly List<Vector3> _grassPos = new(); // evidence probes only; placement math unchanged
    /// <summary>Nearest generated grass tuft position, for evidence probes.</summary>
    public Vector3 NearestGrass(Vector3 p)
    {
        Vector3 best = p; float bestD2 = float.MaxValue;
        foreach (var g in _grassPos)
        {
            float dx = g.X - p.X, dz = g.Z - p.Z;
            float d2 = dx * dx + dz * dz;
            if (d2 < bestD2) { bestD2 = d2; best = g; }
        }
        return best;
    }
    public const int QuadrantCount = 4;

    // Phase 7 tree distance LOD: per-tree hi/lo canopy meshes, swapped by a
    // 4 Hz pass. Visual-only; chopping, placement and saves are untouched.
    private readonly List<(MeshInstance3D canopy, ArrayMesh hi, ArrayMesh lo, Vector3 pos)> _lodTrees = new();
    private readonly List<bool> _treeLow = new();
    private double _lodAccum;
    public const float TreeLodDistance = 90f;
    // Hysteresis around the nominal 90m line: entering low detail requires
    // 92m, returning to high requires 88m. A player hesitating at the
    // boundary no longer flips the canopy mesh every 4 Hz tick.
    public const float TreeLodEnter = 92f;
    public const float TreeLodExit = 88f;
    public int LowLodCount { get; private set; }
    public (int high, int low) CanopyVertexCounts()
    {
        int high=0,low=0;
        foreach(var item in _lodTrees) { high+=item.hi.SurfaceGetArrayLen(0);low+=item.lo.SurfaceGetArrayLen(0); }
        return (high,low);
    }

    /// <summary>Harness: reset every canopy to high detail so LOD counts are
    /// deterministic under hysteresis regardless of camera history.</summary>
    public void ResetTreeLodHigh()
    {
        for (int i = 0; i < _lodTrees.Count; i++)
        {
            var (canopy, hi, lo, pos) = _lodTrees[i];
            if (!GodotObject.IsInstanceValid(canopy)) continue;
            canopy.Mesh = hi; _treeLow[i] = false;
        }
        LowLodCount = 0;
    }

    /// <summary>Harness: is this tree (index into Trees) currently on its low canopy?</summary>
    public bool IsTreeLowLod(int treeIndex) => treeIndex >= 0 && treeIndex < _treeLow.Count && _treeLow[treeIndex];

    private static readonly Color[] LeafColors =
    {
        new Color("2a9c68"), new Color("4dbd6c"), new Color("258e78"),
        new Color("77bc57"), new Color("3cac85"),
    };
    private static readonly Color[] PineColors =
    {
        new Color("2c9e8b"), new Color("258270"), new Color("3aa49b"),
    };
    private static readonly Color TrunkColor = new("ac763f");
    private static readonly Color TrunkDark = new("80502d");

    public override void _Ready()
    {
        if (CityWorld.Active) return;   // his city brings its own trees
        _treeMat = new StandardMaterial3D { VertexColorUseAsAlbedo = true, Roughness = 0.9f, DiffuseMode=BaseMaterial3D.DiffuseModeEnum.Toon };
        _animeBarkMat = new ShaderMaterial{Shader=new Shader{Code=@"
shader_type spatial;
render_mode unshaded;
void fragment(){float sun=0.65+0.35*max(dot(normalize(NORMAL),normalize(vec3(-0.4,0.8,0.5))),0.0);ALBEDO=COLOR.rgb*sun;}
"}};
        _animeLeafMat = new ShaderMaterial { Shader = new Shader { Code = @"
shader_type spatial;
render_mode unshaded,cull_disabled;
void vertex(){ float ph=VERTEX.x*2.3+VERTEX.z*1.9+VERTEX.y*1.7; VERTEX.x+=sin(TIME*2.1+ph)*0.022; VERTEX.z+=cos(TIME*1.7+ph*1.3)*0.022; VERTEX.y+=sin(TIME*2.6+ph)*0.012; }
void fragment(){ float l = dot(COLOR.rgb,vec3(0.299,0.587,0.114)); vec3 c = l < 0.50 ? vec3(0.25,0.51,0.33) : (l < 0.68 ? vec3(0.37,0.67,0.37) : vec3(0.56,0.81,0.45)); ALBEDO = c; ROUGHNESS = 1.0; SPECULAR = 0.0; }
" } };
        _grassMat = new ShaderMaterial { Shader = new Shader { Code = GrassWindShaderCode } };

        // --- 170 choppable tree slots: identical placement math to JS v0.4.0 ---
        for (int t = 0; t < (WorldSeedManager.GeneratorVersion>=2?0:WorldSettings.TreeSlots); t++)
        {
            double a = TerrainNoise.Hash2(t, 7) * Mathf.Pi * 2;
            double r = 20 + TerrainNoise.Hash2(t, 13) * (WorldSettings.WorldSize * 0.46f - 20);
            float tx = (float)(System.Math.Cos(a) * r);
            float tz = (float)(System.Math.Sin(a) * r);
            float th = TerrainNoise.HeightAt(tx, tz);
            if (th > 11f) continue; // not on bare rock (JS rule)

            var tree = new ResourceGenerator { Id = t, X = tx, Z = tz, Name = $"Tree_{t}" };
            float h = th;
            tree.Position = new Vector3(tx, h, tz);
            tree.Visual = MakeTreeVisual(tx, tz);
            tree.AddChild(tree.Visual);
            // Solid wood only. Leaves/branches remain passable overhead.
            float trunkH = 2.6f + (float)TerrainNoise.Hash2(tx + 9, tz + 3) * 1.4f;
            tree.SolidTrunk = new StaticBody3D { Name = "SolidTrunk", CollisionLayer = 1, CollisionMask = 0 };
            tree.SolidTrunk.AddChild(new CollisionShape3D {
                Shape = new CylinderShape3D { Radius = 0.30f, Height = trunkH + 0.45f },
                Position = new Vector3(0, (trunkH + 0.45f) / 2f, 0),
            });
            tree.Visual.AddChild(tree.SolidTrunk);
            AddChild(tree);
            Trees.Add(tree);
        }

        if(WorldSeedManager.GeneratorVersion>=2)
        {
            for(int j=-5;j<5;j++)for(int i=-5;i<5;i++)for(int slot=0;slot<9;slot++)
                if(NewWorldTerrain.TreePosition(i,j,slot,out var pos)&&StructureField.TrunkAllowed(pos))AddChild(CreateFarTree(NewWorldTerrain.TreeId(i,j,slot),pos.X,pos.Y));
        }

        // --- decorative bushes: clustered wobbled blobs, organic silhouette ---
        for (int i = 0; i < 90; i++)
        {
            float bx = (float)(TerrainNoise.Hash2(i, 211) - 0.5) * 400;
            float bz = (float)(TerrainNoise.Hash2(i, 307) - 0.5) * 400;
            float bh = TerrainNoise.HeightAt(bx, bz);
            if (bh < 1.2f || bh > 10.5f) continue;
            if (WorldSeedManager.GeneratorVersion >= 10 && Gen10Terrain.WetD(bx, bz)) continue;   // never in a river or lake
            if(WorldSeedManager.GeneratorVersion>=2&&BiomeGenerator.BiomeAt(bx,bz,bh,.2f) is Biome.Desert or Biome.Beach or Biome.SnowPeaks)continue;
            if(WorldSeedManager.GeneratorVersion>=8&&BiomeGenerator.BiomeAt(bx,bz,bh,.2f)==Biome.SnowRegion)continue;
            var bush = new MeshInstance3D { Mesh = MakeBushMesh(i), MaterialOverride = _treeMat };
            float bs = 0.6f + (float)TerrainNoise.Hash2(i, 401) * 0.9f;
            bush.Scale = new Vector3(bs, bs * 0.8f, bs);
            bush.Position = new Vector3(bx, bh + 0.15f, bz);
            AddChild(bush);
            _decorProps.Add(bush);
        }

        // --- decorative rocks ---
        for (int i = 0; i < 40; i++)
        {
            double ra = TerrainNoise.Hash2(i, 77) * Mathf.Pi * 2;
            double rr = 15 + TerrainNoise.Hash2(i, 88) * (WorldSettings.WorldSize * 0.45f - 15);
            float rx = (float)(System.Math.Cos(ra) * rr);
            float rz = (float)(System.Math.Sin(ra) * rr);
            if (WorldSeedManager.GeneratorVersion >= 10 && Gen10Terrain.WetD(rx, rz)) continue;   // never in a river or lake
            var rock = new MeshInstance3D { Mesh = MakeRockMesh(i), MaterialOverride = _treeMat };
            float rs = 0.5f + (float)TerrainNoise.Hash2(i, 99) * 1.4f;
            rock.Scale = new Vector3(rs, rs * 0.7f, rs);
            rock.Position = new Vector3(rx, TerrainNoise.HeightAt(rx, rz) + rs * 0.2f, rz);
            rock.Rotation = new Vector3((float)TerrainNoise.Hash2(i, 1) * 3, (float)TerrainNoise.Hash2(i, 2) * 3, (float)TerrainNoise.Hash2(i, 3) * 3);
            // Reuse the original rock vertices for a convex solid, not an
            // oversized canopy/bounding-box obstruction.
            var solidRock = new StaticBody3D { Name = "SolidRock", CollisionLayer = 1, CollisionMask = 0 };
            var rockHull = rock.Mesh.CreateConvexShape();
            var points = rockHull.Points;
            for (int k=0;k<points.Length;k++) points[k] = rock.Transform * points[k];
            rockHull.Points = points;
            solidRock.AddChild(new CollisionShape3D { Shape = rockHull });
            // Bake the rotated/nonuniform mesh transform into hull vertices;
            // physics bodies themselves must not inherit nonuniform scale.
            AddChild(solidRock);
            _rockSolids[rock] = solidRock;
            AddChild(rock);
            _decorProps.Add(rock);
        }

        // Decorative fallen logs removed at user request. Trees and rocks keep their original positions.

        _meadow=new UnderTreeMeadow{Vegetation=this,GrassMaterial=_grassMat,Tuft=MakeGrassTuftMesh()};AddChild(_meadow);

        // --- grass tufts: one MultiMesh per world quadrant (Phase 7) ---
        // Identical placement math and per-tuft colors to the original single
        // island-wide MultiMesh; each tuft is bucketed by position sign so a
        // quadrant behind the camera costs no draw. Skipped tufts (water or
        // rock) are simply not instanced instead of zero-scaled.
        var quadT = new List<Transform3D>[QuadrantCount];
        var quadC = new List<Color>[QuadrantCount];
        for (int q = 0; q < QuadrantCount; q++) { quadT[q] = new List<Transform3D>(); quadC[q] = new List<Color>(); }
        for (int i = 0; i < GrassSlots; i++)
        {
            float gx = (float)(TerrainNoise.Hash2(i, 811) - 0.5) * WorldSettings.WorldSize * 0.92f;
            float gz = (float)(TerrainNoise.Hash2(i, 877) - 0.5) * WorldSettings.WorldSize * 0.92f;
            // Generator 10 carves river beds, so grass stands on the carved ground and never in the water.
            float gh = WorldSeedManager.GeneratorVersion >= 10 ? Gen10Terrain.HeightD(gx, gz) : TerrainNoise.HeightAt(gx, gz);
            if (gh < 1.2f || gh > 10.5f) continue;
            if (WorldSeedManager.GeneratorVersion >= 10 && Gen10Terrain.WetD(gx, gz)) continue;
            float gs = 0.55f + (float)TerrainNoise.Hash2(i, 907) * 0.75f;
            var basis = new Basis(Vector3.Up, (float)TerrainNoise.Hash2(i, 941) * Mathf.Tau).Scaled(new Vector3(gs, gs, gs));
            // Phase 4: grass follows the biome under it (position math unchanged)
            var gcol = new Color("6da244").Lerp(new Color("86b650"), (float)TerrainNoise.VNoise(gx * 0.012 + 5, gz * 0.012 + 9) * 0.6f);
            var gbiome = BiomeGenerator.BiomeAt(gx, gz, gh, 0.2f);
            if(WorldSeedManager.GeneratorVersion>=2 && gbiome is Biome.Desert or Biome.Beach or Biome.Rocky or Biome.SnowPeaks)continue;
            if(WorldSeedManager.GeneratorVersion>=8 && gbiome==Biome.SnowRegion)continue;
            if (gbiome == Biome.DryPlains) gcol = gcol.Lerp(new Color("a3ad56"), 0.25f);
            else if (gbiome == Biome.Forest) gcol = gcol.Lerp(new Color("4a7a34"), 0.25f);
            else if (gbiome == Biome.PineForest) gcol = gcol.Lerp(new Color("5d8a4e"), 0.30f);
            int q = (gx >= 0 ? 1 : 0) + (gz >= 0 ? 2 : 0);
            quadT[q].Add(new Transform3D(basis, new Vector3(gx, gh, gz)));
            _grassPos.Add(new Vector3(gx, gh, gz));
            quadC[q].Add(gcol);
        }
        _grassMms = new MultiMesh[QuadrantCount];
        for (int q = 0; q < QuadrantCount; q++)
        {
            var mm = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                UseColors = true,
                Mesh = MakeGrassTuftMesh(),
                InstanceCount = quadT[q].Count,
            };
            for (int i = 0; i < quadT[q].Count; i++)
            {
                mm.SetInstanceTransform(i, quadT[q][i]);
                mm.SetInstanceColor(i, quadC[q][i]);
            }
            _grassMms[q] = mm;
            var gn = new MultiMeshInstance3D { Multimesh = mm, MaterialOverride = _grassMat };
            _grassNodes.Add(gn);
            AddChild(gn);
        }
        CallDeferred(nameof(ApplyFootprintSkip));
    }

    /// <summary>b144: a house interior should not have grass in it. Runs deferred, once the village exists,
    /// and zeroes the scale of any tuft inside a building footprint instead of re-instancing the MultiMeshes.</summary>
    public void ApplyFootprintSkip()
    {
        if (_grassMms == null) return;
        int skipped = 0;
        foreach (var mm in _grassMms)
        {
            if (mm == null) continue;
            for (int i = 0; i < mm.InstanceCount; i++)
            {
                var t = mm.GetInstanceTransform(i);
                var p = t.Origin;
                foreach (var f in VillageBuildings.Footprints)
                {
                    if (Mathf.Abs(p.X - f.centre.X) > f.hx + 0.35f) continue;
                    if (Mathf.Abs(p.Z - f.centre.Y) > f.hz + 0.35f) continue;
                    mm.SetInstanceTransform(i, new Transform3D(new Basis(Vector3.Zero, Vector3.Zero, Vector3.Zero), p));
                    skipped++;
                    break;
                }
            }
        }
        GD.Print($"OWSGRASS footprints={VillageBuildings.Footprints.Count} skipped={skipped}");
    }

    /// <summary>Quality gate: 0 hides grass, 1 shows every tuft. Applied per
    /// quadrant by Main.ApplySettings; each quadrant truncates its own count.</summary>
    public void SetGrassDensity(float f)
    {
        _meadow?.SetDensity(f);
        if (_grassMms == null) return;
        foreach (var mm in _grassMms)
            mm.VisibleInstanceCount = Mathf.Clamp((int)(mm.InstanceCount * f), 0, mm.InstanceCount);
    }

    public int GrassVisible
    {
        get
        {
            int n = 0;
            if (_grassMms != null)
                foreach (var mm in _grassMms)
                    n += mm.VisibleInstanceCount < 0 ? mm.InstanceCount : mm.VisibleInstanceCount;
            return n+(_meadow?.VisibleCount??0);
        }
    }
    public int GrassTotal
    {
        get
        {
            int n = 0;
            if (_grassMms != null) foreach (var mm in _grassMms) n += mm.InstanceCount;
            return n+(_meadow?.TotalCount??0);
        }
    }

    /// <summary>Exact visible count SetGrassDensity(f) produces (per-quadrant truncation).</summary>
    public int ExpectedGrassVisible(float f)
    {
        int n = 0;
        foreach (var mm in _grassMms) n += Mathf.Clamp((int)(mm.InstanceCount * f), 0, mm.InstanceCount);
        return n+(_meadow?.Expected(f)??0);
    }
    public int GrassQuadrants => _grassMms?.Length ?? 0;
    public Aabb GrassQuadrantAabb(int q) => _grassMms[q].GetAabb();

    // Decorative props (bushes, rocks, logs) in deterministic creation order.
    // Trees are gameplay resources and are never in this list.
    private readonly List<MeshInstance3D> _decorProps = new();
    private readonly List<Node3D> _grassNodes = new();

    /// <summary>Generator 7 rebase: the spawn-area decor keeps its LOGICAL place, so when the world origin
    /// moves by S every static node moves by -S. Heights stay correct because the terrain function is
    /// origin-aware. Camera-relative groundcover is left alone; it re-anchors itself.</summary>
    public void ShiftStatic(double dx, double dz)
    {
        var d = new Vector3((float)-dx, 0f, (float)-dz);
        foreach (var n in _decorProps) if (GodotObject.IsInstanceValid(n)) n.Position += d;
        foreach (var n in _grassNodes) if (GodotObject.IsInstanceValid(n)) n.Position += d;
        for (int i = Trees.Count - 1; i >= 0; i--)
        {
            var t = Trees[i];
            if (!GodotObject.IsInstanceValid(t)) { Trees.RemoveAt(i); continue; }
            t.Position += d; t.X += d.X; t.Z += d.Z;
        }
        for (int i = 0; i < _sway.Count; i++) { var s = _sway[i]; _sway[i] = (s.canopy, s.phase, s.pos + d); }
        for (int i = 0; i < _lodTrees.Count; i++) { var s = _lodTrees[i]; _lodTrees[i] = (s.canopy, s.hi, s.lo, s.pos + d); }
        for (int i = 0; i < _grassPos.Count; i++) _grassPos[i] += d;
    }
    private readonly Dictionary<MeshInstance3D,StaticBody3D> _rockSolids = new();
    public int DecorTotal => _decorProps.Count;
    public System.Collections.Generic.IReadOnlyList<MeshInstance3D> DecorForProbe => _decorProps;
    /// <summary>Nearest decorative prop position, for evidence probes.</summary>
    public Vector3 NearestDecor(Vector3 p)
    {
        Vector3 best = p; float bestD2 = float.MaxValue;
        foreach (var d in _decorProps)
        {
            var gp = d.GlobalPosition;
            float dx = gp.X - p.X, dz = gp.Z - p.Z;
            float d2 = dx * dx + dz * dz;
            if (d2 < bestD2) { bestD2 = d2; best = gp; }
        }
        return best;
    }
    public int FoliageShown { get; private set; } = -1;
    public float LodDistance { get; private set; }

    /// <summary>Phase 6 foliage density: shows a deterministic prefix share of
    /// decorative props. Placement math is untouched; only Visible flips.</summary>
    public void SetFoliageDensity(float f)
    {
        int show = Mathf.Clamp((int)Mathf.Round(_decorProps.Count * Mathf.Clamp(f, 0f, 1f)), 0, _decorProps.Count);
        for (int i = 0; i < _decorProps.Count; i++)
        {
            _decorProps[i].Visible = i < show;
            // Invisible density-culled rocks must never be invisible walls.
            if (_rockSolids.TryGetValue(_decorProps[i], out var solid))
                solid.CollisionLayer = i < show ? 1u : 0u;
        }
        FoliageShown = show;
    }

    /// <summary>Phase 6 LOD: visibility range for decorative props (m).</summary>
    public void SetLodDistance(float d)
    {
        foreach (var prop in _decorProps) prop.VisibilityRangeEnd = Mathf.Max(d, 0f);
        LodDistance = d;
    }

    private static readonly Color[] BushColors =
    {
        new Color("39a86e"), new Color("64b85f"), new Color("2a9278"),
    };

    /// <summary>Layered shrub crown with pointed leaves and visible woody stems.</summary>
    private static ArrayMesh MakeBushMesh(int seed)
    {
        var b=new MeshBuilder();var col=BushColors[seed%BushColors.Length];
        b.AddBlob(new Vector3(0,.30f,0),.48f,.65f,8,4,col.Darkened(.15f),seed+1201);
        for(int k=0;k<7;k++){
            float a=k*Mathf.Tau/7+(float)TerrainNoise.Hash2(seed,1213)*Mathf.Tau;
            var radial=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));
            var c=radial*.36f+Vector3.Up*(.40f+(k%3)*.10f);
            b.AddFrustum(new Vector3(0,.06f,0),c.Normalized(),.035f,.016f,c.Length(),5,new Color("6b4a2b"));
            b.AddBlob(c,.32f,.65f,7,4,col.Lightened(k%2==0?.07f:0),seed+k*11);
            for(int j=0;j<3;j++){
                var root=c+Vector3.Up*(j*.065f);var direction=(radial.Rotated(Vector3.Up,(j-1)*.67f)*.75f+Vector3.Up*(.35f+j*.19f)).Normalized();
                float length=.38f+(float)TerrainNoise.Hash2(seed+k,j+1271)*.20f;
                b.AddLeaf(root,direction*length,.13f,col.Lightened(.11f+j*.045f));
            }
        }
        return b.Build();
    }

    /// <summary>Squashed wobbled boulder with a lighter top face tone.</summary>
    private static ArrayMesh MakeRockMesh(int seed)
    {
        var b = new MeshBuilder();
        double s0 = TerrainNoise.Hash2(seed, 1301) * 100.0;
        float g = 0.55f + (float)TerrainNoise.Hash2(seed, 1313) * 0.15f;
        var gray = new Color(g, g, g * 0.98f);
        b.AddBlob(new Vector3(0, 0.35f, 0), 0.85f, 0.6f, 8, 5, gray, s0 + 1);
        if (TerrainNoise.Hash2(seed, 1327) > 0.5)
            b.AddBlob(new Vector3(0.35f, 0.2f, 0.15f), 0.45f, 0.55f, 7, 4, gray.Lightened(0.07f), s0 + 2);
        return b.Build();
    }

    /// <summary>Tapered log with darker bark ridge rings at both ends.</summary>
    private static ArrayMesh MakeLogMesh(int seed)
    {
        var b = new MeshBuilder();
        float g = 0.9f + (float)TerrainNoise.Hash2(seed, 1401) * 0.2f;
        var bark = new Color("7a5a36") * g;
        var barkDark = bark.Darkened(0.25f);
        var axis = Vector3.Up; // rotated onto its side by the instance transform
        b.AddFrustum(new Vector3(0, -1.1f, 0), axis, 0.28f, 0.22f, 2.2f, 8, bark);
        b.AddFrustum(new Vector3(0, -1.12f, 0), axis, 0.31f, 0.29f, 0.12f, 8, barkDark);
        b.AddFrustum(new Vector3(0, 1.0f, 0), axis, 0.25f, 0.23f, 0.12f, 8, barkDark);
        return b.Build();
    }

    /// <summary>Five curved tapered blades, dark roots and light anime-style tips.</summary>
    private static ArrayMesh MakeGrassTuftMesh()
    {
        var b=new MeshBuilder();
        for(int k=0;k<5;k++)
        {
            float angle=k*Mathf.Tau/5f+.25f;
            var right=new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle));
            var lean=new Vector3(-right.Z,0,right.X);
            float height=.79f+(k%3)*.15f;
            b.AddGrassBlade(lean*(k%2==0?.16f:-.16f),right*.098f,lean*(.17f+(k%2)*.1f),height);
        }
        return b.Build();
    }

    /// <summary>
    /// One realistic tree: tapered trunk with root flare (static mesh) and a
    /// canopy mesh that sways. Broadleaf trees get a cluster of wobbled leaf
    /// blobs on short branches; pines get a stack of layered cones.
    /// </summary>
    public ResourceGenerator CreateFarTree(int id, float x, float z)
    {
        var tree = new ResourceGenerator { Id = id, X = x, Z = z, Name = $"FarTree_{id}",
            Position = new Vector3(x, TerrainNoise.HeightAtFar(x, z), z) };
        if (WorldSeedManager.GeneratorVersion >= 10)
            return FinishImportedResource(tree, StructureField.TrailTreeMesh((int)(StructureField.Hash((ulong)(uint)WorldSeedManager.Current,id,101)%12)), 0.30f, 0f);
        tree.Visual = MakeTreeVisual(x, z, false, id);
        tree.AddChild(tree.Visual);
        TreeKey(id,x,z,out float khx,out float khz);
        float h = 2.6f + (float)TerrainNoise.Hash2(khx + 9, khz + 3) * 1.4f;
        tree.SolidTrunk = new StaticBody3D { CollisionLayer = 1, CollisionMask = 0 };
        tree.SolidTrunk.AddChild(new CollisionShape3D {
            Shape = new CylinderShape3D { Radius = 0.30f, Height = h + 0.45f },
            Position = new Vector3(0, (h + 0.45f) / 2f, 0) });
        tree.Visual.AddChild(tree.SolidTrunk);
        Trees.Add(tree);
        return tree;
    }

    static SphereMesh _appleMesh;
    static StandardMaterial3D _appleMat;

    /// <summary>Generator 9: an apple tree from the spawn registry. Same broadleaf visual family as
    /// the forest (fixed design so every apple tree reads as an apple tree), plus fruit in the crown.
    /// Local coordinates, like CreateFarTree.</summary>
    public ResourceGenerator CreateAppleTree(int id, float x, float z, float scale, float yaw,
        float colliderRadius = 0.30f, float colliderHeight = 4.0f)
    {
        var tree = new ResourceGenerator { Id = id, X = x, Z = z, Registry = true, Name = $"AppleTree_{id}",
            Position = new Vector3(x, TerrainNoise.HeightAtFar(x, z), z) };
        if (WorldSeedManager.GeneratorVersion >= 10)
        {
            FinishImportedResource(tree, StructureField.OrchardMesh(0), colliderRadius, yaw);
            AddImportedWildApples(tree, id);
            return tree;
        }
        tree.Visual = MakeTreeVisual(x, z, false, id, 4);
        tree.Visual.Scale = Vector3.One * scale;
        tree.Visual.Rotation = new Vector3(0, yaw, 0);
        tree.AddChild(tree.Visual);
        float h = colliderHeight / Mathf.Max(0.2f, scale);
        tree.SolidTrunk = new StaticBody3D { CollisionLayer = 1, CollisionMask = 0 };
        tree.SolidTrunk.AddChild(new CollisionShape3D {
            Shape = new CylinderShape3D { Radius = colliderRadius / Mathf.Max(0.2f, scale), Height = h + 0.45f },
            Position = new Vector3(0, (h + 0.45f) / 2f, 0) });
        tree.Visual.AddChild(tree.SolidTrunk);
        AddApples(tree, id);
        Trees.Add(tree);
        return tree;
    }

    ResourceGenerator FinishImportedResource(ResourceGenerator tree, Mesh mesh, float radius, float yaw)
    {
        tree.ImportedVisual = true;
        tree.Visual = new Node3D { Rotation = new Vector3(0,yaw==0 ? (float)TerrainNoise.Hash2(tree.Id,101)*Mathf.Tau : yaw,0) };
        tree.SolidTrunk = new StaticBody3D { CollisionLayer=1, CollisionMask=0 };
        const float trunkHeight = 2.5f;
        tree.SolidTrunk.AddChild(new CollisionShape3D { Shape=new CylinderShape3D { Radius=radius, Height=trunkHeight },
            Position=Vector3.Up*(trunkHeight*0.5f) });
        tree.Visual.AddChild(new MeshInstance3D { Name="BilalTree", Mesh=mesh, MaterialOverride=StructureField.ImportedTreeMaterial,
            Scale=Vector3.One*StructureField.ImportedTreeScale(mesh), CastShadow=GeometryInstance3D.ShadowCastingSetting.Off });
        tree.Visual.AddChild(tree.SolidTrunk);
        tree.AddChild(tree.Visual);
        Trees.Add(tree);
        return tree;
    }

    static void AddImportedWildApples(ResourceGenerator tree, int id)
    {
        tree.Apples = new System.Collections.Generic.List<MeshInstance3D>();
        var fruit = StructureField.OrchardFruitMesh(0);
        var points = StructureField.OrchardFruitPoints[0];
        float scale = StructureField.ImportedTreeScale(StructureField.OrchardMesh(0));
        // Preserve the exact old apple total and per-tree save key. Only the visible models change.
        int total = 11 + (int)(TerrainNoise.Hash2(id % 977, 97) * 6);
        for (int i=0;i<total;i++)
        {
            var p = points[i % points.Length];
            if (i >= points.Length) p = p.Rotated(Vector3.Up, (i / points.Length) * 0.72f) + Vector3.Up * (0.43f * (i / points.Length));
            var apple = new MeshInstance3D { Mesh=fruit, MaterialOverride=StructureField.ImportedTreeMaterial,
                Position=p*scale, Scale=Vector3.One*scale, CastShadow=GeometryInstance3D.ShadowCastingSetting.Off, VisibilityRangeEnd=44f };
            tree.Visual.AddChild(apple);
            tree.Apples.Add(apple);
        }
    }

    /// <summary>Fruit sits on the crown shell so it reads from a distance without adding much geometry.</summary>
    private static void AddApples(ResourceGenerator tree, int id)
    {
        var visual = tree.Visual;
        tree.Apples = new System.Collections.Generic.List<MeshInstance3D>();
        _appleMesh ??= new SphereMesh { Radius = 0.17f, Height = 0.34f, RadialSegments = 8, Rings = 4 };
        _appleMat ??= new StandardMaterial3D {
            AlbedoColor = new Color("e04a35"), Roughness = 0.66f, MetallicSpecular = 0.15f,
            // Fruit hangs inside the crown, where it would read as a dark blob. A little self
            // lighting keeps it legible as an apple without making it glow.
            EmissionEnabled = true, Emission = new Color("7a1d12"), EmissionEnergyMultiplier = 1.0f };
        int n = 11 + (int)(TerrainNoise.Hash2(id % 977, 97) * 6);
        for (int i = 0; i < n; i++)
        {
            float a = (float)(TerrainNoise.Hash2(id % 983 + i * 13, 211) * Mathf.Tau);
            float r = 1.05f + (float)TerrainNoise.Hash2(id % 991 + i * 17, 223) * 0.95f;
            float y = 1.35f + (float)TerrainNoise.Hash2(id % 997 + i * 19, 227) * 1.30f;
            var fruit = new MeshInstance3D {
                Mesh = _appleMesh, MaterialOverride = _appleMat,
                Position = new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            visual.AddChild(fruit);
            tree.Apples.Add(fruit);
        }
    }

    // ---- generator 9 (b74): registry plants. Decoration only: no collision, not in the tree
    // list, so a plant can never be aimed at or chopped for wood. The mesh is shared per variant,
    // so a whole meadow of flowers costs four meshes rather than one per plant.
    static ArrayMesh[] _flowerMeshes, _mushroomMeshes, _bushMeshes;

    static readonly Color[] FlowerColors =
    {
        new Color("f2d14b"), new Color("f6f2e4"), new Color("e06aa8"), new Color("9a8df2"),
    };

    /// <summary>Ground height for a local position: generator 10 carves river beds, so plants stand on
    /// the carved height field rather than the uncarved base terrain (which would leave them standing
    /// above the water).</summary>
    static float GroundAt(float x, float z)
        => WorldSeedManager.GeneratorVersion >= 10 ? Gen10Terrain.Height(x, z) : TerrainNoise.HeightAtFar(x, z);

    /// <summary>Generator 9: one plant from the spawn registry at a local position.</summary>
    public Node3D CreatePlant(SpawnKind kind, int id, float x, float z, float scale, float yaw)
    {
        var node = new MeshInstance3D
        {
            Mesh = PlantMesh(kind, id),
            MaterialOverride = _treeMat,
            Name = $"{kind}_{id}",
            Position = new Vector3(x, GroundAt(x, z), z),
            Scale = Vector3.One * scale,
            Rotation = new Vector3(0, yaw, 0),
            CastShadow = kind == SpawnKind.Bush
                ? GeometryInstance3D.ShadowCastingSetting.On
                : GeometryInstance3D.ShadowCastingSetting.Off,
        };
        node.SetMeta("plant", (int)kind);
        return node;
    }

    private static ArrayMesh PlantMesh(SpawnKind kind, int id)
    {
        int variant = System.Math.Abs(id / 7) % 4;
        switch (kind)
        {
            case SpawnKind.Flower:
                _flowerMeshes ??= new ArrayMesh[4];
                return _flowerMeshes[variant] ??= MakeFlowerClumpMesh(variant);
            case SpawnKind.Mushroom:
                _mushroomMeshes ??= new ArrayMesh[3];
                int m = variant % 3;
                return _mushroomMeshes[m] ??= MakeMushroomClumpMesh(m);
            case SpawnKind.Bush:
                _bushMeshes ??= new ArrayMesh[3];
                int bv = variant % 3;
                return _bushMeshes[bv] ??= MakeBushMesh(variant * 13 + 5);
            default:
                return null;
        }
    }

    /// <summary>A clump of small flowers: thin stems, four petals round a bright heart, a few leaves.</summary>
    private static ArrayMesh MakeFlowerClumpMesh(int variant)
    {
        var b = new MeshBuilder();
        var petal = FlowerColors[variant % FlowerColors.Length];
        var stem = new Color("4c8a3c");
        var heart = new Color("f7e9a0");
        int n = 7 + variant % 3;
        for (int k = 0; k < n; k++)
        {
            float a = k * Mathf.Tau / n + (float)TerrainNoise.Hash2(variant * 31 + k, 431) * 0.8f;
            float r = 0.06f + (float)TerrainNoise.Hash2(variant * 37 + k, 433) * 0.26f;
            float h = 0.20f + (float)TerrainNoise.Hash2(variant * 41 + k, 439) * 0.30f;
            var foot = new Vector3(Mathf.Cos(a) * r * 0.35f, 0f, Mathf.Sin(a) * r * 0.35f);
            var head = new Vector3(Mathf.Cos(a) * r, h, Mathf.Sin(a) * r);
            b.AddFrustum(foot, head - foot, 0.014f, 0.009f, (head - foot).Length(), 4, stem);
            for (int p = 0; p < 4; p++)
            {
                float pa = p * Mathf.Tau / 4f + a;
                var pc = head + new Vector3(Mathf.Cos(pa) * 0.052f, 0.004f, Mathf.Sin(pa) * 0.052f);
                b.AddBlob(pc, 0.050f, 0.34f, 5, 2, petal, variant * 101 + k * 7 + p);
            }
            b.AddBlob(head + Vector3.Up * 0.014f, 0.022f, 0.6f, 5, 2, heart, variant * 211 + k);
        }
        for (int k = 0; k < 3; k++)
        {
            float a = k * Mathf.Tau / 3f + 0.6f + variant;
            b.AddLeaf(new Vector3(Mathf.Cos(a) * 0.05f, 0.02f, Mathf.Sin(a) * 0.05f),
                new Vector3(Mathf.Cos(a), 0.55f, Mathf.Sin(a)).Normalized() * 0.14f, 0.045f, stem.Lightened(0.08f));
        }
        return b.Build();
    }

    /// <summary>Mushrooms: pale stalks under a domed cap with a darker gill rim underneath.</summary>
    private static ArrayMesh MakeMushroomClumpMesh(int variant)
    {
        var b = new MeshBuilder();
        Color[] caps = { new Color("c0392b"), new Color("9c6b3c"), new Color("d9b98a") };
        var cap = caps[variant % caps.Length];
        var stalk = new Color("efe6d2");
        var gills = cap.Darkened(0.35f);
        int n = 3 + variant;
        for (int k = 0; k < n; k++)
        {
            float a = k * Mathf.Tau / n + (float)TerrainNoise.Hash2(variant * 53 + k, 449) * 0.9f;
            float r = 0.03f + (float)TerrainNoise.Hash2(variant * 59 + k, 457) * 0.16f;
            float h = 0.10f + (float)TerrainNoise.Hash2(variant * 61 + k, 461) * 0.11f;
            float rad = 0.055f + (float)TerrainNoise.Hash2(variant * 67 + k, 463) * 0.035f;
            var foot = new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
            b.AddFrustum(foot, Vector3.Up, 0.024f, 0.019f, h, 5, stalk);
            var top = foot + Vector3.Up * h;
            b.AddBlob(top + Vector3.Up * 0.012f, rad, 0.5f, 7, 3, cap, variant * 71 + k);
            b.AddBlob(top + Vector3.Up * 0.002f, rad * 0.92f, 0.12f, 7, 2, gills, variant * 73 + k);
        }
        return b.Build();
    }

    /// <summary>One tree design. Crown fields describe broadleaf lobes, or pine tiers (Tiers, Radius, TierH, Spread=tier length).</summary>
    private readonly struct TreeDesign
    {
        public readonly int Tiers,Lobes,Roots,Branches,Sprays;public readonly float Radius,Spread,BaseY,TierH,TopScale,YScale,TrunkScale,RootSpread,Bend,BranchLen,SprayLo,SprayHi,Tint;public readonly bool Twin;public readonly string TintColor;
        public TreeDesign(int tiers,int lobes,float radius,float spread,float baseY,float tierH,float topScale,float yScale,float trunk,int roots,float rootSpread,float bend,bool twin,int branches,float branchLen,float sprayLo,float sprayHi,int sprays,float tint=0f,string tintColor="a8b44c")
        {Tiers=tiers;Lobes=lobes;Radius=radius;Spread=spread;BaseY=baseY;TierH=tierH;TopScale=topScale;YScale=yScale;TrunkScale=trunk;Roots=roots;RootSpread=rootSpread;Bend=bend;Twin=twin;Branches=branches;BranchLen=branchLen;SprayLo=sprayLo;SprayHi=sprayHi;Sprays=sprays;Tint=tint;TintColor=tintColor;}
    }
    // 0-9 broadleaf, 10-13 pine. Matte 3-tone look comes from the shared materials; designs only change shape and a little leaf tint.
    private static readonly TreeDesign[] Designs =
    {
        new(3,5,1.25f,1.75f,.25f,.88f,.70f,.55f,1.00f,5,.90f,0f,false,5,1.65f,-.25f,.95f,9),                 // 0 classic round crown
        new(1,6,1.45f,2.30f,.55f,0f,1f,.38f,.85f,3,1.15f,.35f,false,5,2.4f,-.10f,.60f,8,.18f),               // 1 flat umbrella crown, wide spread
        new(4,3,1.00f,.80f,.10f,.95f,.65f,.80f,.90f,4,.80f,0f,false,3,1.1f,-.20f,1.0f,7),                    // 2 tall oval crown
        new(2,6,1.15f,1.70f,.20f,.70f,.80f,.70f,1.00f,5,.90f,.15f,false,5,1.8f,-1.0f,-.20f,12,.15f,"1f7a5c"), // 3 weeping, drooping leaves
        new(2,4,1.60f,1.00f,.30f,1.00f,.80f,.70f,1.35f,7,1.0f,0f,false,4,1.2f,-.25f,.95f,10),                // 4 low bushy crown, thick trunk, many roots
        new(2,5,1.20f,1.90f,.30f,.90f,.70f,.55f,.90f,5,.90f,.10f,true,4,1.8f,-.25f,.95f,8,.30f),             // 5 twin trunk, yellow-green
        new(3,4,1.00f,1.50f,.35f,.80f,.70f,.50f,1.10f,6,1.25f,.60f,false,6,2.0f,-.25f,.95f,7),               // 6 gnarled bent trunk, big roots
        new(2,3,.75f,1.50f,.50f,.90f,.70f,.55f,.80f,4,.90f,.40f,false,6,2.2f,-.25f,.95f,4,.40f),             // 7 sparse dry crown, long bare branches
        new(4,4,1.15f,1.90f,.20f,.70f,.50f,.35f,1.00f,5,1.0f,0f,false,5,1.7f,-.25f,.95f,8),                  // 8 layered wide cloud crown
        new(5,3,.70f,.50f,.00f,.80f,.60f,.90f,.70f,3,.70f,0f,false,2,.7f,-.20f,1.0f,6),                      // 9 slim poplar column
        new(6,5,1.35f,1.20f,0f,.70f,1f,1f,.80f,3,.8f,0f,false,0,0f,0f,0f,0),                                  // 10 tall slim pine
        new(4,5,2.20f,1.60f,0f,.95f,1f,1f,1.10f,4,1.0f,0f,false,0,0f,0f,0f,0),                                // 11 broad fir
        new(5,5,1.80f,1.42f,0f,.83f,1f,1f,1.00f,3,.9f,0f,false,0,0f,0f,0f,0),                                 // 12 classic pine
        new(7,5,1.10f,1.00f,0f,.60f,1f,1f,.75f,3,.7f,0f,false,0,0f,0f,0f,0),                                  // 13 spire pine
    };
    private static int PickDesign(float x, float z, bool pine)
    {
        if (ForceDesign >= 0) return ForceDesign;
        double h = TerrainNoise.Hash2(x * 1.7 + 3, z * 2.3 + 5);
        return pine ? 10 + (int)(h * 4) % 4 : (int)(h * 10) % 10;
    }
    public static int ForceDesign = -1;
    public static int DesignCount => Designs.Length;
    /// <summary>Harness: build one tree of a given design for screenshots. Not part of the world.</summary>
    public Node3D BuildTreePreview(int design, float x, float z){ForceDesign=design;try{return MakeTreeVisual(x,z,false);}finally{ForceDesign=-1;}}
    public static int DesignFor(float x, float z, bool pine) => PickDesign(x, z, pine);

    /// <summary>Generator 6: tree look is hashed from the stable tree id (identical at every origin), not from the float position. Older generators keep hashing the position.</summary>
    private static void TreeKey(int id,float x,float z,out float hx,out float hz)
    {
        if(WorldSeedManager.GeneratorVersion>=7&&id>=0){hx=(id*0.7548776662f)%977f;hz=(id*0.5698402910f)%983f+0.37f;}
        else{hx=x;hz=z;}
    }
    private Node3D MakeTreeVisual(float x, float z, bool track = true, int key = -1, int design = -1)
    {
        TreeKey(key,x,z,out float hx,out float hz);
        var g = new Node3D();
        float h1 = TerrainNoise.HeightAt(x, z);
        var biome = BiomeGenerator.BiomeAt(x, z, h1, 0.2f);
        bool pine = BiomeGenerator.IsPine(biome);
        var palette = pine ? PineColors : LeafColors;
        var leafCol = palette[(int)(TerrainNoise.Hash2(hx, hz) * palette.Length) % palette.Length];
        // Phase 4: broadleaf canopy follows the biome it stands in
        if (!pine)
        {
            if (biome == Biome.Forest) leafCol = leafCol.Lerp(new Color("227e66"), 0.35f);
            else if (biome == Biome.DryPlains) leafCol = leafCol.Lerp(new Color("a8b44c"), 0.45f);
        }
        float jitter = (float)TerrainNoise.Hash2(hx + 31, hz + 17);
        var trunkCol = TrunkColor.Lerp(TrunkDark, jitter * 0.6f);

        float trunkH = 2.6f + (float)TerrainNoise.Hash2(hx + 9, hz + 3) * 1.4f;
        var D = Designs[design >= 0 && design < Designs.Length ? design : PickDesign(hx, hz, pine)];
        if (D.Tint > 0) leafCol = leafCol.Lerp(new Color(D.TintColor), D.Tint);
        float ts = D.TrunkScale;
        double baseAng=TerrainNoise.Hash2(hx+5,hz+11)*Mathf.Tau;
        // lateral drift of the bole top. The collider stays at the base, so the drift is kept small.
        var drift = new Vector3(Mathf.Cos((float)baseAng) * D.Bend * 0.5f, 0, Mathf.Sin((float)baseAng) * D.Bend * 0.5f);

        // ---- trunk: root flare + tapered (optionally bent or twin) bole, static ----
        var tb = new MeshBuilder();
        // smooth flared base: sinks below the ground and narrows into the trunk, no separate roots
        tb.AddFrustum(new Vector3(0, -0.2f, 0), Vector3.Up, 0.78f * ts, 0.46f * ts, 0.38f, 9, trunkCol.Darkened(0.12f));
        tb.AddFrustum(new Vector3(0, 0.17f, 0), Vector3.Up, 0.46f * ts, 0.30f * ts, 0.40f, 9, trunkCol.Darkened(0.06f));
        if (D.Bend > 0.01f)
        {
            // three segments that curve toward the drift direction
            var p0 = new Vector3(0, 0.45f, 0);
            for (int sg = 0; sg < 3; sg++)
            {
                float f0 = sg / 3f, f1 = (sg + 1) / 3f;
                var a0 = p0 + new Vector3(drift.X * f0 * f0, trunkH * f0, drift.Z * f0 * f0);
                var a1 = p0 + new Vector3(drift.X * f1 * f1, trunkH * f1, drift.Z * f1 * f1);
                tb.AddFrustum(a0 - new Vector3(0, 0.02f, 0), (a1 - a0).Normalized(), Mathf.Lerp(0.30f, 0.15f, f0) * ts, Mathf.Lerp(0.30f, 0.15f, f1) * ts, a0.DistanceTo(a1) + 0.04f, 9, trunkCol);
            }
        }
        else tb.AddFrustum(new Vector3(0, 0.45f, 0), Vector3.Up, 0.30f * ts, 0.15f * ts, trunkH, 9, trunkCol);
        if (D.Twin)
        {
            var dir = new Vector3(Mathf.Cos((float)baseAng + 2.2f) * 0.36f, 1f, Mathf.Sin((float)baseAng + 2.2f) * 0.36f).Normalized();
            tb.AddFrustum(new Vector3(0, 0.5f, 0), dir, 0.22f, 0.1f, trunkH * 0.85f, 8, trunkCol.Darkened(0.05f));
            tb.AddFrustum(new Vector3(0, 0.5f, 0), dir, 0.22f, 0.1f, 0.01f, 8, trunkCol);
        }
        var trunk = new MeshInstance3D { Mesh = tb.Build(), MaterialOverride = pine ? _treeMat : _animeBarkMat };
        g.AddChild(trunk);

        // Broadleaf branches remain static and opaque; the leaf crown sways as one mesh.
        var cb = new MeshBuilder();
        var pivot = new Node3D { Position = new Vector3(drift.X, trunkH, drift.Z) };
        if (!pine)
        {
            for (int k = 0; k < D.Branches; k++)
            {
                float an = (float)baseAng + k * Mathf.Tau / D.Branches;
                float bl = D.BranchLen;
                var tip = drift + new Vector3(Mathf.Cos(an) * bl, trunkH + .48f + (k % 2) * .42f, Mathf.Sin(an) * bl);
                var elbow = drift + new Vector3(Mathf.Cos(an) * bl * .38f, trunkH - .25f, Mathf.Sin(an) * bl * .38f);
                var origin = drift * 0.6f + new Vector3(0, trunkH - 1.0f, 0);
                tb.AddFrustum(origin, (elbow - origin).Normalized(), .18f * Mathf.Min(ts, 1.1f), .115f, origin.DistanceTo(elbow), 7, new Color("966132"));
                tb.AddFrustum(elbow, (tip - elbow).Normalized(), .115f, .035f, elbow.DistanceTo(tip), 6, new Color("b17b42"));
            }
            trunk.Mesh = tb.Build();
        }
        void Crown(MeshBuilder mesh,bool low){
         if(pine){for(int tier=0;tier<D.Tiers;tier++){float radius=D.Radius-tier*D.Radius*(0.78f/D.Tiers);float y=-1.1f+tier*D.TierH;mesh.AddFrustum(new Vector3(0,y,0),Vector3.Up,radius,.05f,D.Spread,low?8:12,leafCol.Darkened(.14f-tier*.035f));for(int k=0;k<5;k++){float an=(float)baseAng+k*Mathf.Tau/5+tier*.6f;mesh.AddBlob(new Vector3(Mathf.Cos(an)*radius*.5f,y+.22f,Mathf.Sin(an)*radius*.5f),radius*.57f,.23f,low?5:7,low?3:4,leafCol.Lightened(tier*.018f),k+tier*7+x);}}}
         else{
          for(int tier=0;tier<D.Tiers;tier++){
           int lobes=tier==D.Tiers-1&&D.Tiers>1?Mathf.Max(1,D.Lobes-2):D.Lobes;
           float t=D.Tiers==1?0f:tier/(float)(D.Tiers-1);
           float radius=Mathf.Lerp(D.Radius,D.Radius*D.TopScale,t);
           for(int k=0;k<lobes;k++){
            float an=(float)baseAng+k*Mathf.Tau/lobes+tier*.63f;
            float spread=Mathf.Lerp(D.Spread,D.Spread*D.TopScale*.6f,t);
            var c=new Vector3(Mathf.Cos(an)*spread,D.BaseY+tier*D.TierH+Mathf.Sin(an*2)*.16f,Mathf.Sin(an)*spread);
            float seed=hx+hz+k*13+tier*7;
            mesh.AddBlob(c,radius*.80f,D.YScale*.9f,low?6:8,low?3:4,leafCol.Darkened(.22f),seed,true);
            // Anime leaf foliage: one small leaf shape repeated densely over the whole crown shell.
            int count=low?24:52;
            for(int j=0;j<count;j++){
             float u=(j+.5f)/count;float ny=1f-2f*u*.98f;float rr=Mathf.Sqrt(Mathf.Max(0f,1f-ny*ny));float az=j*2.399963f+an;
             var nrm=new Vector3(Mathf.Cos(az)*rr,ny,Mathf.Sin(az)*rr);
             var pos=c+new Vector3(nrm.X*radius*.92f,nrm.Y*radius*D.YScale*.92f,nrm.Z*radius*.92f);
             float rot=(float)TerrainNoise.Hash2(seed+j,91)*Mathf.Tau;
             var tan=nrm.Cross(Vector3.Up);if(tan.LengthSquared()<.01f)tan=Vector3.Right;tan=tan.Normalized();
             var tan2=nrm.Cross(tan).Normalized();
             var dirT=(tan*Mathf.Cos(rot)+tan2*Mathf.Sin(rot));
             var axis=(dirT*.75f+nrm*.55f+Vector3.Down*.10f).Normalized();
             float sz=.62f+.18f*(float)TerrainNoise.Hash2(seed+j,17);
             var color=MeshBuilder.AnimeLeafColor(ny*.7f+.25f,seed+j*.37f);
             mesh.AddAnimeLeaf(pos-axis*sz*.2f,axis,nrm,sz,sz*.42f,color);
            }
           }
          }
         }
        }
        Crown(cb,false);var hiMesh=track?cb.Build():null;var lb=new MeshBuilder();Crown(lb,true);
        var loMesh = lb.Build();
        var canopy = new MeshInstance3D { Mesh = track ? hiMesh : loMesh, MaterialOverride = pine ? _treeMat : _animeLeafMat };
        pivot.AddChild(canopy);
        if (track) _lodTrees.Add((canopy, hiMesh, loMesh, new Vector3(x, 0, z)));
        if (track) _treeLow.Add(false);
        g.AddChild(pivot);
        if (track) _sway.Add((pivot, TerrainNoise.Hash2(hx, hz) * 6.28, new Vector3(x, 0, z)));

        float s = 0.8f + (float)TerrainNoise.Hash2(hz, hx) * 0.7f;
        g.Scale = new Vector3(s, s, s);
        g.Rotation = new Vector3(0, (float)TerrainNoise.Hash2(hx * 3, hz * 3) * Mathf.Pi * 2f, 0);
        return g;
    }

    public override void _Process(double delta)
    {
        // Tree LOD runs on a 4 Hz timer, not per frame, independent of sway.
        _lodAccum += delta;
        if (_lodAccum >= 0.25)
        {
            _lodAccum = 0;
            var lodCam = GetViewport().GetCamera3D();
            UpdateTreeLod(lodCam != null ? lodCam.GlobalPosition : Vector3.Zero);
        }
        var cam = GetViewport().GetCamera3D();
        var camPos = cam != null ? cam.GlobalPosition : Vector3.Zero;
        // Wind follows quality. Player contact remains enabled at every preset.
        // One shared uniform update, no per-blade CPU loops or physics bodies.
        if (_grassMat is ShaderMaterial gsm)
        {
            gsm.SetShaderParameter("wind_strength", SwayEnabled ? GrassWindStrength : 0.0f);
            gsm.SetShaderParameter("push_pos", GrassPushOverride ?? (GodotObject.IsInstanceValid(GrassInteractor) ? GrassInteractor.GlobalPosition : camPos));
        }
        if (!SwayEnabled) return;
        double t = Time.GetTicksMsec() / 1000.0;
        float swayD2 = SwayDistance * SwayDistance;
        foreach (var (canopy, ph, pos) in _sway)
        {
            if (!GodotObject.IsInstanceValid(canopy)) continue;
            var flat = new Vector3(camPos.X, 0, camPos.Z);
            if (flat.DistanceSquaredTo(pos) > swayD2) continue; // distant trees stand still
            float rx = (float)System.Math.Sin(t * 1.4 + ph) * 0.045f;
            float rz = (float)System.Math.Cos(t * 1.1 + ph) * 0.045f;
            canopy.Rotation = new Vector3(rx, 0, rz);
        }
    }

    /// <summary>Distance LOD swap: canopy mesh only, 4 Hz. Trees stay
    /// interactive at any distance; only the far silhouette is cheaper.</summary>
    private void UpdateTreeLod(Vector3 camPos)
    {
        var flat = new Vector3(camPos.X, 0, camPos.Z);
        float enterD2 = TreeLodEnter * TreeLodEnter;
        float exitD2 = TreeLodExit * TreeLodExit;
        int low = 0;
        for (int i = 0; i < _lodTrees.Count; i++)
        {
            var (canopy, hi, lo, pos) = _lodTrees[i];
            if (!GodotObject.IsInstanceValid(canopy)) continue;
            float d2 = flat.DistanceSquaredTo(pos);
            bool far = _treeLow[i] ? d2 > exitD2 : d2 > enterD2;
            if (far != _treeLow[i]) { canopy.Mesh = far ? lo : hi; _treeLow[i] = far; }
            if (far) low++;
        }
        LowLodCount = low;
    }

    // Independent regression probe: clockwise exterior faces and closed welded
    // boundaries. Uses the production builders, never changes the live world.
    public static bool CheckMeshGeometry()
    {
        bool all = true;
        void Check(ArrayMesh mesh, string name)
        {
            var a = mesh.SurfaceGetArrays(0);
            var vertices = a[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            var normals = a[(int)Mesh.ArrayType.Normal].AsVector3Array();
            var indices = a[(int)Mesh.ArrayType.Index].AsInt32Array();
            var welded = new Dictionary<string,int>();
            var ids = new int[vertices.Length];
            for (int i=0;i<vertices.Length;i++)
            {
                var v=vertices[i];
                string key=$"{Mathf.RoundToInt(v.X*10000)},{Mathf.RoundToInt(v.Y*10000)},{Mathf.RoundToInt(v.Z*10000)}";
                if (!welded.TryGetValue(key,out int id)) { id=welded.Count; welded[key]=id; }
                ids[i]=id;
            }
            var edges=new Dictionary<(int,int),int>();
            int wrong=0, triangles=0;
            for(int t=0;t<indices.Length;t+=3)
            {
                int x=indices[t],y=indices[t+1],z=indices[t+2];
                var cross=(vertices[y]-vertices[x]).Cross(vertices[z]-vertices[x]);
                if(cross.LengthSquared()<1e-12f) continue;
                triangles++;
                if(cross.Dot(normals[x]+normals[y]+normals[z])>=0) wrong++;
                void Edge(int u,int v) { u=ids[u];v=ids[v];var key=u<v?(u,v):(v,u);edges.TryGetValue(key,out int n);edges[key]=n+1; }
                Edge(x,y);Edge(y,z);Edge(z,x);
            }
            int open=0;foreach(var n in edges.Values) if(n!=2)open++;
            bool ok=wrong==0 && open==0 && triangles>0;
            GD.Print($"OWSMESH {(ok?"PASS":"FAIL")} {name} triangles={triangles} wrongFacing={wrong} nonManifoldEdges={open}");
            all &= ok;
        }
        foreach(int seg in new[]{6,8,9,10})
        {
            var b=new MeshBuilder();b.AddBlob(Vector3.Zero,1.55f,0.78f,seg,6,Colors.White,12.34);Check(b.Build(),$"blob seg={seg}");
            var f=new MeshBuilder();f.AddFrustum(Vector3.Zero,Vector3.Up,1.45f,0.02f,2.3f,seg,Colors.White);Check(f.Build(),$"cone seg={seg}");
        }
        foreach(int seed in new[]{0,1,2,17,89})Check(MakeBushMesh(seed),$"animebush seed={seed}");
        GD.Print(all?"OWSMESH ALL PASS":"OWSMESH FAILED");return all;
    }

    /// <summary>Builds a single vertex-colored ArrayMesh from primitives.</summary>
    private sealed class MeshBuilder
    {
        private readonly List<Vector3> _verts = new();
        private readonly List<Vector3> _normals = new();
        private readonly List<Color> _colors = new();
        private readonly List<int> _indices = new();

        /// <summary>Truncated cone along an arbitrary direction, smooth side normals and closed end caps.</summary>
        public void AddFrustum(Vector3 baseCenter, Vector3 dir, float bottomR, float topR, float height, int seg, Color col)
        {
            var axis = dir.Normalized();
            var u = axis.Cross(Vector3.Up);
            if (u.LengthSquared() < 0.0001f) u = axis.Cross(Vector3.Right);
            u = u.Normalized();
            var v = axis.Cross(u).Normalized();

            int start = _verts.Count;
            for (int ring = 0; ring <= 1; ring++)
            {
                float r = ring == 0 ? bottomR : topR;
                var cc = baseCenter + axis * (height * ring);
                for (int i = 0; i <= seg; i++)
                {
                    float theta = Mathf.Tau * i / seg;
                    var radial = u * Mathf.Cos(theta) + v * Mathf.Sin(theta);
                    // side normal, tilted for the cone slope
                    var n = (radial * height + axis * (bottomR - topR)).Normalized();
                    _verts.Add(cc + radial * r);
                    _normals.Add(n);
                    _colors.Add(col);
                }
            }
            for (int i = 0; i < seg; i++)
            {
                int a0 = start + i, a1 = start + i + 1;
                int b0 = start + seg + 1 + i, b1 = start + seg + 1 + i + 1;
                _indices.Add(a0); _indices.Add(b0); _indices.Add(a1);
                _indices.Add(a1); _indices.Add(b0); _indices.Add(b1);
            }
            // Closed clockwise end caps. Pine canopies are viewed from below;
            // an uncapped cone otherwise disappears when its sides face away.
            for (int ring = 0; ring <= 1; ring++)
            {
                float radius = ring == 0 ? bottomR : topR;
                if (radius <= 0f) continue;
                Vector3 cc = baseCenter + axis * (height * ring);
                Vector3 normal = ring == 0 ? -axis : axis;
                int c = _verts.Count;
                _verts.Add(cc); _normals.Add(normal); _colors.Add(col);
                for (int i = 0; i <= seg; i++)
                {
                    float theta = Mathf.Tau * i / seg;
                    _verts.Add(cc + (u * Mathf.Cos(theta) + v * Mathf.Sin(theta)) * radius);
                    _normals.Add(normal); _colors.Add(col);
                }
                for (int i = 0; i < seg; i++)
                {
                    _indices.Add(c);
                    _indices.Add(c + 1 + i + (ring == 0 ? 0 : 1));
                    _indices.Add(c + 1 + i + (ring == 0 ? 1 : 0));
                }
            }
        }

        /// <summary>Sphere blob with deterministic radial wobble for an organic canopy silhouette.</summary>
        public void AddBlob(Vector3 center, float radius, float yScale, int seg, int rings, Color col, double seed, bool animeLeaf=false)
        {
            int start = _verts.Count;
            for (int j = 0; j <= rings; j++)
            {
                float phi = Mathf.Pi * j / rings;
                for (int i = 0; i <= seg; i++)
                {
                    float theta = Mathf.Tau * (i % seg) / seg;
                    float sp = j == 0 || j == rings ? 0f : Mathf.Sin(phi);
                    var n = new Vector3(
                        sp * Mathf.Cos(theta),
                        Mathf.Cos(phi),
                        sp * Mathf.Sin(theta));
                    // Duplicate seam vertices must coincide, as must every pole.
                    int wi = j == 0 || j == rings ? 0 : i % seg;
                    float w = 1f + 0.24f * ((float)TerrainNoise.Hash2(seed + wi * 3.13, seed + j * 7.71) - 0.5f);
                    _verts.Add(center + new Vector3(n.X * radius * w, n.Y * radius * yScale * w, n.Z * radius * w));
                    _normals.Add(n);
                    _colors.Add(animeLeaf?AnimeLeafColor(n.Y,seed+wi*.7f):col);
                }
            }
            for (int j = 0; j < rings; j++)
            {
                for (int i = 0; i < seg; i++)
                {
                    int a0 = start + j * (seg + 1) + i, a1 = a0 + 1;
                    int b0 = a0 + seg + 1, b1 = b0 + 1;
                    // Godot front faces are clockwise. The old order exposed
                    // the inside shell and culled the exterior of rocks/leaves.
                    _indices.Add(a0); _indices.Add(b0); _indices.Add(a1);
                    _indices.Add(a1); _indices.Add(b0); _indices.Add(b1);
                }
            }
        }

        /// <summary>One upright quad (two triangles), brighter at the top - for grass blades.</summary>
        public void AddQuad(Vector3 center, Vector3 right, Vector3 up, Color bottomCol, Color topCol)
        {
            int start = _verts.Count;
            var n = right.Cross(up).Normalized();
            _verts.Add(center - right); _normals.Add(n); _colors.Add(bottomCol);
            _verts.Add(center + right); _normals.Add(n); _colors.Add(bottomCol);
            _verts.Add(center + right * 0.4f + up); _normals.Add(n); _colors.Add(topCol);
            _verts.Add(center - right * 0.4f + up); _normals.Add(n); _colors.Add(topCol);
            _indices.Add(start); _indices.Add(start + 1); _indices.Add(start + 2);
            _indices.Add(start); _indices.Add(start + 2); _indices.Add(start + 3);
        }

        public static Color AnimeLeafColor(float up,double seed){
            var dark=new Color("3f8a58");var middle=new Color("62b95e");var sun=new Color("b2e07e");
            float t=Mathf.Clamp((up+.45f)/1.4f,0,1);
            var color=t<.48f?dark.Lerp(middle,t/.48f):middle.Lerp(sun,(t-.48f)/.52f);
            return color.Lightened((float)TerrainNoise.Hash2(seed,91)*.08f);
        }

        public void AddTreeLeaf(Vector3 root,Vector3 axis,float width,Color col){
            var side=axis.Cross(Vector3.Up).Normalized()*width;var mid=root+axis*.46f;
            var normal=side.Cross(axis).Normalized();var points=new[]{root,mid+side,root+axis,mid-side,mid+normal*.026f,mid-normal*.026f};
            int start=_verts.Count;
            for(int i=0;i<6;i++){_verts.Add(points[i]);_normals.Add(normal);_colors.Add(i==5?col.Darkened(.16f):col);}
            for(int face=0;face<2;face++)for(int k=0;k<4;k++){
                int ai=k,bi=(k+1)%4,ci=4+face;var outward=face==0?normal:-normal;
                if((points[bi]-points[ai]).Cross(points[ci]-points[ai]).Dot(outward)>0)(ai,bi)=(bi,ai);
                _indices.Add(start+ai);_indices.Add(start+bi);_indices.Add(start+ci);
            }
        }

        /// <summary>One cute anime leaf: teardrop outline with rounded shoulders, raised midrib, tip curled up. 7 shared vertices, both faces.</summary>
        public void AddAnimeLeaf(Vector3 root,Vector3 axis,Vector3 up,float len,float wid,Color col)
        {
            var a=axis.Normalized();var n=up-a*up.Dot(a);if(n.LengthSquared()<1e-5f)n=Vector3.Up;n=n.Normalized();var sd=a.Cross(n).Normalized()*wid;
            var pts=new[]{root,root+a*len*.30f-sd*.95f,root+a*len*.66f-sd*.62f,root+a*len+n*len*.14f,root+a*len*.66f+sd*.62f,root+a*len*.30f+sd*.95f,root+a*len*.42f+n*len*.07f};
            int start=_verts.Count;
            for(int i=0;i<7;i++){_verts.Add(pts[i]);_normals.Add(n);_colors.Add(i==6?col.Lightened(.10f):col);}
            int[] fan={0,1,6, 1,2,6, 2,3,6, 3,4,6, 4,5,6, 5,0,6};
            for(int t=0;t<fan.Length;t+=3)
            {
                int i0=fan[t],i1=fan[t+1],i2=fan[t+2];
                if((pts[i1]-pts[i0]).Cross(pts[i2]-pts[i0]).Dot(n)>0)(i1,i2)=(i2,i1);
                _indices.Add(start+i0);_indices.Add(start+i1);_indices.Add(start+i2);
                _indices.Add(start+i0);_indices.Add(start+i2);_indices.Add(start+i1);
            }
        }

        public void AddLeaf(Vector3 root,Vector3 axis,float width,Color col)
        {
            var side=axis.Cross(Vector3.Up).Normalized()*width;var mid=root+axis*.46f;
            var normal=side.Cross(axis).Normalized()*.026f;var points=new[]{root,mid+side,root+axis,mid-side,mid+normal,mid-normal};
            for(int face=0;face<2;face++)for(int k=0;k<4;k++){
                var a=points[k];var b=points[(k+1)%4];var c=points[4+face];var outward=face==0?normal:-normal;
                if((b-a).Cross(c-a).Dot(outward)>0)(a,b)=(b,a);
                var n=-(b-a).Cross(c-a).Normalized();int start=_verts.Count;
                foreach(var v in new[]{a,b,c}){_verts.Add(v);_normals.Add(n);_colors.Add(face==0?col:col.Darkened(.16f));}
                _indices.Add(start);_indices.Add(start+1);_indices.Add(start+2);
            }
        }

        public void AddGrassBlade(Vector3 root,Vector3 width,Vector3 lean,float height)
        {
            int s=_verts.Count;var n=width.Cross(Vector3.Up).Normalized();
            var points=new[]{root-width,root+width,root+Vector3.Up*height*.55f+lean*.3f-width*.65f,root+Vector3.Up*height*.55f+lean*.3f+width*.65f,root+Vector3.Up*height+lean};
            for(int k=0;k<5;k++){_verts.Add(points[k]);_normals.Add(n);_colors.Add(k<2?new Color(.58f,.70f,.4f):k<4?new Color(.94f,1,.7f):new Color(1,1,.86f));}
            foreach(int k in new[]{0,1,2,1,3,2,2,3,4})_indices.Add(s+k);
        }

        public ArrayMesh Build()
        {
            var arrays = new Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = _verts.ToArray();
            arrays[(int)Mesh.ArrayType.Normal] = _normals.ToArray();
            arrays[(int)Mesh.ArrayType.Color] = _colors.ToArray();
            arrays[(int)Mesh.ArrayType.Index] = _indices.ToArray();
            var mesh = new ArrayMesh();
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
            return mesh;
        }
    }
}
