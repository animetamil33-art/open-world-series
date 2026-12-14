using Godot;

namespace OpenWorldSeries;

/// <summary>
/// Existing ocean plane, with layered waves and a texture-free Compatibility shader.
/// Coastal tint uses the existing square terrain footprint, not sampled bathymetry.
/// No terrain, water level, collision, placement or save changes.
/// </summary>
public partial class WaterGenerator : MeshInstance3D
{
    private ShaderMaterial _mat;
    private bool _expanded;

    public static WaterGenerator Create()
    {
        float outer = WorldSeedManager.GeneratorVersion>=2?840f:WorldSettings.WorldSize * 1.4f;
        bool depthShading = WorldSeedManager.GeneratorVersion >= 10;
        var node = new WaterGenerator
        {
            _expanded = WorldSeedManager.GeneratorVersion>=2,
            Position = new Vector3(0, WorldSettings.WaterY, 0),
            ExtraCullMargin = 0.35f,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        if (depthShading)
        {
            // the open sea shades by the real bed depth, the same way the rivers do, so the beach
            // shallows read pale instead of one flat blue
            node._outer = outer;
            node._grid = new ArrayMesh();
            node.Rebuild();
            node.Mesh = node._grid;
        }
        else
        {
            node.Mesh = new PlaneMesh { Size = new Vector2(outer * 2f, outer * 2f), SubdivideWidth = 48, SubdivideDepth = 48 };
        }
        node._mat = new ShaderMaterial { Shader = new Shader { Code = OceanShader } };
        node._mat.SetShaderParameter("island_half_size", WorldSettings.WorldSize * 0.5f);
        node._mat.SetShaderParameter("legacy_square_coast",node._expanded?0f:1f);
        node._mat.SetShaderParameter("depth_shading", depthShading ? 1f : 0f);
        node.MaterialOverride = node._mat;
        All.Add(node);
        return node;
    }

    // ---- depth-shaded sea (generator 10 and later) ----
    const int SeaSeg = 112;         // 1680 m across in 15 m cells
    const float DepthRange = 12f;   // metres of water the colour ramp covers
    float _outer = 840f;
    ArrayMesh _grid;
    float[] _depth = new float[(SeaSeg + 1) * (SeaSeg + 1)];

    void SampleDepth()
    {
        float ex = _outer * 2f / SeaSeg;
        for (int iz = 0; iz <= SeaSeg; iz++)
            for (int ix = 0; ix <= SeaSeg; ix++)
            {
                float lx = Position.X - _outer + ix * ex, lz = Position.Z - _outer + iz * ex;
                float d = WorldSettings.WaterY - Gen10Terrain.Height(lx, lz);
                _depth[iz * (SeaSeg + 1) + ix] = Mathf.Clamp(d / DepthRange, 0f, 1f);
            }
    }

    /// <summary>Rebuilds the sea mesh colours. Called when the plane snaps to a new 42 m cell, not per frame.</summary>
    void Rebuild()
    {
        if (_grid == null) return;
        SampleDepth();
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        float ex = _outer * 2f / SeaSeg;
        void V(int ix, int iz)
        {
            st.SetNormal(Vector3.Up);
            st.SetUV(new Vector2(ix / (float)SeaSeg, iz / (float)SeaSeg));
            float d = _depth[iz * (SeaSeg + 1) + ix];
            st.SetColor(new Color(d, 0f, 0f, 1f));
            st.AddVertex(new Vector3(-_outer + ix * ex, 0f, -_outer + iz * ex));
        }
        for (int iz = 0; iz < SeaSeg; iz++)
            for (int ix = 0; ix < SeaSeg; ix++)
            {
                V(ix, iz); V(ix + 1, iz); V(ix + 1, iz + 1);
                V(ix, iz); V(ix + 1, iz + 1); V(ix, iz + 1);
            }
        _grid.ClearSurfaces();
        _grid.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, st.CommitToArrays());
    }

    /// <summary>Phase 6 water quality: 0 flat surface, 1 broad waves only,
    /// 2 full ripples. One uniform, no shader recompilation.</summary>
    public void SetQuality(int q) => _mat?.SetShaderParameter("detail_level", Mathf.Clamp(q, 0, 2));
    public bool Covers(Vector3 p)
    {
        float outer = _expanded?840f:WorldSettings.WorldSize * 1.4f;
        return Mathf.Abs(p.X-Position.X) <= outer && Mathf.Abs(p.Z-Position.Z) <= outer;
    }
    public override void _Process(double delta)
    {
        if(!_expanded)return;var cam=GetViewport().GetCamera3D();if(cam==null)return;
        var want=new Vector3(Mathf.Floor(cam.GlobalPosition.X/42)*42,WorldSettings.WaterY,Mathf.Floor(cam.GlobalPosition.Z/42)*42);
        if(want!=Position){Position=want;Rebuild();}
    }
    public float DetailLevel => _mat == null ? -1f : (float)_mat.GetShaderParameter("detail_level");
    public float DepthShading => _mat == null ? -1f : (float)_mat.GetShaderParameter("depth_shading");
    public static void SetDebugGreen(bool on) { foreach (var g in All) if (GodotObject.IsInstanceValid(g) && g._mat != null) g._mat.SetShaderParameter("debug_green", on ? 1f : 0f); }
    public string MaterialReport => _mat == null ? "none" : $"priority={_mat.RenderPriority} depth={( _mat.Shader != null && _mat.Shader.Code.Contains("depth_test_disabled") ? "OFF" : "on")}";
    public static readonly System.Collections.Generic.List<WaterGenerator> All = new();
    /// <summary>b147 diag: the stored bed depth (0..1 over 12 m) at a local position, as the shader sees it.</summary>
    public float Depth01At(float lx, float lz)
    {
        if (_depth == null) return -1f;
        float ex = _outer * 2f / SeaSeg, s = SeaSeg + 1;
        float fx = (lx - (Position.X - _outer)) / ex, fz = (lz - (Position.Z - _outer)) / ex;
        int ix = Mathf.Clamp(Mathf.FloorToInt(fx), 0, SeaSeg - 1), iz = Mathf.Clamp(Mathf.FloorToInt(fz), 0, SeaSeg - 1);
        float tx = Mathf.Clamp(fx - ix, 0f, 1f), tz = Mathf.Clamp(fz - iz, 0f, 1f);
        float a = Mathf.Lerp(_depth[iz * (int)s + ix], _depth[iz * (int)s + ix + 1], tx);
        float b = Mathf.Lerp(_depth[(iz + 1) * (int)s + ix], _depth[(iz + 1) * (int)s + ix + 1], tx);
        return Mathf.Lerp(a, b, tz);
    }

    private const string OceanShader = @"
shader_type spatial;
render_mode specular_schlick_ggx, cull_disabled;

uniform vec3 coastal_color : source_color = vec3(0.045, 0.64, 0.66);
uniform vec3 deep_color : source_color = vec3(0.035, 0.30, 0.64);
uniform float island_half_size = 210.0;
uniform float legacy_square_coast = 1.0;
uniform float wave_speed = 1.0;
uniform float detail_level = 2.0;   // Phase 6 quality: 0 flat, 1 broad waves, 2 full
uniform float depth_shading = 0.0;  // 1 on generator 10 and later: shade by the real bed depth in COLOR.r
uniform float debug_green = 0.0;    // b148 ownership test: paint the whole plane flat green
varying vec2 ocean_pos;
varying vec2 broad_slope;

void vertex() {
    ocean_pos = (MODEL_MATRIX * vec4(VERTEX,1.0)).xz;
    float t = TIME * wave_speed;
    if (detail_level >= 1.0) {
        float a = dot(ocean_pos, vec2(0.08, 0.035)) + t * 0.8;
        float b = dot(ocean_pos, vec2(-0.045, 0.065)) - t * 0.6;
        float c = dot(ocean_pos, vec2(0.14, -0.09)) + t * 1.1;
        VERTEX.y += sin(a) * 0.14 + sin(b) * 0.10 + sin(c) * 0.045;
        broad_slope = cos(a) * 0.14 * vec2(0.08, 0.035)
                    + cos(b) * 0.10 * vec2(-0.045, 0.065)
                    + cos(c) * 0.045 * vec2(0.14, -0.09);
    } else {
        broad_slope = vec2(0.0);
    }
}

void fragment() {
    float t = TIME * wave_speed;
    float view_distance = length(VERTEX);
    // Fine ripples are normal-only. Fade them before they become sub-pixel noise.
    float ripple_fade = 1.0 - smoothstep(65.0, 230.0, view_distance);
    // b147: a slow positional drift on the phase, so the trains stop being evenly spaced corduroy
    float drift = 0.6 * sin(ocean_pos.x * 0.017 + ocean_pos.y * 0.013 + 0.9);
    float r1 = dot(ocean_pos, vec2(0.9, 0.43)) + t * 1.1 + drift
             + 0.45 * sin(dot(ocean_pos, vec2(0.11, 0.07)) - t * 0.22);
    float r2 = dot(ocean_pos, vec2(-0.51, 0.8)) - t * 0.9 - drift * 0.7
             + 0.3 * sin(dot(ocean_pos, vec2(0.08, -0.13)) + t * 0.19);
    float rip = step(1.5, detail_level);
    vec2 ripple = (cos(r1) * vec2(0.035, 0.017)
                + cos(r2) * vec2(-0.012, 0.025)) * ripple_fade * rip;
    vec2 slope = broad_slope + ripple;
    vec3 world_normal = normalize(vec3(-slope.x, 1.0, -slope.y));
    // Render the underside too, with lighting facing the submerged viewer.
    if (!FRONT_FACING) world_normal = -world_normal;
    NORMAL = normalize((VIEW_MATRIX * vec4(world_normal, 0.0)).xyz);

    // The terrain really is a square mesh. This is a coastal color cue only,
    // never a claim of physical water depth or a newly carved shoreline.
    float coast_distance = max(abs(ocean_pos.x), abs(ocean_pos.y)) - island_half_size;
    float deep_mix = smoothstep(0.0, 34.0, max(coast_distance, 0.0));
    vec3 color = mix(coastal_color, deep_color, deep_mix);
    if (depth_shading > 0.5) {
        // same ramp as the river surface, so the beach shallows and the river shallows match
        float bed = COLOR.r * 12.0;
        vec3 shallow = vec3(0.62, 0.86, 0.85);
        vec3 mid = vec3(0.32, 0.64, 0.78);
        vec3 deep = vec3(0.12, 0.40, 0.62);
        color = mix(shallow, mid, smoothstep(0.12, 0.85, bed));
        color = mix(color, deep, smoothstep(1.1, 3.6, bed));
        // white water where the bed comes up to the surface: a foam line along the waterline
        float band = 1.0 - smoothstep(0.02, 0.20, bed);
        float wash = smoothstep(0.15, 0.95, 0.5 + 0.5 * sin(ocean_pos.x * 0.42 + ocean_pos.y * 0.33 - t * 1.1));
        color = mix(color, vec3(1.0, 1.0, 1.0), band * (0.30 + 0.25 * wash));
    }
    // b147: the sky tint is gated by distance as well as angle, so near water keeps its colour and only
    // the far water goes pale instead of the whole surface going milky
    float fresnel = pow(1.0 - clamp(dot(NORMAL, VIEW), 0.0, 1.0), 6.0);
    float far = smoothstep(45.0, 260.0, view_distance);
    color = mix(color, vec3(0.32, 0.73, 0.89), fresnel * 0.28 * far);
    color += (sin(r1) * sin(r2)) * 0.006 * ripple_fade * rip;

    // Narrow, broken edge highlights without a depth texture or screen reads.
    float edge_wave = sin(ocean_pos.x * 0.37 + ocean_pos.y * 0.29 - t * 0.9);
    float edge = 1.0 - smoothstep(0.25, 1.5, abs(coast_distance - 0.35 - edge_wave * 0.25));
    float broken = smoothstep(-0.2, 0.7, sin(ocean_pos.x * 0.8 - ocean_pos.y * 0.6 + t));
    float foam = edge * (0.18 + broken * 0.32) * legacy_square_coast;
    float crest = smoothstep(0.84, 0.94, sin(dot(ocean_pos,vec2(0.22,0.13))-t*.6)) * smoothstep(0.35,0.85,sin(dot(ocean_pos,vec2(-.09,.24))+t*.35));
    crest *= (1.0-smoothstep(45.0,180.0,view_distance))*.17*step(.5,detail_level);
    color=mix(color,vec3(.68,.94,1.0),crest);
    ALBEDO = mix(color, vec3(0.83, 0.96, 0.94), foam);
    ROUGHNESS = mix(0.26 + 0.045 * sin(r2) * ripple_fade * rip, 0.65, foam);
    SPECULAR = 0.35;
    if (debug_green > 0.5) { ALBEDO = vec3(0.0, 1.0, 0.0); }
    METALLIC = 0.0;
    // Opaque surface: no costly transparent sorting, refraction or screen-space reflection.
}
";
}
