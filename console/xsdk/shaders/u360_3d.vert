#version 450
// Clip-space vertices from the glue (Unity's: y up, z from -w to w), already lit: to Vulkan's
// clip space (z from 0 to w; y flipped for the screen, as the viewport constants' sign says).
layout(location = 0) in vec4 a_clip;
layout(location = 1) in vec2 a_uv;
layout(location = 2) in vec4 a_color;
layout(location = 3) in vec4 a_blend;

layout(push_constant) uniform Target {
    vec4 viewport; // 2 / width, -+2 / height, -1, +-1: viewport.y < 0 for the screen
} T;

layout(location = 0) out vec4 v_color;
layout(location = 1) out vec2 v_uv;
layout(location = 2) out vec4 v_blend;

void main() {
    float flip = T.viewport.y < 0.0 ? -1.0 : 1.0;
    gl_Position = vec4(a_clip.x, a_clip.y * flip, (a_clip.z + a_clip.w) * 0.5, a_clip.w);
    v_color = a_color;
    v_uv = a_uv;
    v_blend = a_blend;
}
