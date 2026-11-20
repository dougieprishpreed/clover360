#version 450
// UI drawing a camera's render texture (item mode 39): its texels are already premultiplied, as a linear-space
// Unity render texture drawn by UI/Default comes out (its second multiply by alpha in linear ~ none in gamma); the
// slot screen's red glows behind the symbols were a third as bright multiplied again (rp06).
layout(location = 0) in vec4 v_color;
layout(location = 1) in vec2 v_uv;
layout(location = 2) in vec4 v_blend;
layout(set = 0, binding = 0) uniform sampler2D g_tex;
layout(location = 0) out vec4 o_color;
void main() {
    vec4 t = texture(g_tex, v_uv);
    vec4 c = v_color * v_blend;
    o_color = vec4(t.rgb * c.rgb * c.a, t.a * c.a);
}
