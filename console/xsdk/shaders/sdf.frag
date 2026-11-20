#version 450
// TextMesh Pro's distance-field text, as its Distance Field shader shades a face (or an underlay, drawn first as an
// item of its own): the atlas distance through the edge in v_blend.r over 1 / sharpness, the sharpness (target pixels
// a unit of distance) in v_blend.g in quarter steps (u360_imports.c's sdf_item), the face colour in the vertex colour,
// the alpha times the tint's (v_blend.a), premultiplied.
layout(location = 0) in vec4 v_color;
layout(location = 1) in vec2 v_uv;
layout(location = 2) in vec4 v_blend;
layout(set = 0, binding = 0) uniform sampler2D g_tex;
layout(location = 0) out vec4 o_color;
void main() {
    float d = texture(g_tex, v_uv).a;
    float a = clamp((d - v_blend.r) * (v_blend.g * 63.75) + 0.5, 0.0, 1.0) * v_color.a * v_blend.a;
    o_color = vec4(v_color.rgb * a, a);
}
