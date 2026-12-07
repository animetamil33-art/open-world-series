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
        var mesh = new PlaneMesh { Size = new Vector2(outer * 2f, outer * 2f), SubdivideWidth = 48, SubdivideDepth = 48 };
        var node = new WaterGenerator
        {
            Mesh = mesh,
            _expanded = WorldSeedManager.GeneratorVersion>=2,
            Position = new Vector3(0, WorldSettings.WaterY, 0),
            ExtraCullMargin = 0.35f,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        node._mat = new ShaderMaterial { Shader = new Shader { Code = OceanShader } };
        node._mat.SetShaderParameter("island_half_size", WorldSettings.WorldSize * 0.5f);
        node._mat.SetShaderParameter("legacy_square_coast",node._expanded?0f:1f);
        node.MaterialOverride = node._mat;
        return node;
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
        Position=new Vector3(Mathf.Floor(cam.GlobalPosition.X/42)*42,WorldSettings.WaterY,Mathf.Floor(cam.GlobalPosition.Z/42)*42);
    }
    public float DetailLevel => _mat == null ? -1f : (float)_mat.GetShaderParameter("detail_level");

    private const string OceanShader = @"
shader_type spatial;
render_mode specular_schlick_ggx, cull_disabled;

uniform vec3 coastal_color : source_color = vec3(0.045, 0.64, 0.66);
uniform vec3 deep_color : source_color = vec3(0.035, 0.30, 0.64);
uniform float island_half_size = 210.0;
uniform float legacy_square_coast = 1.0;
uniform float wave_speed = 1.0;
uniform float detail_level = 2.0;   // Phase 6 quality: 0 flat, 1 broad waves, 2 full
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
    float r1 = dot(ocean_pos, vec2(0.9, 0.43)) + t * 1.1
             + 0.45 * sin(dot(ocean_pos, vec2(0.11, 0.07)) - t * 0.22);
    float r2 = dot(ocean_pos, vec2(-0.51, 0.8)) - t * 0.9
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
    float fresnel = pow(1.0 - clamp(dot(NORMAL, VIEW), 0.0, 1.0), 4.0);
    color = mix(color, vec3(0.32, 0.73, 0.89), fresnel * 0.48);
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
    ROUGHNESS = mix(0.24 + 0.045 * sin(r2) * ripple_fade * rip, 0.65, foam);
    SPECULAR = 0.55;
    METALLIC = 0.0;
    // Opaque surface: no costly transparent sorting, refraction or screen-space reflection.
}
";
}
