#version 450
// The game's final image drawn to the screen (item mode 39 there, with the brightness setting): its texels premultiplied
// already (premultex.frag), taken through a gamma (v_blend.r x 2) for a TV, where the dark room sank to black.
layout(location = 0) in vec4 v_color;
layout(location = 1) in vec2 v_uv;
layout(location = 2) in vec4 v_blend;
layout(set = 0, binding = 0) uniform sampler2D g_tex;
layout(location = 0) out vec4 o_color;
void main() {
    vec4 t = texture(g_tex, v_uv);
    vec3 lifted = exp2(log2(max(t.rgb, vec3(1e-6))) * (v_blend.r * 2.0));
    float a = v_color.a * v_blend.a;
    o_color = vec4(lifted * v_color.rgb * a, t.a * a);
}
