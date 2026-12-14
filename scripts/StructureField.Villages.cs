using Godot;
using System;
using System.Collections.Generic;

namespace OpenWorldSeries;

/// <summary>b90: small clusters that read as a lived-in place, instead of a lone ruin. A centre with either a
/// stone well or a fenced yard, and two or three ruined huts standing around it. Placement is a pure
/// function of the world seed and the square, so the same world always has the same villages in the same
/// places. Decoration and collision only: nothing is written to the save except the crates inside the huts,
/// which use the same opened-crate record b89 already added.</summary>
public partial class StructureField
{
    public const int ClusterTile = 480;        // one candidate per 480 m square
    public const float ClusterRadius = 760f;   // villages are built this close to the player
    public const float YardMaxRelief = 3.2f;   // the whole yard has to be roughly level
    public const float YardSpread = 11f;       // half-size of the ground the yard is checked over

    public enum ClusterKind { Well, Yard }

    readonly Dictionary<Vector2I, Node3D> _villages = new();
    int _pendingV, _lastCiV = int.MinValue, _lastCjV = int.MinValue;

    public const float PlotStepLimit = 0.15f;   // b139: the doorstep he is willing to step up

    /// <summary>The step at one house door for a village at this centre. Same arithmetic the placement uses.</summary>
    static float PlotStep(float cx, float cz, float ang, float rad)
    {
        float bs = VillageBuildings.BuildScale;
        float hx = cx + Mathf.Cos(ang) * rad, hz = cz + Mathf.Sin(ang) * rad;
        float doorG = Ground(hx - Mathf.Cos(ang) * 2.7f * bs, hz - Mathf.Sin(ang) * 2.7f * bs);
        float hi = doorG;
        for (int c = 0; c < 4; c++)
        {
            float sx = hx + (c == 0 ? 2.7f : c == 1 ? -2.7f : 0f) * bs;
            float sz = hz + (c == 2 ? 2.7f : c == 3 ? -2.7f : 0f) * bs;
            hi = Mathf.Max(hi, Ground(sx, sz));
        }
        return hi - doorG;
    }

    /// <summary>The worst door step over the plots this village would get at this centre.</summary>
    static float WorstPlotStep(float cx, float cz, ulong h, int huts)
    {
        float worst = 0f;
        for (int k = 0; k < huts; k++)
        {
            ulong q = Hash(h ^ 0x94D049BB133111EBUL, k, 5);
            float ang = (k / (float)huts) * Mathf.Tau + ((q & 255UL) / 255f) * 0.55f;
            float rad = 9.5f + ((q >> 8) & 63UL) / 63f * 3.0f;
            worst = Mathf.Max(worst, PlotStep(cx, cz, ang, rad));
        }
        return worst;
    }

    /// <summary>The existing site constraints: dry all over the yard, above the water line, and level enough.</summary>
    static bool SpotOk(float x, float z, out float relief)
    {
        float lo = 1e9f, hi = -1e9f;
        for (int a = -1; a <= 1; a++)
            for (int b = -1; b <= 1; b++)
            {
                float sx = x + a * YardSpread, sz = z + b * YardSpread;
                if (Gen10Terrain.WetD(sx, sz)) { relief = 0f; return false; }
                float g = Ground(sx, sz);
                if (g < lo) lo = g;
                if (g > hi) hi = g;
            }
        relief = hi - lo;
        return lo >= WorldSettings.WaterY + 0.6f && relief <= YardMaxRelief;
    }

    /// <summary>Where the village in this square stands. Pure: same seed and square, same answer.</summary>
    public static bool ClusterSpot(int i, int j, out float cx, out float cz, out float relief, out int huts,
        out ClusterKind kind, out SpotWhy why)
    {
        cx = cz = relief = 0f; huts = 0; kind = ClusterKind.Well; why = SpotWhy.Ok;
        if (!Enabled) { why = SpotWhy.Disabled; return false; }
        ulong h = Hash((ulong)(uint)WorldSeedManager.Current ^ 0x5BE0CD19137E2179UL, i, j);
        if ((h & 3UL) != 1) { why = SpotWhy.NoRuin; return false; }   // one square in four carries a village
        for (int t = 0; t < 5; t++)
        {
            ulong q = Hash((ulong)(uint)WorldSeedManager.Current ^ (0x2545F4914F6CDD1DUL * (ulong)(t + 3)), i, j);
            float fx = (q & 1023UL) / 1023f, fz = ((q >> 20) & 1023UL) / 1023f;
            float x = (i + 0.2f + 0.6f * fx) * ClusterTile, z = (j + 0.2f + 0.6f * fz) * ClusterTile;
            float lo = 1e9f, hi = -1e9f;
            bool wet = false;
            for (int a = -1; a <= 1 && !wet; a++)
                for (int b = -1; b <= 1; b++)
                {
                    float sx = x + a * YardSpread, sz = z + b * YardSpread;
                    if (Gen10Terrain.WetD(sx, sz)) { wet = true; break; }
                    float g = Ground(sx, sz);
                    if (g < lo) lo = g;
                    if (g > hi) hi = g;
                }
            if (wet) { why = SpotWhy.Wet; continue; }
            if (lo < WorldSettings.WaterY + 0.6f) { why = SpotWhy.BelowWater; continue; }
            if (hi - lo > YardMaxRelief) { why = SpotWhy.TooSteep; continue; }
            // b139: the village stays where it was unless the ground there cannot give every house a small
            // doorstep. If it cannot, take the CLOSEST centre that can, not the flattest one anywhere, so
            // his existing world changes as little as possible. Same seed, same square, same answer.
            int hutsN = 2 + (int)((h >> 12) & 1UL);
            if (WorstPlotStep(x, z, h, hutsN) > PlotStepLimit)
            {
                float bx = x, bz = z, bestD = float.MaxValue;
                for (float r = 6f; r <= 30f; r += 6f)
                {
                    for (int a = 0; a < 16; a++)
                    {
                        float ang2 = a / 16f * Mathf.Tau;
                        float nx = x + Mathf.Cos(ang2) * r, nz = z + Mathf.Sin(ang2) * r;
                        float lx = (nx / ClusterTile - i), lz = (nz / ClusterTile - j);
                        if (lx < 0.2f || lx > 0.8f || lz < 0.2f || lz > 0.8f) continue;   // stays inside its own square
                        if (!SpotOk(nx, nz, out float _)) continue;
                        if (WorstPlotStep(nx, nz, h, hutsN) > PlotStepLimit) continue;
                        float d = (nx - x) * (nx - x) + (nz - z) * (nz - z);
                        if (d < bestD) { bestD = d; bx = nx; bz = nz; }
                    }
                    if (bestD < float.MaxValue) break;    // nearest ring that works wins; do not search further out
                }
                if (bestD < float.MaxValue)
                {
                    GD.Print($"OWSSITE moved {i}:{j} by {Mathf.Sqrt(bestD):F1} m to keep the doorsteps small");
                    x = bx; z = bz;
                }
                else GD.Print($"OWSSITE kept {i}:{j}, no flat centre in the square, plots will be skipped");
            }
            cx = x; cz = z; relief = hi - lo;
            huts = hutsN;
            kind = ((h >> 20) & 1UL) == 0 ? ClusterKind.Well : ClusterKind.Yard;
            return true;
        }
        return false;
    }

    /// <summary>One village, centred on the square's chosen point. The huts stand on a ring around the
    /// centre, each facing it, and any hut whose own ground is too steep or wet is left out.</summary>
    Node3D Village(float cx, float cz, float relief, int huts, ClusterKind kind, ulong h, string keyBase, out List<Vector2> spots)
    {
        var root = new Node3D { Name = "Village" };
        var args=OS.GetCmdlineUserArgs();
        bool warmTops=Array.IndexOf(args,"--owsroofbefore")<0;
        int thatchTone=Array.IndexOf(args,"--owsthatchbefore")<0?(int)((h>>44)&3UL):-1;
        spots = new List<Vector2>();
        float centreY = Ground(cx, cz);
        var centre = new Node3D { Position = new Vector3(0, centreY - 0.15f, 0) };
        // b138: his well stands in the middle of the village, at 1:1, with its bucket running.
        centre.AddChild(VillageBuildings.Build("well", out _));
        root.AddChild(centre);
        for (int k = 0; k < huts; k++)
        {
            ulong q = Hash(h ^ 0x94D049BB133111EBUL, k, 5);
            float ang = (k / (float)huts) * Mathf.Tau + ((q & 255UL) / 255f) * 0.55f;
            float rad = 9.5f + ((q >> 8) & 63UL) / 63f * 3.0f;
            float hx = cx + Mathf.Cos(ang) * rad, hz = cz + Mathf.Sin(ang) * rad;
            if (Gen10Terrain.WetD(hx, hz)) continue;
            // b139: the floor inside a house sits on the highest ground under its footprint (so no ground can
            // come up through it), and he steps up at the door by the difference to the ground at the doorway.
            // That step is the one number that has to stay small, so a plot whose ground is not flat enough
            // inside the footprint is skipped rather than given a floating floor.
            float bs = VillageBuildings.BuildScale;
            float faceY = Mathf.Atan2(-Mathf.Cos(ang), -Mathf.Sin(ang));
            float doorG = Ground(hx - Mathf.Cos(ang) * 2.7f * bs, hz - Mathf.Sin(ang) * 2.7f * bs);
            float lo = doorG, hi = doorG;
            for (int c = 0; c < 4; c++)
            {
                float sx = hx + (c == 0 ? 2.7f : c == 1 ? -2.7f : 0f) * bs;
                float sz = hz + (c == 2 ? 2.7f : c == 3 ? -2.7f : 0f) * bs;
                float gg = Ground(sx, sz);
                if (gg < lo) lo = gg;
                if (gg > hi) hi = gg;
            }
            float step = hi - doorG;
            if (step > 0.15f) { GD.Print($"OWSSTEP skip {keyBase}:{k} step={step:F3}"); continue; }
            GD.Print($"OWSSTEP ok {keyBase}:{k} step={step:F3}");
            var holder = new Node3D
            {
                Position = new Vector3(hx - cx, doorG, hz - cz),
                Rotation = new Vector3(0, faceY, 0),
            };
            string model = HutModel(h, k, huts);
            holder.AddChild(VillageBuildings.Build(model, out var info));
            // his houses carry no crates of their own, so the one crate a village hut used to hold goes inside it,
            // at a back corner, on the ground: the loot and the saved opened-crate record stay as they were.
            if (VillageBuildings.HasDoor(model) && info.Ok)
            {
                holder.AddChild(Crate(new Vector3((-info.Size.X * 0.5f + 1.05f) * bs, 0f, (-info.Size.Z * 0.5f + 1.05f) * bs),
                                      Hash(h ^ 0xA1B2C3UL, k, 23), $"{keyBase}:{k}:0"));
                if (k == 0 && ((h >> 40) & 1UL) == 0)
                    holder.AddChild(Crate(new Vector3((info.Size.X * 0.5f - 1.10f) * bs, 0f, (-info.Size.Z * 0.5f + 1.30f) * bs),
                                          Hash(h ^ 0xD4E5F6UL, k, 29), $"{keyBase}:{k}:1"));
            }
            var lantern = HutLantern();
            lantern.Position=new Vector3(1.65f,0,3.12f);
            var baseOffset=new Vector2(lantern.Position.X,lantern.Position.Z-.18f).Rotated(-holder.Rotation.Y);
            lantern.Position=new Vector3(lantern.Position.X,Ground(hx+baseOffset.X,hz+baseOffset.Y)-holder.Position.Y+1.55f,lantern.Position.Z);
            holder.AddChild(lantern);
            root.AddChild(holder);
            spots.Add(new Vector2(hx - cx, hz - cz));
        }
        // b138: the stall where the merchant stands, the watchtower near the edge looking out, and the windmill out
        // on open ground because of the blades. Each one takes the first dry, level bearing it can find.
        float a0 = ((h >> 8) & 255UL) / 255f * Mathf.Tau;
        float a1 = a0 + 2.2f, a2 = a0 + 4.1f;
        // b139: the buildings are 1.35x bigger, so the three specials move out to keep clear daylight between
        // footprints. Houses occupy the radial band 6.64 m to 15.36 m (ring 9.5-12.5 m plus half-extents
        // 2.86/2.76). The stall stays inside that band at 4.4 m so its 2.03 m half never reaches a house,
        // the tower starts at 17.5 m so its half clears the house band, and the mill at 23.5 m so its blades
        // have room as well as its base.
        var stall = Extras(root, cx, cz, "market_stall", 4.4f, a0);
        Extras(root, cx, cz, "watchtower", 17.5f, a1);
        Extras(root, cx, cz, "windmill", 23.5f, a2);
        if (spots.Count > 0) root.AddChild(Path(cx, cz, spots, h));
        root.AddChild(VillageLife(new Vector2(cx, cz), kind, spots, h, stall));
        return root;
    }

    /// <summary>b138: which of his buildings stands on a village plot. Homes are the common ones; the inn, the
    /// bakery and the blacksmith are the specials and take the last plot, so a village has at most one of each.</summary>
    static string HutModel(ulong h, int k, int huts)
    {
        if (k == 0) return VillageBuildings.Homes[0];
        if (k == 1) return VillageBuildings.Homes[1];
        int which = (int)((h >> 20) % (ulong)VillageBuildings.Specials.Length);
        return VillageBuildings.Specials[which];
    }

    /// <summary>b138: put one of his buildings out on the first dry, level bearing from the centre.</summary>
    Vector2? Extras(Node3D root, float cx, float cz, string file, float radius, float angle)
    {
        for (int t = 0; t < 6; t++)
        {
            float a = angle + t * 1.05f;
            float ex = cx + Mathf.Cos(a) * radius, ez = cz + Mathf.Sin(a) * radius;
            if (Gen10Terrain.WetD(ex, ez)) continue;
            float g = Ground(ex, ez);
            if (g < WorldSettings.WaterY + 0.6f) continue;
            float lo = g, hi = g;
            for (int c = 0; c < 4; c++)
            {
                float sx = ex + (c == 0 ? 3f : c == 1 ? -3f : 0f) * VillageBuildings.BuildScale, sz = ez + (c == 2 ? 3f : c == 3 ? -3f : 0f) * VillageBuildings.BuildScale;
                float gg = Ground(sx, sz);
                if (gg < lo) lo = gg;
                if (gg > hi) hi = gg;
            }
            if (hi - lo > MaxRelief) continue;
            var holder = new Node3D { Position = new Vector3(ex - cx, lo - Sink, ez - cz), Rotation = new Vector3(0, -a + Mathf.Pi, 0) };
            holder.AddChild(VillageBuildings.Build(file, out _));
            root.AddChild(holder);
            return new Vector2(ex - cx, ez - cz);
        }
        return null;
    }

    static ArrayMesh _lanternFrame;
    static VillageLantern HutLantern()
    {
        if(_lanternFrame==null)
        {
            var st=new SurfaceTool();st.Begin(Mesh.PrimitiveType.Triangles);
            var iron=new Color("48392f");var bronze=new Color("92734b");
            Box(st,new Vector3(0,-.032f,0),new Vector3(.37f,.064f,.36f),iron);
            Box(st,new Vector3(0,.34f,0),new Vector3(.39f,.075f,.38f),bronze);
            Box(st,new Vector3(0,.388f,0),new Vector3(.24f,.048f,.24f),iron);
            foreach(float x in new[]{-.145f,.145f})foreach(float z in new[]{-.145f,.145f})
                Box(st,new Vector3(x,.16f,z),new Vector3(.038f,.33f,.038f),iron);
            Box(st,new Vector3(0,.42f,-.15f),new Vector3(.05f,.05f,.41f),iron);
            Box(st,new Vector3(0,-.64f,-.18f),new Vector3(.12f,2.21f,.12f),new Color("684a30"));
            _lanternFrame=st.Commit();
        }
        var root=new VillageLantern {Name="DoorLantern"};
        root.AddChild(new MeshInstance3D {Mesh=_lanternFrame,MaterialOverride=_mat,CastShadow=GeometryInstance3D.ShadowCastingSetting.Off});
        return root;
    }

    static StandardMaterial3D _pathMat;
    static ShaderMaterial _wornPathMat;
    static ShaderMaterial WornPathMat()=>_wornPathMat??=new ShaderMaterial {Shader=new Shader {Code=@"
shader_type spatial;
render_mode cull_disabled, specular_disabled;
varying vec2 patch;
void vertex(){patch=(MODEL_MATRIX*vec4(VERTEX,1.0)).xz;}
float h(vec2 p){return fract(sin(dot(p,vec2(127.1,311.7)))*43758.5453);}
float noise2(vec2 p){vec2 j=floor(p),f=fract(p);f=f*f*(3.0-2.0*f);return mix(mix(h(j),h(j+vec2(1.,0.)),f.x),mix(h(j+vec2(0.,1.)),h(j+vec2(1.,1.)),f.x),f.y);}
void fragment(){
 float patchiness=noise2(patch*2.1);
 float shoulder=clamp(COLOR.a+(patchiness-.55)*.62,0.,1.);
 if(COLOR.a<.995 && shoulder<.30)discard;
 float grit=noise2(patch*15.0);
 ALBEDO=COLOR.rgb*(.77+.39*patchiness+.095*grit);
 EMISSION=vec3(.11);
 ROUGHNESS=1.;
}
"}};

    static void Tri(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Color col)
    {
        st.SetColor(col); st.SetNormal(Vector3.Up); st.AddVertex(a);
        st.SetColor(col); st.SetNormal(Vector3.Up); st.AddVertex(b);
        st.SetColor(col); st.SetNormal(Vector3.Up); st.AddVertex(c);
    }

    static readonly Color Dirt = new Color(0.54f, 0.44f, 0.29f);
    static readonly Color Dirt2 = new Color(0.47f, 0.38f, 0.25f);

    /// <summary>One worn strip between two points, laid just above the ground and following it.</summary>
    void Strip(SurfaceTool st, float cx, float cz, Vector2 a, Vector2 b, ulong h, float yShift = 0f)
    {
        float len = (b - a).Length();
        if (len < 1.2f) return;
        var dir = (b - a) / len;
        var side = new Vector2(-dir.Y, dir.X);
        int n = Mathf.Max(3, Mathf.RoundToInt(len / 1.3f));
        for (int k = 0; k < n; k++)
        {
            float t0 = k / (float)n, t1 = (k + 1) / (float)n;
            float w0 = 0.60f + (Hash(h ^ 0x51ED270BUL, k, 3) & 63UL) / 63f * 0.36f;
            float w1 = 0.60f + (Hash(h ^ 0x51ED270BUL, k + 1, 3) & 63UL) / 63f * 0.36f;
            var p0 = a + dir * (len * t0); var p1 = a + dir * (len * t1);
            var l0 = At(cx, cz, p0 + side * -w0, yShift); var r0 = At(cx, cz, p0 + side * w0, yShift);
            var l1 = At(cx, cz, p1 + side * -w1, yShift); var r1 = At(cx, cz, p1 + side * w1, yShift);
            var col = (k & 1) == 0 ? Dirt : Dirt2;
            // both windings, so the strip is visible whichever way it is looked at or wound
            Tri(st, l0, r0, r1, col); Tri(st, l0, r1, r0, col);
            Tri(st, l0, r1, l1, col); Tri(st, l0, l1, r1, col);
        }
    }

    /// <summary>A point on the path surface: the highest ground nearby, well clear of the rendered terrain.</summary>
    Vector3 At(float cx, float cz, Vector2 p, float yShift = 0f)
    {
        float lx = cx + p.X, lz = cz + p.Y;
        float g = Ground(lx, lz);
        g = Mathf.Max(g, Ground(lx + 1.2f, lz));
        g = Mathf.Max(g, Ground(lx - 1.2f, lz));
        g = Mathf.Max(g, Ground(lx, lz + 1.2f));
        g = Mathf.Max(g, Ground(lx, lz - 1.2f));
        return new Vector3(p.X, g + 0.16f + yShift, p.Y);
    }

    Node3D PathNode(SurfaceTool st,bool worn=false)
    {
        _pathMat ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true, Roughness = 1f, Metallic = 0f, MetallicSpecular = 0f,
            EmissionEnabled = true, Emission = new Color(0.11f, 0.11f, 0.11f),
        };
        var node = new Node3D { Name = "Path" };
        node.AddChild(new MeshInstance3D
        {
            Mesh = st.Commit(), MaterialOverride = worn ? (Material)WornPathMat() : _mat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
        return node;
    }

    /// <summary>A worn dirt path from the middle of the village out to each hut.</summary>
    Node3D Path(float cx, float cz, List<Vector2> spots, ulong h)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        bool worn=System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owspathbefore")<0;
        foreach(var s in spots)
        {
            if(worn)TrailRibbon(st,cx,cz,new(){Vector2.Zero,s},0,1,h,worn:true);
            else Strip(st,cx,cz,Vector2.Zero,s,h);
        }
        return PathNode(st,worn);
    }

    /// <summary>b92: a lone ruin gets the same treatment - a worn track leading in from the front, and one
    /// small animal scratching about in front of the doorway, so it does not look like the odd one out.</summary>
    Node3D RuinLife(float cx, float cz, ulong h, float relief, float baseY)
    {
        var root = new Node3D { Name = "Life" };
        float dx = ((h >> 6) & 63UL) / 63f * 3.2f - 1.6f;
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        Strip(st, cx, cz, new Vector2(0, 1.6f), new Vector2(dx, 8.6f), h ^ 0x7A1F3C5DUL, -baseY);
        root.AddChild(PathNode(st));
        ulong q = Hash(h ^ 0x3C6EF372FE94F82BUL, 1, 41);
        bool goat = ((q >> 5) & 1UL) == 0;
        var species = goat ? "Goat" : "Hen";
        var model = RoleAnimal.Build(species, out var anim2);
        var body = model;
        var a = new VillageAnimal
        {
            Name = goat ? "Goat" : "Chicken",
            Position = new Vector3(dx, 0, 5.0f),
            Home = new Vector2(dx, 5.0f),
            Radius = 1.9f,          // it stays in front of the door, never through a wall
            BaseY = baseY,
        };
        a.Anim=anim2;a.Species=species;a.ActionName=RoleAnimal.ActionsFor(species)[0];
        a.AddChild(body);
        a.Init(body, new Vector2(cx, cz), (int)(q & 0x7fffffff));
        root.AddChild(a);
        return root;
    }

    static Node3D ChickenBody()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        var white = new Color(0.88f, 0.86f, 0.80f);
        var brown = new Color(0.72f, 0.58f, 0.38f);
        var beak = new Color(0.92f, 0.66f, 0.20f);
        var comb = new Color(0.76f, 0.22f, 0.18f);
        Box(st, new Vector3(0, 0.30f, 0), new Vector3(0.34f, 0.30f, 0.46f), white);          // body
        Box(st, new Vector3(0, 0.50f, 0.20f), new Vector3(0.19f, 0.20f, 0.19f), white);        // head
        Box(st, new Vector3(0, 0.50f, 0.31f), new Vector3(0.09f, 0.06f, 0.10f), beak);          // beak
        Box(st, new Vector3(0, 0.62f, 0.19f), new Vector3(0.06f, 0.08f, 0.14f), comb);          // comb
        Box(st, new Vector3(0, 0.34f, -0.26f), new Vector3(0.16f, 0.20f, 0.16f), brown);        // tail
        Box(st, new Vector3(-0.08f, 0.08f, 0.02f), new Vector3(0.05f, 0.16f, 0.05f), beak);     // legs
        Box(st, new Vector3(0.08f, 0.08f, 0.02f), new Vector3(0.05f, 0.16f, 0.05f), beak);
        var root = new Node3D();
        root.AddChild(new MeshInstance3D { Mesh = st.Commit(), MaterialOverride = _mat });
        return root;
    }

    static Node3D GoatBody()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        var hide = new Color(0.76f, 0.72f, 0.64f);
        var dark = new Color(0.52f, 0.48f, 0.42f);
        var horn = new Color(0.36f, 0.32f, 0.26f);
        Box(st, new Vector3(0, 0.52f, 0), new Vector3(0.42f, 0.38f, 0.86f), hide);             // body
        Box(st, new Vector3(0, 0.74f, 0.50f), new Vector3(0.26f, 0.26f, 0.30f), hide);          // head
        Box(st, new Vector3(0, 0.66f, 0.66f), new Vector3(0.20f, 0.14f, 0.14f), dark);          // muzzle
        Box(st, new Vector3(-0.10f, 0.90f, 0.48f), new Vector3(0.06f, 0.16f, 0.06f), horn);     // horns
        Box(st, new Vector3(0.10f, 0.90f, 0.48f), new Vector3(0.06f, 0.16f, 0.06f), horn);
        Box(st, new Vector3(0, 0.58f, -0.46f), new Vector3(0.08f, 0.20f, 0.08f), dark);         // tail
        Box(st, new Vector3(-0.14f, 0.16f, 0.30f), new Vector3(0.09f, 0.32f, 0.09f), dark);     // legs
        Box(st, new Vector3(0.14f, 0.16f, 0.30f), new Vector3(0.09f, 0.32f, 0.09f), dark);
        Box(st, new Vector3(-0.14f, 0.16f, -0.30f), new Vector3(0.09f, 0.32f, 0.09f), dark);
        Box(st, new Vector3(0.14f, 0.16f, -0.30f), new Vector3(0.09f, 0.32f, 0.09f), dark);
        var root = new Node3D();
        root.AddChild(new MeshInstance3D { Mesh = st.Commit(), MaterialOverride = _mat });
        return root;
    }

    // ---- the well: a stone rim with a dark water surface, two posts and a crossbar ----
    internal static Node3D Well(ulong h,bool detail=true)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        var boxes = new List<(Vector3 c, Vector3 s)>();
        var stone = new Color(0.66f, 0.62f, 0.55f);
        var stone2 = new Color(0.57f, 0.53f, 0.47f);
        var wood = new Color(0.40f, 0.30f, 0.19f);
        var water = new Color(0.16f, 0.26f, 0.33f);
        const float r = 1.35f;
        // the rim, four blocks around a square well mouth
        Solid(st, boxes, new Vector3(0, 0.45f, -r), new Vector3(2.9f, 0.9f, 0.42f), stone);
        Solid(st, boxes, new Vector3(0, 0.45f, r), new Vector3(2.9f, 0.9f, 0.42f), stone2);
        Solid(st, boxes, new Vector3(-r, 0.45f, 0), new Vector3(0.42f, 0.9f, 2.9f), stone2);
        Solid(st, boxes, new Vector3(r, 0.45f, 0), new Vector3(0.42f, 0.9f, 2.9f), stone);
        Box(st, new Vector3(0, 0.42f, 0), new Vector3(2.24f, 0.12f, 2.24f), water);     // the water, just inside the rim
        // two posts and a crossbar over the mouth
        Box(st, new Vector3(-r + 0.2f, 1.55f, 0), new Vector3(0.26f, 1.3f, 0.26f), wood);
        Box(st, new Vector3(r - 0.2f, 1.55f, 0), new Vector3(0.26f, 1.3f, 0.26f), wood);
        Box(st, new Vector3(0, 2.16f, 0), new Vector3(2.9f, 0.22f, 0.24f), wood);
        if(detail)
        {
            // Masonry courses keep the original square collision rim and water level.
            var mortar=new Color("716957");
            st.Clear();st.Begin(Mesh.PrimitiveType.Triangles);
            foreach(var b in boxes)Box(st,b.c,b.s*.995f,mortar);
            for(int side=0;side<4;side++)
            {
                bool alongX=side<2;float sign=(side&1)==0?-1f:1f;
                float run=alongX?2.90f:2.26f;
                for(int row=0;row<3;row++)
                {
                    float u=-run*.5f;
                    for(int k=0;u<run*.5f-.01f;k++)
                    {
                        float width=Mathf.Min(k==0&&row%2==1?.30f:.60f,run*.5f-u);float mid=u+width*.5f;
                        ulong q=Hash(h,side*13+row,k);Color col=new Color("ada48c").Darkened((q&15UL)/100f);
                        Vector3 size=alongX?new(width-.032f,.265f,.44f):new(.44f,.265f,width-.032f);
                        if(width>.064f)Box(st,alongX?new(mid,.153f+row*.283f,sign*r):new(sign*r,.153f+row*.283f,mid),size,col);
                        u+=width;
                    }
                }
                Vector3 cap=alongX?new Vector3(3.04f,.115f,.51f):new Vector3(.51f,.115f,2.25f);
                Box(st,alongX?new(0,.895f,sign*r):new(sign*r,.895f,0),cap,new Color("b9ad92"));
            }
            Box(st,new(0,.42f,0),new(2.24f,.12f,2.24f),new Color("386a67"));
            for(int side=-1;side<=1;side+=2)
            {
                Box(st,new(1.15f*side,1.56f,0),new(.25f,1.34f,.25f),new Color("805936"));
                Box(st,new(1.15f*side,1.94f,0),new(.285f,.075f,.28f),new Color("5b4933"));
            }
            Box(st,new(0,2.18f,0),new(2.90f,.22f,.25f),new Color("89613e"));
            Box(st,new(0,1.68f,0),new(.048f,.82f,.048f),new Color("c3aa77"));
            Box(st,new(0,1.24f,0),new(.36f,.24f,.36f),new Color("866543"));
            Box(st,new(0,1.30f,0),new(.39f,.046f,.39f),new Color("504637"));
            Box(st,new(0,1.37f,0),new(.39f,.035f,.39f),new Color("694d37"));
            Box(st,new(0,1.392f,0),new(.30f,.012f,.30f),new Color("433326"));
        }
        var root = new Node3D { Name = "Well" };
        root.AddChild(new MeshInstance3D { Mesh = st.Commit(), MaterialOverride = _mat });
        var body = new StaticBody3D { Name = "Solid", CollisionLayer = 1, CollisionMask = 0 };
        foreach (var b in boxes) body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = b.s }, Position = b.c });
        root.AddChild(body);
        return root;
    }

    // ---- the yard: a post-and-rail fence round a square plot, with a gap to walk in ----
    internal static Node3D Yard(ulong h,bool detail=true)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        var boxes = new List<(Vector3 c, Vector3 s)>();
        var wood = new Color(0.42f, 0.31f, 0.20f);
        var wood2 = new Color(0.36f, 0.26f, 0.16f);
        const float s = 5.0f;      // half-size of the yard
        const float ph = 1.05f;    // post height
        // twelve posts around the square, with a two-post gap on the south side for a way in
        var posts = new List<Vector2>();
        for (int k = 0; k < 6; k++) { float t = -s + k * (2f * s / 5f); posts.Add(new Vector2(t, -s)); posts.Add(new Vector2(t, s)); }
        for (int k = 1; k < 5; k++) { float t = -s + k * (2f * s / 5f); posts.Add(new Vector2(-s, t)); posts.Add(new Vector2(s, t)); }
        foreach (var p in posts)
            Solid(st, boxes, new Vector3(p.X, ph * 0.5f, p.Y), new Vector3(0.20f, ph, 0.20f), ((int)(Mathf.Abs(p.X + p.Y) * 7) & 1) == 0 ? wood : wood2);
        // two rails along each side, stopping short of the gap in the middle of the south side
        void Rail(float x0, float z0, float x1, float z1)
        {
            var mid = new Vector3((x0 + x1) * 0.5f, 0, (z0 + z1) * 0.5f);
            var len = new Vector2(x1 - x0, z1 - z0).Length();
            var size = Mathf.Abs(x1 - x0) > Mathf.Abs(z1 - z0) ? new Vector3(len, 0.10f, 0.09f) : new Vector3(0.09f, 0.10f, len);
            Box(st, mid + Vector3.Up * 0.82f, size, wood);
            Box(st, mid + Vector3.Up * 0.42f, size, wood2);
        }
        Rail(-s, -s, s, -s);
        Rail(-s, -s, -s, s);
        Rail(s, -s, s, s);
        Rail(-s, s, -2.1f, s);        // south side, gap in the middle
        Rail(2.1f, s, s, s);
        if(detail)
        {
            // Mark the opening without filling its span or adding collision.
            foreach(int sign in new[]{-1,1})
            {
                float x=sign*3f;
                Box(st,new(x,.61f,s),new(.29f,1.22f,.29f),new Color("916a45"));
                Box(st,new(x,1.245f,s),new(.34f,.12f,.34f),new Color("b08b59"));
                Box(st,new(x,.88f,s),new(.31f,.095f,.315f),new Color("5a452f"));
                Box(st,new(x,.76f,s+.154f),new(.09f,.38f,.027f),new Color("a38158"));
            }
            // A light rail face and wooden pegs make its grain and joints legible on foot.
            void CapRail(Vector2 a,Vector2 b)
            {
                var p=(a+b)*.5f;float len=a.DistanceTo(b);
                Box(st,new(p.X,.857f,p.Y),a.Y==b.Y?new(len,.034f,.105f):new(.105f,.034f,len),new Color("96704a"));
            }
            CapRail(new(-s,-s),new(s,-s));CapRail(new(-s,-s),new(-s,s));CapRail(new(s,-s),new(s,s));
            CapRail(new(-s,s),new(-2.1f,s));CapRail(new(2.1f,s),new(s,s));
            foreach(var p in posts)
            {
                Box(st,new(p.X,1.048f,p.Y),new(.236f,.070f,.236f),new Color("9e7852"));
                if(p.Y==-s||p.Y==s&&Mathf.Abs(p.X)>2.1f)
                    Box(st,new(p.X,.83f,p.Y+Mathf.Sign(p.Y)*.105f),new(.055f,.060f,.025f),new Color("64462e"));
            }
        }
        var root = new Node3D { Name = "Yard" };
        root.AddChild(new MeshInstance3D { Mesh = st.Commit(), MaterialOverride = _mat });
        var body = new StaticBody3D { Name = "Solid", CollisionLayer = 1, CollisionMask = 0 };
        foreach (var b in boxes) body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = b.s }, Position = b.c });
        root.AddChild(body);
        return root;
    }

    void AddVillage(int i, int j, float cx, float cz, float relief, int huts, ClusterKind kind)
    {
        var node = new Node3D { Name = $"Village_{i}_{j}", Position = new Vector3(cx - (float)WorldOrigin.X, 0, cz - (float)WorldOrigin.Z) };
        ulong vh = Hash((ulong)(uint)WorldSeedManager.Current ^ 0x5BE0CD19137E2179UL, i, j);
        node.AddChild(Village(cx, cz, relief, huts, kind, vh, $"c{i}:{j}", out var hutSpots));
        var track = VillageTrack(i, j, cx, cz, vh, out var trail, out var orchard);   // b93: out to the neighbouring village
        if (track != null) node.AddChild(track);
        AddVillageEntrances(node, i, j, new Vector2(cx, cz), kind, hutSpots);
        VillageTrees(node, new Vector2(cx, cz), vh, trail, orchard);
        AddRestSpot(node, new Vector2(cx, cz), kind, hutSpots, vh);
        AddVillageWaymarks(node, new Vector2(cx, cz), kind, hutSpots);
        AddChild(node);
        _villages[new Vector2I(i, j)] = node;
    }

    /// <summary>Builds villages around the player, one or two per call so a frame never stalls.</summary>
    void TickVillages(Vector3 p)
    {
        float ox = (float)WorldOrigin.X, oz = (float)WorldOrigin.Z;
        int ci = Mathf.FloorToInt((p.X + ox) / ClusterTile), cj = Mathf.FloorToInt((p.Z + oz) / ClusterTile);
        if (ci == _lastCiV && cj == _lastCjV && _pendingV == 0) return;
        _lastCiV = ci; _lastCjV = cj;
        int span = Mathf.CeilToInt(ClusterRadius / ClusterTile);
        int budget = 1;
        _pendingV = 0;
        for (int j = cj - span; j <= cj + span; j++)
            for (int i = ci - span; i <= ci + span; i++)
            {
                var key = new Vector2I(i, j);
                if (_villages.ContainsKey(key)) continue;
                if (budget <= 0) { _pendingV++; continue; }
                budget--;
                _villages[key] = null;
                if (!ClusterSpot(i, j, out float cx, out float cz, out float relief, out int huts, out ClusterKind kind, out _)) continue;
                AddVillage(i, j, cx, cz, relief, huts, kind);
            }
        var drop = new List<Vector2I>();
        foreach (var k in _villages.Keys)
            if (Mathf.Abs(k.X - ci) > span + 1 || Mathf.Abs(k.Y - cj) > span + 1) drop.Add(k);
        foreach (var k in drop) { _villages[k]?.QueueFree(); _villages.Remove(k); _fords.Remove(k); DropEntranceLinks(k); }
    }

    /// <summary>Villages move with the floating origin like the ruins do.</summary>
    void RebaseVillages()
    {
        foreach (var kv in _villages)
        {
            var k = kv.Key;
            if (!ClusterSpot(k.X, k.Y, out float cx, out float cz, out _, out _, out _, out _)) continue;
            if (kv.Value != null && GodotObject.IsInstanceValid(kv.Value))
                kv.Value.Position = new Vector3(cx - (float)WorldOrigin.X, 0, cz - (float)WorldOrigin.Z);
        }
    }
}
