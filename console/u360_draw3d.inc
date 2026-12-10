/* ---- 3D draws (Clover360: Unity360.Engine.Scene3D) ------------------------------------------
 * Included at the end of u360_imports.c (it shares the frame's draw list). The glue keeps meshes
 * host-side. With u360_gpu_meshes (the console) a mesh's draw is an item naming the mesh, its index
 * range and its constants: the renderer keeps a GPU copy of the mesh and u360_mesh.vert transforms,
 * lights, fogs and snaps its vertices. Otherwise (and for sprites and canvas meshes, which bring
 * their own vertices) each draw becomes clip-space triangles already lit and fogged here, drawn
 * through one pass-through vertex shader (u360_3d.vert). Vertex lighting is what the PS1 look wants.
 *
 * mesh_data(id, version, n, pos, nrm, uv, col, ni, idx): a mesh's vertices (f32 x y z; normals
 * f32 x y z or 0; uvs f32 u v or 0; colours u8 r g b a or 0) and u32 indices, kept by id until
 * its version changes.
 * mesh_weights(id, n, bones, weights): a mesh's four bone indices (i32) and weights (f32) a vertex,
 * after its mesh_data, for mesh_skin.
 * mesh_skin(dst, src, bones, mats): mesh dst is mesh src posed by its bones' matrices (12 f32 each:
 * rows 0-2 of the 3x4 that takes the bind pose to the renderer's space), its normals by their 3x3.
 * draw_env(args): the lights and fog for the draws after it (until the next draw_env):
 *   f32 ambient r g b, u32 fog (0 off, 1 linear, 2 exp, 3 exp2), f32 start end density, f32 fog r g b,
 *   u32 lights, then per light 12 f32: type (0 spot, 1 directional, 2 point), x y z (position, or
 *   for a directional light the direction toward it), r g b (colour x intensity), range, 4 unused; at byte 428
 *   (after 8 lights' room) 16 f32 the view's view-projection (column-major), for the PS1 snap.
 * The PS1 snap (a draw's snap grid > 0: PSXEffects' WORLD_SPACE_SNAPPING, _VertexSnappingDetail cells a unit): the
 *   vertex's world position to the grid, its clip position moved by the view-projection of the difference. Fixed in
 *   the world, it no longer moved posters and photos against the walls and desk they lie on as the camera turned.
 *   The ambient and light colours are linear (CloverPit renders in linear space); lit vertices go back by 1/2.2.
 * draw_mesh(args): u32 mesh, first index, index count, texture (-1 none), flags (1 lit, 2 cutout,
 *   4 transparent, 8 additive, 16 its own vertices: n, pos, uv, col and a u32 triangle list
 *   follow at 46..), f32 cutoff, 16 f32 model-view-projection (Unity's m00 m10 m20 m30 m01 ...),
 *   12 f32 the world matrix's rows 0-2 (m00 m01 m02 m03 m10 ...), f32 colour r g b a, f32 snap grid
 *   (0 off), u32 cull (0 off, 1 back, 2 front); SDF text (flags 32): f32 cutoff its edge (TextMesh Pro's 0.5 - weight,
 *   less an underlay's dilation), 40 f32 its sharpness (screen pixels a unit of distance), 41/42 f32 an underlay's uv
 *   offset.
 *   46 u32 n, 47 pos (f32 x y z), 48 uv (f32 u v), 49 col (u8 rgba), 50 tri count, 51 tris (u32).
 * flags 32: TextMesh Pro SDF text (mode 44). flags 64: the texture sampled nearest (FilterMode.Point). flags 128 and
 * 256: its U and V repeat (else clamp). flags 512: blended and writing depth (mode 45). flags 1024: blended, its texture a
 * camera's render texture, premultiplied already (mode 46: the slot screen). flags 2048 (with 32): an SDF text's underlay,
 * its colour the draw's alone (the vertex colours' alpha only). flags 4096: Quick Outline's mask (mode 47: the stencil set to
 * 1 over the object, depth ignored, no colour); flags 8192: its fill (mode 48: blended where the stencil is not 1, depth
 * ignored, both faces). flags 16384: opaque (or cut out, flags 2) without writing depth (mode 50: PS1Shader's _ZWrite 0,
 * the alarm siren, whose inner parts drawn after its dome show over it).
 * The items: mode 40 opaque, 41 alpha blended, 42 cut out (blend alpha = cutoff), 43 additive, 44 SDF text,
 * 45 alpha blended writing depth.
 *
 * U360_CHECK3D=1 (PC): every GPU mesh draw is also made on the CPU, and its vertices compared with
 * u360_mesh.vert's arithmetic done here (gpu_vs_ref): the largest differences go to the log.
 */

typedef struct mesh3d {
    u360_mesh3d m;   /* what the renderer reads (u360_mesh3d_at) */
    U16* bones;      /* 4 a vertex (0xFFFF none), or NULL */
    float* weights;  /* 4 a vertex, or NULL */
    U32 skin_of;     /* posed by mesh_skin from this mesh + 1 (0: its own data); its uv, col and idx are that mesh's */
    U32 skin_ver;    /* the source's version it was laid out for */
    size_t bytes;    /* its copies' bytes as counted (mesh_count) */
} mesh3d;

int u360_gpu_meshes = 0;

static mesh3d* meshes3d;
static unsigned meshes3d_cap;
static u360_vertex3d* draw_verts3d;
static unsigned draw_vert3d_count, draw_vert3d_cap;
static float* draw_blocks3d;
static unsigned draw_block3d_count, draw_block3d_cap;
static float* draw_envs3d;
static unsigned draw_env3d_count, draw_env3d_cap;
static int draw_env_cur = -1;   /* this frame's env block for the draws now (-1: none yet) */
static U32 mesh_versions = 0x40000000u;   /* versions mesh_skin gives (apart from the managed ones) */

typedef struct light3d { int type; float x, y, z, r, g, b, range; } light3d;
static struct {
    float ar, ag, ab;
    int fog;
    float fs, fe, fd, fr, fg, fb;
    unsigned lights;
    light3d light[8];
    float vp[16];   /* the view's view-projection, the camera's rect folded in (the world snap) */
    float anchor[3];   /* the snap grid's origin: the camera (PSXEffects' camSnapping), else 0 */
    float eye[3], pix;   /* the eye and the angle a pixel spans (0: an orthographic view), for PS1Shader's depth offset */
} env3d;
/* The draw's PS1Shader depth offset factor (Offset [_Offset], 1: PSXEffects' polygonInaccuracy), for vertex3d */
static float vtx_poly;

/* PS1Shader's depth offset: Unity's slope bias (factor x the depth's steepest change a pixel), which pushes a polygon
 * away from the camera, as a move of the vertex away from the eye along its own ray, by factor x pixel angle x tan(the
 * angle between its normal and the ray) of its distance: the screen position stays, the depth moves as the bias would
 * (the console has no depth bias). u360_mesh.vert's arithmetic. The first build pulled toward the eye: the slot
 * machine's soft shadow on the desk and the "20%" painted by the magazines flickered as the view moved (rp16). */
static float poly_pull(float factor, float pix, float wx, float wy, float wz, float nx, float ny, float nz, const float* eye) {
    float rx = wx - eye[0], ry = wy - eye[1], rz = wz - eye[2];
    float r2 = rx * rx + ry * ry + rz * rz;
    float cb = (float)fabs(nx * rx + ny * ry + nz * rz) / (float)sqrt(r2 > 1e-12f ? r2 : 1e-12f);
    float s2 = 1.0f - cb * cb;
    float tb = (float)sqrt(s2 > 0.0f ? s2 : 0.0f) / (cb > 0.05f ? cb : 0.05f);
    float pull = factor * pix * tb;
    return pull < 0.0f ? 0.0f : pull > 0.25f ? 0.25f : pull;
}

const u360_mesh3d* u360_mesh3d_at(unsigned id) {
    return id < meshes3d_cap && meshes3d[id].m.n ? &meshes3d[id].m : NULL;
}

/* The copies' bytes and count (u360_mesh3d_stats): each mesh's own (mesh3d.bytes) kept as its copies are made and
 * freed. */
static size_t mesh_bytes;
static unsigned mesh_held, mesh_dropped;

static size_t mesh_size(const mesh3d* m) {
    size_t n = m->m.n, b = 0;
    if (m->m.pos) b += n * 12;
    if (m->m.nrm) b += n * 12;
    if (!m->skin_of) {
        if (m->m.uv) b += n * 8;
        if (m->m.col) b += n * 4;
        if (m->m.idx) b += (size_t)(m->m.ni ? m->m.ni : 1) * 4;
    }
    if (m->bones) b += n * 8;
    if (m->weights) b += n * 16;
    return b;
}

static void mesh_free(mesh3d* m) {
    if (m->bytes) {
        mesh_bytes -= m->bytes;
        mesh_held--;
    }
    free((void*)m->m.pos); free((void*)m->m.nrm);
    if (!m->skin_of) { free((void*)m->m.uv); free((void*)m->m.col); free((void*)m->m.idx); }
    free(m->bones); free(m->weights);
    memset(m, 0, sizeof(*m));
}

/* After a mesh's copies were made or changed: its bytes counted again. */
static void mesh_count(mesh3d* m) {
    size_t b = mesh_size(m);
    if (m->bytes == 0 && b != 0) mesh_held++;
    if (m->bytes != 0 && b == 0) mesh_held--;
    mesh_bytes = mesh_bytes - m->bytes + b;
    m->bytes = b;
}

void u360_mesh3d_stats(unsigned* held, unsigned* kb, unsigned* dropped) {
    *held = mesh_held;
    *kb = (unsigned)(mesh_bytes >> 10);
    *dropped = mesh_dropped;
}

/* The slot for id, the table grown to hold it; NULL past the ids it takes. */
static mesh3d* mesh_slot(U32 id) {
    if (id >= 1u << 20) return NULL;
    if (id >= meshes3d_cap) {
        unsigned c = meshes3d_cap ? meshes3d_cap : 256, old = meshes3d_cap;
        void* b;
        while (c <= id) c *= 2;
        b = realloc(meshes3d, (size_t)c * sizeof(mesh3d));
        if (b == NULL) return NULL;
        meshes3d = (mesh3d*)b;
        memset(meshes3d + old, 0, (size_t)(c - old) * sizeof(mesh3d));
        meshes3d_cap = c;
    }
    return &meshes3d[id];
}

void i4_u3609_meshX5Fdata(wasmModuleInstance* inst, U32 id, U32 version, U32 n, U32 pos, U32 nrm, U32 uv, U32 col, U32 ni, U32 idx) {
    u360_plat_render_wait();   /* the render thread may still read the last frame's meshes */
    mesh3d* m;
    U32 i;
    const U8* s;
    float* f;
    U32* ix;
    (void)inst;
    if ((m = mesh_slot(id)) == NULL) return;
    /* A mesh posed from this one shares its uvs, colours and indices: its next pose (before any draw of it, in
     * ConsoleHost3D) sees the new version and lays it out again. */
    mesh_free(m);
    m->m.version = version;
    if (n == 0 || !srt_mem_ok(pos, n * 12) || (ni && !srt_mem_ok(idx, ni * 4))) return;
    f = (float*)malloc((size_t)n * 12);
    ix = (U32*)malloc((size_t)(ni ? ni : 1) * 4);
    m->m.pos = f;
    m->m.idx = ix;
    if (!f || !ix) { mesh_free(m); return; }
    m->m.n = n;
    m->m.ni = ni;
    s = srt_mem_ptr(pos);
    for (i = 0; i < n * 3; i++) f[i] = lef(s + i * 4);
    if (nrm && srt_mem_ok(nrm, n * 12) && (f = (float*)malloc((size_t)n * 12)) != NULL) {
        s = srt_mem_ptr(nrm);
        for (i = 0; i < n * 3; i++) f[i] = lef(s + i * 4);
        m->m.nrm = f;
    }
    if (uv && srt_mem_ok(uv, n * 8) && (f = (float*)malloc((size_t)n * 8)) != NULL) {
        s = srt_mem_ptr(uv);
        for (i = 0; i < n * 2; i++) f[i] = lef(s + i * 4);
        m->m.uv = f;
    }
    if (col && srt_mem_ok(col, n * 4)) {
        U8* c = (U8*)malloc((size_t)n * 4);
        if (c != NULL) { memcpy(c, srt_mem_ptr(col), (size_t)n * 4); m->m.col = c; }
    }
    s = srt_mem_ptr(idx);
    for (i = 0; i < ni; i++) {
        U32 v = le32(s + i * 4);
        ix[i] = v < n ? v : 0;   /* an index past the vertices draws the first (as the CPU path did) */
    }
    mesh_count(m);
}

/* The copies of meshes whose managed data is gone (ConsoleHost.DropDeadMeshes: their ids, never given again), and the
 * poses made from them. Every mesh's copies were kept for the whole run before: each new run of the room made ~700
 * meshes anew (TextMesh Pro's texts, the posed slots), and the console's long session (rp18, four runs) ran out of
 * memory for its textures: the slot machine and more drawn without them. */
void i4_u3609_meshX5Fdrop(wasmModuleInstance* inst, U32 ids, U32 count) {
    const U8* s;
    U32 i, k;
    int any_source = 0;
    (void)inst;
    if (count == 0 || !srt_mem_ok(ids, count * 4)) return;
    u360_plat_render_wait();   /* the render thread may still read the last frame's meshes */
    u360_plat_gpu_hold(1);     /* and the replay thread a kept loading frame's */
    s = srt_mem_ptr(ids);
    for (i = 0; i < count; i++) {
        U32 id = le32(s + i * 4);
        if (id < meshes3d_cap && meshes3d[id].bones) any_source = 1;
    }
    /* a pose shares its source's uvs, colours and indices: the poses of a source let go go with it */
    if (any_source)
        for (k = 0; k < meshes3d_cap; k++) {
            if (!meshes3d[k].skin_of) continue;
            for (i = 0; i < count; i++)
                if (meshes3d[k].skin_of == le32(s + i * 4) + 1) { mesh_free(&meshes3d[k]); break; }
        }
    for (i = 0; i < count; i++) {
        U32 id = le32(s + i * 4);
        if (id >= meshes3d_cap) continue;
        if (meshes3d[id].m.n || meshes3d[id].m.pos || meshes3d[id].m.idx) mesh_dropped++;
        mesh_free(&meshes3d[id]);
    }
    u360_plat_gpu_hold(0);
}

U32 i4_u36012_meshX5Fversion(wasmModuleInstance* inst, U32 id) {
    (void)inst;
    return id < meshes3d_cap ? meshes3d[id].m.version : 0xFFFFFFFFu;
}

void i4_u36012_meshX5Fweights(wasmModuleInstance* inst, U32 id, U32 n, U32 bones, U32 weights) {
    u360_plat_render_wait();   /* the render thread may still read the last frame's meshes */
    mesh3d* m;
    const U8 *b, *w;
    U32 i;
    (void)inst;
    if (id >= meshes3d_cap) return;
    m = &meshes3d[id];
    if (m->m.n == 0 || n != m->m.n || !srt_mem_ok(bones, n * 16) || !srt_mem_ok(weights, n * 16)) return;
    free(m->bones); free(m->weights);
    m->bones = (U16*)malloc((size_t)n * 8);
    m->weights = (float*)malloc((size_t)n * 16);
    if (!m->bones || !m->weights) { free(m->bones); free(m->weights); m->bones = NULL; m->weights = NULL; mesh_count(m); return; }
    mesh_count(m);
    b = srt_mem_ptr(bones);
    w = srt_mem_ptr(weights);
    for (i = 0; i < n * 4; i++) {
        U32 bi = le32(b + i * 4);
        m->bones[i] = (U16)(bi > 0xFFFEu ? 0xFFFFu : bi);
        m->weights[i] = lef(w + i * 4);
    }
}

/* NSkinnedMeshRenderer.Posed's arithmetic, in the same order (a bone's point times its weight, summed bone 0 to 3). */
void i4_u3609_meshX5Fskin(wasmModuleInstance* inst, U32 dst, U32 src, U32 nbones, U32 mats) {
    u360_plat_render_wait();   /* the render thread may still read the last frame's meshes */
    static float* sk;
    static unsigned sk_cap;
    const mesh3d* s;
    mesh3d* d;
    const U8* mp;
    U32 i, v, n;
    (void)inst;
    if (src >= meshes3d_cap || dst == src || nbones == 0 || nbones > 4096 || !srt_mem_ok(mats, nbones * 48)) return;
    if (meshes3d[src].m.n == 0 || !meshes3d[src].bones || !meshes3d[src].weights) return;
    if ((d = mesh_slot(dst)) == NULL) return;
    s = &meshes3d[src];   /* after mesh_slot: the table may have moved */
    n = s->m.n;
    if (d->skin_of != src + 1 || d->skin_ver != s->m.version || d->m.n != n || (s->m.nrm != NULL) != (d->m.nrm != NULL)) {
        float *p, *q = NULL;
        mesh_free(d);
        p = (float*)malloc((size_t)n * 12);
        if (s->m.nrm) q = (float*)malloc((size_t)n * 12);
        if (!p || (s->m.nrm && !q)) { free(p); free(q); return; }
        d->m.pos = p; d->m.nrm = q;
        d->m.uv = s->m.uv; d->m.col = s->m.col; d->m.idx = s->m.idx;
        d->m.n = n; d->m.ni = s->m.ni;
        d->skin_of = src + 1;
        d->skin_ver = s->m.version;
        mesh_count(d);
    }
    if (nbones * 12 > sk_cap) {
        float* b = (float*)realloc(sk, (size_t)nbones * 12 * sizeof(float));
        if (b == NULL) return;
        sk = b;
        sk_cap = nbones * 12;
    }
    mp = srt_mem_ptr(mats);
    for (i = 0; i < nbones * 12; i++) sk[i] = lef(mp + i * 4);
    {
        const float* sp = s->m.pos;
        const float* sn = s->m.nrm;
        float* dp = (float*)d->m.pos;
        float* dn = (float*)d->m.nrm;
        for (v = 0; v < n; v++) {
            float x = sp[v * 3], y = sp[v * 3 + 1], z = sp[v * 3 + 2];
            float ax = 0.0f, ay = 0.0f, az = 0.0f, bx = 0.0f, by = 0.0f, bz = 0.0f;
            float nx = 0.0f, ny = 0.0f, nz = 0.0f;
            unsigned k;
            if (sn) { nx = sn[v * 3]; ny = sn[v * 3 + 1]; nz = sn[v * 3 + 2]; }
            for (k = 0; k < 4; k++) {
                float wt = s->weights[v * 4 + k];
                unsigned bi = s->bones[v * 4 + k];
                const float* M;
                if (wt <= 0.0f || bi >= nbones) continue;
                M = sk + bi * 12;
                ax += (M[0] * x + M[1] * y + M[2] * z + M[3]) * wt;
                ay += (M[4] * x + M[5] * y + M[6] * z + M[7]) * wt;
                az += (M[8] * x + M[9] * y + M[10] * z + M[11]) * wt;
                if (sn) {
                    bx += (M[0] * nx + M[1] * ny + M[2] * nz) * wt;
                    by += (M[4] * nx + M[5] * ny + M[6] * nz) * wt;
                    bz += (M[8] * nx + M[9] * ny + M[10] * nz) * wt;
                }
            }
            dp[v * 3] = ax; dp[v * 3 + 1] = ay; dp[v * 3 + 2] = az;
            if (dn) { dn[v * 3] = bx; dn[v * 3 + 1] = by; dn[v * 3 + 2] = bz; }
        }
    }
    d->m.version = ++mesh_versions;
}

/* A camera over part of its target (Camera.rect): its clip space folded into the target's (Unity's pixel rect, y from
 * the bottom, as the views' scissors take it). */
static void fold_view_rect(float* m) {
    const u360_view* cv;
    float tw, th;
    unsigned k;
    if (draw_view_count == 0) return;
    cv = &draw_views[draw_view_count - 1];
    tw = cv->tw ? (float)cv->tw : 1.0f; th = cv->th ? (float)cv->th : 1.0f;
    if (cv->w > 0.0f && cv->h > 0.0f && (cv->x != 0.0f || cv->y != 0.0f || cv->w < tw || cv->h < th)) {
        float sx = cv->w / tw, ox = (2.0f * cv->x + cv->w) / tw - 1.0f;
        float sy = cv->h / th, oy = (2.0f * cv->y + cv->h) / th - 1.0f;
        for (k = 0; k < 4; k++) {
            m[k * 4] = sx * m[k * 4] + ox * m[k * 4 + 3];
            m[k * 4 + 1] = sy * m[k * 4 + 1] + oy * m[k * 4 + 3];
        }
    }
}

/* This frame's env block for the GPU's draws, with the snap grid a draw asks for. */
static int env_block(float snap) {
    float* e;
    unsigned i;
    if (draw_env_cur >= 0 && draw_envs3d[draw_env_cur * U360_ENV3D + 12] == snap) return draw_env_cur;
    if (!draw_grow((void**)&draw_envs3d, &draw_env3d_cap, draw_env3d_count + 1, U360_ENV3D * sizeof(float))) return -1;
    e = draw_envs3d + draw_env3d_count * U360_ENV3D;
    memset(e, 0, U360_ENV3D * sizeof(float));
    e[0] = env3d.ar; e[1] = env3d.ag; e[2] = env3d.ab; e[3] = (float)env3d.fog;
    if (env3d.fe > env3d.fs) { e[4] = -1.0f / (env3d.fe - env3d.fs); e[5] = env3d.fe / (env3d.fe - env3d.fs); }
    else { e[4] = 0.0f; e[5] = 1.0f; }
    e[6] = env3d.fd;
    e[8] = env3d.fr; e[9] = env3d.fg; e[10] = env3d.fb;
    e[12] = snap; e[13] = snap > 0.0f ? 1.0f / snap : 0.0f;
    e[14] = env3d.anchor[0]; e[15] = env3d.anchor[1]; e[11] = env3d.anchor[2];   /* snap.zw, fogColor.w */
    memcpy(e + 80, env3d.vp, 16 * sizeof(float));
    e[96] = env3d.eye[0]; e[97] = env3d.eye[1]; e[98] = env3d.eye[2]; e[99] = env3d.pix;
    for (i = 0; i < 4; i++)   /* the eye's clip position (the camera's rect folded in, as vp) */
        e[100 + i] = env3d.vp[i] * env3d.eye[0] + env3d.vp[4 + i] * env3d.eye[1] + env3d.vp[8 + i] * env3d.eye[2] + env3d.vp[12 + i];
    for (i = 0; i < env3d.lights; i++) {
        const light3d* l = &env3d.light[i];
        float* lp = e + 16 + i * 4;
        float* lc = e + 48 + i * 4;
        lp[0] = l->x; lp[1] = l->y; lp[2] = l->z; lp[3] = l->type == 1 ? 1.0f : 0.0f;
        lc[0] = l->r; lc[1] = l->g; lc[2] = l->b; lc[3] = l->range;
    }
    draw_env_cur = (int)draw_env3d_count++;
    return draw_env_cur;
}

void i4_u3608_drawX5Fenv(wasmModuleInstance* inst, U32 args) {
    const U8* p;
    U32 i, n;
    (void)inst;
    if (!srt_mem_ok(args, 44)) return;
    p = srt_mem_ptr(args);
    env3d.ar = lef(p); env3d.ag = lef(p + 4); env3d.ab = lef(p + 8);
    env3d.fog = (int)le32(p + 12);
    env3d.fs = lef(p + 16); env3d.fe = lef(p + 20); env3d.fd = lef(p + 24);
    env3d.fr = lef(p + 28); env3d.fg = lef(p + 32); env3d.fb = lef(p + 36);
    n = le32(p + 40);
    if (n > 8) n = 8;
    if (!srt_mem_ok(args, 44 + n * 48)) n = 0;
    env3d.lights = n;
    for (i = 0; i < n; i++) {
        const U8* l = p + 44 + i * 48;
        env3d.light[i].type = (int)lef(l);
        env3d.light[i].x = lef(l + 4); env3d.light[i].y = lef(l + 8); env3d.light[i].z = lef(l + 12);
        env3d.light[i].r = lef(l + 16); env3d.light[i].g = lef(l + 20); env3d.light[i].b = lef(l + 24);
        env3d.light[i].range = lef(l + 28);
    }
    memset(env3d.vp, 0, sizeof(env3d.vp));
    if (srt_mem_ok(args, 428 + 64)) {
        for (i = 0; i < 16; i++) env3d.vp[i] = lef(p + 428 + 4 * i);
        if (draw_view_count > 0) fold_view_rect(env3d.vp);
    }
    env3d.anchor[0] = env3d.anchor[1] = env3d.anchor[2] = 0.0f;
    if (srt_mem_ok(args, 492 + 12))
        for (i = 0; i < 3; i++) env3d.anchor[i] = lef(p + 492 + 4 * i);
    env3d.eye[0] = env3d.eye[1] = env3d.eye[2] = env3d.pix = 0.0f;
    if (srt_mem_ok(args, 504 + 16)) {
        for (i = 0; i < 3; i++) env3d.eye[i] = lef(p + 504 + 4 * i);
        env3d.pix = lef(p + 516);
    }
    draw_env_cur = -1;   /* the next GPU draw makes this env's block */
}

/* One vertex: clip position, lit and fogged colour. */
static void vertex3d(u360_vertex3d* o, const float* mvp, const float* w, const float* tint, U32 flags, float snap,
                     const float* p, const float* nrm, const float* uv, const U8* col) {
    float x = p[0], y = p[1], z = p[2];
    float cx = mvp[0] * x + mvp[4] * y + mvp[8] * z + mvp[12];
    float cy = mvp[1] * x + mvp[5] * y + mvp[9] * z + mvp[13];
    float cz = mvp[2] * x + mvp[6] * y + mvp[10] * z + mvp[14];
    float cw = mvp[3] * x + mvp[7] * y + mvp[11] * z + mvp[15];
    float r = tint[0], g = tint[1], b = tint[2], a = tint[3];
    float vr = 1.0f, vg = 1.0f, vb = 1.0f;
    if (col) { vr = col[0] * (1.0f / 255.0f); vg = col[1] * (1.0f / 255.0f); vb = col[2] * (1.0f / 255.0f); a *= col[3] * (1.0f / 255.0f); }
    if (flags & 1) {
        float wx = w[0] * x + w[1] * y + w[2] * z + w[3];
        float wy = w[4] * x + w[5] * y + w[6] * z + w[7];
        float wz = w[8] * x + w[9] * y + w[10] * z + w[11];
        float nx = 0.0f, ny = 1.0f, nz = 0.0f, len;
        float lr = env3d.ar, lg = env3d.ag, lb = env3d.ab;
        unsigned i;
        if (nrm) {
            nx = w[0] * nrm[0] + w[1] * nrm[1] + w[2] * nrm[2];
            ny = w[4] * nrm[0] + w[5] * nrm[1] + w[6] * nrm[2];
            nz = w[8] * nrm[0] + w[9] * nrm[1] + w[10] * nrm[2];
            len = nx * nx + ny * ny + nz * nz;
            if (len > 1e-12f) { len = 1.0f / (float)sqrt(len); nx *= len; ny *= len; nz *= len; }
        }
        for (i = 0; i < env3d.lights; i++) {
            const light3d* l = &env3d.light[i];
            float k;
            if (l->type == 1) {
                k = nx * l->x + ny * l->y + nz * l->z;
            } else {
                float dx = l->x - wx, dy = l->y - wy, dz = l->z - wz;
                float d2 = dx * dx + dy * dy + dz * dz, r2 = l->range * l->range, inv;
                if (d2 >= r2 || r2 <= 0.0f) continue;
                inv = d2 > 1e-12f ? 1.0f / (float)sqrt(d2) : 0.0f;
                /* Unity's built-in attenuation (approximated): 1 / (1 + 25 d^2 / range^2) */
                k = (nx * dx + ny * dy + nz * dz) * inv / (1.0f + 25.0f * d2 / r2);
            }
            if (k <= 0.0f) continue;
            lr += l->r * k; lg += l->g * k; lb += l->b * k;
        }
        /* linear light (draw_env's colours are linear): the vertex colour x light encoded by 1/2.2 */
        vr = (float)exp2(log2(vr * lr > 1e-6f ? vr * lr : 1e-6f) * 0.45454545f);
        vg = (float)exp2(log2(vg * lg > 1e-6f ? vg * lg : 1e-6f) * 0.45454545f);
        vb = (float)exp2(log2(vb * lb > 1e-6f ? vb * lb : 1e-6f) * 0.45454545f);
    }
    r *= vr; g *= vg; b *= vb;
    if (env3d.fog && cw > 0.0f) {
        float f;
        if (env3d.fog == 1) f = env3d.fe > env3d.fs ? (env3d.fe - cw) / (env3d.fe - env3d.fs) : 1.0f;
        else if (env3d.fog == 2) f = (float)exp(-env3d.fd * cw);
        else f = (float)exp(-(env3d.fd * cw) * (env3d.fd * cw));
        f = f < 0.0f ? 0.0f : f > 1.0f ? 1.0f : f;
        f = (float)exp2(log2(f > 1e-6f ? f : 1e-6f) * 0.45454545f);   /* the linear fade, encoded */
        if (flags & 8) { r *= f; g *= f; b *= f; }   /* additive fades to nothing */
        else { r = env3d.fr + (r - env3d.fr) * f; g = env3d.fg + (g - env3d.fg) * f; b = env3d.fb + (b - env3d.fb) * f; }
    }
    if (snap > 0.0f) {
        /* the PS1 snap: the world position to the grid, the clip position moved by the view-projection of the step */
        const float* V = env3d.vp;
        float wx = w[0] * x + w[1] * y + w[2] * z + w[3];
        float wy = w[4] * x + w[5] * y + w[6] * z + w[7];
        float wz = w[8] * x + w[9] * y + w[10] * z + w[11];
        float inv = 1.0f / snap, ax = wx + env3d.anchor[0], ay = wy + env3d.anchor[1], az = wz + env3d.anchor[2];
        float dx = (float)floor(ax * snap + 0.5f) * inv - ax, dy = (float)floor(ay * snap + 0.5f) * inv - ay, dz = (float)floor(az * snap + 0.5f) * inv - az;
        cx += V[0] * dx + V[4] * dy + V[8] * dz;
        cy += V[1] * dx + V[5] * dy + V[9] * dz;
        cz += V[2] * dx + V[6] * dy + V[10] * dz;
        cw += V[3] * dx + V[7] * dy + V[11] * dz;
    }
    if (vtx_poly > 0.0f && env3d.pix > 0.0f) {
        float wx = w[0] * x + w[1] * y + w[2] * z + w[3];
        float wy = w[4] * x + w[5] * y + w[6] * z + w[7];
        float wz = w[8] * x + w[9] * y + w[10] * z + w[11];
        float nx = 0.0f, ny = 1.0f, nz = 0.0f, ec[4], s;
        unsigned i;
        if (nrm) {
            float len;
            nx = w[0] * nrm[0] + w[1] * nrm[1] + w[2] * nrm[2];
            ny = w[4] * nrm[0] + w[5] * nrm[1] + w[6] * nrm[2];
            nz = w[8] * nrm[0] + w[9] * nrm[1] + w[10] * nrm[2];
            len = nx * nx + ny * ny + nz * nz;
            len = 1.0f / (float)sqrt(len > 1e-12f ? len : 1e-12f);
            nx *= len; ny *= len; nz *= len;
        }
        s = poly_pull(vtx_poly, env3d.pix, wx, wy, wz, nx, ny, nz, env3d.eye);
        for (i = 0; i < 4; i++)
            ec[i] = env3d.vp[i] * env3d.eye[0] + env3d.vp[4 + i] * env3d.eye[1] + env3d.vp[8 + i] * env3d.eye[2] + env3d.vp[12 + i];
        cx -= (ec[0] - cx) * s; cy -= (ec[1] - cy) * s; cz -= (ec[2] - cz) * s; cw -= (ec[3] - cw) * s;
    }
    o->x = cx; o->y = cy; o->z = cz; o->w = cw;
    o->u = uv ? uv[0] : 0.0f;
    o->v = uv ? uv[1] : 0.0f;
    o->color[0] = unorm8(r); o->color[1] = unorm8(g); o->color[2] = unorm8(b); o->color[3] = unorm8(a);
}

#ifdef U360_HOST_NATIVE
/* u360_mesh.vert's arithmetic, step for step (selects as the shader makes them), for U360_CHECK3D: out x y z w
 * (Unity's clip space, before the shader's flip and depth remap), r g b a (clamped), blend alpha. */
static void gpu_vs_ref(const float* D, const float* E, const float* pos, const float* nrm, const U8* col, float* out) {
    float px = pos[0], py = pos[1], pz = pos[2];
    float ax = nrm ? nrm[0] : 0.0f, ay = nrm ? nrm[1] : 0.0f, az = nrm ? nrm[2] : 0.0f;
    float cx = D[0] * px + D[4] * py + D[8] * pz + D[12];
    float cy = D[1] * px + D[5] * py + D[9] * pz + D[13];
    float cz = D[2] * px + D[6] * py + D[10] * pz + D[14];
    float cw = D[3] * px + D[7] * py + D[11] * pz + D[15];
    float wx = D[16] * px + D[17] * py + D[18] * pz + D[19];
    float wy = D[20] * px + D[21] * py + D[22] * pz + D[23];
    float wz = D[24] * px + D[25] * py + D[26] * pz + D[27];
    float nx = D[16] * ax + D[17] * ay + D[18] * az;
    float ny = D[20] * ax + D[21] * ay + D[22] * az;
    float nz = D[24] * ax + D[25] * ay + D[26] * az;
    float l2 = nx * nx + ny * ny + nz * nz, inv = 1.0f / (float)sqrt(l2 > 1e-12f ? l2 : 1e-12f);
    float lr = E[0], lg = E[1], lb = E[2], c[4], f, fl, fe, fe2, m, s, t;
    unsigned i;
    nx *= inv; ny *= inv; nz *= inv;
    nx = nx + (0.0f - nx) * D[35]; ny = ny + (1.0f - ny) * D[35]; nz = nz + (0.0f - nz) * D[35];
    for (i = 0; i < 8; i++) {
        const float* lp = E + 16 + i * 4;
        const float* lc = E + 48 + i * 4;
        float dx = lp[0] - wx, dy = lp[1] - wy, dz = lp[2] - wz;
        float d2 = dx * dx + dy * dy + dz * dz, r2 = lc[3] * lc[3];
        float in_range = 1.0f - (d2 >= r2 ? 1.0f : 0.0f);
        float kp = (nx * dx + ny * dy + nz * dz) / (float)sqrt(d2 > 1e-12f ? d2 : 1e-12f) / (1.0f + 25.0f * d2 / (r2 > 1e-12f ? r2 : 1e-12f));
        float kd = nx * lp[0] + ny * lp[1] + nz * lp[2], k;
        kp *= in_range;
        k = kp + (kd - kp) * lp[3];
        k = k > 0.0f ? k : 0.0f;
        lr += lc[0] * k; lg += lc[1] * k; lb += lc[2] * k;
    }
    {
        /* linear light, its product with the vertex colour encoded by 1/2.2; unlit draws keep their colours */
        float a0 = col ? col[0] / 255.0f : 1.0f, a1 = col ? col[1] / 255.0f : 1.0f, a2 = col ? col[2] / 255.0f : 1.0f;
        if (D[40] >= 0.5f) a0 = a1 = a2 = 1.0f;   /* an underlay: the vertex colour's alpha alone */
        float e0 = (float)exp2(log2(a0 * lr > 1e-6f ? a0 * lr : 1e-6f) * 0.45454545f);
        float e1 = (float)exp2(log2(a1 * lg > 1e-6f ? a1 * lg : 1e-6f) * 0.45454545f);
        float e2 = (float)exp2(log2(a2 * lb > 1e-6f ? a2 * lb : 1e-6f) * 0.45454545f);
        c[0] = D[28] * (a0 + (e0 - a0) * D[32]);
        c[1] = D[29] * (a1 + (e1 - a1) * D[32]);
        c[2] = D[30] * (a2 + (e2 - a2) * D[32]);
        c[3] = D[31] * (col ? col[3] / 255.0f : 1.0f);
    }
    {
        float wf = cw > 0.0f ? cw : 0.0f;
        fl = E[4] * wf + E[5];
        fe = (float)exp2(-E[6] * wf * 1.4426950f);
        fe2 = (float)exp2(-(E[6] * wf) * (E[6] * wf) * 1.4426950f);
    }
    m = E[3];
    f = 1.0f + (fl - 1.0f) * (m >= 0.5f ? 1.0f : 0.0f);
    f = f + (fe - f) * (m >= 1.5f ? 1.0f : 0.0f);
    f = f + (fe2 - f) * (m >= 2.5f ? 1.0f : 0.0f);
    f = f < 0.0f ? 0.0f : f > 1.0f ? 1.0f : f;
    f = 1.0f + (f - 1.0f) * (cw >= 1e-20f ? 1.0f : 0.0f);
    f = (float)exp2(log2(f > 1e-6f ? f : 1e-6f) * 0.45454545f);
    for (i = 0; i < 3; i++) {
        float fogged = E[8 + i] + (c[i] - E[8 + i]) * f, faded = c[i] * f;
        c[i] = fogged + (faded - fogged) * D[33];
    }
    s = E[12] >= 0.5f ? 1.0f : 0.0f;
    t = 0.0f;
    {
        /* the world snap: the world position to the grid, the clip position moved by the view-projection (E 80-95) */
        const float* W = D + 16;
        const float* V = E + 80;
        float wx = W[0] * px + W[1] * py + W[2] * pz + W[3];
        float wy = W[4] * px + W[5] * py + W[6] * pz + W[7];
        float wz = W[8] * px + W[9] * py + W[10] * pz + W[11];
        float ax = wx + E[14], ay = wy + E[15], az = wz + E[11];   /* the grid's anchor (the camera) */
        float dx = (float)floor(ax * E[12] + 0.5f) * E[13] - ax, dy = (float)floor(ay * E[12] + 0.5f) * E[13] - ay;
        float dz = (float)floor(az * E[12] + 0.5f) * E[13] - az;
        cx += (V[0] * dx + V[4] * dy + V[8] * dz) * s;
        cy += (V[1] * dx + V[5] * dy + V[9] * dz) * s;
        cz += (V[2] * dx + V[6] * dy + V[10] * dz) * s;
        cw += (V[3] * dx + V[7] * dy + V[11] * dz) * s;
        (void)t;
    }
    {
        /* PS1Shader's depth offset (D 41 the factor, E 96-99 the eye and pixel angle, E 100-103 the eye's clip position) */
        float pull = poly_pull(D[41], E[99], wx, wy, wz, nx, ny, nz, E + 96);
        cx -= (E[100] - cx) * pull; cy -= (E[101] - cy) * pull; cz -= (E[102] - cz) * pull; cw -= (E[103] - cw) * pull;
    }
    out[0] = cx; out[1] = cy; out[2] = cz; out[3] = cw;
    for (i = 0; i < 4; i++) out[4 + i] = c[i] < 0.0f ? 0.0f : c[i] > 1.0f ? 1.0f : c[i];
    out[8] = D[34];
}
static int check3d = -1;
static double check3d_pos, check3d_col;
static unsigned long check3d_verts, check3d_draws, check3d_snaps;
void u360_check3d_report(void) {
    if (check3d_draws)
        fprintf(stderr, "CHECK3D %lu GPU draws, %lu vertices: largest clip-space difference %.6g (w-relative), colour %.4f; %lu "
                        "differed by a snap step\n", check3d_draws, check3d_verts, check3d_pos, check3d_col, check3d_snaps);
}
#endif

void i4_u3609_drawX5Fmesh(wasmModuleInstance* inst, U32 args) {
    const U8* p;
    float mvp[16], w[12], tint[4], cutoff, snap, sdf_scale = 1.0f, sdf_du = 0.0f, sdf_dv = 0.0f;
    U32 mesh, first, count, flags, cull, k, t;
    int tex;
    u360_item* it;
    unsigned mode;
    const mesh3d* m = NULL;
    /* sprites' and canvas meshes' own vertices */
    U32 own_n = 0, own_tris = 0;
    const U8 *own_pos = NULL, *own_uv = NULL, *own_col = NULL, *own_idx = NULL;
    double t0 = draw_now_ms();
    (void)inst;
    if (draw_view_count == 0 || !srt_mem_ok(args, 46 * 4)) return;
    p = srt_mem_ptr(args);
    mesh = le32(p); first = le32(p + 4); count = le32(p + 8); tex = (int)le32(p + 12); flags = le32(p + 16);
    cutoff = lef(p + 20);
    for (k = 0; k < 16; k++) mvp[k] = lef(p + 24 + k * 4);
    for (k = 0; k < 12; k++) w[k] = lef(p + 88 + k * 4);
    for (k = 0; k < 4; k++) tint[k] = lef(p + 136 + k * 4);
    snap = lef(p + 152);
    cull = le32(p + 156);
    vtx_poly = lef(p + 172);   /* PS1Shader's depth offset factor (0: none) */
    if (!(vtx_poly > 0.0f && vtx_poly < 64.0f)) vtx_poly = 0.0f;
    if (flags & 32) { sdf_scale = lef(p + 160); sdf_du = lef(p + 164); sdf_dv = lef(p + 168); }
    fold_view_rect(mvp);
    if (flags & 16) {
        if (!srt_mem_ok(args, 52 * 4)) return;
        own_n = le32(p + 184); own_tris = le32(p + 200);
        if (own_n == 0 || own_tris == 0) return;
        if (!srt_mem_ok(le32(p + 188), own_n * 12) || !srt_mem_ok(le32(p + 204), own_tris * 4)) return;
        own_pos = srt_mem_ptr(le32(p + 188));
        own_uv = le32(p + 192) && srt_mem_ok(le32(p + 192), own_n * 8) ? srt_mem_ptr(le32(p + 192)) : NULL;
        own_col = le32(p + 196) && srt_mem_ok(le32(p + 196), own_n * 4) ? srt_mem_ptr(le32(p + 196)) : NULL;
        own_idx = srt_mem_ptr(le32(p + 204));
        first = 0;
        count = own_tris;
    } else {
        if (mesh >= meshes3d_cap) return;
        m = &meshes3d[mesh];
        if (m->m.n == 0 || first >= m->m.ni) return;
        if (first + count > m->m.ni) count = m->m.ni - first;
    }
    count -= count % 3;
    if (count == 0) return;
    if (!draw_grow((void**)&draw_items, &draw_item_cap, draw_item_count + 1, sizeof(u360_item))) return;
    /* 45: blended and writing depth (flags 512: a material's _ZWrite 1 with alpha blending) */
    mode = (flags & 4096) ? 47u : (flags & 8192) ? 48u : (flags & 32) ? 44u : (flags & 8) ? 43u
         : (flags & 4) ? ((flags & 1024) ? 46u : (flags & 512) ? 45u : 41u) : (flags & 16384) ? 50u : (flags & 2) ? 42u : 40u;
    if (mode == 50 && !(flags & 2)) cutoff = 0.0f;   /* meshcut.frag: nothing cut */
#ifdef U360_HOST_NATIVE
    if (check3d < 0) check3d = getenv("U360_CHECK3D") && *getenv("U360_CHECK3D") == '1';
#endif
    /* SDF text's edge and sharpness ride on its vertices (below); culling only for the modes with culling pipelines */
    if (m && u360_gpu_meshes && (!cull || mode == 40 || mode == 42 || mode == 50)) {
        /* the GPU's draw: the mesh, its index range and its constants (u360_mesh.vert) */
        float* b;
        int env = env_block(snap);
        if (env < 0 || !draw_grow((void**)&draw_blocks3d, &draw_block3d_cap, draw_block3d_count + 1, U360_BLOCK3D * sizeof(float))) return;
        b = draw_blocks3d + draw_block3d_count * U360_BLOCK3D;
        memcpy(b, mvp, 16 * sizeof(float));
        memcpy(b + 16, w, 12 * sizeof(float));
        memcpy(b + 28, tint, 4 * sizeof(float));
        b[32] = (flags & 1) ? 1.0f : 0.0f;
        b[33] = (flags & 8) ? 1.0f : 0.0f;
        b[34] = mode == 42 || mode == 50 ? unorm8(cutoff) / 255.0f : 1.0f;
        b[35] = m->m.nrm ? 0.0f : 1.0f;
        /* TextMesh Pro's edge and sharpness (the CPU path's blend bytes, the same quantizing), its uv offset, an underlay */
        if (mode == 44) {
            float sq = sdf_scale * 4.0f + 0.5f;
            b[36] = unorm8(cutoff) / 255.0f;
            b[37] = (float)(U8)(sq < 1.0f ? 1.0f : sq > 255.0f ? 255.0f : sq) / 255.0f;
        } else b[36] = b[37] = 1.0f;
        b[38] = sdf_du; b[39] = sdf_dv;
        b[40] = (flags & 2048) ? 1.0f : 0.0f;
        b[41] = vtx_poly;   /* PS1Shader's depth offset factor */
        b[42] = b[43] = 0.0f;
        it = &draw_items[draw_item_count++];
        memset(it, 0, sizeof(*it));
        it->texture = tex >= 0 ? draw_texture(tex) : -1;
        it->filter = ((flags >> 6) & 7u) | (cull & 3u) << 4;   /* bit 0 nearest, 1 U repeats, 2 V repeats; 4-5 the cull */
        it->mode = mode;
        it->first = first;
        it->count = count;
        it->x0 = 1.0f; it->x1 = 0.0f;   /* no box: drawn wherever it lands */
        it->textures[0] = it->textures[1] = -1;
        it->mesh = mesh + 1;
        it->block = draw_block3d_count++;
        it->env = (unsigned)env;
        draw_views[draw_view_count - 1].items++;
#ifdef U360_HOST_NATIVE
        if (check3d) {
            /* the CPU's vertices for the same triangles, against the shader's arithmetic */
            const float* E = draw_envs3d + env * U360_ENV3D;
            check3d_draws++;
            for (t = 0; t < count; t++) {
                u360_vertex3d o;
                float g[9], d, dc, scale;
                U32 v = m->m.idx[first + t];
                vertex3d(&o, mvp, w, tint, flags, snap, m->m.pos + v * 3, m->m.nrm ? m->m.nrm + v * 3 : NULL,
                         m->m.uv ? m->m.uv + v * 2 : NULL, m->m.col ? m->m.col + v * 4 : NULL);
                gpu_vs_ref(b, E, m->m.pos + v * 3, m->m.nrm ? m->m.nrm + v * 3 : NULL, m->m.col ? m->m.col + v * 4 : NULL, g);
                scale = o.w > 0.0f ? o.w : -o.w;
                if (scale < 1e-6f) scale = 1e-6f;
                d = (float)fabs(o.z - g[2]) / scale;
                if ((float)fabs(o.w - g[3]) / scale > d) d = (float)fabs(o.w - g[3]) / scale;
                {
                    /* x and y: a snap step apart (a rounding at a grid line) counts separately */
                    float dx = (float)fabs(o.x - g[0]) / scale, dy = (float)fabs(o.y - g[1]) / scale;
                    float step = snap > 0.0f ? 1.5f / snap : 0.0f;
                    if (step > 0.0f && (dx > 1e-4f || dy > 1e-4f) && dx <= step && dy <= step) check3d_snaps++;
                    else { if (dx > d) d = dx; if (dy > d) d = dy; }
                }
                if (d > check3d_pos) check3d_pos = d;
                for (k = 0; k < 4; k++) {
                    dc = (float)fabs(o.color[k] / 255.0f - g[4 + k]);
                    if (dc > check3d_col) check3d_col = dc;
                }
                dc = (float)fabs((mode == 42 || mode == 50 ? unorm8(cutoff) : 255) / 255.0f - g[8]);
                if (dc > check3d_col) check3d_col = dc;
                check3d_verts++;
            }
        }
#endif
        draw_build_ms += draw_now_ms() - t0;
        return;
    }
    if (!draw_grow((void**)&draw_verts3d, &draw_vert3d_cap, draw_vert3d_count + count, sizeof(u360_vertex3d))) return;
    it = &draw_items[draw_item_count++];
    memset(it, 0, sizeof(*it));
    it->texture = tex >= 0 ? draw_texture(tex) : -1;
    it->filter = (flags >> 6) & 7u;
    it->mode = mode;
    it->first = draw_vert3d_count;
    it->x0 = 1.0f; it->x1 = 0.0f;   /* no box: drawn wherever it lands */
    it->textures[0] = it->textures[1] = -1;
    for (t = 0; t < count; t += 3) {
        u360_vertex3d* o = draw_verts3d + draw_vert3d_count;
        for (k = 0; k < 3; k++) {
            const U8* vc;
            U8 under[4];
            float uu[2];
            const float* up = NULL;
            if (m) {
                U32 v = m->m.idx[first + t + k];
                vc = m->m.col ? m->m.col + v * 4 : NULL;
                if (m->m.uv) { uu[0] = m->m.uv[v * 2] + sdf_du; uu[1] = m->m.uv[v * 2 + 1] + sdf_dv; up = uu; }
                if ((flags & 2048) && vc) { under[0] = under[1] = under[2] = 255; under[3] = vc[3]; vc = under; }
                vertex3d(&o[k], mvp, w, tint, flags, snap, m->m.pos + v * 3, m->m.nrm ? m->m.nrm + v * 3 : NULL, up, vc);
            } else {
                U32 v = le32(own_idx + (t + k) * 4);
                float pp[3];
                if (v >= own_n) v = 0;
                pp[0] = lef(own_pos + v * 12); pp[1] = lef(own_pos + v * 12 + 4); pp[2] = lef(own_pos + v * 12 + 8);
                if (own_uv) { uu[0] = lef(own_uv + v * 8) + sdf_du; uu[1] = lef(own_uv + v * 8 + 4) + sdf_dv; up = uu; }
                vc = own_col ? own_col + v * 4 : NULL;
                if ((flags & 2048) && vc) { under[0] = under[1] = under[2] = 255; under[3] = vc[3]; vc = under; }
                vertex3d(&o[k], mvp, w, tint, flags & ~1u, snap, pp, NULL, up, vc);
            }
            if (mode == 44) {
                /* meshsdf.frag: the edge, and the sharpness in quarter steps */
                float sq = sdf_scale * 4.0f + 0.5f;
                o[k].blend[0] = unorm8(cutoff);
                o[k].blend[1] = (U8)(sq < 1.0f ? 1.0f : sq > 255.0f ? 255.0f : sq);
                o[k].blend[2] = o[k].blend[3] = 255;
            } else {
                o[k].blend[0] = o[k].blend[1] = o[k].blend[2] = 255;
                o[k].blend[3] = mode == 42 || mode == 50 ? unorm8(cutoff) : 255;
            }
        }
        if (cull && o[0].w > 0.0f && o[1].w > 0.0f && o[2].w > 0.0f) {
            /* Unity's front faces wind clockwise on the screen (y up): drop the side the material culls */
            float ax = o[0].x / o[0].w, ay = o[0].y / o[0].w, bx = o[1].x / o[1].w, by = o[1].y / o[1].w, qx = o[2].x / o[2].w, qy = o[2].y / o[2].w;
            float area = (bx - ax) * (qy - ay) - (qx - ax) * (by - ay);
            if ((cull == 1 && area > 0.0f) || (cull == 2 && area < 0.0f)) continue;
        }
        draw_vert3d_count += 3;
    }
    it->count = draw_vert3d_count - it->first;
    if (it->count == 0) { draw_item_count--; return; }
    draw_views[draw_view_count - 1].items++;
    draw_build_ms += draw_now_ms() - t0;
}
