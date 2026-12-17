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
// 1 = the texture is the colour (pavement, which has no paint of its own); 0 = the texture only modulates the vertex
// colour, which is what keeps the lane markings on the roads
uniform float texture_albedo = 1.0;
// 1 = saturated vertex paint survives (the road's lane markings); 0 = the surface colour is ignored entirely, which is
// what the pavement needs: its own colour is a blue-grey that read as teal once it was multiplied with anything
uniform float paint_keep = 0.0;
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
    vec3 paved = tex * 1.15;
    vec3 tinted = base * k;
    // the town floor sits inside the same node as the carriageway and is painted green, so the surface colour is the
    // texture; but the lane markings are paint, and they are saturated, so they keep their vertex colour
    float sat = max(base.r, max(base.g, base.b)) - min(base.r, min(base.g, base.b));
    // The map paints its own floor teal in vertex colour. Keep a vertex colour only where it is paint on the road
    // (white or yellow markings, where blue is not the strongest channel) and drop the teal floor to our texture.
    float blueish = clamp((base.b - base.r) * 4.0, 0.0, 1.0);
    vec3 road = mix(base, paved, blueish * paint_keep);
    ALBEDO = mix(tinted, road, texture_albedo) * mix(1.0, 0.90, edge * 0.6);
    ROUGHNESS = 0.94;
    SPECULAR = 0.10;
}
