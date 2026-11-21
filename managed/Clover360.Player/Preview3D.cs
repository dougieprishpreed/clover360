using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity360.Engine;
using UnityEngine;

namespace Clover360.Player
{
    /// <summary>
    /// A software picture of a frame (PC checks only): the 3D draw list (Scene3D) rasterized with
    /// a z-buffer, point sampling, per-vertex lighting and fog, render textures first, then the
    /// screen's UI items (RenderList) on top. Writes a PNG. Not the console's renderer; a check of
    /// what the engine hands one.
    /// </summary>
    public static class Preview3D
    {
        public static int W = 640, H = 360;
        public static string Dir;
        public static readonly HashSet<int> Frames = new HashSet<int>();

        sealed class Tex { public int W, H; public byte[] Rgba; }
        static readonly Dictionary<string, Tex> texCache = new Dictionary<string, Tex>();
        static readonly Dictionary<RenderTexture, Tex> rtCache = new Dictionary<RenderTexture, Tex>(ReferenceEqualityComparer.Instance as IEqualityComparer<RenderTexture>);
        static string texDir;

        /// <summary>A runtime texture's pixels (a video's frame: top row first) as the preview's texture (bottom row first).</summary>
        static Tex VideoTex(Texture t)
        {
            var rp = RuntimePixels.Get(t);
            if (rp == null || rp.Channels != 4) return null;
            var tx = new Tex { W = rp.W, H = rp.H, Rgba = new byte[rp.W * rp.H * 4] };
            for (int y = 0; y < rp.H; y++) Buffer.BlockCopy(rp.Data, y * rp.W * 4, tx.Rgba, (rp.H - 1 - y) * rp.W * 4, rp.W * 4);
            return tx;
        }

        static Tex TexOf(Texture t)
        {
            if (t == null) return null;
            if (t is RenderTexture rt) return rtCache.TryGetValue(rt, out var r) ? r : null;
            var src = (Objects.Of(t) as NAsset)?.Source;
            if (src == null) return null;
            string k = src.File.Path.Replace('/', '_');
            if (k.EndsWith(".chob")) k = k.Substring(0, k.Length - 5);
            k += "_" + IdText.Of(src.PathId);
            if (texCache.TryGetValue(k, out var have)) return have;
            Tex tex = null;
            string fn = Path.Combine(texDir, k + ".tex");
            if (File.Exists(fn)) tex = Decode(File.ReadAllBytes(fn));
            texCache[k] = tex;
            return tex;
        }

        static Tex Decode(byte[] b)
        {
            int fmt = BitConverter.ToInt32(b, 8), w = BitConverter.ToInt32(b, 12), h = BitConverter.ToInt32(b, 16);
            var o = new byte[w * h * 4];
            int at = 28;
            switch (fmt)
            {
                case 4: Buffer.BlockCopy(b, at, o, 0, Math.Min(o.Length, b.Length - at)); break;
                case 3: for (int i = 0; i < w * h && at + i * 3 + 2 < b.Length; i++) { o[i * 4] = b[at + i * 3]; o[i * 4 + 1] = b[at + i * 3 + 1]; o[i * 4 + 2] = b[at + i * 3 + 2]; o[i * 4 + 3] = 255; } break;
                case 1: for (int i = 0; i < w * h && at + i < b.Length; i++) { o[i * 4] = o[i * 4 + 1] = o[i * 4 + 2] = 255; o[i * 4 + 3] = b[at + i]; } break;
                case 5: for (int i = 0; i < w * h && at + i * 4 + 3 < b.Length; i++) { o[i * 4] = b[at + i * 4 + 1]; o[i * 4 + 1] = b[at + i * 4 + 2]; o[i * 4 + 2] = b[at + i * 4 + 3]; o[i * 4 + 3] = b[at + i * 4]; } break;
                case 10: case 12: DecodeDxt(b, at, w, h, fmt == 12, o); break;
                default: return null;
            }
            return new Tex { W = w, H = h, Rgba = o };
        }

        static void DecodeDxt(byte[] b, int at, int w, int h, bool dxt5, byte[] o)
        {
            int bw = Math.Max(1, (w + 3) / 4), bh = Math.Max(1, (h + 3) / 4), bs = dxt5 ? 16 : 8;
            var pal = new byte[16]; var al = new byte[8];
            for (int by = 0; by < bh; by++)
                for (int bx = 0; bx < bw; bx++)
                {
                    int p = at + (by * bw + bx) * bs;
                    if (p + bs > b.Length) return;
                    ulong abits = 0;
                    if (dxt5)
                    {
                        al[0] = b[p]; al[1] = b[p + 1];
                        for (int i = 2; i < 8; i++) al[i] = (byte)(al[0] > al[1] ? ((8 - i) * al[0] + (i - 1) * al[1]) / 7 : i < 6 ? ((6 - i) * al[0] + (i - 1) * al[1]) / 5 : i == 6 ? 0 : 255);
                        for (int i = 0; i < 6; i++) abits |= (ulong)b[p + 2 + i] << (8 * i);
                        p += 8;
                    }
                    int c0 = b[p] | b[p + 1] << 8, c1 = b[p + 2] | b[p + 3] << 8;
                    void C(int c, int i) { pal[i * 4] = (byte)(((c >> 11) & 31) * 255 / 31); pal[i * 4 + 1] = (byte)(((c >> 5) & 63) * 255 / 63); pal[i * 4 + 2] = (byte)((c & 31) * 255 / 31); pal[i * 4 + 3] = 255; }
                    C(c0, 0); C(c1, 1);
                    for (int k = 0; k < 3; k++)
                    {
                        if (c0 > c1 || dxt5) { pal[8 + k] = (byte)((2 * pal[k] + pal[4 + k]) / 3); pal[12 + k] = (byte)((pal[k] + 2 * pal[4 + k]) / 3); }
                        else { pal[8 + k] = (byte)((pal[k] + pal[4 + k]) / 2); pal[12 + k] = 0; }
                    }
                    pal[11] = 255; pal[15] = (byte)(c0 > c1 || dxt5 ? 255 : 0);
                    uint bits = (uint)(b[p + 4] | b[p + 5] << 8 | b[p + 6] << 16 | b[p + 7] << 24);
                    for (int py = 0; py < 4; py++)
                        for (int px = 0; px < 4; px++)
                        {
                            int x = bx * 4 + px, y = by * 4 + py;
                            if (x >= w || y >= h) continue;
                            int idx = (int)(bits >> (2 * (py * 4 + px))) & 3, d = (y * w + x) * 4;
                            o[d] = pal[idx * 4]; o[d + 1] = pal[idx * 4 + 1]; o[d + 2] = pal[idx * 4 + 2];
                            o[d + 3] = dxt5 ? al[(int)(abits >> (3 * (py * 4 + px))) & 7] : pal[idx * 4 + 3];
                        }
                }
        }

        // ------------------------------------------------------------ frame

        static float[] col = new float[0], dep = new float[0];
        static int drawnPixels, blendedPixels, triCount, triTiny;
        static bool sdf3d, noDepth;
        static readonly bool canvasNoDepth = Environment.GetEnvironmentVariable("U360_PREVIEW_CANVAS_NODEPTH") == "1";
        static readonly Dictionary<RenderTexture, float[]> frameTargets = new Dictionary<RenderTexture, float[]>(ReferenceEqualityComparer.Instance as IEqualityComparer<RenderTexture>);
        static readonly bool traceItems = Environment.GetEnvironmentVariable("U360_PREVIEW_ITEMS") == "1";
        static readonly string traceCam = Environment.GetEnvironmentVariable("U360_PREVIEW_CAMERA");
        static int cw, ch;

        public static void Write(int frame)
        {
            texDir ??= Path.Combine(AssetDb.Root, "textures");
            var views = Scene3D.Build();
            frameTargets.Clear();
            var uiViews = RenderList.Build();
            float[] screen = new float[W * H * 4];
            foreach (var v in views)
            {
                int tw = W, th = H;
                float[] target = screen;
                if (v.Target != null)
                {
                    tw = Math.Max(1, Math.Min(1024, Icalls.RtWidth(v.Target))); th = Math.Max(1, Math.Min(1024, Icalls.RtHeight(v.Target)));
                    // cameras drawing into one target share it this frame (the UI camera after the game's)
                    if (!frameTargets.TryGetValue(v.Target, out target) || target.Length != tw * th * 4) frameTargets[v.Target] = target = new float[tw * th * 4];
                }
                Begin(target, tw, th, v);
                drawnPixels = 0;
                foreach (var d in v.Opaque) Raster(v, d, false);
                foreach (var d in v.Transparent)
                {
                    int b0 = blendedPixels, t0 = triCount;
                    Raster(v, d, true);
                    if (traceCam != null && v.Camera.Name == traceCam && d.Kind == 2)
                        Console.WriteLine($"PREVIEW    blended {d.Name}: {blendedPixels - b0} pixels, {triCount - t0} triangles, tex {(TexOf(d.Texture) != null ? "ok" : "MISSING")}, verts {d.Vertices?.Length} first {(d.Vertices != null && d.Vertices.Length > 0 ? d.Vertices[0].ToString() : "")} vcol {(d.Colors != null && d.Colors.Length > 0 ? d.Colors[0].ToString() : "none")} uv {(d.Uv != null && d.Uv.Length > 2 ? d.Uv[0] + " " + d.Uv[2] : "")} scale {d.World.lossyScale}");
                }
                // the camera's UI on top, in its target's pixels (as the console host sends them)
                float fullW = v.Target != null ? Icalls.RtWidth(v.Target) : Icalls.ScreenWidth, fullH = v.Target != null ? Icalls.RtHeight(v.Target) : Icalls.ScreenHeight;
                bool split = v.OverUi.Count > 0;
                foreach (var rv in uiViews)
                    if (ReferenceEquals(rv.Camera, v.Camera))
                        foreach (var it in rv.Items)
                            if (it.Kind == "ui" && (!split || it.ZDepth > v.OverUiDepth))
                            {
                                if (traceItems) Console.WriteLine($"PREVIEW   camera item {it.Name} tex={it.Texture?.GetType().Name}:{it.Texture?.name} {(it.Texture != null ? Icalls.TextureWidth(it.Texture) + "x" + Icalls.TextureHeight(it.Texture) : "")} shader={(MaterialState.Of(it.Material)?.Shader is Shader sh ? Objects.Of(sh)?.Name : "-")} verts={it.Screen?.Length}");
                                RasterItem(it, fullW, fullH);
                            }
                // meshes under the camera's canvases, then its UI in front of them (Scene3D.View.OverUi)
                foreach (var d in v.OverUi) Raster(v, d, false);
                if (split)
                    foreach (var rv in uiViews)
                        if (ReferenceEquals(rv.Camera, v.Camera))
                            foreach (var it in rv.Items)
                                if (it.Kind == "ui" && it.ZDepth <= v.OverUiDepth) RasterItem(it, fullW, fullH);
                if (traceCam != null && v.Camera.Name == traceCam)
                    foreach (var d in v.Opaque.Concat(v.Transparent))
                        Console.WriteLine($"PREVIEW    draw {d.Name} kind={d.Kind} indices={(d.Triangles != null ? d.Triangles.Length : d.Mesh != null && d.SubMesh < d.Mesh.SubMeshes.Count ? d.Mesh.SubMeshes[d.SubMesh].Length : 0)} queue={d.Queue} shader={(d.Mat?.Shader != null ? Objects.Of(d.Mat.Shader)?.Name : "-")} tex={d.Texture?.name} color={d.Color} kw={string.Join(" ", d.Mat?.Keywords ?? new List<string>())} at={(Vector3)d.World.GetColumn(3)} seq={d.Sequence}");
                if (Environment.GetEnvironmentVariable("U360_TRACE_DRAWS") == "1")
                {
                    // U360_TRACE_DRAWS=1: what each camera draws, grouped (the draw counts of a view)
                    var groups = new Dictionary<string, int>();
                    foreach (var d in v.Opaque.Concat(v.Transparent))
                    {
                        string go = d.Renderer != null ? d.Renderer.gameObject.name : d.Name ?? "?";
                        string key = $"{go} | {d.Material?.name} | kind {d.Kind} | {(d.Mesh?.Vertices.Length ?? d.Vertices?.Length ?? 0)} verts";
                        groups[key] = groups.TryGetValue(key, out int gn) ? gn + 1 : 1;
                    }
                    foreach (var kv in groups.OrderByDescending(x => x.Value).Take(400)) Console.WriteLine($"DRAWS {v.Camera.Name}: {kv.Value} x {kv.Key}");
                }
                if (Environment.GetEnvironmentVariable("U360_TRACE_DRAWS") == "2")
                    foreach (var d in v.Transparent)
                        Console.WriteLine($"ORDER {v.Camera.Name}: {(d.Renderer != null ? d.Renderer.gameObject.name : d.Name)} | {d.Material?.name} | kind {d.Kind} layer {d.SortLayer} order {d.SortOrder} queue {d.Queue} dist {Math.Sqrt(d.Distance):0.00} centered {d.Centered} {d.Center} pivot {(Vector3)d.World.GetColumn(3)}");
                Console.WriteLine($"PREVIEW  camera {v.Camera.Name} depth={v.Camera.Depth} target={(v.Target == null ? "screen" : v.Target.name + " " + tw + "x" + th)} clear={v.Clear} bg={v.Background} mask={v.Camera.CullingMask:X} ortho={v.Camera.Ortho} fov={v.Camera.Fov} near={v.Camera.Near} far={v.Camera.Far} opaque={v.Opaque.Count} transparent={v.Transparent.Count} lights={v.Lights.Count} pixels={drawnPixels} eye={v.Eye}");
                if (v.Target != null)
                {
                    var t = new Tex { W = tw, H = th, Rgba = new byte[tw * th * 4] };
                    // rows bottom first, as file textures store them (v = 0 at the bottom)
                    for (int i = 0; i < tw * th * 4; i++) t.Rgba[i] = (byte)Math.Clamp(target[i] * 255f, 0, 255);
                    rtCache[v.Target] = t;
                    if (Environment.GetEnvironmentVariable("U360_PREVIEW_DUMP_RT") == "1")
                    {
                        // U360_PREVIEW_DUMP_RT=1: each render texture as drawn, next to the frame (opaque, top row first)
                        var rp = new byte[tw * th * 4];
                        for (int y = 0; y < th; y++)
                            for (int x = 0; x < tw; x++)
                                for (int k = 0; k < 4; k++)
                                    rp[(y * tw + x) * 4 + k] = k == 3 ? (byte)255 : t.Rgba[((th - 1 - y) * tw + x) * 4 + k];
                        Directory.CreateDirectory(Dir);
                        Png.Write(Path.Combine(Dir, $"rt_{v.Target.name}_{v.Camera.Name.Replace(' ', '_')}_{frame:D5}.png"), rp, tw, th);
                    }
                }
            }
            // the screen's UI on top
            col = screen; cw = W; ch = H;
            var ui = uiViews;
            foreach (var rv in ui)
            {
                int n = 0;
                foreach (var it in rv.Items) if (it.Kind == "ui") n++;
                Console.WriteLine($"PREVIEW  ui view camera={rv.Camera?.Name ?? "overlay"} target={(rv.Target == null ? "screen" : rv.Target.name)} blit={rv.IsBlit} items={rv.Items.Count} ui={n}");
                if (rv.Target != null || rv.Camera != null) continue;
                foreach (var it in rv.Items)
                    if (it.Kind == "ui" || it.Kind == "mask")
                    {
                        if (traceItems) Console.WriteLine($"PREVIEW   item {it.Name} tex={it.Texture?.GetType().Name}:{it.Texture?.name} verts={it.Screen?.Length} tint={it.Tint}");
                        RasterItem(it, Icalls.ScreenWidth, Icalls.ScreenHeight);
                    }
            }
            var png = new byte[W * H * 4];
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                    for (int k = 0; k < 4; k++)
                        png[(y * W + x) * 4 + k] = k == 3 ? (byte)255 : (byte)Math.Clamp(screen[((H - 1 - y) * W + x) * 4 + k] * 255f, 0, 255);
            Directory.CreateDirectory(Dir);
            Png.Write(Path.Combine(Dir, $"frame_{frame:D5}.png"), png, W, H);
            int draws = 0; foreach (var v in views) draws += v.Opaque.Count + v.Transparent.Count;
            Console.WriteLine($"PREVIEW frame {frame}: {views.Count} cameras, {draws} 3D draws ({Scene3D.CulledDraws} culled so far) -> {Dir}");
        }

        static void Begin(float[] target, int w, int h, Scene3D.View v)
        {
            col = target; cw = w; ch = h;
            if (dep.Length < w * h) dep = new float[w * h];
            Array.Fill(dep, float.MaxValue, 0, w * h);
            if (sten.Length < w * h) sten = new byte[w * h];
            Array.Clear(sten, 0, w * h);
            if (v.Clear == CameraClearFlags.SolidColor || v.Clear == CameraClearFlags.Skybox)
            {
                var c = v.Clear == CameraClearFlags.Skybox ? (Scene3D.FogOn ? Scene3D.FogColor : new Color(0.1f, 0.1f, 0.12f)) : v.Background;
                for (int i = 0; i < w * h; i++) { col[i * 4] = c.r; col[i * 4 + 1] = c.g; col[i * 4 + 2] = c.b; col[i * 4 + 3] = c.a; }
            }
        }

        struct V { public Vector4 Clip; public Vector2 Uv; public Color C; }

        static Color Light(Scene3D.View v, Vector3 wp, Vector3 n, bool lit)
        {
            if (!lit) return Color.white;
            var c = Scene3D.AmbientLinear;   // linear sums, encoded at the end (as u360_mesh.vert)
            foreach (var l in v.Lights)
            {
                var lt = l.GameObject.Transform;
                float k;
                if (l.Type == LightType.Directional)
                    k = Math.Max(0f, Vector3.Dot(n, -(lt.Rotation * Vector3.forward)));
                else
                {
                    var d = lt.Position - wp;
                    float dist2 = d.sqrMagnitude, r2 = l.Range * l.Range;
                    if (dist2 >= r2) continue;
                    float att = 1f / (1f + 25f * dist2 / r2);
                    k = Math.Max(0f, Vector3.Dot(n, d.normalized)) * att;
                }
                c += Scene3D.LightLinear(l) * k;
            }
            float Enc(float x) => (float)Math.Pow(Math.Max(x, 1e-6f), 1.0 / 2.2);
            return new Color(Enc(c.r), Enc(c.g), Enc(c.b), 1f);
        }

        static readonly int cutoffId = ShaderProps.Id("_Cutoff");

        static void Raster(Scene3D.View v, Scene3D.Draw d, bool blend)
        {
            Vector3[] pos; Vector2[] uv; Color32[] cols; int[] tris; Vector3[] nrm = null;
            if (d.Mesh != null)
            {
                pos = d.Mesh.Vertices; tris = d.Mesh.SubMeshes[d.SubMesh]; cols = d.Mesh.Colors; nrm = d.Mesh.Normals;
                var u4 = d.Mesh.Uv[0];
                uv = new Vector2[pos.Length];
                if (u4 != null) for (int i = 0; i < uv.Length && i < u4.Length; i++) uv[i] = new Vector2(u4[i].x, u4[i].y);
            }
            else { pos = d.Vertices; uv = d.Uv; cols = d.Colors; tris = d.Triangles; }
            if (pos == null || tris == null) return;
            var tex = TexOf(d.Texture);
            if (d.Texture is RenderTexture && tex == null) return;   // never drawn into: transparent (Effects.WasDrawn)
            string shader = d.Mat?.Shader != null ? Objects.Of(d.Mat.Shader)?.Name ?? "" : "";
            bool lit = d.Kind != 5 && (shader.StartsWith("PSXEffects", StringComparison.Ordinal) || shader == "Standard" || shader.StartsWith("Legacy Shaders/Diffuse", StringComparison.Ordinal));
            bool cutout = d.Mat != null && (d.Mat.Keywords.Contains("CUTOUT") || d.Mat.Keywords.Contains("_ALPHATEST_ON"));
            noDepth = canvasNoDepth && d.Kind == 2 || d.Pass != 0;   // Quick Outline's passes ignore depth
            outlinePass = d.Pass;
            sdf3d = shader.StartsWith("TextMeshPro/Distance", StringComparison.Ordinal) || shader.StartsWith("TextMeshPro/Mobile/Distance", StringComparison.Ordinal);
            float cutoff = ConsoleHost.Cutoff(d.Mat);
            opaqueNoDepth = !blend && (d.Kind == 0 || d.Kind == 3) && d.Pass == 0 && ConsoleHost.NoDepthWrite(d.Mat);   // the console's mode 50
            // as the console draws them: an outline hull without its front faces, a blended material with _ZWrite 1 writing depth
            cullSign = d.Kind == 4 && d.Pass == 0 ? CullFrontSign : 0;
            if ((d.Kind == 0 || d.Kind == 3) && d.Pass == 0 && d.Mat != null && d.Mat.Keywords.Contains("BFC") && d.Mat.Floats.TryGetValue(culId, out var cul))
                cullSign = cul >= 1.5f ? -CullFrontSign : cul >= 0.5f ? CullFrontSign : 0;   // the material's Cull [_Cul] (2 back)
            blendDepth = blend && d.Kind != 1 && d.Kind != 2 && d.Mat != null && d.Mat.Floats.TryGetValue(zWriteId, out var zw) && zw >= 0.5f;
            premulTex = blend && d.Kind == 2 && d.Texture is RenderTexture && !sdf3d;   // the console's mode 46
            var mvp = v.Proj * v.ViewM * d.World;
            var vs = new V[pos.Length];
            for (int i = 0; i < pos.Length; i++)
            {
                var p = pos[i];
                vs[i].Clip = mvp * new Vector4(p.x, p.y, p.z, 1f);
                vs[i].Uv = uv != null && i < uv.Length ? uv[i] : default;
                var c = d.Color;
                if (cols != null && i < cols.Length) c *= (Color)cols[i];
                if (lit)
                {
                    var wp = d.World.MultiplyPoint3x4(p);
                    var n = nrm != null && i < nrm.Length ? d.World.MultiplyVector(nrm[i]).normalized : Vector3.up;
                    var l = Light(v, wp, n, true);
                    c = new Color(c.r * l.r, c.g * l.g, c.b * l.b, c.a);
                }
                vs[i].C = c;
            }
            var poly = new List<V>(8);
            var tmp = new List<V>(8);
            if (sdf3d)
            {
                // TextMesh Pro's face and underlay, as the console draws them (TmpSdf, meshsdf.frag)
                var sp = TmpSdf.Of(d.Mat);
                sdfSharp = TmpSdf.Sharpness3D(pos, uv, d.Texture, mvp, cw, ch, sp);
                var face = vs;
                if (sp.Underlay)
                {
                    var under = new V[vs.Length];
                    for (int i = 0; i < vs.Length; i++)
                        under[i] = new V { Clip = vs[i].Clip, Uv = vs[i].Uv + sp.UnderOffset, C = new Color(sp.Under.r, sp.Under.g, sp.Under.b, sp.Under.a * vs[i].C.a) };
                    sdfEdge = sp.UnderEdge;
                    Pass(under);
                }
                for (int i = 0; i < vs.Length; i++) face[i].C = new Color(vs[i].C.r * sp.Face.r, vs[i].C.g * sp.Face.g, vs[i].C.b * sp.Face.b, vs[i].C.a * sp.Face.a);
                sdfEdge = sp.FaceEdge;
                Pass(face);
                return;
            }
            Pass(vs);
            void Pass(V[] vs)
            {
            for (int t = 0; t + 2 < tris.Length; t += 3)
            {
                int a = tris[t], b = tris[t + 1], c = tris[t + 2];
                if (a >= vs.Length || b >= vs.Length || c >= vs.Length) continue;
                poly.Clear(); poly.Add(vs[a]); poly.Add(vs[b]); poly.Add(vs[c]);
                // clip against the near plane (z >= -w)
                tmp.Clear();
                for (int i = 0; i < poly.Count; i++)
                {
                    var p0 = poly[i]; var p1 = poly[(i + 1) % poly.Count];
                    float d0 = p0.Clip.z + p0.Clip.w, d1 = p1.Clip.z + p1.Clip.w;
                    if (d0 >= 0) tmp.Add(p0);
                    if ((d0 >= 0) != (d1 >= 0))
                    {
                        float s = d0 / (d0 - d1);
                        tmp.Add(new V { Clip = Vector4.Lerp(p0.Clip, p1.Clip, s), Uv = Vector2.Lerp(p0.Uv, p1.Uv, s), C = Color.Lerp(p0.C, p1.C, s) });
                    }
                }
                for (int i = 1; i + 1 < tmp.Count; i++) Tri(tmp[0], tmp[i], tmp[i + 1], tex, blend, cutout, cutoff, d.Kind == 1);
            }
            }
        }

        /// <summary>SDF text's edge and sharpness for the triangles being drawn (TmpSdf).</summary>
        static float sdfEdge = 0.5f, sdfSharp = 5f;

        static readonly int zWriteId = ShaderProps.Id("_ZWrite"), culId = ShaderProps.Id("_Cul");
        /// <summary>U360_PREVIEW_CULL_SIGN (1 or -1): which screen winding an outline hull drops (the front faces).</summary>
        static readonly int CullFrontSign = int.TryParse(Environment.GetEnvironmentVariable("U360_PREVIEW_CULL_SIGN"), out int cs) ? cs : -1;
        static int cullSign, outlinePass;
        static bool blendDepth, premulTex, opaqueNoDepth;
        static byte[] sten = Array.Empty<byte>();

        static void Tri(V a, V b, V c, Tex tex, bool blend, bool cutout, float cutoff, bool sprite)
        {
            Vector3 S(V q) => new Vector3((q.Clip.x / q.Clip.w * 0.5f + 0.5f) * cw, (q.Clip.y / q.Clip.w * 0.5f + 0.5f) * ch, q.Clip.z / q.Clip.w);
            var pa = S(a); var pb = S(b); var pc = S(c);
            float area = (pb.x - pa.x) * (pc.y - pa.y) - (pc.x - pa.x) * (pb.y - pa.y);
            triCount++;
            if (Math.Abs(area) < 1e-6f) { triTiny++; return; }
            if (cullSign != 0 && Math.Sign(area) == cullSign) return;
            int x0 = Math.Max(0, (int)Math.Floor(Math.Min(pa.x, Math.Min(pb.x, pc.x)))), x1 = Math.Min(cw - 1, (int)Math.Ceiling(Math.Max(pa.x, Math.Max(pb.x, pc.x))));
            int y0 = Math.Max(0, (int)Math.Floor(Math.Min(pa.y, Math.Min(pb.y, pc.y)))), y1 = Math.Min(ch - 1, (int)Math.Ceiling(Math.Max(pa.y, Math.Max(pb.y, pc.y))));
            float iwa = 1f / a.Clip.w, iwb = 1f / b.Clip.w, iwc = 1f / c.Clip.w;
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    float px = x + 0.5f, py = y + 0.5f;
                    float wa = ((pb.x - px) * (pc.y - py) - (pc.x - px) * (pb.y - py)) / area;
                    float wb = ((pc.x - px) * (pa.y - py) - (pa.x - px) * (pc.y - py)) / area;
                    float wc = 1f - wa - wb;
                    if (wa < 0 || wb < 0 || wc < 0) continue;
                    float z = wa * pa.z + wb * pb.z + wc * pc.z;
                    int i = y * cw + x;
                    if (z > dep[i] && !noDepth) continue;
                    float iw = wa * iwa + wb * iwb + wc * iwc;
                    float u = (wa * a.Uv.x * iwa + wb * b.Uv.x * iwb + wc * c.Uv.x * iwc) / iw;
                    float v = (wa * a.Uv.y * iwa + wb * b.Uv.y * iwb + wc * c.Uv.y * iwc) / iw;
                    float r = wa * a.C.r + wb * b.C.r + wc * c.C.r, g = wa * a.C.g + wb * b.C.g + wc * c.C.g;
                    float bl = wa * a.C.b + wb * b.C.b + wc * c.C.b, al = wa * a.C.a + wb * b.C.a + wc * c.C.a;
                    float va = al;   // the vertex alpha alone: a premultiplied texture's colours take only it
                    if (tex != null)
                    {
                        int tx = ((int)Math.Floor(u * tex.W) % tex.W + tex.W) % tex.W, ty = ((int)Math.Floor(v * tex.H) % tex.H + tex.H) % tex.H;
                        int ti = (ty * tex.W + tx) * 4;
                        if (sdf3d) al *= Math.Clamp((tex.Rgba[ti + 3] / 255f - sdfEdge) * sdfSharp + 0.5f, 0f, 1f);
                        else { r *= tex.Rgba[ti] / 255f; g *= tex.Rgba[ti + 1] / 255f; bl *= tex.Rgba[ti + 2] / 255f; al *= tex.Rgba[ti + 3] / 255f; }
                    }
                    if (cutout && al < cutoff) continue;
                    if (outlinePass == 1) { sten[i] = 1; continue; }   // the mask: the stencil only
                    if (outlinePass == 2 && sten[i] == 1) continue;   // the fill: where the mask is not
                    int o = i * 4;
                    if (blend || sprite)
                    {
                        if (al <= 0.003f) continue;
                        float k = premulTex ? va : al;
                        col[o] = col[o] * (1 - al) + r * k; col[o + 1] = col[o + 1] * (1 - al) + g * k; col[o + 2] = col[o + 2] * (1 - al) + bl * k;
                        col[o + 3] = al + col[o + 3] * (1 - al);   // as the console's premultiplied blend writes it
                        if (blendDepth) dep[i] = z;
                        blendedPixels++;
                    }
                    else
                    {
                        col[o] = r; col[o + 1] = g; col[o + 2] = bl; col[o + 3] = 1f; if (!opaqueNoDepth) dep[i] = z; drawnPixels++;
                    }
                }
        }

        /// <summary>A screen UI item (pixels in the engine's screen size, origin bottom-left).</summary>
        static void RasterItem(RenderList.Item it, float fullW, float fullH)
        {
            if (it.Screen == null || it.Triangles == null) return;
            var tex = it.Texture is RenderTexture vrt && NVideoPlayer.FrameFor(vrt) is Texture vf ? VideoTex(vf) : TexOf(it.Texture);
            if (it.Texture is RenderTexture && tex == null) return;   // never drawn into: transparent (Effects.WasDrawn)
            bool video = tex != null && it.Texture is RenderTexture && NVideoPlayer.FrameFor((RenderTexture)it.Texture) != null;
            string shader = it.Material != null && MaterialState.Of(it.Material)?.Shader is Shader sh ? Objects.Of(sh)?.Name ?? "" : "";
            bool sdf = shader.StartsWith("TextMeshPro/Distance", StringComparison.Ordinal) || shader.StartsWith("TextMeshPro/Mobile", StringComparison.Ordinal);
            // a camera's render texture through a plain UI material: its texels premultiplied already (the console's mode 39)
            bool premul = !video && !sdf && it.Texture is RenderTexture && it.Effect < 0 && Effects.ModeOf(MaterialState.Of(it.Material)?.Shader) == 0;
            float sx = cw / fullW, sy = ch / fullH;
            var saveDep = dep;
            // TextMesh Pro's face and underlay, as the console draws them (TmpSdf, sdf.frag): the underlay first
            TmpSdf.P sp = sdf ? TmpSdf.Of(MaterialState.Of(it.Material)) : null;
            if (sdf)
            {
                sdfSharp = TmpSdf.Sharpness2D(it, it.Texture, sp) * sx;
                if (sp.Underlay) { sdfEdge = sp.UnderEdge; Pass(true); }
                sdfEdge = sp.FaceEdge;
            }
            Pass(false);
            void Pass(bool under)
            {
            for (int t = 0; t + 2 < it.Triangles.Length; t += 3)
            {
                V Mk(int k)
                {
                    var p = it.Screen[k];
                    var c = it.Tint;
                    if (it.Colors != null && k < it.Colors.Length) c *= (Color)it.Colors[k];
                    var uvk = it.Uv != null && k < it.Uv.Length ? it.Uv[k] : default;
                    if (under) { c = new Color(sp.Under.r, sp.Under.g, sp.Under.b, sp.Under.a * c.a); uvk += sp.UnderOffset; }
                    else if (sp != null) c = new Color(c.r * sp.Face.r, c.g * sp.Face.g, c.b * sp.Face.b, c.a * sp.Face.a);
                    // clip coordinates for an orthographic screen: x, y in -1..1, w 1
                    return new V { Clip = new Vector4(p.x * sx / cw * 2f - 1f, p.y * sy / ch * 2f - 1f, -1f, 1f), Uv = uvk, C = c };
                }
                int a = it.Triangles[t], b = it.Triangles[t + 1], c2 = it.Triangles[t + 2];
                if (a >= it.Screen.Length || b >= it.Screen.Length || c2 >= it.Screen.Length) continue;
                UiTri(Mk(a), Mk(b), Mk(c2), tex, sdf, premul);
            }
            }
        }

        static void UiTri(V a, V b, V c, Tex tex, bool sdf, bool premul = false)
        {
            Vector2 S(V q) => new Vector2((q.Clip.x * 0.5f + 0.5f) * cw, (q.Clip.y * 0.5f + 0.5f) * ch);
            var pa = S(a); var pb = S(b); var pc = S(c);
            float area = (pb.x - pa.x) * (pc.y - pa.y) - (pc.x - pa.x) * (pb.y - pa.y);
            if (Math.Abs(area) < 1e-6f) return;
            int x0 = Math.Max(0, (int)Math.Floor(Math.Min(pa.x, Math.Min(pb.x, pc.x)))), x1 = Math.Min(cw - 1, (int)Math.Ceiling(Math.Max(pa.x, Math.Max(pb.x, pc.x))));
            int y0 = Math.Max(0, (int)Math.Floor(Math.Min(pa.y, Math.Min(pb.y, pc.y)))), y1 = Math.Min(ch - 1, (int)Math.Ceiling(Math.Max(pa.y, Math.Max(pb.y, pc.y))));
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    float px = x + 0.5f, py = y + 0.5f;
                    float wa = ((pb.x - px) * (pc.y - py) - (pc.x - px) * (pb.y - py)) / area;
                    float wb = ((pc.x - px) * (pa.y - py) - (pa.x - px) * (pc.y - py)) / area;
                    float wc = 1f - wa - wb;
                    if (wa < 0 || wb < 0 || wc < 0) continue;
                    float u = wa * a.Uv.x + wb * b.Uv.x + wc * c.Uv.x, v = wa * a.Uv.y + wb * b.Uv.y + wc * c.Uv.y;
                    float r = wa * a.C.r + wb * b.C.r + wc * c.C.r, g = wa * a.C.g + wb * b.C.g + wc * c.C.g;
                    float bl = wa * a.C.b + wb * b.C.b + wc * c.C.b, al = wa * a.C.a + wb * b.C.a + wc * c.C.a;
                    float va = al;   // the vertex alpha alone (a premultiplied texture's colours take only it)
                    if (tex != null)
                    {
                        int tx = Math.Clamp((int)(u * tex.W), 0, tex.W - 1), ty = Math.Clamp((int)(v * tex.H), 0, tex.H - 1);
                        int ti = (ty * tex.W + tx) * 4;
                        float ta = tex.Rgba[ti + 3] / 255f;
                        if (sdf) ta = Math.Clamp((ta - sdfEdge) * sdfSharp + 0.5f, 0f, 1f);
                        else { r *= tex.Rgba[ti] / 255f; g *= tex.Rgba[ti + 1] / 255f; bl *= tex.Rgba[ti + 2] / 255f; }
                        al *= ta;
                    }
                    if (al <= 0.003f) continue;
                    int o = (y * cw + x) * 4;
                    float k = premul ? va : al;
                    col[o] = col[o] * (1 - al) + r * k; col[o + 1] = col[o + 1] * (1 - al) + g * k; col[o + 2] = col[o + 2] * (1 - al) + bl * k;
                    col[o + 3] = al + col[o + 3] * (1 - al);   // the console's premultiplied blend writes alpha so (a render texture's UI)
                }
        }
    }
}
