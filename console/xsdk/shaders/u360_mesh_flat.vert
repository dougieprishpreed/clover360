#version 450
// A console test of the GPU mesh path (Back + LB, mode 1): u360_mesh.vert without the lights, fog and snap. The draw's
// block alone (its MVP and tint) with the mesh's position, uv and colour.
layout(location = 0) in vec3 a_pos;
layout(location = 1) in vec3 a_nrm;
layout(location = 2) in vec2 a_uv;
layout(location = 3) in vec4 a_color;

layout(push_constant) uniform Target {
    vec4 viewport; // 2 / width, -+2 / height, -1, +-1: viewport.y < 0 for the screen
} T;

layout(set = 1, binding = 0) uniform Draw {
    mat4 mvp;
    vec4 w0, w1, w2;
    vec4 tint;
    vec4 params;
} D;

layout(location = 0) out vec4 v_color;
layout(location = 1) out vec2 v_uv;
layout(location = 2) out vec4 v_blend;

void main() {
    vec4 clip = D.mvp * vec4(a_pos, 1.0);
    float flip = T.viewport.y < 0.0 ? -1.0 : 1.0;
    gl_Position = vec4(clip.x, clip.y * flip, (clip.z + clip.w) * 0.5, clip.w);
    v_color = clamp(D.tint * a_color, 0.0, 1.0) + vec4(a_nrm * 0.0, 0.0);
    v_uv = a_uv;
    v_blend = vec4(1.0, 1.0, 1.0, D.params.z);
}
