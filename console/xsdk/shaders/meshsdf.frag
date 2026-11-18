#version 450
// TextMesh Pro's signed-distance text in the scene: the atlas's distance through a fixed edge
// (0.4 to 0.6), times the vertex colour, premultiplied.
layout(location = 0) in vec4 v_color;
layout(location = 1) in vec2 v_uv;
layout(location = 2) in vec4 v_blend;
layout(set = 0, binding = 0) uniform sampler2D g_tex;
layout(location = 0) out vec4 o_color;
void main() {
    float d = texture(g_tex, v_uv).a;
    float a = clamp((d - 0.4) * 5.0, 0.0, 1.0) * v_color.a;
    o_color = vec4(v_color.rgb * a, a);
}
