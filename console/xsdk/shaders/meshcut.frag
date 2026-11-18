#version 450
// 3D meshes cut out: texels below the cutoff (the blend alpha) are not drawn.
layout(location = 0) in vec4 v_color;
layout(location = 1) in vec2 v_uv;
layout(location = 2) in vec4 v_blend;
layout(set = 0, binding = 0) uniform sampler2D g_tex;
layout(location = 0) out vec4 o_color;
void main() {
    vec4 c = texture(g_tex, v_uv) * v_color;
    if (c.a < v_blend.a) discard;
    o_color = vec4(c.rgb, 1.0);
}
