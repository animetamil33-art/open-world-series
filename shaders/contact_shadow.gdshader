shader_type spatial;
// Contact shadow under a vehicle: a soft elliptical patch that fades to nothing at the edge, so it reads as the
// ground darkening under the car rather than a black rectangle laid on the road. Unshaded, never writes depth,
// and the patch is a little tighter than the body so the silhouette still does the grounding at distance.
render_mode unshaded, blend_mix, depth_draw_never, cull_disabled;

uniform float opacity : hint_range(0.0, 1.0) = 0.38;
uniform float softness : hint_range(0.0, 0.95) = 0.30;
uniform vec2 squash = vec2(1.30, 1.00);

void fragment() {
    vec2 d = (UV - vec2(0.5)) * 2.0 * squash;
    float r = length(d);
    float a = 1.0 - smoothstep(softness, 1.0, r);
    a = a * a;
    ALBEDO = vec3(0.0);
    ALPHA = a * opacity;
}
