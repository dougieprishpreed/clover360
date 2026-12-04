#version 450
// Meshes kept on the GPU: the glue's vertex3d (u360_draw3d.inc) as a vertex shader, with the same arithmetic.
// Model space in; the draw's model-view-projection (Unity's clip space, the camera's rect folded in), its world
// rows for the lights; vertex lighting (ambient plus up to 8 lights, Unity's built-in attenuation approximated, in linear space),
// fog on the clip w, the PS1 snap of world positions to a grid (PSXEffects' WORLD_SPACE_SNAPPING: the clip position
// moved by the view-projection of the step); then Vulkan's clip space as u360_3d.vert.
// xost (xsdk docs/xsc.md): no branches (selects), a constant 8-light loop it unrolls, the block's matrix used where
// it is (a copied mat4 is multiplied as its transpose), no second length(), and nothing a select drops may be NaN.
layout(location = 0) in vec3 a_pos;
layout(location = 1) in vec3 a_nrm;
layout(location = 2) in vec2 a_uv;
layout(location = 3) in vec4 a_color;

layout(push_constant) uniform Target {
    vec4 viewport; // 2 / width, -+2 / height, -1, +-1: viewport.y < 0 for the screen
} T;

layout(set = 1, binding = 0) uniform Draw {
    mat4 mvp;
    vec4 w0, w1, w2;   // the world matrix's rows 0-2
    vec4 tint;
    vec4 params;       // lit, additive, the blend alpha (mode 42's cutoff), 1 when the mesh has no normals
    vec4 sdf;          // TextMesh Pro (mode 44, meshsdf.frag): v_blend.r its edge, .g its sharpness; the uv offset (an underlay's)
    vec4 sdf2;         // x 1: an underlay (the vertex colour's alpha alone)
} D;

layout(set = 2, binding = 0) uniform Env {
    vec4 ambient;            // rgb, fog mode (0 off, 1 linear, 2 exp, 3 exp2)
    vec4 fog;                // linear: f = x w + y; z density
    vec4 fogColor;
    vec4 snap;               // grid, 1 / grid (0 off), the grid's anchor x and y (z: fogColor.w): the camera
    vec4 lightPos[8];        // xyz, w 1 for a directional light (xyz towards it), else a point light at xyz
    vec4 lightColor[8];      // rgb (colour x intensity), w range
    mat4 vp;                 // the view-projection (the world snap)
    vec4 eye;                // the eye, w the angle a pixel spans (0: orthographic): PS1Shader's depth offset
    vec4 eyeClip;            // the eye's clip position (vp's)
} E;

layout(location = 0) out vec4 v_color;
layout(location = 1) out vec2 v_uv;
layout(location = 2) out vec4 v_blend;

void main() {
    vec4 p = vec4(a_pos, 1.0);
    vec4 clip = D.mvp * p;
    vec3 wp = vec3(dot(D.w0, p), dot(D.w1, p), dot(D.w2, p));
    vec3 wn = vec3(dot(D.w0.xyz, a_nrm), dot(D.w1.xyz, a_nrm), dot(D.w2.xyz, a_nrm));
    wn = wn * inversesqrt(max(dot(wn, wn), 1e-12));
    vec3 n = mix(wn, vec3(0.0, 1.0, 0.0), D.params.w);
    vec3 light = E.ambient.rgb;
    for (int i = 0; i < 8; i++) {
        vec4 lp = E.lightPos[i];
        vec4 lc = E.lightColor[i];
        vec3 d = lp.xyz - wp;
        float d2 = dot(d, d);
        float r2 = lc.w * lc.w;
        float inRange = 1.0 - step(r2, d2);
        float kp = dot(n, d) * inversesqrt(max(d2, 1e-12)) / (1.0 + 25.0 * d2 / max(r2, 1e-12)) * inRange;
        float kd = dot(n, lp.xyz);
        float k = max(mix(kp, kd, lp.w), 0.0);
        light += lc.rgb * k;
    }
    // CloverPit renders in linear colour space: the ambient and the lights come linear (the glue's draw_env), a
    // lit vertex's colour x light goes back to the sRGB-like frame buffer by 1/2.2 (the texture's own value then
    // multiplies it exactly as Unity's linear product would, encoded). Unlit draws keep their colours.
    vec3 vrgb = mix(a_color.rgb, vec3(1.0), D.sdf2.x);
    vec4 c = D.tint * vec4(mix(vrgb, exp2(log2(max(vrgb * light, vec3(1e-6))) * 0.45454545), D.params.x), a_color.a);

    float w = clip.w;
    float wf = max(w, 0.0);   // behind the eye exp2 would overflow, and a select passes on the side it drops
    float fl = E.fog.x * wf + E.fog.y;
    float fe = exp2(-E.fog.z * wf * 1.4426950);
    float dw = E.fog.z * wf;
    float fe2 = exp2(-dw * dw * 1.4426950);
    float mode = E.ambient.w;
    float f = mix(1.0, fl, step(0.5, mode));
    f = mix(f, fe, step(1.5, mode));
    f = mix(f, fe2, step(2.5, mode));
    f = clamp(f, 0.0, 1.0);
    f = mix(1.0, f, step(1e-20, w));
    f = exp2(log2(max(f, 1e-6)) * 0.45454545);   // the linear fade, encoded (exact for black fog: the room's)
    vec3 fogged = E.fogColor.rgb + (c.rgb - E.fogColor.rgb) * f;
    c.rgb = mix(fogged, c.rgb * f, D.params.y);   // additive fades to nothing

    float on = step(0.5, E.snap.x);
    vec3 ap = wp + vec3(E.snap.z, E.snap.w, E.fogColor.w);   // PS1Shader snaps relative to the camera (camSnapping)
    vec3 step3 = floor(ap * E.snap.x + 0.5) * E.snap.y - ap;
    clip = clip + (E.vp * vec4(step3, 0.0)) * on;

    // PS1Shader's Offset [_Offset], 1 (D.sdf2.y the factor): Unity's slope bias, which pushes a polygon away from the
    // camera, as a move away from the eye along the vertex's own ray, factor x pixel angle x tan(the normal's angle to
    // the ray) of its distance (the console has no depth bias)
    vec3 ray = wp - E.eye.xyz;
    float cb = abs(dot(n, ray)) * inversesqrt(max(dot(ray, ray), 1e-12));
    float tb = sqrt(max(1.0 - cb * cb, 0.0)) / max(cb, 0.05);
    float pull = clamp(D.sdf2.y * E.eye.w * tb, 0.0, 0.25);
    clip = clip - (E.eyeClip - clip) * pull;

    float flip = T.viewport.y < 0.0 ? -1.0 : 1.0;
    gl_Position = vec4(clip.x, clip.y * flip, (clip.z + clip.w) * 0.5, clip.w);
    v_color = clamp(c, 0.0, 1.0);
    v_uv = a_uv + D.sdf.zw;
    v_blend = vec4(D.sdf.x, D.sdf.y, 1.0, D.params.z);
}
