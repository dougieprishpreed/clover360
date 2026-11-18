/* ---- 3D draws (Clover360: Unity360.Engine.Scene3D) ------------------------------------------
 * Included at the end of u360_imports.c (it shares the frame's draw list). The glue keeps meshes
 * host-side and turns each draw into clip-space triangles already lit and fogged: vertex lighting
 * is what the PS1 look wants, and the console then needs one pass-through vertex shader.
 *
 * mesh_data(id, version, n, pos, nrm, uv, col, ni, idx): a mesh's vertices (f32 x y z; normals
 * f32 x y z or 0; uvs f32 u v or 0; colours u8 r g b a or 0) and u32 indices, kept by id until
 * its version changes.
 * draw_env(args): the lights and fog for the draws after it (until the next draw_env):
 *   f32 ambient r g b, u32 fog (0 off, 1 linear, 2 exp, 3 exp2), f32 start end density, f32 fog r g b,
 *   u32 lights, then per light 12 f32: type (0 spot, 1 directional, 2 point), x y z (position, or
 *   for a directional light the direction toward it), r g b (colour x intensity), range, 4 unused.
 * draw_mesh(args): u32 mesh, first index, index count, texture (-1 none), flags (1 lit, 2 cutout,
 *   4 transparent, 8 additive, 16 its own vertices: n, pos, uv, col and a u32 triangle list
 *   follow at 46..), f32 cutoff, 16 f32 model-view-projection (Unity's m00 m10 m20 m30 m01 ...),
 *   12 f32 the world matrix's rows 0-2 (m00 m01 m02 m03 m10 ...), f32 colour r g b a, f32 snap grid
 *   (0 off), u32 cull (0 off, 1 back, 2 front).
 *   46 u32 n, 47 pos (f32 x y z), 48 uv (f32 u v), 49 col (u8 rgba), 50 tri count, 51 tris (u32).
 * flags 32: TextMesh Pro SDF text (mode 44).
 * The items: mode 40 opaque, 41 alpha blended, 42 cut out (blend alpha = cutoff), 43 additive, 44 SDF text.
 */

typedef struct mesh3d {
    U32 version, n, ni;
    float* pos;      /* x y z */
    float* nrm;      /* x y z, or NULL */
    float* uv;       /* u v, or NULL */
    U8* col;         /* r g b a, or NULL */
    U32* idx;
} mesh3d;

static mesh3d* meshes3d;
static unsigned meshes3d_cap;
static u360_vertex3d* draw_verts3d;
static unsigned draw_vert3d_count, draw_vert3d_cap;

typedef struct light3d { int type; float x, y, z, r, g, b, range; } light3d;
static struct {
    float ar, ag, ab;
    int fog;
    float fs, fe, fd, fr, fg, fb;
    unsigned lights;
    light3d light[8];
} env3d;

static void mesh_free(mesh3d* m) {
    free(m->pos); free(m->nrm); free(m->uv); free(m->col); free(m->idx);
    memset(m, 0, sizeof(*m));
}

void i4_u3609_meshX5Fdata(wasmModuleInstance* inst, U32 id, U32 version, U32 n, U32 pos, U32 nrm, U32 uv, U32 col, U32 ni, U32 idx) {
    mesh3d* m;
    U32 i;
    const U8* s;
    (void)inst;
    if (id >= 1u << 20) return;
    if (id >= meshes3d_cap) {
        unsigned c = meshes3d_cap ? meshes3d_cap : 256, old = meshes3d_cap;
        void* b;
        while (c <= id) c *= 2;
        b = realloc(meshes3d, (size_t)c * sizeof(mesh3d));
        if (b == NULL) return;
        meshes3d = (mesh3d*)b;
        memset(meshes3d + old, 0, (size_t)(c - old) * sizeof(mesh3d));
        meshes3d_cap = c;
    }
    m = &meshes3d[id];
    mesh_free(m);
    m->version = version;
    if (n == 0 || !srt_mem_ok(pos, n * 12) || (ni && !srt_mem_ok(idx, ni * 4))) return;
    m->n = n;
    m->ni = ni;
    m->pos = (float*)malloc((size_t)n * 12);
    m->idx = (U32*)malloc((size_t)(ni ? ni : 1) * 4);
    if (!m->pos || !m->idx) { mesh_free(m); return; }
    s = srt_mem_ptr(pos);
    for (i = 0; i < n * 3; i++) m->pos[i] = lef(s + i * 4);
    if (nrm && srt_mem_ok(nrm, n * 12) && (m->nrm = (float*)malloc((size_t)n * 12)) != NULL) {
        s = srt_mem_ptr(nrm);
        for (i = 0; i < n * 3; i++) m->nrm[i] = lef(s + i * 4);
    }
    if (uv && srt_mem_ok(uv, n * 8) && (m->uv = (float*)malloc((size_t)n * 8)) != NULL) {
        s = srt_mem_ptr(uv);
        for (i = 0; i < n * 2; i++) m->uv[i] = lef(s + i * 4);
    }
    if (col && srt_mem_ok(col, n * 4) && (m->col = (U8*)malloc((size_t)n * 4)) != NULL) memcpy(m->col, srt_mem_ptr(col), (size_t)n * 4);
    s = srt_mem_ptr(idx);
    for (i = 0; i < ni; i++) m->idx[i] = le32(s + i * 4);
}

U32 i4_u36012_meshX5Fversion(wasmModuleInstance* inst, U32 id) {
    (void)inst;
    return id < meshes3d_cap ? meshes3d[id].version : 0xFFFFFFFFu;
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
    if (col) { r *= col[0] * (1.0f / 255.0f); g *= col[1] * (1.0f / 255.0f); b *= col[2] * (1.0f / 255.0f); a *= col[3] * (1.0f / 255.0f); }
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
        r *= lr; g *= lg; b *= lb;
    }
    if (env3d.fog && cw > 0.0f) {
        float f;
        if (env3d.fog == 1) f = env3d.fe > env3d.fs ? (env3d.fe - cw) / (env3d.fe - env3d.fs) : 1.0f;
        else if (env3d.fog == 2) f = (float)exp(-env3d.fd * cw);
        else f = (float)exp(-(env3d.fd * cw) * (env3d.fd * cw));
        f = f < 0.0f ? 0.0f : f > 1.0f ? 1.0f : f;
        if (flags & 8) { r *= f; g *= f; b *= f; }   /* additive fades to nothing */
        else { r = env3d.fr + (r - env3d.fr) * f; g = env3d.fg + (g - env3d.fg) * f; b = env3d.fb + (b - env3d.fb) * f; }
    }
    if (snap > 0.0f && cw > 1e-6f) {
        /* the PS1 vertex jitter: positions snapped to a coarse grid on the screen */
        float inv = 1.0f / cw;
        cx = (float)floor(cx * inv * snap + 0.5f) / snap * cw;
        cy = (float)floor(cy * inv * snap + 0.5f) / snap * cw;
    }
    o->x = cx; o->y = cy; o->z = cz; o->w = cw;
    o->u = uv ? uv[0] : 0.0f;
    o->v = uv ? uv[1] : 0.0f;
    o->color[0] = unorm8(r); o->color[1] = unorm8(g); o->color[2] = unorm8(b); o->color[3] = unorm8(a);
}

void i4_u3609_drawX5Fmesh(wasmModuleInstance* inst, U32 args) {
    const U8* p;
    float mvp[16], w[12], tint[4], cutoff, snap;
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
    {
        /* A camera over part of its target (Camera.rect): its clip space folded into the target's (Unity's
         * pixel rect, y from the bottom, as the views' scissors take it). */
        const u360_view* cv = &draw_views[draw_view_count - 1];
        float tw = cv->tw ? (float)cv->tw : 1.0f, th = cv->th ? (float)cv->th : 1.0f;
        if (cv->w > 0.0f && cv->h > 0.0f && (cv->x != 0.0f || cv->y != 0.0f || cv->w < tw || cv->h < th)) {
            float sx = cv->w / tw, ox = (2.0f * cv->x + cv->w) / tw - 1.0f;
            float sy = cv->h / th, oy = (2.0f * cv->y + cv->h) / th - 1.0f;
            for (k = 0; k < 4; k++) {
                mvp[k * 4] = sx * mvp[k * 4] + ox * mvp[k * 4 + 3];
                mvp[k * 4 + 1] = sy * mvp[k * 4 + 1] + oy * mvp[k * 4 + 3];
            }
        }
    }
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
        if (m->n == 0 || first >= m->ni) return;
        if (first + count > m->ni) count = m->ni - first;
    }
    count -= count % 3;
    if (count == 0) return;
    if (!draw_grow((void**)&draw_items, &draw_item_cap, draw_item_count + 1, sizeof(u360_item))) return;
    if (!draw_grow((void**)&draw_verts3d, &draw_vert3d_cap, draw_vert3d_count + count, sizeof(u360_vertex3d))) return;
    mode = (flags & 32) ? 44u : (flags & 8) ? 43u : (flags & 4) ? 41u : (flags & 2) ? 42u : 40u;
    it = &draw_items[draw_item_count++];
    memset(it, 0, sizeof(*it));
    it->texture = tex >= 0 ? draw_texture(tex) : -1;
    it->mode = mode;
    it->first = draw_vert3d_count;
    it->x0 = 1.0f; it->x1 = 0.0f;   /* no box: drawn wherever it lands */
    it->textures[0] = it->textures[1] = -1;
    for (t = 0; t < count; t += 3) {
        u360_vertex3d* o = draw_verts3d + draw_vert3d_count;
        for (k = 0; k < 3; k++) {
            if (m) {
                U32 v = m->idx[first + t + k];
                if (v >= m->n) v = 0;
                vertex3d(&o[k], mvp, w, tint, flags, snap, m->pos + v * 3, m->nrm ? m->nrm + v * 3 : NULL, m->uv ? m->uv + v * 2 : NULL,
                         m->col ? m->col + v * 4 : NULL);
            } else {
                U32 v = le32(own_idx + (t + k) * 4);
                float pp[3], uu[2];
                if (v >= own_n) v = 0;
                pp[0] = lef(own_pos + v * 12); pp[1] = lef(own_pos + v * 12 + 4); pp[2] = lef(own_pos + v * 12 + 8);
                if (own_uv) { uu[0] = lef(own_uv + v * 8); uu[1] = lef(own_uv + v * 8 + 4); }
                vertex3d(&o[k], mvp, w, tint, flags & ~1u, snap, pp, NULL, own_uv ? uu : NULL, own_col ? own_col + v * 4 : NULL);
            }
            o[k].blend[0] = o[k].blend[1] = o[k].blend[2] = 255;
            o[k].blend[3] = mode == 42 ? unorm8(cutoff) : 255;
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
