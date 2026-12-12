/* The translated player (work/managed/c) as a headless PC program: the
 * console build's code path without the console. It checks what the XEX
 * would get each frame (the draw list's structure, textures, audio) and
 * logs the player's output.
 *
 *   host_native [--root DIR] [--frames N] [--memory MB] [--audio-out F.wav] [-- player args...]
 *
 * --root (default ".") is mounted as the player's "/"; the player's own
 * arguments follow "--" (default: run --console 1 --data /work/GameData
 * --save /work/managed/save_native). Build: tools/build_console.py --native. */
#include <math.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <time.h>
#include "u360_host.h"
#ifdef U360_LHS_SIM
unsigned long long u360_libm_calls[4];   /* w2c2_base.h: the console's library rounding and divides, counted */
#endif

static long frames_left = 3600, frame_no;

#ifdef U360_COVERAGE
/* host_native_cov (build_console.py --coverage, from Cuphead360): each translated function's calls and the frame of its
   first, written to U360_COVERAGE_OUT (default coverage.bin) every 600 frames and at exit: pairs of little-endian u32
   by index fN (tools/coverage.py reads them; code paging pages what never ran). */
#define U360_COV_MAX (1u << 19)
unsigned u360_cov[U360_COV_MAX], u360_cov_first[U360_COV_MAX], u360_cov_frame;
static void cov_write(void) {
    const char* path = getenv("U360_COVERAGE_OUT");
    FILE* f = fopen(path && *path ? path : "coverage.bin", "wb");
    unsigned i;
    if (!f) return;
    for (i = 0; i < U360_COV_MAX; i++) {
        fwrite(&u360_cov[i], 4, 1, f);
        fwrite(&u360_cov_first[i], 4, 1, f);
    }
    fclose(f);
}
#endif
static unsigned long draw_items, draw_vertices, draw_vertices3d, draw_meshes3d, views_seen, bad_lists, textures_files, textures_pixels;
/* Render texture passes that go on with what the target held, as xsdk/main.cpp begins them: a camera back on a target drawn
 * earlier in the frame, after another target's pass, not clearing all of its colour (the room's Camera Ui Global). */
static unsigned long rt_resumes;
static unsigned long audio_frames;
static FILE* wav;
static clock_t started;
static unsigned long loading_frames;   /* frames marked the loading screen (the console's host draws these again during a hold-up) */
static unsigned long ahead_frames;     /* the hourglass's frames recorded ahead (not drawn) */

/* U360_TRACE_TEX=<ctex dir>: the textures each frame draws and what they
 * cost the console (their .ctx sizes, runtime ones at 4 bytes a pixel), with
 * how much of that only items wholly off their view draw. A line when a
 * texture is first drawn, and one when the frame's set changes by a MB. */
#define TRACE_IDS 65536
static const char* trace_dir;
static char* tex_key[TRACE_IDS];
static long tex_bytes[TRACE_IDS];          /* -1 not known yet */
static unsigned char tex_seen[TRACE_IDS];  /* drawn before */
static long tex_on_frame[TRACE_IDS], tex_any_frame[TRACE_IDS];
static long trace_last_total = -1;

/* U360_TRACE_DRAWN=<file>: for tools/texture_cache_sim.py, a line a drawn frame ("F frame loading id id ...":
 * the textures its items sample, once each), each read-ahead ask ("A frame id wanted"), each texture named or
 * given pixels ("K id key", "P id") and the scene read-ahead's marks ("S frame begin"). */
static FILE* drawn_trace;
static unsigned long gc_decommits, gc_commits;   /* the collector's pages given back and taken again (calls) */
static long drawn_mark[TRACE_IDS];
/* The most screen pixels a unit of each texture's u and of its v was drawn across ("D id du dv" lines at the end: over
 * the page's width and height, the screen pixels a texel covered at most; tools/texture_density.py). */
static float drawn_du[TRACE_IDS], drawn_dv[TRACE_IDS];

static void drawn_density(const u360_frame* f, const u360_item* it) {
    const u360_vertex* v = f->vertices + it->first;
    unsigned t, n = it->count / 3;
    if (n > 20) n = 3;   /* a mesh: one transform for all of it */
    for (t = 0; t < n; t++, v += 3) {
        double e1x = v[1].x - v[0].x, e1y = v[1].y - v[0].y, e2x = v[2].x - v[0].x, e2y = v[2].y - v[0].y;
        double d1u = v[1].u - v[0].u, d1v = v[1].v - v[0].v, d2u = v[2].u - v[0].u, d2v = v[2].v - v[0].v;
        double det = d1u * d2v - d1v * d2u, jxu, jyu, jxv, jyv, su, sv;
        if (det > -1e-12 && det < 1e-12) continue;
        jxu = (e1x * d2v - e2x * d1v) / det;
        jyu = (e1y * d2v - e2y * d1v) / det;
        jxv = (e2x * d1u - e1x * d2u) / det;
        jyv = (e2y * d1u - e1y * d2u) / det;
        su = sqrt(jxu * jxu + jyu * jyu);
        sv = sqrt(jxv * jxv + jyv * jyv);
        if (su > drawn_du[it->texture]) drawn_du[it->texture] = (float)su;
        if (sv > drawn_dv[it->texture]) drawn_dv[it->texture] = (float)sv;
    }
}

/* U360_FRAME_MS=n: each frame takes at least n ms, as on the console (its
 * frame step and audio step follow the clock, so the game runs differently). */
static long frame_ms;
static clock_t frame_start;

static long tex_cost(int id) {
    if (tex_bytes[id] < 0 && tex_key[id] && trace_dir) {
        char path[1024];
        FILE* f;
        snprintf(path, sizeof(path), "%s/%s.ctx", trace_dir, tex_key[id]);
        f = fopen(path, "rb");
        tex_bytes[id] = 0;
        if (f) {
            fseek(f, 0, SEEK_END);
            tex_bytes[id] = ftell(f);
            fclose(f);
        }
    }
    return tex_bytes[id] < 0 ? 0 : tex_bytes[id];
}

static void trace_item(const u360_item* it, const u360_view* v) {
    int id = it->texture, on;
    if (id < 0 || id >= TRACE_IDS) return;
    on = !(it->x1 < v->x || it->x0 > v->x + v->w || it->y1 < v->y || it->y0 > v->y + v->h);
    if (on) tex_on_frame[id] = frame_no;
    tex_any_frame[id] = frame_no;
    if (!tex_seen[id]) {
        tex_seen[id] = 1;
        printf("TEX first drawn frame %ld: %s, %ld KB%s\n", frame_no, tex_key[id] ? tex_key[id] : "(runtime)", tex_cost(id) >> 10,
               on ? "" : " (off its view)");
    }
}

static void trace_frame(void) {
    long total = 0, off = 0;
    int id, n = 0, n_off = 0;
    for (id = 0; id < TRACE_IDS; id++) {
        if (tex_any_frame[id] != frame_no || !tex_seen[id]) continue;
        n++;
        total += tex_cost(id);
        if (tex_on_frame[id] != frame_no) {
            n_off++;
            off += tex_cost(id);
        }
    }
    if (trace_last_total < 0 || total > trace_last_total + (1 << 20) || total + (1 << 20) < trace_last_total) {
        printf("TEXSET frame %ld: %d textures, %ld MB; drawn only off view: %d, %ld MB\n", frame_no, n, total >> 20, n_off, off >> 20);
        trace_last_total = total;
    }
}

/* A check of the console's audio carry-on (u360_mix_extend: its audio thread mixing the last mix's voices on
 * while the game is late): U360_TEST_CARRY="N,F": every Nth frame, F frames carried on before it, as if
 * that frame had come F frames late. The WAV should run on without a seam (CARRY lines: where). */
static void test_carry(void) {
    static int every = -1, frames = 0;
    if (every < 0) {
        const char* e = getenv("U360_TEST_CARRY");
        every = 0;
        if (e != NULL && sscanf(e, "%d,%d", &every, &frames) != 2) every = 0;
    }
    if (every > 0 && frame_no > 0 && frame_no % every == 0) {
        unsigned long at = audio_frames;
        int done = 0, n;
        while (done < frames && (n = u360_mix_extend(frames - done < 256 ? frames - done : 256)) > 0) done += n;
        printf("CARRY frame %ld: %d frames carried on at output frame %lu\n", frame_no, done, at);
    }
}

/* U360_STACK_REPORT=1 (Windows): the guest thread's deepest stack use. Its stack is painted below the first
 * frame's depth, and the untouched paint is found again every 300 frames. The console's game thread has 16 MB
 * (u360_start(16)); this check runs with U360_STACK_MB (default 64). */
#ifdef _WIN32
__declspec(dllimport) void __stdcall GetCurrentThreadStackLimits(unsigned long long* low, unsigned long long* high);
static unsigned long long stack_lo, stack_hi, stack_peak_kb;
static void stack_report(void) {
    static int on = -1;
    volatile char here = 0;
    if (on < 0) {
        on = getenv("U360_STACK_REPORT") != NULL;
        if (on) {
            GetCurrentThreadStackLimits(&stack_lo, &stack_hi);
            stack_lo += 64 * 1024;   /* past the guard pages */
            memset((void*)(uintptr_t)stack_lo, 0xCD, (size_t)((uintptr_t)&here - 16384 - stack_lo));
        }
    }
    if (!on || frame_no % 300 != 0) return;
    {
        const unsigned* p = (const unsigned*)(uintptr_t)stack_lo;
        unsigned long long kb;
        while ((uintptr_t)p < (uintptr_t)&here && *p == 0xCDCDCDCDu) ++p;
        kb = (stack_hi - (uintptr_t)p) >> 10;
        if (kb > stack_peak_kb) stack_peak_kb = kb;
        printf("[host] frame %ld: guest stack deepest %llu KB of %llu KB\n", frame_no, stack_peak_kb, (stack_hi - stack_lo + 65536) >> 10);
    }
}
/* U360_IO_REPORT=1 (Windows): the process's file reads, a line whenever a frame read 4 MB or more (a load):
 * the console's heartbeat counts the same bytes, so a frozen console's log shows how far its load had got. */
typedef struct { unsigned long long r_ops, w_ops, o_ops, r_bytes, w_bytes, o_bytes; } host_io_counters;
__declspec(dllimport) int __stdcall GetProcessIoCounters(void* process, host_io_counters* out);
__declspec(dllimport) void* __stdcall GetCurrentProcess(void);
static void io_report(void) {
    static int on = -1;
    static unsigned long long last_bytes, last_ops;
    host_io_counters c;
    if (on < 0) on = getenv("U360_IO_REPORT") != NULL;
    if (!on || !GetProcessIoCounters(GetCurrentProcess(), &c)) return;
    if (c.r_bytes - last_bytes >= (4u << 20))
        printf("[host] frame %ld: %llu MB read since the last frame (%llu reads); %llu MB in all\n", frame_no,
               (c.r_bytes - last_bytes) >> 20, c.r_ops - last_ops, c.r_bytes >> 20);
    last_bytes = c.r_bytes;
    last_ops = c.r_ops;
}
/* The runtime's file calls, counted as the console's heartbeat counts them (main.cpp's __wrap_srt_plat_*):
 * build_console.py compiles srt_plat_win32.c with its three renamed *_real. U360_IO_COUNTS=1: the counts at each
 * frame that read 4 MB or more, and every 100th read during it; U360_IO_PARK=N: read N parks its thread (prints
 * "[io] parked", then spins), so tools/sample_native.py --after "\[io\] parked" shows what asked for it. */
#include "srt_plat.h"
int srt_plat_open_real(const char* path, int flags, srt_file** out);
int srt_plat_read_real(srt_file* f, void* buf, size_t len, size_t* done);
int srt_plat_seek_real(srt_file* f, srt_i64 offset, int whence, srt_u64* newpos);
__declspec(dllimport) void __stdcall Sleep(unsigned long ms);
static volatile long io_opens, io_reads, io_seeks;
static volatile unsigned long long io_bytes;
static long io_park = -2;
static int io_counts = -1;
static char io_last_path[300] = "";
static long io_open_now, io_open_most;   /* files open at once (xsdk has 32 slots in all) */
int srt_plat_close_real(srt_file* f);
int srt_plat_open(const char* path, int flags, srt_file** out) {
    int r;
    ++io_opens;
    snprintf(io_last_path, sizeof(io_last_path), "%s", path);
    r = srt_plat_open_real(path, flags, out);
    if (r == 0 && ++io_open_now > io_open_most) io_open_most = io_open_now;
    if (io_counts < 0) io_counts = getenv("U360_IO_COUNTS") != NULL;
    if (io_counts)
        printf("[io] open #%ld %s (frame %ld, read %ld): %s; %ld open now, %ld at most\n", io_opens, path, frame_no, io_reads,
               r == 0 ? "ok" : "failed", io_open_now, io_open_most);
    return r;
}
int srt_plat_close(srt_file* f) {
    --io_open_now;
    return srt_plat_close_real(f);
}
int srt_plat_seek(srt_file* f, srt_i64 offset, int whence, srt_u64* newpos) {
    ++io_seeks;
    return srt_plat_seek_real(f, offset, whence, newpos);
}
int srt_plat_read(srt_file* f, void* buf, size_t len, size_t* done) {
    long n = ++io_reads;
    int r = srt_plat_read_real(f, buf, len, done);
    io_bytes += *done;
    if (io_park == -2) io_park = getenv("U360_IO_PARK") ? atol(getenv("U360_IO_PARK")) : -1;
    if (io_counts < 0) io_counts = getenv("U360_IO_COUNTS") != NULL;
    if (io_counts && n % 100 == 0)
        printf("[io] frame %ld: %ld opens, %ld reads, %llu MB, %ld seeks\n", frame_no, io_opens, n, io_bytes >> 20, io_seeks);
    if (n == io_park) {
        printf("[io] parked at read %ld (frame %ld): %ld opens, %llu MB, %ld seeks; last open %s\n", n, frame_no, io_opens,
               io_bytes >> 20, io_seeks, io_last_path);
        fflush(stdout);
        for (;;) ++io_bytes;   /* spinning: the sampler takes the busiest thread */
    }
    return r;
}
#else
static void stack_report(void) {}
static void io_report(void) {}
#endif

int u360_plat_frame_begin(void) {
    test_carry();
    stack_report();
    io_report();
    if (frame_ms > 0) {
        while ((clock() - frame_start) * 1000 / CLOCKS_PER_SEC < frame_ms) {
        }
        frame_start = clock();
    }
    if (frame_no > 0 && frame_no % 300 == 0) {
        unsigned reserved, fails, out = u360_gc_memory(&reserved, &fails);
        static unsigned least = 0xFFFFFFFFu;
        unsigned held = u360_memory_kb() - out;
        if (held < least) least = held;
        {
            unsigned fc, fi, ff, fd = u360_fold_counts(&fc, &fi, &ff);
            printf("[host] frame %ld: effects over nothing: %u views left out, %u passes made clears, %u sprites left out, in %u frames\n",
                   frame_no, fd, fc, fi, ff);
        }
#ifdef U360_LHS_SIM
        {
            static unsigned long long last[4];
            printf("[host] frame %ld: library calls a frame (the console's): float rounding %.1f, double rounding %.1f, 64-bit divides %.1f, 32-bit divides %.1f\n",
                   frame_no, (u360_libm_calls[0] - last[0]) / 300.0, (u360_libm_calls[1] - last[1]) / 300.0,
                   (u360_libm_calls[2] - last[2]) / 300.0, (u360_libm_calls[3] - last[3]) / 300.0);
            memcpy(last, u360_libm_calls, sizeof(last));
        }
#endif
        printf("[host] frame %ld: collector's blocks %u MB, %u MB of linear memory given back: %u of %u MB held (least %u); "
               "%lu decommits, %lu commits, %u failed\n", frame_no, reserved >> 10, out >> 10, held >> 10, u360_memory_kb() >> 10,
               least >> 10, gc_decommits, gc_commits, fails);
        {
            unsigned mn, mkb, md;
            u360_mesh3d_stats(&mn, &mkb, &md);
            printf("[host] frame %ld: meshes held %u (%u KB), %u let go\n", frame_no, mn, mkb, md);
        }
    }
    if (frame_no > 0 && frame_no % 600 == 0) {
        double secs = (double)(clock() - started) / CLOCKS_PER_SEC;
        unsigned am[7], ap[3];
        u360_audio_memory(am);
        u360_audio_parked(ap);
        printf("[host] frame %ld: %.1f fps; last frame %lu views, %lu items, %lu vertices, %lu 3D vertices, %lu GPU mesh draws; textures %lu files, %lu runtime; "
               "audio %.1f s; memory %u MB; bad lists %lu; items off the sprite pages %u; loading-screen frames %lu (%lu recorded ahead); "
               "audio memory: %u clips decoded %u KB (peak %u), compressed %u KB open + %u KB kept, stream buffers %u KB, %u decoders "
               "(%u parked; %u opens took a parked one, %u opened anew)\n",
               frame_no, frame_no / (secs > 0 ? secs : 1), views_seen, draw_items, draw_vertices, draw_vertices3d, draw_meshes3d, textures_files,
               textures_pixels, audio_frames / 48000.0, u360_memory_kb() / 1024, bad_lists, u360_remap_misses(), loading_frames, ahead_frames,
               am[0], am[1], am[2], am[3], am[4], am[5], am[6], ap[0], ap[1], ap[2]);
        fflush(stdout);
    }
    frame_no++;
#ifdef U360_COVERAGE
    {
        static int registered;
        if (!registered) { registered = 1; atexit(cov_write); }
        u360_cov_frame = (unsigned)frame_no;
        if (frame_no % 600 == 0 || frames_left <= 1) cov_write();
    }
#endif
    return frames_left-- > 0;
}

void u360_plat_host_stats(unsigned* out, int n) {
    /* no GPU here: the frame count only */
    static long frames_seen = 0;
    int i;
    for (i = 0; i < n; i++) out[i] = 0;
    if (n > 0) out[0] = (unsigned)(frame_no - frames_seen);
    frames_seen = frame_no;
}

void u360_check3d_report(void);   /* u360_draw3d.inc */

int u360_plat_pad(int index, u360_pad* out) {
    (void)out;
    return index == 0; /* one connected pad, idle (the bot drives input when given) */
}

/* U360_DUMP_DRAW=<file>:<n>: every n-th frame's draw list, as u32 frame, u32 length and the bytes:
 * u32 views, items, vertices, then the u360_view, u360_item and u360_vertex records as they are
 * (tools comparing two ways of writing it, such as ConsoleHost's U360_DRAW=managed). */
static FILE* dump_file;
static FILE* dump_keys;   /* <file>.keys: "id key" for each texture as the platform got it */
static long dump_every;

void u360_plat_render_wait(void) {}
void u360_plat_gpu_hold(int on) { (void)on; }

void u360_plat_draw(const u360_frame* f) {
    unsigned v, i;
    if (f->loading & 0x40000000u) {   /* the console keeps these, it doesn't draw them */
        ++ahead_frames;
        return;
    }
    if (f->loading) ++loading_frames;
    if (drawn_trace) {
        fprintf(drawn_trace, "F %ld %d", frame_no, f->loading ? 1 : 0);
        for (i = 0; i < f->item_count; i++) {
            int id = f->items[i].texture;
            if (id >= 0 && id < TRACE_IDS && !f->loading) drawn_density(f, &f->items[i]);
            if (id < 0 || id >= TRACE_IDS || drawn_mark[id] == frame_no + 1) continue;
            drawn_mark[id] = frame_no + 1;
            fprintf(drawn_trace, " %d", id);
        }
        fputc('\n', drawn_trace);
    }
    views_seen = f->view_count;
    draw_items = draw_vertices = draw_vertices3d = draw_meshes3d = 0;
    /* U360_TRACE_3D=<frame>[,<frame>...]: that frame's CPU-path 3D items (their first vertex in clip space), by view */
    {
        static const char* t3 = (const char*)-1;
        if (t3 == (const char*)-1) t3 = getenv("U360_TRACE_3D");
        if (t3) {
            char key[24];
            const char* hit;
            snprintf(key, sizeof key, "%ld", frame_no);
            hit = strstr(t3, key);
            if (hit && (hit == t3 || hit[-1] == ',') && (hit[strlen(key)] == 0 || hit[strlen(key)] == ','))
                for (v = 0; v < f->view_count; v++)
                    for (i = f->views[v].first_item; i < f->views[v].first_item + f->views[v].items && i < f->item_count; i++) {
                        const u360_item* it = &f->items[i];
                        if (it->mode < 40 || it->mode > 50 || it->mesh) continue;
                        if (it->first + it->count > f->vertex3d_count || it->count == 0) continue;
                        {
                            const u360_vertex3d* q = &f->vertices3d[it->first];
                            fprintf(stderr, "TRACE3D frame %ld view %u target %u item %u mode %u count %u tex %d v0 (%.3f %.3f %.3f %.3f) col %u %u %u %u\n",
                                    frame_no, v, f->views[v].target, i, it->mode, it->count, it->texture, q->x / q->w, q->y / q->w, q->z / q->w, q->w,
                                    q->color[0], q->color[1], q->color[2], q->color[3]);
                        }
                    }
        }
    }
    if (dump_file && dump_every > 0 && frame_no % dump_every == 0) {
        unsigned head[5];
        head[0] = (unsigned)frame_no;
        head[1] = 12 + f->view_count * (unsigned)sizeof(u360_view) + f->item_count * (unsigned)sizeof(u360_item) +
                  f->vertex_count * (unsigned)sizeof(u360_vertex);
        head[2] = f->view_count;
        head[3] = f->item_count;
        head[4] = f->vertex_count;
        fwrite(head, 4, 5, dump_file);
        fwrite(f->views, sizeof(u360_view), f->view_count, dump_file);
        fwrite(f->items, sizeof(u360_item), f->item_count, dump_file);
        fwrite(f->vertices, sizeof(u360_vertex), f->vertex_count, dump_file);
    }
    {
        unsigned drawn[64], nd = 0, cur = 0, k;
        int open = 0;
        for (v = 0; v < f->view_count; v++) {
            const u360_view* view = &f->views[v];
            int again = 0, whole;
            if (open && view->target == cur) continue;
            open = 1;
            cur = view->target;
            if (view->target == 0) continue;
            for (k = 0; k < nd; k++) again |= drawn[k] == view->target;
            if (!again && nd < 64) drawn[nd++] = view->target;
            whole = view->x <= 0 && view->y <= 0 && view->x + view->w >= (float)view->tw && view->y + view->h >= (float)view->th;
            if (again && !(view->clear & 4u) && !((view->clear & 1u) && whole)) rt_resumes++;
        }
    }
    for (v = 0; v < f->view_count; v++) {
        const u360_view* view = &f->views[v];
        if (view->first_item + view->items > f->item_count) { bad_lists++; return; }
        for (i = view->first_item; i < view->first_item + view->items; i++) {
            const u360_item* it = &f->items[i];
            if (((it->mode >= 40 && it->mode <= 48) || it->mode == 50) && it->mesh) {   /* a GPU mesh draw: its index range and blocks */
                const u360_mesh3d* m = u360_mesh3d_at(it->mesh - 1);
                if (!m || it->count % 3 != 0 || it->first + it->count > m->ni || it->block >= f->block3d_count || it->env >= f->env3d_count) {
                    bad_lists++;
                    return;
                }
                draw_items++;
                draw_meshes3d++;
                continue;
            }
            if ((it->mode >= 40 && it->mode <= 48) || it->mode == 50) {   /* 3D items index the clip-space vertices */
                if (it->count % 3 != 0 || it->first + it->count > f->vertex3d_count) { bad_lists++; return; }
                draw_items++;
                draw_vertices3d += it->count;
                continue;
            }
            if (it->count % 3 != 0 || it->first + it->count > f->vertex_count) { bad_lists++; return; }
            if (trace_dir) trace_item(it, view);
            draw_items++;
            draw_vertices += it->count;
        }
    }
    if (trace_dir) trace_frame();
}

/* U360_TRACE_PREFETCH=1: each read-ahead asked for, with the frame (the console's loader reads them). */
static int trace_prefetch = -1;
void u360_plat_texture_prefetch(int id, int wanted) {
    if (trace_prefetch < 0) trace_prefetch = getenv("U360_TRACE_PREFETCH") != NULL;
    if (trace_prefetch && id >= 0 && id < TRACE_IDS)
        printf("PREFETCH frame %ld%s: %s\n", frame_no, wanted ? " wanted" : "", tex_key[id] ? tex_key[id] : "(runtime)");
    if (drawn_trace) fprintf(drawn_trace, "A %ld %d %d\n", frame_no, id, wanted);
}

/* A level's page kept as stored bytes on the console (its fill under the hourglass): traced ("G frame id"). */
/* The collector's pages: decommitted and committed in the linear memory's reservation (VirtualAlloc'd by
 * srt_plat_win32.c), so a touch of a page given back faults here as it would freeze the console. */
#ifdef _WIN32
__declspec(dllimport) void* __stdcall VirtualAlloc(void* p, size_t n, unsigned long type, unsigned long protect);
__declspec(dllimport) int __stdcall VirtualFree(void* p, size_t n, unsigned long type);
int u360_plat_memory_decommit(void* p, size_t n) {
    ++gc_decommits;
    return VirtualFree(p, n, 0x4000 /* MEM_DECOMMIT */) ? 0 : -1;
}
int u360_plat_memory_commit(void* p, size_t n) {
    ++gc_commits;
    return VirtualAlloc(p, n, 0x1000 /* MEM_COMMIT */, 0x04 /* PAGE_READWRITE */) != NULL ? 0 : -1;
}
#else
int u360_plat_memory_decommit(void* p, size_t n) { (void)p; (void)n; return -1; }
int u360_plat_memory_commit(void* p, size_t n) { (void)p; (void)n; return 0; }
#endif

int u360_plat_file_write(const char* path, const void* data, size_t n) {
    FILE* f = getenv("U360_FILE_WRITE_FAILS") ? NULL : fopen(path, "wb");   /* the env: the fallback, tested */
    int ok;
    if (f == NULL) {
        printf("[host] file write: cannot open %s (left to the game)\n", path);
        return 0;
    }
    ok = n == 0 || fwrite(data, 1, n, f) == n;
    fclose(f);
    printf("[host] file write: %s, %u bytes%s\n", path, (unsigned)n, ok ? "" : " (short: left to the game)");
    return ok;
}

int u360_plat_texture_tight(void) {
    static int tight = -1;   /* asked every frame: getenv once */
    if (tight < 0) tight = getenv("U360_TEXTURE_TIGHT") != NULL;
    return tight;
}

void u360_plat_texture_guess(int id) {
    if (drawn_trace) fprintf(drawn_trace, "G %ld %d\n", frame_no, id);
}

/* A scene's first seconds' page (its learned list, read under the hold on the console): traced ("A frame id 3"), and
 * counted (U360_TRACE_PREFETCH=1 names them). */
static unsigned first_asked;
void u360_plat_texture_first(int id) {
    if (id < 0) {
        if (first_asked) printf("[host] first seconds' pages asked for: %u\n", first_asked);
        first_asked = 0;
        return;
    }
    ++first_asked;
    if (trace_prefetch < 0) trace_prefetch = getenv("U360_TRACE_PREFETCH") != NULL;
    if (trace_prefetch && id < TRACE_IDS) printf("PREFETCH frame %ld first: %s\n", frame_no, tex_key[id] ? tex_key[id] : "(runtime)");
    if (drawn_trace) fprintf(drawn_trace, "A %ld %d 3\n", frame_no, id);
}

/* The locked 30's frame in between: not drawn here; U360_TWEEN=1 says yes when asked, 2 for every frame (the bot's
 * scripted runs never ask), and U360_TRACE_TWEEN=1 tells, every 300 frames, how many items moved and the largest
 * move (a PC check of the matching). */
int u360_plat_tween(int on) {
    static int allowed = -1;
    if (allowed < 0) allowed = getenv("U360_TWEEN") != NULL ? atoi(getenv("U360_TWEEN")) : 0;
    return allowed == 2 || (on && allowed == 1);
}
void u360_plat_draw_tween(const u360_frame* f, const float* shifts) {
    static int trace = -1;
    static unsigned frames, items, moved;
    static float most;
    unsigned i;
    if (trace < 0) trace = getenv("U360_TRACE_TWEEN") != NULL;
    if (!trace) return;
    frames++;
    for (i = 0; i < f->item_count; i++) {
        float dx = shifts[2 * i], dy = shifts[2 * i + 1], d = dx * dx + dy * dy;
        items++;
        if (d > 0.0f) moved++;
        if (d > most) most = d;
    }
    if (frames % 300 == 0) {
        printf("TWEEN frame %ld: %u frames, %u items, %u moved, the largest half-move %.1f px\n", frame_no, frames, items, moved,
               (double)sqrtf(most));
        items = moved = 0;
        most = 0.0f;
    }
}

/* Textures read at once here: none ever pending. */
int u360_plat_textures_pending(void) { return 0; }
void u360_plat_textures_scene(int begin) {
    if (trace_prefetch < 0) trace_prefetch = getenv("U360_TRACE_PREFETCH") != NULL;
    if (trace_prefetch) printf("PREFETCH frame %ld: scene read-ahead %s\n", frame_no, begin ? "begins" : "ends");
    if (drawn_trace) fprintf(drawn_trace, "S %ld %d\n", frame_no, begin);
}
int u360_plat_textures_waited(void) { return 0; }
/* No output playing in real time here (the WAV takes what is mixed): the player mixes each frame's time. */
int u360_plat_audio_queued(void) { return -1; }

void u360_plat_texture_file(int id, const char* key) {
    textures_files++;
    if (drawn_trace) fprintf(drawn_trace, "K %d %s\n", id, key);
    if (dump_keys) {
        fprintf(dump_keys, "%d %s\n", id, key);
        fflush(dump_keys);
    }
    if (id >= 0 && id < TRACE_IDS) {
        free(tex_key[id]);
        tex_key[id] = (char*)malloc(strlen(key) + 1);
        if (tex_key[id]) strcpy(tex_key[id], key);
        tex_bytes[id] = -1;
        tex_seen[id] = 0;
    }
}

void u360_plat_texture_pixels(int id, int width, int height, const unsigned char* bgra) {
    (void)bgra;
    textures_pixels++;
    if (drawn_trace) fprintf(drawn_trace, "P %d\n", id);
    if (id >= 0 && id < TRACE_IDS) {
        free(tex_key[id]);
        tex_key[id] = NULL;
        tex_bytes[id] = (long)width * height * 4;
    }
}

void u360_plat_audio_native(const float* lr, int frames) {
    /* the WAV writer reads little-endian floats: this PC is one */
    u360_plat_audio((const unsigned char*)lr, frames);
}

void u360_plat_audio(const unsigned char* f32le, int frames) {
    audio_frames += (unsigned long)frames;
    if (wav) {
        /* 16-bit for the WAV, rounded half to even as the managed writer did (Math.Round) */
        static short pcm[48000 * 2];
        int i;
        for (i = 0; i < frames * 2; i++) {
            float f;
            unsigned u = (unsigned)f32le[4 * i] | ((unsigned)f32le[4 * i + 1] << 8) | ((unsigned)f32le[4 * i + 2] << 16) |
                         ((unsigned)f32le[4 * i + 3] << 24);
            memcpy(&f, &u, 4);
            f = f < -1.0f ? -1.0f : f > 1.0f ? 1.0f : f;
            pcm[i] = (short)lrintf(f * 32767.0f);
        }
        fwrite(pcm, 4, (size_t)frames, wav);
    }
}

void u360_plat_log(const char* text, size_t len) {
    fwrite(text, 1, len, stdout);
    fflush(stdout);
}

static void wav_header(FILE* f, unsigned long frames) {
    unsigned char h[44];
    unsigned long bytes = frames * 4;
    memcpy(h, "RIFF", 4);
    h[4] = (unsigned char)(bytes + 36); h[5] = (unsigned char)((bytes + 36) >> 8);
    h[6] = (unsigned char)((bytes + 36) >> 16); h[7] = (unsigned char)((bytes + 36) >> 24);
    memcpy(h + 8, "WAVEfmt ", 8);
    h[16] = 16; h[17] = h[18] = h[19] = 0;
    h[20] = 1; h[21] = 0; h[22] = 2; h[23] = 0;
    h[24] = 0x80; h[25] = 0xBB; h[26] = 0; h[27] = 0;          /* 48000 */
    h[28] = 0x00; h[29] = 0xEE; h[30] = 0x02; h[31] = 0;       /* 192000 */
    h[32] = 4; h[33] = 0; h[34] = 16; h[35] = 0;
    memcpy(h + 36, "data", 4);
    h[40] = (unsigned char)bytes; h[41] = (unsigned char)(bytes >> 8);
    h[42] = (unsigned char)(bytes >> 16); h[43] = (unsigned char)(bytes >> 24);
    fseek(f, 0, SEEK_SET);
    fwrite(h, 1, 44, f);
}

int main(int argc, char** argv) {
    static const char* defaults[] = { "cuphead360", "run", "--console", "1", "--data", "/work/GameData", "--save",
                                      "/work/managed/save_native" };
    const char* guest[64];
    int guestc = 0, i, code;
    const char* root = ".";
    const char* wav_path = NULL;
    unsigned memory_mb = 1024;
    for (i = 1; i < argc; i++) {
        if (!strcmp(argv[i], "--root") && i + 1 < argc) root = argv[++i];
        else if (!strcmp(argv[i], "--frames") && i + 1 < argc) frames_left = atol(argv[++i]);
        else if (!strcmp(argv[i], "--memory") && i + 1 < argc) memory_mb = (unsigned)atoi(argv[++i]);
        else if (!strcmp(argv[i], "--audio-out") && i + 1 < argc) wav_path = argv[++i];
        else if (!strcmp(argv[i], "--")) { i++; break; }
        else { fprintf(stderr, "usage: %s [--root DIR] [--frames N] [--memory MB] [--audio-out F] [-- args]\n", argv[0]); return 2; }
    }
    if (i < argc) {
        guest[guestc++] = "cuphead360";
        for (; i < argc && guestc < 63; i++) guest[guestc++] = argv[i];
    } else {
        for (guestc = 0; guestc < (int)(sizeof(defaults) / sizeof(defaults[0])); guestc++) guest[guestc] = defaults[guestc];
    }
    if (wav_path) {
        wav = fopen(wav_path, "wb");
        if (wav) fwrite("\0\0\0\0\0\0\0\0\0\0\0\0\0\0\0\0\0\0\0\0\0\0\0\0\0\0\0\0\0\0\0\0\0\0\0\0\0\0\0\0\0\0\0\0", 1, 44, wav);
    }
    trace_dir = getenv("U360_TRACE_TEX");
    if (getenv("U360_TRACE_DRAWN")) drawn_trace = fopen(getenv("U360_TRACE_DRAWN"), "w");
    if (getenv("U360_GC_DECOMMIT") && atoi(getenv("U360_GC_DECOMMIT")) == 0) u360_gc_memory_off = 1;
    if (getenv("U360_FOLD_EFFECTS") && atoi(getenv("U360_FOLD_EFFECTS")) == 0) u360_fold_effects = 0;
    if (getenv("U360_TRACE_COVER")) u360_cover_path = getenv("U360_TRACE_COVER");
    if (getenv("U360_TRACE_MISSES")) { extern int rm_trace_misses; rm_trace_misses = atoi(getenv("U360_TRACE_MISSES")); }
    {
        extern int u360_pcm_whole;
        u360_pcm_whole = getenv("U360_PCM_WHOLE") != NULL;
    }
    if (getenv("U360_DUMP_DRAW")) {
        static char path[1024];
        char* colon;
        strncpy(path, getenv("U360_DUMP_DRAW"), sizeof(path) - 1);
        colon = strrchr(path, ':');
        if (colon && colon > path + 1) {
            *colon = 0;
            dump_every = atol(colon + 1);
            dump_file = fopen(path, "wb");
            {
                static char kp[1100];
                sprintf(kp, "%s.keys", path);
                dump_keys = fopen(kp, "w");
            }
        }
    }
    frame_ms = getenv("U360_FRAME_MS") ? atol(getenv("U360_FRAME_MS")) : 0;
    /* The module's data segments: the C stage's file (work/managed/c, from the repository's root), or
     * U360_PLAYER_DATA; the console reads <root>/GameData/PLAYER.DAT (stage_console.py puts it there). */
    u360_player_data_at(getenv("U360_PLAYER_DATA") ? getenv("U360_PLAYER_DATA") : "work/managed/c/PLAYER.DAT");
    for (i = 0; i < TRACE_IDS; i++) tex_bytes[i] = -1;
    started = clock();
    /* meshes drawn from GPU copies, as the console draws them (U360_GPU3D=0: transformed here, the old path);
     * U360_CHECK3D=1 compares the two for every mesh draw */
    u360_gpu_meshes = !getenv("U360_GPU3D") || atoi(getenv("U360_GPU3D")) != 0;
    /* U360_START_DELAY_MS: wait before the guest starts, so tools/sample_native.py (triggered by this line) has its
     * symbols loaded when the boot begins (the PC's whole boot is shorter than the sampler's set-up). */
    if (getenv("U360_START_DELAY_MS")) {
        printf("[host] waiting %s ms before the guest starts\n", getenv("U360_START_DELAY_MS"));
        fflush(stdout);
#ifdef _WIN32
        Sleep((unsigned long)atol(getenv("U360_START_DELAY_MS")));
#endif
    }
    code = u360_run(root, guestc, guest, memory_mb, getenv("U360_STACK_MB") ? (unsigned)atoi(getenv("U360_STACK_MB")) : 64, -1);
    u360_check3d_report();
    if (wav) { wav_header(wav, audio_frames); fclose(wav); }
    if (dump_file) fclose(dump_file);
    u360_cover_write();
    if (drawn_trace) {
        for (i = 0; i < TRACE_IDS; i++)
            if (drawn_du[i] > 0 || drawn_dv[i] > 0) fprintf(drawn_trace, "D %d %.1f %.1f\n", i, drawn_du[i], drawn_dv[i]);
        fclose(drawn_trace);
    }
    printf("[host] exit %d after %ld frames; linear memory %u MB; bad lists %lu; render texture passes going on from earlier in their frame %lu\n",
           code, frame_no, u360_memory_kb() / 1024, bad_lists, rt_resumes);
    return code;
}
