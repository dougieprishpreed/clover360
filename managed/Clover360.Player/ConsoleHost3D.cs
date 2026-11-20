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

        /// <summary>PS1 vertex snapping grid (NDC units of 1/snap); 0 turns it off. snap.txt beside the XEX can set it.</summary>
        public static float Snap = 160f;

        static Uploaded Upload(MeshData d)
        {
            if (!uploaded.TryGetValue(d.Id, out var u)) uploaded[d.Id] = u = new Uploaded();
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
                if (ReferenceEquals(u.UvFrom, u0) && u.Uv != null && u.Uv.Length == n * 2) uv = u.Uv;
                else
                {
                    uv = new float[n * 2];
                    for (int i = 0; i < n; i++) { uv[i * 2] = u0[i].x; uv[i * 2 + 1] = u0[i].y; }
                    u.UvFrom = u0; u.Uv = uv;
                }
            }
            var nrm = d.Normals != null && d.Normals.Length >= n ? d.Normals : null;
            var col = d.Colors != null && d.Colors.Length >= n ? d.Colors : null;
            fixed (Vector3* pp = d.Vertices)
            fixed (Vector3* np = nrm)
            fixed (float* up = uv)
            fixed (Color32* cp = col)
            fixed (int* ip = u.Idx)
                MeshDataImport(d.Id, d.Version, n, pp, np, up, cp, total, ip);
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
                fixed (int* bp = bones) fixed (float* wp = weights) MeshWeightsImport(md.Id, n, bp, wp);
                u.WeightsVersion = md.Version;
            }
            var slot = d.Skin.PosedSlot;
            // once a frame per renderer (its submeshes and cameras draw the same pose); the slot's Version is its frame
            if (slot.Version != Clock.FrameCount)
            {
                slot.Version = Clock.FrameCount;
                int nb = d.Skin.SkinMatrices(md, ref skinMats);
                // The same bones as the pose the slot holds (the reels' idle symbols, still charms): its vertices stay
                // (mesh_skin was 4% of host_native's room frame). A new source mesh version poses again.
                var last = lastPose.GetValue(slot, _ => new LastPose());
                int nf = nb * 12;
                bool same = last.Mesh == md.Id && last.MeshVersion == md.Version && last.Count == nf;
                if (same) for (int i = 0; i < nf; i++) if (last.Mats[i] != skinMats[i]) { same = false; break; }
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

        static readonly int cutoffId3 = ShaderProps.Id("_Cutoff");
        static readonly Dictionary<Shader, int> shaderKind = new Dictionary<Shader, int>();

        /// <summary>1 lit, 8 additive (per shader name).</summary>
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
            DrawEnv(e);
        }

        static void Draw3D(Scene3D.Draw d, Matrix4x4 vp, int* a)
        {
            var f = (float*)a;
            int tex = -1;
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
            if (d.Kind == 1 || d.Kind == 2) flags = (flags & ~1) | 4;   // sprites and canvas meshes: unlit, blended
            if (d.Texture != null && Icalls.PointFiltered(d.Texture)) flags |= 64;   // sampled nearest (u360_item.filter)
            var mvp = vp * d.World;
            a[0] = 0; a[1] = 0; a[2] = 0; a[3] = tex;
            f[5] = ms != null && ms.Floats.TryGetValue(cutoffId3, out var co) ? co : 0.5f;
            // column-major, as Matrix4x4 lays out its fields (m00 m10 m20 m30 m01 ...): copied whole
            *(Matrix4x4*)(f + 6) = mvp;
            var w = d.World;
            f[22] = w.m00; f[23] = w.m01; f[24] = w.m02; f[25] = w.m03;
            f[26] = w.m10; f[27] = w.m11; f[28] = w.m12; f[29] = w.m13;
            f[30] = w.m20; f[31] = w.m21; f[32] = w.m22; f[33] = w.m23;
            f[34] = d.Color.r; f[35] = d.Color.g; f[36] = d.Color.b; f[37] = d.Color.a;
            f[38] = d.Kind == 0 || d.Kind == 3 ? Snap : 0f;
            a[39] = 0;
            if (d.Mesh != null)
            {
                var u = Upload(d.Mesh);
                if (d.SubMesh >= u.SubFirst.Length) return;
                a[0] = d.Skin != null ? PoseOnHost(d, u) : d.Mesh.Id; a[1] = u.SubFirst[d.SubMesh]; a[2] = u.SubCount[d.SubMesh];
                a[4] = flags;
                DrawMesh(a);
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
                DrawMesh(a);
            }
        }

        /// <summary>The 3D views, each followed by its camera's UI items; then the overlay canvases.</summary>
        static void DrawFrame3D(List<RenderList.View> ui)
        {
            float* vh = stackalloc float[13];
            float* env = stackalloc float[11 + 8 * 12];
            int* a = stackalloc int[ItemSlots > 52 ? ItemSlots : 52];
            int* m = stackalloc int[52];
            var views = Scene3D.Build();
            foreach (var v in views)
            {
                var cam = v.Camera;
                vh[0] = v.Pixel.x; vh[1] = v.Pixel.y; vh[2] = v.Pixel.width; vh[3] = v.Pixel.height;
                bool clear = v.Clear == CameraClearFlags.SolidColor || v.Clear == CameraClearFlags.Skybox;
                ((uint*)vh)[4] = (clear ? 1u : 0u) | (v.Clear != CameraClearFlags.Nothing ? 2u : 0u);
                var bg = v.Clear == CameraClearFlags.Skybox ? (Scene3D.FogOn ? Scene3D.FogColor : Color.black) : v.Background;
                vh[5] = bg.r; vh[6] = bg.g; vh[7] = bg.b; vh[8] = 1f;
                ((uint*)vh)[9] = (uint)Effects.TargetId(v.Target);
                ((uint*)vh)[10] = (uint)(v.Target != null ? Effects.Width(v.Target) : Icalls.ScreenWidth);
                ((uint*)vh)[11] = (uint)(v.Target != null ? Effects.Height(v.Target) : Icalls.ScreenHeight);
                vh[12] = v.Target != null ? bg.a : 1f;
                DrawView(vh);
                Env(v, env);
                var vp = v.Proj * v.ViewM;
                foreach (var d in v.Opaque) Draw3D(d, vp, m);
                foreach (var d in v.Transparent) Draw3D(d, vp, m);
                masks.Clear();
                lastMaterial = null;
                foreach (var rv in ui)
                {
                    if (!ReferenceEquals(rv.Camera, cam)) continue;
                    foreach (var it in rv.Items) if (it.Kind == "ui" || it.Kind == "mask") HostItem(it, a);
                }
            }
            foreach (var rv in ui)
            {
                if (rv.Camera != null) continue;
                vh[0] = rv.PixelRect.x; vh[1] = rv.PixelRect.y; vh[2] = rv.PixelRect.width; vh[3] = rv.PixelRect.height;
                ((uint*)vh)[4] = 0u;
                vh[5] = vh[6] = vh[7] = 0f; vh[8] = 1f;
                ((uint*)vh)[9] = (uint)Effects.TargetId(rv.Target);
                ((uint*)vh)[10] = (uint)(rv.Target != null ? Effects.Width(rv.Target) : Icalls.ScreenWidth);
                ((uint*)vh)[11] = (uint)(rv.Target != null ? Effects.Height(rv.Target) : Icalls.ScreenHeight);
                vh[12] = 1f;
                DrawView(vh);
                masks.Clear();
                lastMaterial = null;
                foreach (var it in rv.Items) HostItem(it, a);
            }
            DrawEnd();
        }
    }
}
