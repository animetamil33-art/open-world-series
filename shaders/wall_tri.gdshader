shader_type spatial;
// The three-sample version of the wall finish, kept for the cost comparison: the same texture blended across all
// three world planes. On flat-shaded walls the dominant-axis variant gives the same picture for a third of the reads.
render_mode diffuse_burley, specular_schlick_ggx;

uniform sampler2D albedo_tex : source_color, filter_linear_mipmap, repeat_enable;
uniform sampler2D brick_tex : source_color, filter_linear_mipmap, repeat_enable;
uniform float brick_fraction = 0.30;
uniform float strength : hint_range(0.0, 1.0) = 0.55;
uniform float ground_y = 14.66;
uniform float tiling_lo = 0.22;
uniform float brick_tiling = 0.34;
uniform float brick = 0.0;
uniform float tiling_hi = 0.42;
uniform float sharpness = 6.0;

varying vec3 world_pos;
varying vec3 world_normal;

float hash(vec2 p) { return fract(sin(dot(p, vec2(41.31, 289.17))) * 43758.5453); }

void vertex() {
    world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
    world_normal = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
}

void fragment() {
    vec3 n = abs(normalize(world_normal));
    float h = hash(floor(world_pos.xz / 26.0));
    // the brick-or-plaster choice is per building, keyed on the same world cell, so a brick block sits next to a
    // plastered one instead of the whole tile being one or the other
    float bh = hash(floor(world_pos.xz / 26.0) + vec2(3.7, 1.3));
    bool isBrick = bh < brick_fraction;
    float tiling = isBrick ? brick_tiling : mix(tiling_lo, tiling_hi, h);
    vec3 p = world_pos * tiling;
    vec3 w = pow(n, vec3(sharpness));
    w /= (w.x + w.y + w.z);
    vec3 tex = texture(albedo_tex, p.zy).rgb * w.x
             + texture(albedo_tex, p.xz).rgb * w.y
             + texture(albedo_tex, p.xy).rgb * w.z;
    if (isBrick)
        tex = texture(brick_tex, p.zy).rgb * w.x
            + texture(brick_tex, p.xz).rgb * w.y
            + texture(brick_tex, p.xy).rgb * w.z;
    vec3 base = COLOR.rgb;
    float grime = 1.0 - smoothstep(ground_y, ground_y + 2.2, world_pos.y);
    ALBEDO = mix(base, base * tex * 1.9, strength) * mix(1.0, 0.55, grime * 0.9);
    ROUGHNESS = 0.90;
    SPECULAR = 0.15;
}
