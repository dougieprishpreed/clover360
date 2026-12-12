using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Unity360.Engine;
using UnityEngine;

namespace Clover360.Player
{
    /// <summary>
    /// The 3D half of the console's frame (Scene3D): each camera's view into its target with its
    /// lights and fog (draw_env), its meshes once uploaded (mesh_data) and drawn by reference, its
    /// sprites with their own vertices (draw_mesh), then the UI items RenderList made for the same
    /// camera on top. console/u360_draw3d.inc reads the same slots.
    /// </summary>
    internal static unsafe partial class ConsoleHost
    {
        [DllImport("u360", EntryPoint = "mesh_data"), WasmImportLinkage]
        static extern void MeshDataImport(int id, int version, int n, Vector3* pos, Vector3* nrm, float* uv, Color32* col, int ni, int* idx);
        [DllImport("u360", EntryPoint = "draw_env"), WasmImportLinkage]
        static extern void DrawEnv(float* args);
        [DllImport("u360", EntryPoint = "draw_mesh"), WasmImportLinkage]
        static extern void DrawMesh(int* args);
        [DllImport("u360", EntryPoint = "mesh_weights"), WasmImportLinkage]
        static extern void MeshWeightsImport(int id, int n, int* bones, float* weights);
        [DllImport("u360", EntryPoint = "mesh_skin"), WasmImportLinkage]
        static extern void MeshSkin(int dst, int src, int bones, float* mats);
        [DllImport("u360", EntryPoint = "mesh_drop"), WasmImportLinkage]
        static extern void MeshDrop(int* ids, int count);

        sealed class Uploaded
        {
            public int Version = -1, WeightsVersion = -1;
            public int[] SubFirst, SubCount;
            // what the last upload sent, kept while the mesh's submeshes and uvs are the same arrays (a mesh posed on
            // the managed side keeps its source's)
            public List<int[]> Subs; public int SubsTotal; public int[] Idx;
            public Vector4[] UvFrom; public float[] Uv;
        }
        static readonly Dictionary<int, Uploaded> uploaded = new Dictionary<int, Uploaded>();
        static float[] skinMats;

        // Every mesh the host holds a copy of (mesh_data's, mesh_skin's posed slots), with its managed data weakly. Ids
        // are never given again, and nothing let the host's copies go: each new run of the room made ~700 meshes
        // (TextMesh Pro's texts, the charms' and the reels' copies) and kept the last runs' too, until the console's
        // long session (rp18) had no room left for its textures: the slot machine and more drawn without them.
        static readonly List<(WeakReference<MeshData> Data, int Id)> hosted = new List<(WeakReference<MeshData>, int)>();
        static int[] dropIds = new int[256];
        static int sweptAtGc = -1;
        internal static int MeshesHosted => hosted.Count;
        internal static int MeshesDropped;

        static void Hosted(MeshData d) => hosted.Add((new WeakReference<MeshData>(d), d.Id));

        /// <summary>
        /// After a collection: the meshes whose managed data is gone let go on both sides (the host's copies and poses,
        /// the upload records). Once per collection (a scene's load collects the last one's), before the frame's list.
        /// </summary>
        internal static void DropDeadMeshes()
        {
            int gc = GC.CollectionCount(0);
            if (gc == sweptAtGc) return;
            sweptAtGc = gc;
            int n = 0, keep = 0;
            for (int i = 0; i < hosted.Count; i++)
            {
                var h = hosted[i];
                if (h.Data.TryGetTarget(out _)) { hosted[keep++] = h; continue; }
                if (n == dropIds.Length) Array.Resize(ref dropIds, n * 2);
                dropIds[n++] = h.Id;
                uploaded.Remove(h.Id);
            }
            if (n == 0) return;
            hosted.RemoveRange(keep, hosted.Count - keep);
            fixed (int* p = dropIds) MeshDrop(p, n);
            MeshesDropped += n;
        }

        /// <summary>
        /// The PS1 snap's world grid (cells a unit; 0 off), as PSXEffects does it in CloverPit (WORLD_SPACE_SNAPPING,
        /// _VertexSnappingDetail = vertexInaccuracy / 2 = 32): its shaders' vertices only, fixed in the world. Below 0: the
        /// game's global. The screen-space grid snapped every vertex anew as the view moved: posters, the photo on the
        /// desk and the patterns board flickered against what they lie on (rp07).
        /// </summary>
        public static float Snap = -1f;
        static readonly int snapDetailId = ShaderProps.Id("_VertexSnappingDetail"), culId = ShaderProps.Id("_Cul");
        static readonly Dictionary<Shader, bool> psxShaders = new Dictionary<Shader, bool>();
        static bool PsxSnapped(MaterialState ms)
        {
            var sh = ms?.Shader;
            if (sh == null) return false;
            if (!psxShaders.TryGetValue(sh, out bool psx)) psxShaders[sh] = psx = (Objects.Of(sh)?.Name ?? "").StartsWith("PSXEffects", StringComparison.Ordinal);
            return psx;
        }
        static float SnapGrid => Snap >= 0f ? Snap : ShaderProps.Globals.Floats.TryGetValue(snapDetailId, out var g) ? g : 0f;
        static readonly int vertexInaccuracyId = ShaderProps.Id("_VertexInaccuracy"), camPosFlagId = ShaderProps.Id("_CamPos");

        /// <summary>
        /// PS1Shader's WORLD_SPACE_SNAPPING grid, cells a unit, as its vertex shader (DXBC) has it: a step of detail / 2048,
        /// detail the material's _VertexInaccuracy, or the global _VertexSnappingDetail when that is negative (PSXEffects:
        /// vertexInaccuracy / 2, 32 in the room: 64 cells a unit; 207 of the room's materials ask 16, 24 ask 8). It was the
        /// global value as cells (32) for every material: twice to eight times coarser (rp09: decals and shadows
        /// flickering against what they lie on, charms wobbling in the trigger animation). 0: off.
        /// </summary>
        /// <summary>
        /// PS1Shader's depth offset: its pass has Offset [_Offset], 1, _Offset PSXEffects' polygonInaccuracy (2 in the room;
        /// no material has its own), its slope term pushing each PS1 surface away from the eye by about two pixels' depth
        /// as Unity's Offset does (u360_mesh.vert, the console has no depth bias): the soft shadows and decals over PS1
        /// surfaces stay on top as the view moves. rp15 pulled toward the eye (for the desk polaroid): the slot machine's
        /// soft shadow on the desk and the "20%" painted by the magazines flickered (rp16). U360_PS1_OFFSET: the factor (0 off).
        /// </summary>
        static readonly int offsetId = ShaderProps.Id("_Offset");
        /// <summary>U360_TRACE_DRAW=name part (env.txt beside the XEX on the console): one line a frame for the first draw of a
        /// renderer whose name holds it, as handed to the host (rp15: the slot's TOTAL text missing on the console only).</summary>
        static readonly string traceDraw = Environment.GetEnvironmentVariable("U360_TRACE_DRAW");
        /// <summary>U360_TRACE_SKIN=name part: each frame such a skinned draw is posed, whether its bones moved, whether the
        /// pose was made again and its bones' matrices' translations (the trapdoor's leaves stayed shut on the console, rp16).</summary>
        static readonly string traceSkin = Environment.GetEnvironmentVariable("U360_TRACE_SKIN");
        static int traceDrawFrame = -1;
        static readonly float offsetOverride = float.TryParse(Environment.GetEnvironmentVariable("U360_PS1_OFFSET"), System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out float oo) ? oo : -1f;
        static readonly Dictionary<Shader, bool> ps1Offset = new Dictionary<Shader, bool>();
        static float PolyOffset(MaterialState ms)
        {
            var sh = ms?.Shader;
            if (sh == null) return 0f;
            if (!ps1Offset.TryGetValue(sh, out bool has)) ps1Offset[sh] = has = (Objects.Of(sh)?.Name ?? "") == "PSXEffects/PS1Shader";
            if (!has) return 0f;
            if (offsetOverride >= 0f) return offsetOverride;
            return ShaderProps.Globals.Floats.TryGetValue(offsetId, out var g) && g > 0f ? g : 0f;
        }

        static float SnapCells(MaterialState ms)
        {
            if (Snap >= 0f) return Snap;
            float detail = ms != null && ms.Floats.TryGetValue(vertexInaccuracyId, out var mv) && mv >= 0f ? mv : SnapGrid;
            return detail > 0f ? 2048f / detail : 0f;
        }

        static Uploaded Upload(MeshData d)
        {
            if (!uploaded.TryGetValue(d.Id, out var u))
            {
                uploaded[d.Id] = u = new Uploaded();
                Hosted(d);
            }
            if (u.Version == d.Version) return u;
            u.Version = d.Version;
            int n = d.Vertices.Length;
            int total = 0;
            for (int s = 0; s < d.SubMeshes.Count; s++) total += d.SubMeshes[s].Length;
            bool sameSubs = u.Subs != null && u.Subs.Count == d.SubMeshes.Count && u.SubsTotal == total;
            for (int s = 0; sameSubs && s < d.SubMeshes.Count; s++) sameSubs = ReferenceEquals(u.Subs[s], d.SubMeshes[s]);
            if (!sameSubs)
            {
                var idx = new int[Math.Max(1, total)];
                u.SubFirst = new int[d.SubMeshes.Count];
                u.SubCount = new int[d.SubMeshes.Count];
                int at = 0;
                for (int s = 0; s < d.SubMeshes.Count; s++)
                {
                    u.SubFirst[s] = at; u.SubCount[s] = d.SubMeshes[s].Length;
                    Array.Copy(d.SubMeshes[s], 0, idx, at, d.SubMeshes[s].Length);
                    at += d.SubMeshes[s].Length;
                }
                u.Idx = idx;
                u.Subs = new List<int[]>(d.SubMeshes);
                u.SubsTotal = total;
            }
            float[] uv = null;
            var u0 = d.Uv[0];
            if (u0 != null && u0.Length >= n)
            {
                // filled again at every new version, the buffer kept: a canvas renderer's mesh takes new uvs into the same
                // array (MeshData.CopyInto), so a text changed at the same length ("30" -> "40", the ATM's deposit)
                // kept its old glyphs when the array's identity said the uvs were the same (rp06)
                uv = u.Uv != null && u.Uv.Length == n * 2 ? u.Uv : new float[n * 2];
                for (int i = 0; i < n; i++) { uv[i * 2] = u0[i].x; uv[i * 2 + 1] = u0[i].y; }
                u.UvFrom = u0; u.Uv = uv;
            }
            var nrm = d.Normals != null && d.Normals.Length >= n ? d.Normals : null;
            var col = d.Colors != null && d.Colors.Length >= n ? d.Colors : null;
            long ti0 = System.Diagnostics.Stopwatch.GetTimestamp();
            fixed (Vector3* pp = d.Vertices)
            fixed (Vector3* np = nrm)
            fixed (float* up = uv)
            fixed (Color32* cp = col)
            fixed (int* ip = u.Idx)
                MeshDataImport(d.Id, d.Version, n, pp, np, up, cp, total, ip);
            slowImports++; slowImportVerts += n; slowImportTicks += System.Diagnostics.Stopwatch.GetTimestamp() - ti0;
            u.WeightsVersion = -1;   // the host's copy was made again without them
            return u;
        }

        /// <summary>
        /// A skinned draw posed on the host (Scene3D.SkinOnHost): the bind-pose mesh uploaded with its bone weights once,
        /// its bones' matrices each frame, posed into the renderer's own mesh slot; that slot's id.
        /// </summary>
        sealed class LastPose { public float[] Mats = Array.Empty<float>(); public int Count = -1, Mesh = -1, MeshVersion = -1; }
        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<MeshData, LastPose> lastPose = new System.Runtime.CompilerServices.ConditionalWeakTable<MeshData, LastPose>();

        static int PoseOnHost(Scene3D.Draw d, Uploaded u)
        {
            var md = d.Mesh;
            if (u.WeightsVersion != md.Version)
            {
                int n = md.Vertices.Length;
                var bones = new int[n * 4];
                var weights = new float[n * 4];
                var bw = md.BoneWeights;
                for (int i = 0; i < n && i < bw.Length; i++)
                {
                    var w = bw[i];
                    bones[i * 4] = w.boneIndex0; bones[i * 4 + 1] = w.boneIndex1; bones[i * 4 + 2] = w.boneIndex2; bones[i * 4 + 3] = w.boneIndex3;
                    weights[i * 4] = w.weight0; weights[i * 4 + 1] = w.weight1; weights[i * 4 + 2] = w.weight2; weights[i * 4 + 3] = w.weight3;
                }
                long tw0 = System.Diagnostics.Stopwatch.GetTimestamp();
                fixed (int* bp = bones) fixed (float* wp = weights) MeshWeightsImport(md.Id, n, bp, wp);
                slowWeights++; slowWeightTicks += System.Diagnostics.Stopwatch.GetTimestamp() - tw0;
                u.WeightsVersion = md.Version;
            }
            long tp0 = System.Diagnostics.Stopwatch.GetTimestamp();
            try { return PoseSlot(d, md); }
            finally { parts[3] += System.Diagnostics.Stopwatch.GetTimestamp() - tp0; }
        }

        static int PoseSlot(Scene3D.Draw d, MeshData md)
        {
            var slot = d.Skin.PosedSlot;
            // once a frame per renderer (its submeshes and cameras draw the same pose); the slot's Version is its frame
            if (slot.Version != Clock.FrameCount)
            {
                slot.Version = Clock.FrameCount;
                var last0 = lastPose.GetValue(slot, s => { Hosted(s); return new LastPose(); });
                // no bone (nor the renderer) moved since the pose the slot holds: nothing to make or compare
                bool moved = d.Skin.BonesMoved();
                bool tr = traceSkin != null && d.Name != null && d.Name.Contains(traceSkin, StringComparison.Ordinal);
                if (!moved && last0.Mesh == md.Id && last0.MeshVersion == md.Version)
                {
                    if (tr) Unity360.Engine.Log.Line($"TRACE skin frame {Clock.FrameCount} {d.Name}: no bone moved, the slot's pose kept");
                    return slot.Id;
                }
                int nb = d.Skin.SkinMatrices(md, ref skinMats);
                // The same bones as the pose the slot holds (the reels' idle symbols, still charms): its vertices stay
                // (mesh_skin was 4% of host_native's room frame). A new source mesh version poses again.
                var last = lastPose.GetValue(slot, s => { Hosted(s); return new LastPose(); });
                int nf = nb * 12;
                bool same = last.Mesh == md.Id && last.MeshVersion == md.Version && last.Count == nf;
                if (same) for (int i = 0; i < nf; i++) if (last.Mats[i] != skinMats[i]) { same = false; break; }
                if (tr)
                {
                    var sb = new System.Text.StringBuilder();
                    for (int i = 0; i < nb && i < 6; i++) sb.Append($" [{skinMats[i * 12 + 3]:0.00} {skinMats[i * 12 + 7]:0.00} {skinMats[i * 12 + 11]:0.00} r{skinMats[i * 12 + 5]:0.00}]");
                    Unity360.Engine.Log.Line($"TRACE skin frame {Clock.FrameCount} {d.Name}: moved {moved} same {same} bones {nb} slot {slot.Id} mesh {md.Id} v{md.Version}:{sb}");
                }
                if (!same)
                {
                    fixed (float* sm = skinMats) MeshSkin(slot.Id, md.Id, nb, sm);
                    if (last.Mats.Length < nf) last.Mats = new float[nf];
                    Array.Copy(skinMats, last.Mats, nf);
                    last.Count = nf; last.Mesh = md.Id; last.MeshVersion = md.Version;
                }
            }
            return slot.Id;
        }

        static readonly int cutoffId3 = ShaderProps.Id("_Cutoff"), cutoutThresholdId = ShaderProps.Id("_CutoutThreshold");

        static readonly Dictionary<Shader, bool> ps1Shaders = new Dictionary<Shader, bool>();
        static bool IsPs1(MaterialState ms)
        {
            var sh = ms?.Shader;
            if (sh == null) return false;
            if (!ps1Shaders.TryGetValue(sh, out bool ps1)) ps1Shaders[sh] = ps1 = (Objects.Of(sh)?.Name ?? "").StartsWith("PSXEffects/PS1Shader", StringComparison.Ordinal);
            return ps1;
        }

        /// <summary>
        /// The alpha below which a cut-out material's texels are dropped: Unity's _Cutoff, but PS1Shader's CUTOUT drops
        /// alpha at or below _CutoutThreshold (its pixel shader: discard if threshold >= alpha; Mat Alarm's 0 drops only
        /// the clear texels), half a step up so the console's "below" test matches.
        /// </summary>
        public static float Cutoff(MaterialState ms)
        {
            if (ms == null) return 0.5f;
            if (IsPs1(ms) && ms.Floats.TryGetValue(cutoutThresholdId, out var th)) return th + 0.5f / 255f;
            return ms.Floats.TryGetValue(cutoffId3, out var co) ? co : 0.5f;
        }

        /// <summary>A PS1Shader material whose ZWrite [_ZWrite] is off (its pass takes ZWrite from the property).</summary>
        /// <summary>
        /// A blended material whose shader writes depth by its _ZWrite (Standard, Particles/Standard, PS1Shader: the
        /// ticket machine's, rp06). Sprites/, UI/, legacy particle and TextMesh Pro shaders have ZWrite Off fixed, whatever
        /// float a material kept from an earlier shader: the slot symbols' sparkles (Mat Shine Particles, Sprites/Default
        /// with a stray _ZWrite 1) hid the diamonds behind their quads as black squares (rp11).
        /// </summary>
        public static bool BlendWritesDepth(MaterialState ms)
        {
            if (ms?.Shader == null || !ms.Floats.TryGetValue(zWriteId, out var zw) || zw < 0.5f) return false;
            if (!zWriteShaders.TryGetValue(ms.Shader, out bool reads))
            {
                string n = Objects.Of(ms.Shader)?.Name ?? "";
                reads = !(n.StartsWith("Sprites/", StringComparison.Ordinal) || n.StartsWith("UI/", StringComparison.Ordinal)
                    || n.StartsWith("Legacy Shaders/Particles", StringComparison.Ordinal) || n.StartsWith("Mobile/Particles", StringComparison.Ordinal)
                    || n.StartsWith("Particles/Alpha", StringComparison.Ordinal) || n.StartsWith("Particles/Additive", StringComparison.Ordinal)
                    || n.StartsWith("TextMeshPro", StringComparison.Ordinal));
                zWriteShaders[ms.Shader] = reads;
            }
            return reads;
        }
        static readonly Dictionary<Shader, bool> zWriteShaders = new Dictionary<Shader, bool>();

        public static bool NoDepthWrite(MaterialState ms) => IsPs1(ms) && ms.Floats.TryGetValue(zWriteId, out var z) && z < 0.5f;
        static readonly Dictionary<Shader, int> shaderKind = new Dictionary<Shader, int>();

        /// <summary>1 lit, 8 additive (per shader name).</summary>
        static readonly int zWriteId = ShaderProps.Id("_ZWrite");

        static int ShaderFlags(Shader s)
        {
            if (s == null) return 0;
            if (shaderKind.TryGetValue(s, out int k)) return k;
            string n = Objects.Of(s)?.Name ?? "";
            k = 0;
            if (n.StartsWith("PSXEffects", StringComparison.Ordinal) || n == "Standard" || n.StartsWith("Legacy Shaders/Diffuse", StringComparison.Ordinal)
                || n.StartsWith("Legacy Shaders/VertexLit", StringComparison.Ordinal) || n.StartsWith("ProBuilder6/Standard", StringComparison.Ordinal))
                k |= 1;
            if (n.Contains("Additive") || n.EndsWith("/Add", StringComparison.Ordinal)) k |= 8;
            if (n.StartsWith("TextMeshPro/Distance", StringComparison.Ordinal) || n.StartsWith("TextMeshPro/Mobile/Distance", StringComparison.Ordinal)) k |= 32;
            shaderKind[s] = k;
            return k;
        }

        static void Env(Scene3D.View v, float* e)
        {
            var amb = Scene3D.AmbientLinear;   // linear, as the lights (u360_draw3d.inc)
            e[0] = amb.r; e[1] = amb.g; e[2] = amb.b;
            ((uint*)e)[3] = !Scene3D.FogOn ? 0u : Scene3D.FogMode == FogMode.Linear ? 1u : Scene3D.FogMode == FogMode.Exponential ? 2u : 3u;
            e[4] = Scene3D.FogStart; e[5] = Scene3D.FogEnd; e[6] = Scene3D.FogDensity;
            e[7] = Scene3D.FogColor.r; e[8] = Scene3D.FogColor.g; e[9] = Scene3D.FogColor.b;
            int n = Math.Min(8, v.Lights.Count);
            ((uint*)e)[10] = (uint)n;
            for (int i = 0; i < n; i++)
            {
                var l = v.Lights[i];
                var t = l.GameObject.Transform;
                float* o = e + 11 + i * 12;
                if (l.Type == LightType.Directional)
                {
                    var d = -(t.Rotation * Vector3.forward);
                    o[0] = 1; o[1] = d.x; o[2] = d.y; o[3] = d.z;
                }
                else
                {
                    var p = t.Position;
                    o[0] = l.Type == LightType.Spot ? 0 : 2; o[1] = p.x; o[2] = p.y; o[3] = p.z;
                }
                var lc = Scene3D.LightLinear(l);
                o[4] = lc.r; o[5] = lc.g; o[6] = lc.b;
                o[7] = l.Range;
            }
            *(Matrix4x4*)(e + 107) = v.Proj * v.ViewM;   // column-major, as the draws' matrices
            // the snap grid's anchor, as PS1Shader's DXBC has it: (_WorldSpaceCameraPos + 100 * unity_CameraToWorld's z
            // column) * _CamPos, a point 100 units ahead of the camera (PSXEffects' camSnapping), else the world's origin.
            // Without the forward term the grid never moved at the desk: the polaroid there (snapped to 3.750) stayed
            // under the shelf's soft shadow (3.752) and showed black; the game's grid moves as the view turns, the
            // flicker the original has around the polaroids (rp13).
            float cp = ShaderProps.Globals.Floats.TryGetValue(camPosFlagId, out var cpv) ? cpv : 0f;
            var anchor = cp != 0f ? (v.Eye + v.Camera.GameObject.Transform.Rotation * Vector3.forward * 100f) * cp : Vector3.zero;
            e[123] = anchor.x; e[124] = anchor.y; e[125] = anchor.z;
            // PS1Shader's depth offset (Offset [_Offset], 1): the eye and the angle a pixel of this view spans (perspective
            // views; 0: none), for the vertices' pull toward the eye (u360_mesh.vert)
            e[126] = v.Eye.x; e[127] = v.Eye.y; e[128] = v.Eye.z;
            float ph = v.Pixel.height > 0 ? v.Pixel.height : 720f;
            e[129] = v.Camera != null && !v.Camera.Ortho && v.Proj.m11 > 1e-6f ? 2f / (v.Proj.m11 * ph) : 0f;
            DrawEnv(e);
        }

        static void Draw3D(Scene3D.Draw d, Matrix4x4 vp, int* a)
        {
            var f = (float*)a;
            int tex = -1;
            if (d.Texture is RenderTexture drt && !Effects.WasDrawn(drt)) return;   // never drawn into: transparent
            if (d.Texture != null && (tex = TextureId(d.Texture)) < 0) tex = -1;
            var ms = d.Mat;
            int flags;
            if (ms == null) flags = ShaderFlags(null);
            else if (ms.HostFlagsVersion == ms.Version && ReferenceEquals(ms.HostFlagsShader, ms.Shader)) flags = ms.HostFlags;
            else
            {
                flags = ShaderFlags(ms.Shader);
                if (ms.Keywords.Contains("CUTOUT") || ms.Keywords.Contains("_ALPHATEST_ON")) flags |= 2;
                ms.HostFlags = flags; ms.HostFlagsVersion = ms.Version; ms.HostFlagsShader = ms.Shader;
            }
            if (d.Queue >= 2500) flags |= 4;
            // a blended material that writes depth (_ZWrite 1: the ticket machine's): its own mode, else the wall shadow
            // behind it came through it (rp06)
            if ((flags & 12) == 4 && BlendWritesDepth(ms)) flags |= 512;
            if (d.Kind == 1 || d.Kind == 2) flags = (flags & ~(1 | 512)) | 4;   // sprites and canvas meshes: unlit, blended
            // a world-space canvas showing a camera's render texture (the slot screen): its texels premultiplied already
            // (mode 46, meshpremul.frag), as Unity's linear-space render texture comes out of UI/Default
            if (d.Kind == 2 && d.Texture is RenderTexture && (flags & 40) == 0) flags |= 1024;
            if (d.Kind == 4) flags = 0;   // an outline hull: unlit, opaque, its front faces culled (below)
            if (d.Pass == 1) flags = 4096;   // Quick Outline's mask: the stencil marked, nothing drawn (mode 47)
            if (d.Pass == 2) flags = 8192;   // its fill: on top where the mask is not, blended, both faces (mode 48)
            if (d.Kind == 5) flags &= ~1;   // a line: unlit (its quads carry no normals)
            // an opaque PS1Shader material not writing depth (_ZWrite 0, Mat Alarm): mode 50; the siren's bulb and reflector,
            // drawn after its dome, show over it (rp08: the dome was solid orange)
            if ((flags & 12) == 0 && (d.Kind == 0 || d.Kind == 3) && d.Pass == 0 && NoDepthWrite(ms)) flags |= 16384;
            if (d.Texture != null && Icalls.PointFiltered(d.Texture)) flags |= 64;   // sampled nearest (u360_item.filter)
            // meshes' and canvas meshes' textures repeat as their wrap modes say (Unity's default): the alarm siren's dome took
            // one texel of its atlas through the console's clamping samplers, the LED line's scanlines (a RawImage of uv
            // height 2) one row over the letters' tops (rp06); sprites stay clamped (sprite pages)
            if (d.Texture != null && d.Kind != 1 && d.Kind != 4 && (flags & 32) == 0) flags |= Icalls.RepeatBits(d.Texture) << 7;   // 128 U, 256 V
            Matrix4x4 mvp;
            if (d.HasMvp) mvp = d.Mvp; else MathX.Mul(in vp, in d.World, out mvp);
            a[0] = 0; a[1] = 0; a[2] = 0; a[3] = tex;
            f[5] = Cutoff(ms);
            // column-major, as Matrix4x4 lays out its fields (m00 m10 m20 m30 m01 ...): copied whole
            *(Matrix4x4*)(f + 6) = mvp;
            var w = d.World;
            f[22] = w.m00; f[23] = w.m01; f[24] = w.m02; f[25] = w.m03;
            f[26] = w.m10; f[27] = w.m11; f[28] = w.m12; f[29] = w.m13;
            f[30] = w.m20; f[31] = w.m21; f[32] = w.m22; f[33] = w.m23;
            f[34] = d.Color.r; f[35] = d.Color.g; f[36] = d.Color.b; f[37] = d.Color.a;
            f[38] = (d.Kind == 0 || d.Kind == 3 || d.Kind == 4) && PsxSnapped(ms) ? SnapCells(ms) : 0f;
            f[43] = (d.Kind == 0 || d.Kind == 3) && d.Pass == 0 ? PolyOffset(ms) : 0f;
            a[39] = d.Kind == 4 && d.Pass == 0 ? 2 : 0;   // cull: the old hull's front faces
            // a PS1Shader material culling faces (keyword BFC, Cull [_Cul]: Unity's 1 front, 2 back): the alarm siren's dome
            // hid its light behind its own back faces (rp07)
            if ((d.Kind == 0 || d.Kind == 3) && d.Pass == 0 && ms != null && ms.Keywords.Contains("BFC") && ms.Floats.TryGetValue(culId, out var cul))
                a[39] = cul >= 1.5f ? 1 : cul >= 0.5f ? 2 : 0;
            if (traceDraw != null && d.Name != null && d.Name.Contains(traceDraw, StringComparison.Ordinal) && Unity360.Engine.Clock.FrameCount != traceDrawFrame)
            {
                traceDrawFrame = Unity360.Engine.Clock.FrameCount;
                Unity360.Engine.Log.Line($"TRACE draw frame {traceDrawFrame} {d.Name}: kind {d.Kind} pass {d.Pass} queue {d.Queue} flags {flags} tex {tex} ({d.Texture?.name} {d.Texture?.width}x{d.Texture?.height}) "
                    + $"colour {f[34]:0.00},{f[35]:0.00},{f[36]:0.00},{f[37]:0.00} cutoff {f[5]:0.000} mesh {(d.Mesh != null ? d.Mesh.Vertices.Length + " verts v" + d.Mesh.Version : "own " + (d.Vertices?.Length ?? 0))} "
                    + $"distance {Math.Sqrt(d.Distance):0.00} order {d.SortLayer}/{d.SortOrder}/{d.Sequence} snap {f[38]} offset {f[43]}");
            }
            if (d.Mesh != null)
            {
                var u = Upload(d.Mesh);
                if (d.SubMesh >= u.SubFirst.Length) return;
                a[0] = d.Skin != null ? PoseOnHost(d, u) : d.Mesh.Id; a[1] = u.SubFirst[d.SubMesh]; a[2] = u.SubCount[d.SubMesh];
                a[4] = flags;
                if ((flags & 32) != 0) SdfDraw(d, mvp, a, f, false);
                else DrawMesh(a);
                return;
            }
            if (d.Vertices == null || d.Triangles == null || d.Triangles.Length == 0) return;
            a[4] = flags | 16;
            a[46] = d.Vertices.Length; a[50] = d.Triangles.Length;
            fixed (Vector3* p = d.Vertices)
            fixed (Vector2* uv = d.Uv)
            fixed (Color32* c = d.Colors)
            fixed (int* t = d.Triangles)
            {
                a[47] = (int)p; a[48] = (int)uv; a[49] = (int)c; a[51] = (int)t;
                if ((flags & 32) != 0) SdfDraw(d, mvp, a, f, true);
                else DrawMesh(a);
            }
        }

        /// <summary>
        /// TextMesh Pro's distance-field text in the scene (u360_draw3d.inc, meshsdf.frag): its edge in the cutoff (5), its
        /// sharpness (40), an underlay's uv offset (41/42). An underlay first, a draw of its own (flags 2048: its colour
        /// alone), then the face in the face colour (TmpSdf).
        /// </summary>
        static void SdfDraw(Scene3D.Draw d, Matrix4x4 mvp, int* a, float* f, bool own)
        {
            var p = TmpSdf.Of(d.Mat);
            f[40] = d.Vertices != null && d.Uv != null ? TmpSdf.Sharpness3D(d.Vertices, d.Uv, d.Texture, mvp, viewW, viewH, p)   // canvas meshes carry both
                : TmpSdf.Sharpness3D(d.Mesh, d.Texture, mvp, viewW, viewH, p);
            var c = d.Color;
            if (p.Underlay)
            {
                f[34] = p.Under.r; f[35] = p.Under.g; f[36] = p.Under.b; f[37] = p.Under.a * c.a;
                f[5] = p.UnderEdge; f[41] = p.UnderOffset.x; f[42] = p.UnderOffset.y;
                a[4] |= 2048;
                DrawMesh(a);
                a[4] &= ~2048;
            }
            f[34] = p.Face.r * c.r; f[35] = p.Face.g * c.g; f[36] = p.Face.b * c.b; f[37] = p.Face.a * c.a;
            f[5] = p.FaceEdge; f[41] = 0f; f[42] = 0f;
            DrawMesh(a);
        }

        /// <summary>The view being drawn: its pixel size (SDF text's sharpness).</summary>
        static float viewW = 1f, viewH = 1f;

        /// <summary>The 3D views, each followed by its camera's UI items; then the overlay canvases.</summary>
        static void DrawFrame3D(List<RenderList.View> ui)
        {
            float* vh = stackalloc float[13];
            float* env = stackalloc float[11 + 8 * 12 + 16 + 3 + 4];   // the view-projection at 107, the snap anchor at 123, the eye and pixel angle at 126 (u360_draw3d.inc)
            int* a = stackalloc int[ItemSlots > 52 ? ItemSlots : 52];
            int* m = stackalloc int[52];
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            Array.Copy(parts, partsAtStart, parts.Length);
            slowImports = slowImportVerts = slowWeights = slowNewTextures = 0; slowImportTicks = slowWeightTicks = 0;
            slowBlockReads = ChobFile.BlockReads; slowObjectReads = ChobFile.ObjectReads; slowAlloc = GC.GetAllocatedBytesForCurrentThread();
            var views = Scene3D.Build();
            long t1 = System.Diagnostics.Stopwatch.GetTimestamp();
            parts[0] += t1 - t0;
            foreach (var v in views)
            {
                var cam = v.Camera;
                vh[0] = v.Pixel.x; vh[1] = v.Pixel.y; vh[2] = v.Pixel.width; vh[3] = v.Pixel.height;
                viewW = v.Pixel.width; viewH = v.Pixel.height;
                bool clear = v.Clear == CameraClearFlags.SolidColor || v.Clear == CameraClearFlags.Skybox;
                ((uint*)vh)[4] = (clear ? 1u : 0u) | (v.Clear != CameraClearFlags.Nothing ? 2u : 0u);
                var bg = v.Clear == CameraClearFlags.Skybox ? (Scene3D.FogOn ? Scene3D.FogColor : Color.black) : v.Background;
                vh[5] = bg.r; vh[6] = bg.g; vh[7] = bg.b; vh[8] = 1f;
                ((uint*)vh)[9] = (uint)Effects.TargetId(v.Target);
                Effects.MarkDrawn(v.Target);
                ((uint*)vh)[10] = (uint)(v.Target != null ? Effects.Width(v.Target) : Icalls.ScreenWidth);
                ((uint*)vh)[11] = (uint)(v.Target != null ? Effects.Height(v.Target) : Icalls.ScreenHeight);
                vh[12] = v.Target != null ? bg.a : 1f;
                DrawView(vh);
                Env(v, env);
                var vp = v.Proj * v.ViewM;
                long ta = System.Diagnostics.Stopwatch.GetTimestamp();
                foreach (var d in v.Opaque) { Draw3D(d, vp, m); kinds[d.Kind]++; }
                long tb = System.Diagnostics.Stopwatch.GetTimestamp();
                foreach (var d in v.Transparent) { Draw3D(d, vp, m); kinds[d.Kind]++; }
                long tc = System.Diagnostics.Stopwatch.GetTimestamp();
                parts[1] += tb - ta; parts[2] += tc - tb;
                masks.Clear();
                lastMaterial = null;
                // the camera's UI; with meshes under its canvases (View.OverUi): the items behind them, the meshes (the same
                // view again, nothing cleared: its depth kept), then the items in front
                bool split = v.OverUi.Count > 0;
                long td = System.Diagnostics.Stopwatch.GetTimestamp();
                foreach (var rv in ui)
                {
                    if (!ReferenceEquals(rv.Camera, cam)) continue;
                    foreach (var it in rv.Items)
                        if (it.Kind == "mask" || (it.Kind == "ui" && (!split || it.ZDepth > v.OverUiDepth))) { HostItem(it, a); uiItems++; }
                }
                parts[4] += System.Diagnostics.Stopwatch.GetTimestamp() - td;
                if (split)
                {
                    ((uint*)vh)[4] = 0u;
                    DrawView(vh);
                    Env(v, env);
                    foreach (var d in v.OverUi) Draw3D(d, vp, m);
                    DrawView(vh);
                    masks.Clear();
                    lastMaterial = null;
                    foreach (var rv in ui)
                    {
                        if (!ReferenceEquals(rv.Camera, cam)) continue;
                        foreach (var it in rv.Items) if (it.Kind == "ui" && it.ZDepth <= v.OverUiDepth) HostItem(it, a);
                    }
                }
            }
            foreach (var rv in ui)
            {
                if (rv.Camera != null) continue;
                vh[0] = rv.PixelRect.x; vh[1] = rv.PixelRect.y; vh[2] = rv.PixelRect.width; vh[3] = rv.PixelRect.height;
                ((uint*)vh)[4] = 0u;
                vh[5] = vh[6] = vh[7] = 0f; vh[8] = 1f;
                ((uint*)vh)[9] = (uint)Effects.TargetId(rv.Target);
                Effects.MarkDrawn(rv.Target);
                ((uint*)vh)[10] = (uint)(rv.Target != null ? Effects.Width(rv.Target) : Icalls.ScreenWidth);
                ((uint*)vh)[11] = (uint)(rv.Target != null ? Effects.Height(rv.Target) : Icalls.ScreenHeight);
                vh[12] = 1f;
                DrawView(vh);
                masks.Clear();
                lastMaterial = null;
                ScreenOverlay = rv.Target == null;
                long te = System.Diagnostics.Stopwatch.GetTimestamp();
                foreach (var it in rv.Items) { HostItem(it, a); uiItems++; }
                parts[4] += System.Diagnostics.Stopwatch.GetTimestamp() - te;
                ScreenOverlay = false;
            }
            long tf = System.Diagnostics.Stopwatch.GetTimestamp();
            DrawEnd();
            long tg = System.Diagnostics.Stopwatch.GetTimestamp();
            parts[5] += tg - tf;
            parts[6] += tg - t0;
            if (Diag && (tg - t0) * 1000 > SlowDrawMs * System.Diagnostics.Stopwatch.Frequency) SlowDrawLine(tg - t0);
            DrawPartsLine();
        }

        // The console log's DRAW3D line: where the frame's draw list went (the FRAMES line's "submit"), every 300 frames:
        // the views (Scene3D.Build), the opaque and transparent draws (the skinned poses among them), the UI items, the
        // C glue's end of frame.
        static readonly long[] parts = new long[8];
        static readonly long[] partsAtStart = new long[8];
        // SLOWDRAW: a frame whose draw list took over 100 ms (U360_SLOW_DRAW_MS): its parts as on the DRAW3D line, the
        // meshes handed to the host (count, vertices, ms), the skinned weights imported, the textures asked for the
        // first time (each store restock's 770-850 ms "submit" on the console, rp21)
        static readonly int SlowDrawMs = int.TryParse(Environment.GetEnvironmentVariable("U360_SLOW_DRAW_MS"), out int sdm) ? sdm : 100;
        internal static int slowImports, slowImportVerts, slowWeights, slowNewTextures;
        internal static long slowImportTicks, slowWeightTicks, slowAlloc;
        static int slowBlockReads, slowObjectReads;
        static void SlowDrawLine(long total)
        {
            double k = 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            Console.WriteLine($"SLOWDRAW frame {Clock.FrameCount}: {total * k:0} ms: views {(parts[0] - partsAtStart[0]) * k:0}, opaque {(parts[1] - partsAtStart[1]) * k:0}, "
                + $"transparent {(parts[2] - partsAtStart[2]) * k:0} (skinned poses {(parts[3] - partsAtStart[3]) * k:0}), ui items {(parts[4] - partsAtStart[4]) * k:0}, end {(parts[5] - partsAtStart[5]) * k:0}; "
                + $"meshes to the host {slowImports} ({slowImportVerts} vertices, {slowImportTicks * k:0} ms), weights {slowWeights} ({slowWeightTicks * k:0} ms), new textures {slowNewTextures}; "
                + $"drive: {ChobFile.BlockReads - slowBlockReads} block reads, {ChobFile.ObjectReads - slowObjectReads} object reads; allocated {(GC.GetAllocatedBytesForCurrentThread() - slowAlloc) >> 10} KB");
        }
        static readonly int[] kinds = new int[8];
        static int uiItems, partsFrames;
        static void DrawPartsLine()
        {
            if (++partsFrames < 300) return;
            if (!Diag) { Array.Clear(parts); Array.Clear(kinds); uiItems = 0; partsFrames = 0; return; }
            double k = 1000.0 / System.Diagnostics.Stopwatch.Frequency / partsFrames;
            Console.WriteLine($"DRAW3D last {partsFrames} frames: {parts[6] * k:0.0} ms/frame: views {parts[0] * k:0.0}, opaque {parts[1] * k:0.0}, transparent {parts[2] * k:0.0} "
                + $"(skinned poses {parts[3] * k:0.0}), ui items {parts[4] * k:0.0}, end {parts[5] * k:0.0}; a frame {kinds[0] / (double)partsFrames:0} meshes, {kinds[3] / (double)partsFrames:0} skinned, "
                + $"{kinds[2] / (double)partsFrames:0} canvas, {kinds[1] / (double)partsFrames:0} sprites, {kinds[5] / (double)partsFrames:0} lines/particles, {uiItems / (double)partsFrames:0} ui items");
            Array.Clear(parts); Array.Clear(kinds); uiItems = 0; partsFrames = 0;
        }
    }
}
