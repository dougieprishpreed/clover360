#version 450
// TextMesh Pro's signed-distance text in the scene, as its Distance Field shader shades a face (or an underlay, drawn
// first as a draw of its own): the atlas distance through the edge in v_blend.r over 1 / sharpness, the sharpness
// (target pixels a unit of distance) in v_blend.g in quarter steps; times the vertex colour (the face colour or the
// underlay's folded in), premultiplied. It was a fixed 0.4-0.6 edge: blurry up close, the underlays left out (rp06).
layout(location = 0) in vec4 v_color;
layout(location = 1) in vec2 v_uv;
layout(location = 2) in vec4 v_blend;
layout(set = 0, binding = 0) uniform sampler2D g_tex;
layout(location = 0) out vec4 o_color;
void main() {
    float d = texture(g_tex, v_uv).a;
    float a = clamp((d - v_blend.r) * (v_blend.g * 63.75) + 0.5, 0.0, 1.0) * v_color.a;
    o_color = vec4(v_color.rgb * a, a);
}
