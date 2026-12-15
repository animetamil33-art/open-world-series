using Godot;
using System;

namespace OpenWorldSeries;

/// <summary>Generator 10 water: one mesh per terrain tile on the same lattice as the ground. A quad is
/// drawn when any of its corners carries water; corners that are dry drop to the ground height, so the
/// sheet always ends where the terrain rises through it instead of hanging off the mask edge.</summary>
public static class WaterSurface
{
    private static ShaderMaterial _mat;

    private static ShaderMaterial Mat()
    {
        if (_mat != null) return _mat;
        _mat = new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = @"shader_type spatial;
render_mode blend_mix,cull_disabled;
uniform vec3 shallow=vec3(0.62,0.86,0.85);uniform vec3 mid=vec3(0.32,0.64,0.78);uniform vec3 deep=vec3(0.12,0.40,0.62);
uniform float debug_red=0.0;
varying vec2 wp;
void vertex(){wp=VERTEX.xz;}
void fragment(){
 float d=clamp(UV.y,0.0,1.0)*6.0;
 vec3 c=mix(shallow,mid,smoothstep(0.12,0.85,d));c=mix(c,deep,smoothstep(1.1,3.6,d));
 // b95: seen from underneath the sheet is lit as a ceiling, not as a floor
 vec3 n=normalize(NORMAL);
 if(!FRONT_FACING){n=-n;c=mix(c,vec3(0.10,0.30,0.42),0.45);}
 NORMAL=n;
 // b147 phase 2: a moving wave normal, so the sun lays a highlight on the sheet instead of it reading
 // as flat glass, and the fresnel kept to a narrow grazing band so the near water stays blue.
 float t=TIME*0.9;
 vec2 k1=vec2(0.55,0.32); vec2 k2=vec2(-0.37,0.61);
 float ph1=dot(wp,k1)-t*1.1; float ph2=dot(wp,k2)-t*0.7;
 // b147: a third train at a non-harmonic angle and a slow amplitude drift, so the near field does not
 // read as evenly spaced corduroy bands.
 vec2 k3=vec2(0.21,-0.43);
 float ph3=dot(wp,k3)-t*0.53;
 float drift=0.75+0.25*sin(wp.x*0.037+wp.y*0.029+1.7);
 float amp=mix(0.05,0.15,smoothstep(0.0,1.2,d))*drift;
 vec3 wn=normalize(vec3((-cos(ph1)*k1.x-cos(ph2)*k2.x-cos(ph3)*k3.x*0.7)*amp, 1.0, (-cos(ph1)*k1.y-cos(ph2)*k2.y-cos(ph3)*k3.y*0.7)*amp));
 if(!FRONT_FACING) wn=-wn;
 NORMAL=normalize((VIEW_MATRIX*vec4(wn,0.0)).xyz);
 // b147: the fresnel is gated by distance as well as angle, so only water far from the camera takes the
 // sky tint. Near water keeps its own colour instead of going milky across the whole frame.
 float f=pow(1.0-clamp(dot(NORMAL,VIEW),0.0,1.0),6.0);
 float far=smoothstep(45.0,260.0,length(VERTEX));
 c=mix(c,vec3(0.86,0.94,0.97),f*0.30*far);
 float band=1.0-smoothstep(0.03,0.22,d);
 float wash=0.55+0.45*sin(wp.x*0.55+wp.y*0.41-TIME*1.3);
 c=mix(c,vec3(1.0,1.0,1.0),band*(0.62+0.38*wash));
 if(debug_red>0.5){c=vec3(1.0,0.0,0.0);}ALBEDO=c;ALPHA=1.0;ROUGHNESS=mix(0.26,0.60,band*wash);METALLIC=0.0;SPECULAR=0.35;}
"
            }
        };
        return _mat;
    }

    public static MeshInstance3D BuildMain()
        => Build(-WorldSettings.WorldSize * 0.5f, -WorldSettings.WorldSize * 0.5f, WorldSettings.WorldSize, WorldSettings.WorldSize, WorldSettings.Segments, "Water");

    public static MeshInstance3D BuildChunk(int i, int j)
        => Gen10Terrain.AnyWater(i * 42f, j * 42f, i * 42f + 42f, j * 42f + 42f)
            ? Build(i * 42f, j * 42f, 42f, 42f, 28, $"Water_{i}_{j}")   // b95: 1.5 m cells, so the sheet hugs the bed
            : null;

    // b144: a water vertex that lands on dry ground is pushed down to the ground, never left floating.
    // The far ring samples WaterLevel on a 4.2 m grid, and on dry land that level is the smoothed land
    // height, which can sit above the real ground and paint an opaque sheet over a village.
    private static int _clamped, _emitted, _floating;
    /// <summary>b148 foam scoping: waterline crossing pairs the clip produced, i.e. the quads a one-cell
    /// foam band would need. Counted, never emitted.</summary>
    private static int _crossings;

    private static void Add(SurfaceTool st, float x, float y, float z, float dep)
    {
        _emitted++;
        if (Gen10Terrain.Signed(x, z) <= 0)
        {
            float gh = Gen10Terrain.Height(x, z);
            if (y > gh + 0.005f) { y = gh; _clamped++; }
            if (y > gh + 0.05f) _floating++;
        }
        st.SetNormal(Vector3.Up);
        st.SetUV(new Vector2(0.5f, Mathf.Clamp(dep / 6.0f, 0f, 1f)));
        st.AddVertex(new Vector3(x, y, z));
    }

    /// <summary>b144: counts for the build that just finished: vertices emitted, pushed down to the ground,
    /// and still more than 5 cm above dry ground (must be zero).</summary>
    /// <summary>b147 diag: paint the sheet flat red so a frame can prove which renderer owns a pixel.</summary>
    public static void SetDebugRed(bool on) => Mat().SetShaderParameter("debug_red", on ? 1f : 0f);
    public static (int emitted, int clamped, int floating) LastCounts => (_emitted, _clamped, _floating);

    public static void ResetCounts() { _emitted = _clamped = _floating = 0; }

    // ---- b149 shoreline foam -------------------------------------------------------------------------
    // The clip already finds the two points where a quad crosses the waterline. Those two points are the
    // shoreline; the band is one quad extruded from them into the water. Its own surface, own material, own
    // draw call, no per-frame CPU work, and the width grows with view distance in the vertex shader so the
    // band still reads at the coast instead of thinning to a hairline.
    private static int _foamQuads;
    /// <summary>HDR albedo scale for the foam. Main.cs runs the world at TonemapExposure 0.40-0.48 with a
    /// Linear tonemapper, so 1/0.40 = 2.5 is the smallest scale that still saturates to white at the dimmest
    /// exposure of the day.</summary>
    private const float Scale = 2.5f;
    private static bool _surfaceReported;
    private static StandardMaterial3D _foamRiver, _foamLake, _foamSea;

    public static int FoamQuads => _foamQuads;
    public static void ResetFoamCount() { _foamQuads = 0; }

    private static StandardMaterial3D FoamMat(int kind)
    {
        if (kind == 0) return _foamRiver ??= MakeFoam(0.50f, 0.010f, 2.4f, 1.00f);
        if (kind == 1) return _foamLake ??= MakeFoam(0.65f, 0.012f, 3.0f, 0.90f);
        return _foamSea ??= MakeFoam(0.85f, 0.014f, 3.8f, 0.80f);
    }

    private static StandardMaterial3D MakeFoam(float w, float gain, float cap, float bright)
    {
        // b150: a plain material, not a custom shader. Two custom shader attempts on this surface rendered
        // nothing at all in the Compatibility renderer while a plain StandardMaterial3D drew it, so the band
        // is drawn by the path that is proven and the fade rides in the vertex colour alpha.
        var mat = new StandardMaterial3D
        {
            // b150: the world runs TonemapMode Linear at exposure 0.40-0.48 (Main.cs), so a plain white
            // unshaded surface renders 184 grey, not white - that grey is the "concrete kerb". The albedo is
            // scaled above 1 so the band lands at pure white whatever the time of day, and the inner vertex
            // colour is divided by the same factor so it still lands exactly on the water's shallow colour.
            AlbedoColor = new Color(Scale, Scale, Scale, 1f),
            VertexColorUseAsAlbedo = true,
            Transparency = BaseMaterial3D.TransparencyEnum.Disabled,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            DisableReceiveShadows = true,
        };
        mat.ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded;
        GD.Print($"OWSFOAMMAT fog={mat.DisableFog} shading={mat.ShadingMode} albedo={mat.AlbedoColor} vertexAlbedo={mat.VertexColorUseAsAlbedo} transparency={mat.Transparency} cull={mat.CullMode}");
        return mat;
    }

    /// <summary>b150: one foam band segment, on the WATER side of the waterline. a and b are the waterline
    /// crossing points; (wx,wz) is a point KNOWN TO BE IN THE WATER, used only to pick the inward direction.</summary>
    private static void FoamQuad(SurfaceTool fs, float ax, float ay, float az, float bx, float by, float bz,
        float wx, float wz, float width, float wetDepth = 0.6f)
    {
        float dx = bx - ax, dz = bz - az;
        float len = Mathf.Sqrt(dx * dx + dz * dz);
        if (len < 1e-4f) return;
        dx /= len; dz /= len;
        float inx = -dz, inz = dx;
        float mx = (ax + bx) * 0.5f, mz = (az + bz) * 0.5f;
        // one rule, no sign convention: (wx,wz) is a point known to be in the water, and the band always
        // points at it. Every caller passes a wet point.
        if (inx * (wx - mx) + inz * (wz - mz) < 0f) { inx = -inx; inz = -inz; }
        // b150: no dropped quads. Width and edge brightness ride two smooth seeded fields, so the band thins,
        // thickens and dims gradually along the shore instead of vanishing in rectangular gaps.
        // distance gate: the band's width is scaled by how far the camera is, so it holds a roughly constant
        // width on screen. Without this the foreground is a road and the far shore is a hairline.
        float dist = CameraDistance(ax, ay, az);
        // superlinear in distance: narrow close up (so the foreground is a highlight, not a road) and wider far
        // away (so a distant shore still reads). A linear gate cannot do both with one floor and one cap.
        float dk = Mathf.Clamp(Mathf.Pow(dist / 12f, 2.4f), 0.28f, 4.0f);
        width *= dk;
        float wA = width * (0.70f + 0.60f * BandField(ax, az));
        float wB = width * (0.70f + 0.60f * BandField(bx, bz));
        // break-up with true gaps: the waterline row's strength goes all the way to zero where the field is
        // low, so some stretches have no foam at all, and back to 1 where it is high. Smooth, so a gap fades
        // in and out instead of ending in a straight edge.
        float bA = Mathf.SmoothStep(0.25f, 0.70f, EdgeField(ax, az));
        float bB = Mathf.SmoothStep(0.25f, 0.70f, EdgeField(bx, bz));
        // foam pools on the shallow side: the local water depth under the band brightens or damps it, which is
        // what lets one bank carry a stronger line than the other without a second noise field.
        float sh = Mathf.Clamp(1.05f - wetDepth * 0.5f, 0.60f, 1.0f);
        float eA = bA * sh, eB = bB * sh;
        const float lift = 0.03f;                            // coplanar with the sheet would z-fight and lose
        var shallow = new Color(0.62f / Scale, 0.86f / Scale, 0.85f / Scale, 1f);   // the water shader's shallow
        // colour, divided by the HDR albedo scale so the inner edge renders identical to the water
        void V(float x, float y, float z, Color c)
        {
            fs.SetNormal(new Vector3(inx, 0f, inz));
            fs.SetUV(new Vector2(0f, 0f));
            fs.SetColor(c);
            fs.AddVertex(new Vector3(x, y, z));
        }
        // three rows across the band: waterline (pure white), 40 percent in (still white), inner edge (shallow
        // water colour). The white core is held over the outer 40 percent, then blends into the water.
        float ax0 = ax + inx * wA * 0.12f, az0 = az + inz * wA * 0.12f;
        float bx0 = bx + inx * wB * 0.12f, bz0 = bz + inz * wB * 0.12f;
        float ax1 = ax + inx * wA, az1 = az + inz * wA;
        float bx1 = bx + inx * wB, bz1 = bz + inz * wB;
        // colour runs from the shallow water colour (invisible over water, a true gap) to pure white
        var cA = shallow.Lerp(Colors.White, eA);
        var cB = shallow.Lerp(Colors.White, eB);
        // 0.85 at the middle ring: below the ~0.85 saturation threshold of the 2.5 HDR albedo, so every
        // vertex past this ring is a gradient that never reaches white. The white core is thin by construction
        // and the band can stay wide enough to read at distance without becoming a road up close.
        var mid = new Color(0.85f, 0.85f, 0.85f, 1f);
        var cA0 = shallow.Lerp(mid, eA);
        var cB0 = shallow.Lerp(mid, eB);
        // outer strip: waterline row -> 40 percent row
        V(ax, ay + lift, az, cA); V(bx, by + lift, bz, cB); V(bx0, by + lift, bz0, cB0);
        V(ax, ay + lift, az, cA); V(bx0, by + lift, bz0, cB0); V(ax0, ay + lift, az0, cA0);
        // inner strip: 40 percent row -> inner edge in the shallow water colour
        V(ax0, ay + lift, az0, cA0); V(bx0, by + lift, bz0, cB0); V(bx1, by + lift, bz1, shallow);
        V(ax0, ay + lift, az0, cA0); V(bx1, by + lift, bz1, shallow); V(ax1, ay + lift, az1, shallow);
        _foamQuads++;
    }

    /// <summary>Distance from the active camera to a point, used to gate the band's width by screen scale.</summary>
    private static float CameraDistance(float x, float y, float z)
    {
        var tree = Engine.GetMainLoop() as SceneTree;
        var cam = tree?.Root?.GetViewport()?.GetCamera3D();
        if (cam == null) return 12f;
        return cam.GlobalPosition.DistanceTo(new Vector3(x, y, z));
    }

    /// <summary>Smooth 0..1 field over the world, two sine octaves, for the band's width.</summary>
    private static float BandField(float x, float z)
    {
        float a = 0.5f + 0.5f * Mathf.Sin(0.62f * x + 0.41f * z + 2.1f);
        float b = 0.5f + 0.5f * Mathf.Sin(1.90f * x - 1.30f * z + 0.7f);
        return Mathf.Clamp(a * 0.65f + b * 0.35f, 0f, 1f);
    }

    /// <summary>Smooth 0..1 field over the world, for the band's edge brightness.</summary>
    private static float EdgeField(float x, float z)
    {
        float a = 0.5f + 0.5f * Mathf.Sin(0.37f * x - 0.53f * z + 4.4f);
        float b = 0.5f + 0.5f * Mathf.Sin(1.10f * x + 0.90f * z + 1.3f);
        return Mathf.Clamp(a * 0.7f + b * 0.3f, 0f, 1f);
    }

    /// <summary>b150: give the water mesh its two materials per surface. MaterialOverride on the node would
    /// override BOTH surfaces and the foam would be painted with the water shader, which is exactly how the
    /// first b149 build drew a band nobody could see.</summary>
    private static Mesh AttachFoam(Mesh water, SurfaceTool fs, bool hasFoam, int kind)
    {
        if (water is not ArrayMesh am) return water;
        am.SurfaceSetMaterial(0, Mat());
        if (fs == null || !hasFoam) return am;
        if (System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--owsnofoam") >= 0) return am;   // reference frame: water only
        am.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, fs.CommitToArrays());
        am.SurfaceSetMaterial(am.GetSurfaceCount() - 1, FoamMat(kind));
        if (System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--owsfoamdebug") >= 0)
        {
            var dbg = new StandardMaterial3D { AlbedoColor = new Color(1f, 0f, 1f), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, CullMode = BaseMaterial3D.CullModeEnum.Disabled, VertexColorUseAsAlbedo = false, DisableFog = true };
            am.SurfaceSetMaterial(am.GetSurfaceCount() - 1, dbg);
        }
        // b150: the foam surface's own geometry, so an empty or degenerate surface cannot pass as built
        {
            var arr = fs.CommitToArrays();
            var v = (Vector3[])arr[(int)Mesh.ArrayType.Vertex];
            var box = new Aabb(); bool first = true;
            foreach (var p3 in v) { if (first) { box = new Aabb(p3, Vector3.Zero); first = false; } else box = box.Expand(p3); }
            GD.Print($"OWSFOAMB {am.GetSurfaceCount() - 1} verts={(v.Length > 0 ? v.Length : 0)} box={box.Position}..{box.End} first={(v.Length > 0 ? v[0] : Vector3.Zero)}");
        }
        if (!_surfaceReported)
        {
            _surfaceReported = true;
            for (int i = 0; i < am.GetSurfaceCount(); i++)
            {
                var code = (am.SurfaceGetMaterial(i) as ShaderMaterial)?.Shader?.Code ?? "";
                string which = code.Contains("debug_red") ? "water" : code.Contains("base_width") ? "foam" : "unknown";
                GD.Print($"OWSURFACES kind={kind} surface={i} of={am.GetSurfaceCount()} material={which}");
            }
        }
        return am;
    }

    private const string FoamShader = @"
shader_type spatial;
render_mode blend_mix, cull_disabled, unshaded;

uniform vec3 foam_colour : source_color = vec3(0.96, 0.99, 1.0);
uniform float brightness = 1.0;
varying vec2 fuv;

void vertex() { fuv = UV; }

void fragment() {
    float e = clamp(fuv.x, 0.0, 1.0);
    float core = 1.0 - smoothstep(0.30, 1.0, e);
    ALBEDO = foam_colour;
    ALPHA = clamp(core * brightness, 0.0, 1.0);
}
";   private static void Emit(SurfaceTool st, SurfaceTool fs, float baseW, float x0, float z0, float ex, float ez,
        int[] ax, int[] az, float[,] lvl, float[,] sd, float[,] dp, int k, int kn, int kp)
    {
        int i0 = ax[k], j0 = az[k], in1 = ax[kn], jn1 = az[kn], ip1 = ax[kp], jp1 = az[kp];
        float t1 = sd[i0, j0] / (sd[i0, j0] - sd[in1, jn1]);
        float t2 = sd[i0, j0] / (sd[i0, j0] - sd[ip1, jp1]);
        Add(st, x0 + i0 * ex, lvl[i0, j0], z0 + j0 * ez, dp[i0, j0]);
        Add(st, x0 + (i0 + (in1 - i0) * t1) * ex, Mathf.Lerp(lvl[i0, j0], lvl[in1, jn1], t1), z0 + (j0 + (jn1 - j0) * t1) * ez, 0f);
        Add(st, x0 + (i0 + (ip1 - i0) * t2) * ex, Mathf.Lerp(lvl[i0, j0], lvl[ip1, jp1], t2), z0 + (j0 + (jp1 - j0) * t2) * ez, 0f);
        if (fs != null)
        {
            float x1 = x0 + (i0 + (in1 - i0) * t1) * ex, z1 = z0 + (j0 + (jn1 - j0) * t1) * ez;
            float y1 = Mathf.Lerp(lvl[i0, j0], lvl[in1, jn1], t1);
            float x2 = x0 + (i0 + (ip1 - i0) * t2) * ex, z2 = z0 + (j0 + (jp1 - j0) * t2) * ez;
            float y2 = Mathf.Lerp(lvl[i0, j0], lvl[ip1, jp1], t2);
            FoamQuad(fs, x1, y1, z1, x2, y2, z2, x0 + i0 * ex, z0 + j0 * ez, baseW, dp[i0, j0]);
        }
    }

    /// <summary>b96: the water sheet out past the 4-tile block, in one mesh, on a 4.2 m grid (10 cells per
    /// 42 m tile) so its cells line up exactly with the block it surrounds. The block itself is left out.</summary>
    public static MeshInstance3D BuildFarRing(int ti, int tj, out long buildMs)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        const int seg = 170;                       // 714 m / 4.2 m: 8 tiles out each way plus the block
        const int hole0 = 40, hole1 = 130;         // cells 40..130 are the 378 m block: 168 m in, 378 m wide
        float x0 = (ti - 8) * 42f, z0 = (tj - 8) * 42f;
        var mi = Build(x0, z0, 714f, 714f, seg, "WaterFar", hole0, hole1);
        buildMs = sw.ElapsedMilliseconds;
        return mi;
    }

    /// <summary>b96: the same ring sheet, built a band of rows at a time so no single frame pays for it.
    /// Sampling is the expensive part; the caller ticks this once per frame and gets the mesh when it ends.</summary>
    public static System.Collections.Generic.IEnumerable<int> BuildFarRingSteps(int ti, int tj, System.Action<MeshInstance3D> onDone)
    {
        const int seg = 170;                       // 714 m / 4.2 m: 8 tiles out each way plus the block
        const int hole0 = 40, hole1 = 130;         // cells 40..130 are the 378 m block
        float x0 = (ti - 8) * 42f, z0 = (tj - 8) * 42f;
        float ex = 714f / seg, ez = ex;
        int n = seg + 1;
        var lvl = new float[n, n];
        var sd = new float[n, n];
        var dp = new float[n, n];
        for (int iz = 0; iz < n; iz++)
        {
            float z = z0 + iz * ez;
            for (int ix = 0; ix < n; ix++)
            {
                float x = x0 + ix * ex;
                lvl[ix, iz] = Gen10Terrain.WaterLevel(x, z);
                float gh2 = (float)Gen10Terrain.Height(x, z);
                sd[ix, iz] = Mathf.Min((float)Gen10Terrain.Signed(x, z), lvl[ix, iz] - gh2);
                dp[ix, iz] = Mathf.Max(0f, lvl[ix, iz] - gh2);
            }
            if ((iz & 7) == 7) yield return 1;
        }

        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        var fs = new SurfaceTool();
        fs.Begin(Mesh.PrimitiveType.Triangles);
        float baseW = 1.30f;              // b150 sea band
        int foam0 = _foamQuads;
        int quads = 0;
        var px = new float[8]; var pz = new float[8]; var py = new float[8]; var pd = new float[8];
        int[] ci = { 0, 1, 1, 0 };
        int[] cj = { 0, 0, 1, 1 };
        for (int iz = 0; iz < seg; iz++)
            for (int ix = 0; ix < seg; ix++)
            {
                if (hole0 >= 0 && ix >= hole0 && ix < hole1 && iz >= hole0 && iz < hole1) continue;
                int[] ax = { ix, ix + 1, ix + 1, ix };
                int[] az = { iz, iz, iz + 1, iz + 1 };
                int pos = 0;
                for (int k = 0; k < 4; k++) if (sd[ax[k], az[k]] > 0) pos++;
                if (pos == 0) continue;

                if (pos == 4)
                {
                    // b95: a quad that is fully wet can still have the bed rising through its middle
                    float mcx = x0 + (ix + 0.5f) * ex, mcz = z0 + (iz + 0.5f) * ez;
                    float mcl = Gen10Terrain.WaterLevel(mcx, mcz), mcb = Gen10Terrain.Height(mcx, mcz);
                    if (mcb > mcl - 0.02f) continue;
                    Add(st, x0 + ax[0] * ex, lvl[ax[0], az[0]], z0 + az[0] * ez, dp[ax[0], az[0]]);
                    Add(st, x0 + ax[1] * ex, lvl[ax[1], az[1]], z0 + az[1] * ez, dp[ax[1], az[1]]);
                    Add(st, x0 + ax[2] * ex, lvl[ax[2], az[2]], z0 + az[2] * ez, dp[ax[2], az[2]]);
                    Add(st, x0 + ax[0] * ex, lvl[ax[0], az[0]], z0 + az[0] * ez, dp[ax[0], az[0]]);
                    Add(st, x0 + ax[2] * ex, lvl[ax[2], az[2]], z0 + az[2] * ez, dp[ax[2], az[2]]);
                    Add(st, x0 + ax[3] * ex, lvl[ax[3], az[3]], z0 + az[3] * ez, dp[ax[3], az[3]]);
                    quads++;
                    continue;
                }

                if (pos == 2 && sd[ax[0], az[0]] > 0 && sd[ax[2], az[2]] > 0 || pos == 2 && sd[ax[1], az[1]] > 0 && sd[ax[3], az[3]] > 0)
                {
                    for (int k = 0; k < 4; k++)
                    {
                        if (sd[ax[k], az[k]] <= 0) continue;
                        Emit(st, fs, baseW, x0, z0, ex, ez, ax, az, lvl, sd, dp, k, (k + 1) % 4, (k + 3) % 4);
                    }
                    quads++;
                    continue;
                }

                int m = 0;
                for (int k = 0; k < 4; k++)
                {
                    int k2 = (k + 1) % 4;
                    int i0 = ax[k], j0 = az[k], i1 = ax[k2], j1 = az[k2];
                    if (sd[i0, j0] > 0)
                    {
                        px[m] = x0 + i0 * ex; pz[m] = z0 + j0 * ez; py[m] = lvl[i0, j0]; pd[m] = dp[i0, j0]; m++;
                    }
                    if ((sd[i0, j0] > 0) != (sd[i1, j1] > 0))
                    {
                        float t = sd[i0, j0] / (sd[i0, j0] - sd[i1, j1]);
                        px[m] = x0 + (i0 + (i1 - i0) * t) * ex;
                        pz[m] = z0 + (j0 + (j1 - j0) * t) * ez;
                        py[m] = Mathf.Lerp(lvl[i0, j0], lvl[i1, j1], t); pd[m] = 0f; m++;
                    }
                }
                if (m < 3) continue;
                _crossings += (m - pos);
                // b149: recompute this quad's two waterline crossings and lay one foam quad on them
                {
                    float fx0 = 0f, fz0 = 0f, fy0 = 0f, fx1 = 0f, fz1 = 0f, fy1 = 0f; int nx = 0;
                    for (int k = 0; k < 4 && nx < 2; k++)
                    {
                        int k2 = (k + 1) % 4;
                        int i0 = ax[k], j0 = az[k], i1 = ax[k2], j1 = az[k2];
                        if ((sd[i0, j0] > 0) == (sd[i1, j1] > 0)) continue;
                        float tt = sd[i0, j0] / (sd[i0, j0] - sd[i1, j1]);
                        float cx2 = x0 + (i0 + (i1 - i0) * tt) * ex, cz2 = z0 + (j0 + (j1 - j0) * tt) * ez;
                        float cy2 = Mathf.Lerp(lvl[i0, j0], lvl[i1, j1], tt);
                        if (nx == 0) { fx0 = cx2; fz0 = cz2; fy0 = cy2; } else { fx1 = cx2; fz1 = cz2; fy1 = cy2; }
                        nx++;
                    }
                    if (nx == 2)
                    {
                        float dcx = 0f, dcz = 0f; int nd = 0;
                        for (int k = 0; k < 4; k++) if (sd[ax[k], az[k]] > 0) { dcx += x0 + ax[k] * ex; dcz += z0 + az[k] * ez; nd++; }
                        if (nd > 0 && fs != null) FoamQuad(fs, fx0, fy0, fz0, fx1, fy1, fz1, dcx / nd, dcz / nd, baseW);
                    }
                }
                for (int k = 1; k + 1 < m; k++)
                {
                    Add(st, px[0], py[0], pz[0], pd[0]);
                    Add(st, px[k], py[k], pz[k], pd[k]);
                    Add(st, px[k + 1], py[k + 1], pz[k + 1], pd[k + 1]);
                }
                quads++;
            }
        GD.Print($"OWSRINGCLAMP farRing quads={quads} emitted={_emitted} clamped={_clamped} floating={_floating} crossings={_crossings}");
        _crossings = 0;   // per build, so the number is never cumulative
        if (quads == 0) { onDone(null); yield break; }
        bool hasFoam = _foamQuads > foam0;
        onDone(new MeshInstance3D
        {
            Name = "WaterFar",
            Mesh = AttachFoam(st.Commit(), fs, hasFoam, 2),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
        GD.Print($"OWSFOAM farRing quads={_foamQuads - foam0} tris={(_foamQuads - foam0) * 4} width={baseW:F2}");
    }

    private static MeshInstance3D Build(float x0, float z0, float sizeX, float sizeZ, int seg, string name,
        int hole0 = -1, int hole1 = -1)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        var fs = new SurfaceTool();
        fs.Begin(Mesh.PrimitiveType.Triangles);
        float baseW = 0.45f;              // b150 river band: capped so the foreground never reads as a road
        int foam0 = _foamQuads;
        float ex = sizeX / seg, ez = sizeZ / seg;
        int n = seg + 1;
        var lvl = new float[n, n];
        var sd = new float[n, n];
        var dp = new float[n, n];
        for (int iz = 0; iz < n; iz++)
            for (int ix = 0; ix < n; ix++)
            {
                float x = x0 + ix * ex, z = z0 + iz * ez;
                lvl[ix, iz] = Gen10Terrain.WaterLevel(x, z);
                // b148: wet means the mask says channel AND the ground is really below the surface, so the
                // polygon clip lands on the true waterline instead of the mask's zero.
                float gh = (float)Gen10Terrain.Height(x, z);
                sd[ix, iz] = Mathf.Min((float)Gen10Terrain.Signed(x, z), lvl[ix, iz] - gh);
                // the tint follows the real bed under the drawn surface, not the channel metric
                dp[ix, iz] = Mathf.Max(0f, lvl[ix, iz] - gh);
            }

        int quads = 0;
        var px = new float[8]; var pz = new float[8]; var py = new float[8]; var pd = new float[8];
        int[] ci = { 0, 1, 1, 0 };
        int[] cj = { 0, 0, 1, 1 };
        for (int iz = 0; iz < seg; iz++)
            for (int ix = 0; ix < seg; ix++)
            {
                if (hole0 >= 0 && ix >= hole0 && ix < hole1 && iz >= hole0 && iz < hole1) continue;
                int[] ax = { ix, ix + 1, ix + 1, ix };
                int[] az = { iz, iz, iz + 1, iz + 1 };
                int pos = 0;
                for (int k = 0; k < 4; k++) if (sd[ax[k], az[k]] > 0) pos++;
                if (pos == 0) continue;

                if (pos == 4)
                {
                    // b95: a quad that is fully wet can still have the bed rising through its middle
                    float mcx = x0 + (ix + 0.5f) * ex, mcz = z0 + (iz + 0.5f) * ez;
                    float mcl = Gen10Terrain.WaterLevel(mcx, mcz), mcb = Gen10Terrain.Height(mcx, mcz);
                    if (mcb > mcl - 0.02f) continue;
                    Add(st, x0 + ax[0] * ex, lvl[ax[0], az[0]], z0 + az[0] * ez, dp[ax[0], az[0]]);
                    Add(st, x0 + ax[1] * ex, lvl[ax[1], az[1]], z0 + az[1] * ez, dp[ax[1], az[1]]);
                    Add(st, x0 + ax[2] * ex, lvl[ax[2], az[2]], z0 + az[2] * ez, dp[ax[2], az[2]]);
                    Add(st, x0 + ax[0] * ex, lvl[ax[0], az[0]], z0 + az[0] * ez, dp[ax[0], az[0]]);
                    Add(st, x0 + ax[2] * ex, lvl[ax[2], az[2]], z0 + az[2] * ez, dp[ax[2], az[2]]);
                    Add(st, x0 + ax[3] * ex, lvl[ax[3], az[3]], z0 + az[3] * ez, dp[ax[3], az[3]]);
                    // b150: a fully wet cell whose neighbour is fully dry carries the shoreline on their shared
                    // edge. Without this the band only appears where a quad edge happens to cross, which is why
                    // the first build had 29 quads on a whole lake tile and read as nothing.
                    for (int n2 = 0; n2 < 4; n2++)
                    {
                        int jx = ix + (n2 == 2 ? -1 : n2 == 3 ? 1 : 0);
                        int jz = iz + (n2 == 0 ? -1 : n2 == 1 ? 1 : 0);
                        if (jx < 0 || jz < 0 || jx >= seg || jz >= seg) continue;
                        int[] bxx = { jx, jx + 1, jx + 1, jx }, bzz = { jz, jz, jz + 1, jz + 1 };
                        int p2 = 0; for (int k = 0; k < 4; k++) if (sd[bxx[k], bzz[k]] > 0) p2++;
                        if (p2 != 0) continue;
                        int i1x, i1z, i2x, i2z;
                        if (n2 == 0) { i1x = ix; i1z = iz; i2x = ix + 1; i2z = iz; }
                        else if (n2 == 1) { i1x = ix; i1z = iz + 1; i2x = ix + 1; i2z = iz + 1; }
                        else if (n2 == 2) { i1x = ix; i1z = iz; i2x = ix; i2z = iz + 1; }
                        else { i1x = ix + 1; i1z = iz; i2x = ix + 1; i2z = iz + 1; }
                        // the neighbour is fully dry (p2 == 0), so this cell is the wet one: point the band at
                        // its centre. One rule, the same one every other caller uses.
                        float cxw = x0 + (ix + 0.5f) * ex, czw = z0 + (iz + 0.5f) * ez;   // wet cell centre
                        FoamQuad(fs, x0 + i1x * ex, lvl[i1x, i1z], z0 + i1z * ez,
                                     x0 + i2x * ex, lvl[i2x, i2z], z0 + i2z * ez, cxw, czw, baseW);
                    }
                    quads++;
                    continue;
                }

                if (pos == 2 && sd[ax[0], az[0]] > 0 && sd[ax[2], az[2]] > 0 || pos == 2 && sd[ax[1], az[1]] > 0 && sd[ax[3], az[3]] > 0)
                {
                    for (int k = 0; k < 4; k++)
                    {
                        if (sd[ax[k], az[k]] <= 0) continue;
                        Emit(st, fs, baseW, x0, z0, ex, ez, ax, az, lvl, sd, dp, k, (k + 1) % 4, (k + 3) % 4);
                    }
                    quads++;
                    continue;
                }

                int m = 0;
                for (int k = 0; k < 4; k++)
                {
                    int k2 = (k + 1) % 4;
                    int i0 = ax[k], j0 = az[k], i1 = ax[k2], j1 = az[k2];
                    if (sd[i0, j0] > 0)
                    {
                        px[m] = x0 + i0 * ex; pz[m] = z0 + j0 * ez; py[m] = lvl[i0, j0]; pd[m] = dp[i0, j0]; m++;
                    }
                    if ((sd[i0, j0] > 0) != (sd[i1, j1] > 0))
                    {
                        float t = sd[i0, j0] / (sd[i0, j0] - sd[i1, j1]);
                        px[m] = x0 + (i0 + (i1 - i0) * t) * ex;
                        pz[m] = z0 + (j0 + (j1 - j0) * t) * ez;
                        py[m] = Mathf.Lerp(lvl[i0, j0], lvl[i1, j1], t); pd[m] = 0f; m++;
                    }
                }
                if (m < 3) continue;
                _crossings += (m - pos);
                // b149: recompute this quad's two waterline crossings and lay one foam quad on them
                {
                    float fx0 = 0f, fz0 = 0f, fy0 = 0f, fx1 = 0f, fz1 = 0f, fy1 = 0f; int nx = 0;
                    for (int k = 0; k < 4 && nx < 2; k++)
                    {
                        int k2 = (k + 1) % 4;
                        int i0 = ax[k], j0 = az[k], i1 = ax[k2], j1 = az[k2];
                        if ((sd[i0, j0] > 0) == (sd[i1, j1] > 0)) continue;
                        float tt = sd[i0, j0] / (sd[i0, j0] - sd[i1, j1]);
                        float cx2 = x0 + (i0 + (i1 - i0) * tt) * ex, cz2 = z0 + (j0 + (j1 - j0) * tt) * ez;
                        float cy2 = Mathf.Lerp(lvl[i0, j0], lvl[i1, j1], tt);
                        if (nx == 0) { fx0 = cx2; fz0 = cz2; fy0 = cy2; } else { fx1 = cx2; fz1 = cz2; fy1 = cy2; }
                        nx++;
                    }
                    if (nx == 2)
                    {
                        float dcx = 0f, dcz = 0f; int nd = 0;
                        for (int k = 0; k < 4; k++) if (sd[ax[k], az[k]] > 0) { dcx += x0 + ax[k] * ex; dcz += z0 + az[k] * ez; nd++; }
                        if (nd > 0 && fs != null) FoamQuad(fs, fx0, fy0, fz0, fx1, fy1, fz1, dcx / nd, dcz / nd, baseW);
                    }
                }
                for (int k = 1; k + 1 < m; k++)
                {
                    Add(st, px[0], py[0], pz[0], pd[0]);
                    Add(st, px[k], py[k], pz[k], pd[k]);
                    Add(st, px[k + 1], py[k + 1], pz[k + 1], pd[k + 1]);
                }
                quads++;
            }
        if (quads == 0) return null;
        bool hasFoam = _foamQuads > foam0;
        if (hasFoam) GD.Print($"OWSFOAM {name} quads={_foamQuads - foam0} tris={(_foamQuads - foam0) * 4} width={baseW:F2}");
        return new MeshInstance3D
        {
            Name = name,
            Mesh = AttachFoam(st.Commit(), fs, hasFoam, 0),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
    }
}
