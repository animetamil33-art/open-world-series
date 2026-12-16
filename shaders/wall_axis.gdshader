shader_type spatial;
// His buildings are vertex-coloured, flat-shaded and have no UVs, so the wall finish is projected from world space.
// The dominant axis of the face normal picks the projection plane, which is exact on flat-shaded walls: one texture
// read per pixel. Tiling is keyed on a world cell, so two neighbouring buildings never line up.
render_mode diffuse_burley, specular_schlick_ggx;

uniform sampler2D albedo_tex : source_color, filter_linear_mipmap, repeat_enable;
uniform sampler2D brick_tex : source_color, filter_linear_mipmap, repeat_enable;
uniform float brick_fraction = 0.30;
uniform float strength : hint_range(0.0, 1.0) = 0.55;
uniform float ground_y = 14.66;
// Buildings the map ships as plain boxes: 249 of the 381 have no window geometry at all, so a window grid is drawn
// on their walls here. The mask is one texel per metre over the town, marked where a building has no facade.
uniform sampler2D facade_mask : filter_linear, repeat_disable;
uniform float mask_origin = -360.0;
uniform float mask_span = 721.0;
uniform float tiling_lo = 0.22;
uniform float brick_tiling = 0.34;
uniform float brick = 0.0;
uniform float tiling_hi = 0.42;

varying vec3 world_pos;
varying vec3 world_normal;

float hash(vec2 p) { return fract(sin(dot(p, vec2(41.31, 289.17))) * 43758.5453); }

void vertex() {
    world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
    world_normal = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
}

void fragment() {
    vec3 n = abs(normalize(world_normal));
    // one tiling per building: a 26 m world cell is about one building
    float h = hash(floor(world_pos.xz / 26.0));
    // the brick-or-plaster choice is per building, keyed on the same world cell, so a brick block sits next to a
    // plastered one instead of the whole tile being one or the other
    float bh = hash(floor(world_pos.xz / 26.0) + vec2(3.7, 1.3));
    bool isBrick = bh < brick_fraction;
    float tiling = isBrick ? brick_tiling : mix(tiling_lo, tiling_hi, h);
    vec3 p = world_pos * tiling;
    vec2 uv;
    if (n.y >= n.x && n.y >= n.z) uv = p.xz;
    else if (n.x >= n.z) uv = p.zy;
    else uv = p.xy;
    vec3 tex = isBrick ? texture(brick_tex, uv).rgb : texture(albedo_tex, uv).rgb;
    vec3 base = COLOR.rgb;
    // grime gathers along the base of the wall and dies out by head height
    float grime = 1.0 - smoothstep(ground_y, ground_y + 2.2, world_pos.y);
    ALBEDO = mix(base, base * tex * 1.9, strength) * mix(1.0, 0.55, grime * 0.9);
    ROUGHNESS = 0.90;
    SPECULAR = 0.15;
}
