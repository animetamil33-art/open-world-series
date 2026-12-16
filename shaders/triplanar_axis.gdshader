shader_type spatial;
// One-sample variant of the wall material: the dominant world axis of the face normal picks which plane to
// sample, so a flat wall costs a single texture read instead of three blended ones. On flat-shaded walls, which
// is what his map is, the dominant axis is exact rather than an approximation.
render_mode diffuse_burley, specular_schlick_ggx;

uniform sampler2D albedo_tex : source_color, filter_linear_mipmap, repeat_enable;
uniform float tiling = 0.35;
uniform float strength : hint_range(0.0, 1.0) = 0.45;
uniform vec3 tint : source_color = vec3(1.0);

varying vec3 world_pos;
varying vec3 world_normal;

void vertex() {
    world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
    world_normal = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
}

void fragment() {
    vec3 n = abs(normalize(world_normal));
    vec3 p = world_pos * tiling;
    vec2 uv;
    if (n.y >= n.x && n.y >= n.z) uv = p.xz;
    else if (n.x >= n.z) uv = p.zy;
    else uv = p.xy;
    vec3 tex = texture(albedo_tex, uv).rgb;
    vec3 base = COLOR.rgb * tint;
    ALBEDO = mix(base, base * tex * 2.0, strength);
    ROUGHNESS = 0.88;
    SPECULAR = 0.18;
}
