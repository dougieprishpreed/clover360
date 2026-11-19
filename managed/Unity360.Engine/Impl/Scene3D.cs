using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Bindings;

namespace Unity360.Engine
{
    /// <summary>A Light component: what the PS1 vertex lighting needs.</summary>
    public sealed class NLight : NComponent
    {
        public LightType Type = LightType.Point;
        public Color Color = Color.white;
        public float Intensity = 1f, Range = 10f, SpotAngle = 30f;
        public int CullingMask = -1;

        public override void Load(ChobObject co, SceneBuild b)
        {
            var t = co.Tree;
            Type = (LightType)Tree.Int(t, "m_Type", 2);
            Color = Tree.Color(t, "m_Color");
            Intensity = Tree.Float(t, "m_Intensity", 1f);
            Range = Tree.Float(t, "m_Range", 10f);
            SpotAngle = Tree.Float(t, "m_SpotAngle", 30f);
            CullingMask = (int)Tree.Int(Tree.Get(t, "m_CullingMask"), "m_Bits", -1);
            if (!All.Contains(this)) All.Add(this);
        }

        public override void CopyFrom(NComponent src, Dictionary<NObject, NObject> map)
        {
            var s = (NLight)src;
            if (!All.Contains(this)) All.Add(this);
            Type = s.Type; Color = s.Color; Intensity = s.Intensity; Range = s.Range; SpotAngle = s.SpotAngle; CullingMask = s.CullingMask;
        }

        public static readonly List<NLight> All = new List<NLight>();
        public override void Added() { if (!All.Contains(this)) All.Add(this); }
        public override void Removed() => All.Remove(this);
    }

    /// <summary>A SkinnedMeshRenderer: its mesh and bones (posed on the CPU for now).</summary>
    public sealed class NSkinnedMeshRenderer : NRendererBase
    {
        public Mesh Mesh;
        public Transform[] Bones = Array.Empty<Transform>();
        public Transform RootBone;

        public override void Added() { base.Added(); if (!Scene3D.skinned.Contains(this)) Scene3D.skinned.Add(this); }
        public override void Removed() { base.Removed(); Scene3D.skinned.Remove(this); }

        public override void Load(ChobObject co, SceneBuild b)
        {
            base.Load(co, b);
            var t = co.Tree;
            Mesh = b.Resolve(Tree.Ptr(t, "m_Mesh")) as Mesh;
            RootBone = b.Resolve(Tree.Ptr(t, "m_RootBone")) as Transform;
            var list = Tree.List(t, "m_Bones");
            Bones = new Transform[list.Count];
            for (int i = 0; i < list.Count; i++) if (list[i] is PPtr p) Bones[i] = b.Resolve(p) as Transform;
            if (!Scene3D.skinned.Contains(this)) Scene3D.skinned.Add(this);
        }

        public override void CopyFrom(NComponent src, Dictionary<NObject, NObject> map)
        {
            base.CopyFrom(src, map);
            var s = (NSkinnedMeshRenderer)src;
            if (!Scene3D.skinned.Contains(this)) Scene3D.skinned.Add(this);
            Mesh = s.Mesh; RootBone = Remap(s.RootBone, map);
            Bones = new Transform[s.Bones.Length];
            for (int i = 0; i < Bones.Length; i++) Bones[i] = Remap(s.Bones[i], map);
        }

        static Transform Remap(Transform t, Dictionary<NObject, NObject> map)
        {
            var r = Objects.Of(t);
            return r != null && map != null && map.TryGetValue(r, out var c) ? (Transform)c.Managed : t;
        }

        // The posed mesh, in this renderer's local space (Unity draws a skinned mesh in world space
        // from its bones; here the draw keeps the GameObject's matrix, so posed = world -> local).
        MeshData posed;
        int posedFrame = -1;

        /// <summary>Whether this renderer is posed from bones (else its mesh is drawn as it is).</summary>
        public bool Skinned(MeshData md) => md != null && md.BoneWeights != null && md.BindPoses != null && Bones.Length > 0;

        /// <summary>
        /// The bone matrices that pose the mesh in this renderer's local space, 12 floats each (rows 0-2 of
        /// toLocal * bone * bind pose), into m (resized as needed); the count.
        /// </summary>
        public int SkinMatrices(MeshData md, ref float[] m)
        {
            int nb = md.BindPoses.Length;
            if (m == null || m.Length < nb * 12) m = new float[nb * 12];
            var toLocal = GameObject.Transform.WorldToLocal;
            for (int i = 0; i < nb; i++)
            {
                var bt = i < Bones.Length ? Objects.Of(Bones[i]) as NTransform : null;
                var k = bt == null ? Matrix4x4.identity : toLocal * bt.LocalToWorld * md.BindPoses[i];
                int o = i * 12;
                m[o] = k.m00; m[o + 1] = k.m01; m[o + 2] = k.m02; m[o + 3] = k.m03;
                m[o + 4] = k.m10; m[o + 5] = k.m11; m[o + 6] = k.m12; m[o + 7] = k.m13;
                m[o + 8] = k.m20; m[o + 9] = k.m21; m[o + 10] = k.m22; m[o + 11] = k.m23;
            }
            return nb;
        }

        /// <summary>The posed mesh's slot for a host that poses it (SkinOnHost): an id of its own, kept.</summary>
        public MeshData PosedSlot => posed ??= new MeshData();

        public MeshData Posed()
        {
            var md = MeshData.Of(Mesh);
            if (!Skinned(md)) return md;
            if (posedFrame == Clock.FrameCount && posed != null) return posed;
            posedFrame = Clock.FrameCount;
            int n = md.Vertices.Length;
            posed ??= new MeshData { SubMeshes = md.SubMeshes, Topologies = md.Topologies, Colors = md.Colors };
            posed.SubMeshes = md.SubMeshes; posed.Topologies = md.Topologies; posed.Colors = md.Colors;
            posed.Uv[0] = md.Uv[0]; posed.Uv[1] = md.Uv[1];
            if (posed.Vertices.Length != n) posed.Vertices = new Vector3[n];
            if (md.Normals != null && (posed.Normals == null || posed.Normals.Length != n)) posed.Normals = new Vector3[n];
            var toLocal = GameObject.Transform.WorldToLocal;
            var skin = new Matrix4x4[md.BindPoses.Length];
            for (int i = 0; i < skin.Length; i++)
            {
                var bt = i < Bones.Length ? Objects.Of(Bones[i]) as NTransform : null;
                skin[i] = bt == null ? Matrix4x4.identity : toLocal * bt.LocalToWorld * md.BindPoses[i];
            }
            for (int v = 0; v < n; v++)
            {
                var w = md.BoneWeights[v];
                Vector3 p = md.Vertices[v], acc = default, nacc = default;
                Vector3 nn = md.Normals != null ? md.Normals[v] : default;
                void Add(int bi, float wt)
                {
                    if (wt <= 0f || bi < 0 || bi >= skin.Length) return;
                    acc += skin[bi].MultiplyPoint3x4(p) * wt;
                    if (md.Normals != null) nacc += skin[bi].MultiplyVector(nn) * wt;
                }
                Add(w.boneIndex0, w.weight0); Add(w.boneIndex1, w.weight1); Add(w.boneIndex2, w.weight2); Add(w.boneIndex3, w.weight3);
                posed.Vertices[v] = acc;
                if (md.Normals != null) posed.Normals[v] = nacc;
            }
            posed.Version++;
            return posed;
        }
    }

    /// <summary>NRenderer with its materials loaded (the base the skinned renderer shares with mesh renderers).</summary>
    public class NRendererBase : NRenderer { }

    /// <summary>
    /// The 3D part of a frame: per camera (by depth), its matrices, target, clear, fog, lights and
    /// the meshes, skinned meshes, sprites and world-space canvas meshes it sees, opaque first
    /// (front to back is not needed: depth test), then transparent back to front.
    /// </summary>
    public static class Scene3D
    {
        public sealed class Draw
        {
            public MeshData Mesh;
            public int SubMesh;
            public Matrix4x4 World;
            public Material Material;
            public MaterialState Mat;
            public Texture Texture;
            public Color Color = Color.white;
            public int Queue;
            public float Distance;
            /// <summary>0 mesh, 1 sprite, 2 canvas mesh (world space UI), 3 skinned (posed)</summary>
            public int Kind;
            /// <summary>Sprites and canvas meshes: their own vertices, uvs, colours, triangles (Mesh null).</summary>
            public Vector3[] Vertices;
            public Vector2[] Uv;
            public Color32[] Colors;
            public int[] Triangles;
            public Renderer Renderer;
            /// <summary>Kind 3 with Scene3D.SkinOnHost: the renderer whose bones pose Mesh (the bind pose) on the host.</summary>
            public NSkinnedMeshRenderer Skin;
            public string Name;

            internal void Reset()
            {
                Mesh = null; SubMesh = 0; World = default; Material = null; Mat = null; Texture = null; Color = Color.white;
                Queue = 0; Distance = 0f; Kind = 0; Vertices = null; Uv = null; Colors = null; Triangles = null; Renderer = null;
                Skin = null; Name = null; Sequence = 0;
            }
            /// <summary>Canvas meshes: hierarchy order within their canvas (drawn back to front by canvas, then in order).</summary>
            public int Sequence;
        }

        public sealed class View
        {
            public NCamera Camera;
            public Matrix4x4 ViewM, Proj, VP;
            public Rect Pixel;
            public RenderTexture Target;
            public CameraClearFlags Clear;
            public Color Background;
            public readonly List<Draw> Opaque = new List<Draw>(), Transparent = new List<Draw>();
            public readonly List<NLight> Lights = new List<NLight>();
            public Vector3 Eye;
        }

        public static bool FogOn;
        public static Color FogColor = Color.gray, Ambient = new Color(0.2f, 0.2f, 0.2f, 1f);
        public static float FogStart, FogEnd = 300f, FogDensity = 0.01f;
        public static FogMode FogMode = FogMode.Linear;

        /// <summary>The active scene's RenderSettings (fog, ambient), read when it loads.</summary>
        public static void LoadRenderSettings(ChobObject rs)
        {
            if (rs == null) return;
            var t = rs.Tree;
            FogOn = Tree.Bool(t, "m_Fog");
            FogColor = Tree.Color(t, "m_FogColor");
            FogMode = (FogMode)Tree.Int(t, "m_FogMode", 1);
            FogStart = Tree.Float(t, "m_LinearFogStart", 0f);
            FogEnd = Tree.Float(t, "m_LinearFogEnd", 300f);
            FogDensity = Tree.Float(t, "m_FogDensity", 0.01f);
            Ambient = Tree.Color(t, "m_AmbientSkyColor");
        }

        static readonly List<View> views = new List<View>();
        static readonly int mainTexId = ShaderProps.Id("_MainTex"), colorId = ShaderProps.Id("_Color");

        static int QueueOf(MaterialState ms, Material m)
        {
            if (ms == null) return 2000;
            if (ms.RenderQueue >= 0) return ms.RenderQueue;
            var shader = ms.Shader != null ? Objects.Of(ms.Shader)?.Name ?? "" : "";
            if (ms.Keywords.Contains("TRANSPARENT") || shader.StartsWith("Particles", StringComparison.Ordinal) || shader.StartsWith("Sprites", StringComparison.Ordinal)
                || shader.StartsWith("UI/", StringComparison.Ordinal) || shader.StartsWith("TextMeshPro", StringComparison.Ordinal) || shader.Contains("Transparent"))
                return 3000;
            return 2000;
        }

        static void Add(View v, Draw d)
        {
            var c = d.World.GetColumn(3);
            d.Distance = (new Vector3(c.x, c.y, c.z) - v.Eye).sqrMagnitude;
            (d.Queue >= 2500 ? v.Transparent : v.Opaque).Add(d);
        }

        /// <summary>
        /// The host poses skinned meshes itself (its bone matrices per draw, the vertices in C: the console, where the
        /// managed vertex loop's float loads and stores each stall); kind 3 draws then carry the bind-pose mesh and
        /// Draw.Skin.
        /// </summary>
        public static bool SkinOnHost;

        /// <summary>
        /// The host draws sprites and world-space canvas meshes from meshes it keeps too (the console's GPU path): kinds 1
        /// and 2 then carry a MeshData as well as their vertices: a sprite's one per sprite and flips (kept while its
        /// uvs and triangles are the same arrays), a canvas renderer's its own mesh. They were 216,000 vertices a frame
        /// transformed on the CPU in the room.
        /// </summary>
        public static bool SpritesAsMeshes;

        // A frame's views and draws, used again the next frame (they were made new each frame: 460 KB of garbage
        // a frame in the room).
        static readonly List<View> viewPool = new List<View>();
        static readonly List<Draw> drawPool = new List<Draw>();
        static int drawsUsed;
        static readonly List<NCamera> cams = new List<NCamera>();
        static readonly List<NRenderer> liveMeshes = new List<NRenderer>();
        static readonly List<NSpriteRenderer> liveSprites = new List<NSpriteRenderer>();
        static readonly List<NCanvas> liveCanvases = new List<NCanvas>();
        static readonly Comparison<NCamera> byDepth = (a, b) => a.Depth.CompareTo(b.Depth);
        static readonly Comparison<Draw> transparentOrder = (a, b) => a.Queue != b.Queue ? a.Queue.CompareTo(b.Queue) : a.Distance != b.Distance ? b.Distance.CompareTo(a.Distance) : a.Sequence.CompareTo(b.Sequence);
        static readonly Comparison<Draw> opaqueOrder = (a, b) => a.Queue.CompareTo(b.Queue);

        static Draw NewDraw()
        {
            Draw d;
            if (drawsUsed < drawPool.Count) { d = drawPool[drawsUsed]; d.Reset(); }
            else { d = new Draw(); drawPool.Add(d); }
            drawsUsed++;
            return d;
        }

        /// <summary>A renderer any camera could draw this frame (the cameras then test its layer).</summary>
        static bool Live(NRenderer r) =>
            !r.Destroyed && r.Enabled && r.GameObject != null && !r.GameObject.IsAsset && r.GameObject.ActiveInHierarchy;

        public static List<View> Build()
        {
            views.Clear();
            drawsUsed = 0;
            cams.Clear();
            foreach (var c in Typed.Cameras)
                if (c.Enabled && c.GameObject != null && c.GameObject.ActiveInHierarchy && !c.GameObject.IsAsset) cams.Add(c);
            cams.Sort(byDepth);
            // What any camera could see, worked out once (it was per camera, over every asset's renderer too).
            liveMeshes.Clear();
            foreach (var r in Typed.MeshRenderers) if (Live(r)) liveMeshes.Add(r);
            foreach (var r in skinned) if (Live(r)) liveMeshes.Add(r);
            liveSprites.Clear();
            foreach (var r in Typed.SpriteRenderers) if (r.Sprite != null && Live(r)) liveSprites.Add(r);
            liveCanvases.Clear();
            foreach (var cv in Typed.Canvases)
                if (cv.Mode == RenderMode.WorldSpace && !cv.Destroyed && cv.Enabled && cv.GameObject != null && cv.GameObject.ActiveInHierarchy && !cv.GameObject.IsAsset
                    && IsRootCanvas(cv))
                    liveCanvases.Add(cv);
            for (int ci = 0; ci < cams.Count; ci++)
            {
                var cam = cams[ci];
                View v;
                if (ci < viewPool.Count) v = viewPool[ci];
                else { v = new View(); viewPool.Add(v); }
                v.Camera = cam; v.ViewM = cam.WorldToCamera; v.Proj = cam.Projection; v.VP = v.Proj * v.ViewM; v.Pixel = cam.PixelRect; v.Target = cam.Target;
                v.Clear = cam.ClearFlags; v.Background = cam.Background; v.Eye = cam.GameObject.Transform.Position;
                v.Opaque.Clear(); v.Transparent.Clear(); v.Lights.Clear();
                foreach (var l in NLight.All)
                    if (!l.Destroyed && l.Enabled && l.GameObject.ActiveInHierarchy && !l.GameObject.IsAsset && (l.CullingMask & cam.CullingMask) != 0) v.Lights.Add(l);
                int mask = cam.CullingMask;
                foreach (var r in liveMeshes) if ((mask & (1 << r.GameObject.Layer)) != 0) Gather(v, r);
                foreach (var r in liveSprites) if ((mask & (1 << r.GameObject.Layer)) != 0) GatherSprite(v, r);
                foreach (var cv in liveCanvases)
                    if ((mask & (1 << cv.GameObject.Layer)) != 0) GatherCanvas(v, cv);
                v.Transparent.Sort(transparentOrder);
                v.Opaque.Sort(opaqueOrder);
                views.Add(v);
            }
            return views;
        }

        public static readonly List<NSkinnedMeshRenderer> skinned = new List<NSkinnedMeshRenderer>();

        static void Gather(View v, NRenderer r)
        {
            MeshData md;
            int kind = 0;
            NSkinnedMeshRenderer skin = null;
            if (r is NSkinnedMeshRenderer sk)
            {
                kind = 3;
                if (SkinOnHost && sk.Skinned(md = MeshData.Of(sk.Mesh))) skin = sk;
                else md = sk.Posed();
            }
            else
            {
                NMeshFilter mf = null;
                foreach (var c in r.GameObject.Components) if (c is NMeshFilter f) { mf = f; break; }
                if (mf == null) return;
                md = MeshData.Of(mf.Mesh);
            }
            if (md == null || md.Vertices.Length == 0) return;
            var world = r.GameObject.Transform.LocalToWorld;
            if (kind == 0 && Culled(v.VP, world, md.Bounds)) { CulledDraws++; return; }
            for (int s = 0; s < md.SubMeshes.Count; s++)
            {
                if (md.Topologies[s] != MeshTopology.Triangles || md.SubMeshes[s].Length == 0) continue;
                var mat = s < r.Materials.Length ? r.Materials[s] : r.Materials.Length > 0 ? r.Materials[r.Materials.Length - 1] : null;
                if (mat == null) continue;
                var ms = MaterialState.Of(mat);
                var d = NewDraw();
                d.Mesh = md; d.SubMesh = s; d.World = world; d.Material = mat; d.Mat = ms; d.Kind = kind; d.Renderer = (Renderer)r.Managed; d.Skin = skin;
                d.Texture = ms != null && ms.Textures.TryGetValue(mainTexId, out var tx) ? tx : null;
                d.Color = ms != null && ms.Vectors.TryGetValue(colorId, out var col) ? (Color)col : Color.white;
                d.Queue = QueueOf(ms, mat); d.Name = r.Name;
                Add(v, d);
            }
        }

        public static int CulledDraws;
        static int canvasSeq;
        static readonly string traceCanvas = Environment.GetEnvironmentVariable("U360_TRACE_CANVAS3D");

        static bool IsRootCanvas(NCanvas cv)
        {
            for (var t = cv.GameObject.Transform.Parent; t != null; t = t.Parent)
                foreach (var c in t.GameObject.Components) if (c is NCanvas) return false;
            return true;
        }

        /// <summary>A world-space canvas: its canvas renderers' meshes in hierarchy order, at the canvas's distance.</summary>
        static void GatherCanvas(View v, NCanvas cv)
        {
            var root = cv.GameObject.Transform;
            float dist = (root.Position - v.Eye).sqrMagnitude;
            WalkCanvas(v, root, dist);
        }

        // A canvas mesh's uv0 as Vector2s, kept while its mesh data and version stay (they were copied every frame).
        sealed class CanvasUv { public MeshData Mesh; public int Version = -1; public Vector2[] Uv; }
        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<NCanvasRenderer, CanvasUv> canvasUvs = new System.Runtime.CompilerServices.ConditionalWeakTable<NCanvasRenderer, CanvasUv>();

        static Vector2[] UvOf(NCanvasRenderer cr, MeshData md)
        {
            var c = canvasUvs.GetOrCreateValue(cr);
            if (ReferenceEquals(c.Mesh, md) && c.Version == md.Version && c.Uv != null && c.Uv.Length == md.Vertices.Length) return c.Uv;
            var u4 = md.Uv[0];
            var uv = c.Uv != null && c.Uv.Length == md.Vertices.Length ? c.Uv : new Vector2[md.Vertices.Length];
            for (int i = 0; i < uv.Length; i++) uv[i] = u4 != null && i < u4.Length ? new Vector2(u4[i].x, u4[i].y) : default;
            c.Mesh = md; c.Version = md.Version; c.Uv = uv;
            return uv;
        }

        static void WalkCanvas(View v, NTransform t, float dist)
        {
            if (!t.GameObject.ActiveSelf) return;
            foreach (var comp in t.GameObject.Components)
            {
                if (!(comp is NCanvasRenderer cr)) continue;
                if (traceCanvas != null && cr.Name.Contains(traceCanvas))
                    Log.Line($"CANVAS3D {cr.Name}: mesh {(cr.Mesh == null ? "none" : cr.Mesh.Vertices.Length + " verts")} alpha {cr.InheritedAlpha} color {cr.Color} tex {cr.Texture?.name} cull {cr.Cull} materials {cr.Materials.Length}");
                if (cr.Mesh == null || cr.Mesh.Vertices.Length == 0) continue;
                float alpha = cr.InheritedAlpha;
                if (alpha <= 0.003f || cr.Color.a <= 0.003f) continue;
                var md = cr.Mesh;
                var tris = md.SubMeshes.Count > 0 ? md.SubMeshes[0] : null;
                if (tris == null || tris.Length == 0) continue;
                var uv = UvOf(cr, md);
                var mat = cr.Materials.Length > 0 ? cr.Materials[0] : null;
                if (mat == null && cr.Texture == null) continue;   // no material and no texture: Unity draws nothing
                var col = cr.Color; col.a *= alpha;
                var ms0 = MaterialState.Of(mat);
                var tex = cr.Texture;
                // TextMesh Pro hands its canvas renderers no texture: the font atlas is the material's
                if (tex == null && ms0 != null && ms0.Textures.TryGetValue(mainTexId, out var mt)) tex = mt;
                var d = NewDraw();
                if (SpritesAsMeshes) { d.Mesh = md; d.SubMesh = 0; }
                d.Kind = 2; d.World = t.LocalToWorld; d.Material = mat; d.Mat = ms0; d.Texture = tex;
                d.Color = col; d.Queue = 3000; d.Vertices = md.Vertices; d.Uv = uv; d.Colors = md.Colors; d.Triangles = tris; d.Name = cr.Name;
                d.Distance = dist;
                d.Sequence = canvasSeq++;
                v.Transparent.Add(d);
            }
            foreach (var ch in t.Children) WalkCanvas(v, ch, dist);
        }

        /// <summary>
        /// Whether a box (local bounds under a world matrix) lies wholly outside one of the camera's
        /// frustum planes: its 8 corners in clip space, all beyond the same side.
        /// </summary>
        static bool Culled(in Matrix4x4 vp, in Matrix4x4 world, Bounds b)
        {
            var e = b.extents;
            if (e.x == 0f && e.y == 0f && e.z == 0f) return false;   // bounds not known
            var m = vp * world;
            int outL = 0, outR = 0, outB = 0, outT = 0, outN = 0, outF = 0;
            var c = b.center;
            for (int i = 0; i < 8; i++)
            {
                float x = c.x + ((i & 1) != 0 ? e.x : -e.x), y = c.y + ((i & 2) != 0 ? e.y : -e.y), z = c.z + ((i & 4) != 0 ? e.z : -e.z);
                float cx = m.m00 * x + m.m01 * y + m.m02 * z + m.m03;
                float cy = m.m10 * x + m.m11 * y + m.m12 * z + m.m13;
                float cz = m.m20 * x + m.m21 * y + m.m22 * z + m.m23;
                float cw = m.m30 * x + m.m31 * y + m.m32 * z + m.m33;
                if (cx < -cw) outL++;
                if (cx > cw) outR++;
                if (cy < -cw) outB++;
                if (cy > cw) outT++;
                if (cz < -cw) outN++;
                if (cz > cw) outF++;
            }
            return outL == 8 || outR == 8 || outB == 8 || outT == 8 || outN == 8 || outF == 8;
        }

        // A sprite's mesh for the host (SpritesAsMeshes), per flip: its vertices flipped, uvs and triangles.
        sealed class SpriteMesh { public bool FlipX, FlipY; public Vector2[] UvFrom; public int[] TrisFrom; public Vector3[] Verts; public MeshData Mesh; }
        sealed class SpriteMeshes { public readonly List<SpriteMesh> List = new List<SpriteMesh>(2); }
        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Sprites.Info, SpriteMeshes> spriteMeshes = new System.Runtime.CompilerServices.ConditionalWeakTable<Sprites.Info, SpriteMeshes>();

        static SpriteMesh MeshOf(Sprites.Info info, bool fx, bool fy, Vector2[] uv)
        {
            var all = spriteMeshes.GetOrCreateValue(info).List;
            SpriteMesh m = null;
            for (int i = 0; i < all.Count; i++) if (all[i].FlipX == fx && all[i].FlipY == fy) { m = all[i]; break; }
            if (m == null) { m = new SpriteMesh { FlipX = fx, FlipY = fy }; all.Add(m); }
            var tris = info.Triangles32;
            int n = info.Vertices.Length;
            if (m.Mesh != null && ReferenceEquals(m.UvFrom, uv) && ReferenceEquals(m.TrisFrom, tris) && m.Verts.Length == n) return m;
            var verts = new Vector3[n];
            var u4 = new Vector4[n];
            for (int i = 0; i < n; i++)
            {
                var p = info.Vertices[i];
                verts[i] = new Vector3(fx ? -p.x : p.x, fy ? -p.y : p.y, 0f);
                if (i < uv.Length) u4[i] = new Vector4(uv[i].x, uv[i].y, 0f, 0f);
            }
            m.Mesh ??= new MeshData();
            m.Mesh.Vertices = verts;
            m.Mesh.Uv[0] = u4;
            m.Mesh.SubMeshes = new List<int[]> { tris };
            m.Mesh.Version++;
            m.UvFrom = uv; m.TrisFrom = tris; m.Verts = verts;
            return m;
        }

        // A sprite renderer's vertices (flipped as it flips), kept while its sprite and flips stay.
        sealed class SpriteVerts { public object Info; public bool FlipX, FlipY; public Vector3[] Verts; }
        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<NSpriteRenderer, SpriteVerts> spriteVerts = new System.Runtime.CompilerServices.ConditionalWeakTable<NSpriteRenderer, SpriteVerts>();

        static void GatherSprite(View v, NSpriteRenderer r)
        {
            var info = Sprites.Of(r.Sprite);
            if (info == null || info.Vertices.Length == 0) return;
            var uv = Sprites.RenderUvs(r.Sprite);
            if (SpritesAsMeshes)
            {
                var sm = MeshOf(info, r.FlipX, r.FlipY, uv);
                var mat1 = r.Materials.Length > 0 ? r.Materials[0] : null;
                var d1 = NewDraw();
                d1.Kind = 1; d1.Mesh = sm.Mesh; d1.SubMesh = 0; d1.World = r.GameObject.Transform.LocalToWorld; d1.Material = mat1; d1.Mat = MaterialState.Of(mat1);
                d1.Texture = Sprites.BoundTexture(r.Sprite); d1.Color = r.Color; d1.Queue = 3000; d1.Vertices = sm.Verts; d1.Uv = uv; d1.Triangles = sm.TrisFrom;
                d1.Renderer = (Renderer)r.Managed; d1.Name = r.Name;
                Add(v, d1);
                return;
            }
            var sv = spriteVerts.GetOrCreateValue(r);
            if (!ReferenceEquals(sv.Info, info) || sv.FlipX != r.FlipX || sv.FlipY != r.FlipY || sv.Verts == null || sv.Verts.Length != info.Vertices.Length)
            {
                var verts = sv.Verts != null && sv.Verts.Length == info.Vertices.Length ? sv.Verts : new Vector3[info.Vertices.Length];
                for (int i = 0; i < verts.Length; i++)
                {
                    var p = info.Vertices[i];
                    verts[i] = new Vector3(r.FlipX ? -p.x : p.x, r.FlipY ? -p.y : p.y, 0f);
                }
                sv.Info = info; sv.FlipX = r.FlipX; sv.FlipY = r.FlipY; sv.Verts = verts;
            }
            var mat = r.Materials.Length > 0 ? r.Materials[0] : null;
            var ms = MaterialState.Of(mat);
            var d = NewDraw();
            d.Kind = 1; d.World = r.GameObject.Transform.LocalToWorld; d.Material = mat; d.Mat = ms; d.Texture = Sprites.BoundTexture(r.Sprite);
            d.Color = r.Color; d.Queue = 3000; d.Vertices = sv.Verts; d.Uv = uv; d.Triangles = info.Triangles32; d.Renderer = (Renderer)r.Managed; d.Name = r.Name;
            Add(v, d);
        }
    }

    public static unsafe partial class Icalls
    {
        static NLight L6(IntPtr p) => Objects.At(p) as NLight;
        public static float UnityEngine_Light__get_intensity_Injected(IntPtr self) => L6(self)?.Intensity ?? 0f;
        public static void UnityEngine_Light__set_intensity_Injected(IntPtr self, float value) { var l = L6(self); if (l != null) l.Intensity = value; }
        public static void UnityEngine_Light__get_color_Injected(IntPtr self, out Color ret) => ret = L6(self)?.Color ?? Color.white;
        public static void UnityEngine_Light__set_color_Injected(IntPtr self, ref Color value) { var l = L6(self); if (l != null) l.Color = value; }
        public static float UnityEngine_Light__get_range_Injected(IntPtr self) => L6(self)?.Range ?? 10f;
        public static void UnityEngine_Light__set_range_Injected(IntPtr self, float value) { var l = L6(self); if (l != null) l.Range = value; }
        public static float UnityEngine_Light__get_spotAngle_Injected(IntPtr self) => L6(self)?.SpotAngle ?? 30f;
        public static void UnityEngine_Light__set_spotAngle_Injected(IntPtr self, float value) { var l = L6(self); if (l != null) l.SpotAngle = value; }
        public static LightType UnityEngine_Light__get_type_Injected(IntPtr self) => L6(self)?.Type ?? LightType.Point;
        public static void UnityEngine_Light__set_type_Injected(IntPtr self, LightType value) { var l = L6(self); if (l != null) l.Type = value; }
        public static int UnityEngine_Light__get_cullingMask_Injected(IntPtr self) => L6(self)?.CullingMask ?? -1;
        public static void UnityEngine_Light__set_cullingMask_Injected(IntPtr self, int value) { var l = L6(self); if (l != null) l.CullingMask = value; }
        public static LightShadows UnityEngine_Light__get_shadows_Injected(IntPtr self) => LightShadows.None;
        public static void UnityEngine_Light__set_shadows_Injected(IntPtr self, LightShadows value) { }

        static NSkinnedMeshRenderer SK6(IntPtr p) => Objects.At(p) as NSkinnedMeshRenderer;
        public static IntPtr UnityEngine_SkinnedMeshRenderer__get_sharedMesh_Injected(IntPtr self) => Objects.Ret(SK6(self)?.Mesh);
        public static void UnityEngine_SkinnedMeshRenderer__set_sharedMesh_Injected(IntPtr self, IntPtr value) { var s = SK6(self); if (s != null) s.Mesh = Bind.Obj<Mesh>(value); }
        public static IntPtr UnityEngine_SkinnedMeshRenderer__get_rootBone_Injected(IntPtr self) => Objects.Ret(SK6(self)?.RootBone);
        public static Transform[] UnityEngine_SkinnedMeshRenderer__get_bones_Injected(IntPtr self) => SK6(self)?.Bones ?? Array.Empty<Transform>();
        public static void UnityEngine_SkinnedMeshRenderer__set_bones_Injected(IntPtr self, Transform[] value) { var s = SK6(self); if (s != null) s.Bones = value ?? Array.Empty<Transform>(); }
        public static bool UnityEngine_SkinnedMeshRenderer__get_updateWhenOffscreen_Injected(IntPtr self) => false;
        public static void UnityEngine_SkinnedMeshRenderer__set_updateWhenOffscreen_Injected(IntPtr self, bool value) { }
        public static float UnityEngine_SkinnedMeshRenderer__GetBlendShapeWeight_Injected(IntPtr self, int index) => 0f;
        public static void UnityEngine_SkinnedMeshRenderer__SetBlendShapeWeight_Injected(IntPtr self, int index, float value) { }

        public static float UnityEngine_RenderSettings__get_fogStartDistance() => Scene3D.FogStart;
        public static void UnityEngine_RenderSettings__set_fogStartDistance(float value) => Scene3D.FogStart = value;
        public static float UnityEngine_RenderSettings__get_fogEndDistance() => Scene3D.FogEnd;
        public static void UnityEngine_RenderSettings__set_fogEndDistance(float value) => Scene3D.FogEnd = value;
        public static bool UnityEngine_RenderSettings__get_fog() => Scene3D.FogOn;
        public static void UnityEngine_RenderSettings__set_fog(bool value) => Scene3D.FogOn = value;
        public static float UnityEngine_RenderSettings__get_fogDensity() => Scene3D.FogDensity;
        public static void UnityEngine_RenderSettings__set_fogDensity(float value) => Scene3D.FogDensity = value;
        public static FogMode UnityEngine_RenderSettings__get_fogMode() => Scene3D.FogMode;
        public static void UnityEngine_RenderSettings__set_fogMode(FogMode value) => Scene3D.FogMode = value;
        public static void UnityEngine_RenderSettings__get_fogColor_Injected(out Color ret) => ret = Scene3D.FogColor;
        public static void UnityEngine_RenderSettings__set_fogColor_Injected(ref Color value) => Scene3D.FogColor = value;
        public static void UnityEngine_RenderSettings__get_ambientLight_Injected(out Color ret) => ret = Scene3D.Ambient;
        public static void UnityEngine_RenderSettings__set_ambientLight_Injected(ref Color value) => Scene3D.Ambient = value;
        public static void UnityEngine_RenderSettings__get_ambientSkyColor_Injected(out Color ret) => ret = Scene3D.Ambient;
        public static void UnityEngine_RenderSettings__set_ambientSkyColor_Injected(ref Color value) => Scene3D.Ambient = value;
    }
}
