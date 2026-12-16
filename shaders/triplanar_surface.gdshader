shader_type spatial;
// World-space triplanar surface detail for his imported map: no UVs are needed because the texture is sampled
// on the three world axes and blended by the surface normal. His vertex colours stay the base colour, so the
// texture only adds surface grain on top of the colours he already chose.
render_mode diffuse_burley, specular_schlick_ggx;

uniform sampler2D albedo_tex : source_color, filter_linear_mipmap, repeat_enable;
uniform float tiling = 0.35;
uniform float sharpness = 6.0;
uniform float strength : hint_range(0.0, 1.0) = 0.45;
uniform vec3 tint : source_color = vec3(1.0);

varying vec3 world_pos;
varying vec3 world_normal;

void vertex() {
    world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
    world_normal = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
}

void fragment() {
    vec3 n = normalize(world_normal);
    vec3 w = pow(abs(n), vec3(sharpness));
    w /= max(w.x + w.y + w.z, 0.0001);
    vec3 p = world_pos * tiling;
    vec3 tx = texture(albedo_tex, p.zy).rgb;
    vec3 ty = texture(albedo_tex, p.xz).rgb;
    vec3 tz = texture(albedo_tex, p.xy).rgb;
    vec3 tex = tx * w.x + ty * w.y + tz * w.z;
    vec3 base = COLOR.rgb * tint;
    ALBEDO = mix(base, base * tex * 2.0, strength);
    ROUGHNESS = 0.88;
    SPECULAR = 0.18;
}
