shader_type spatial;
// His roads and pavements are flat vertex-coloured planes with no UVs, so the finish is projected from world space on
// the dominant axis of the face, the same way the walls are. Horizontal faces take the road or pavement face; a
// near-vertical face is a kerb, and gets the kerb finish so the edge reads as a step instead of a painted line.
render_mode diffuse_burley, specular_schlick_ggx;

uniform sampler2D top_tex : source_color, filter_linear_mipmap, repeat_enable;
uniform sampler2D kerb_tex : source_color, filter_linear_mipmap, repeat_enable;
uniform float strength : hint_range(0.0, 1.0) = 0.55;
uniform float tiling = 0.35;
uniform float ground_y = 14.6;
// the texture is used for its tone, not its colour: his ground carries paint (lane dashes, kerb white) in the vertex
// colours, so multiplying the two turned the whole street dark green. Brightness is scaled around the texture's own
// mean instead, which leaves the paint and the markings alone.
uniform float mean_lum = 0.36;
// only the flat town floor takes the finish: the same Terrain piece carries the water and the hills, and painting
// those turned the street into a teal slab
uniform float band_lo = 13.4;
uniform float band_hi = 15.9;

varying vec3 world_pos;
varying vec3 world_normal;

void vertex() {
    world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
    world_normal = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
}

void fragment() {
    vec3 n = abs(normalize(world_normal));
    vec3 p = world_pos * tiling;
    bool upright = n.y < 0.55;
    vec3 tex;
    if (upright)
        tex = texture(kerb_tex, vec2((abs(n.x) > abs(n.z) ? p.z : p.x) * 0.5, p.y)).rgb;
    else
        tex = texture(top_tex, p.xz).rgb;
    vec3 base = COLOR.rgb;
    float lum = dot(tex, vec3(0.299, 0.587, 0.114));
    float inBand = step(band_lo, world_pos.y) * step(world_pos.y, band_hi);
    float k = mix(1.0, lum / max(mean_lum, 0.01), strength * inBand);
    // the ground darkens where it meets a wall or a kerb, which is where the dirt actually collects
    float edge = (upright ? 1.0 : (1.0 - smoothstep(ground_y, ground_y + 0.45, world_pos.y))) * inBand;
    ALBEDO = base * k * mix(1.0, 0.90, edge * 0.6);
    ROUGHNESS = 0.94;
    SPECULAR = 0.10;
}
