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
        /// <summary>m_AABB: the posed mesh's box, in the root bone's space (the renderer's without one), as Unity culls it.</summary>
        public Bounds LocalBounds;

        public override void Added() { base.Added(); if (!Scene3D.skinned.Contains(this)) Scene3D.skinned.Add(this); }
        public override void Removed() { base.Removed(); Scene3D.skinned.Remove(this); }

        public override void Load(ChobObject co, SceneBuild b)
        {
            base.Load(co, b);
            var t = co.Tree;
            Mesh = b.Resolve(Tree.Ptr(t, "m_Mesh")) as Mesh;
            RootBone = b.Resolve(Tree.Ptr(t, "m_RootBone")) as Transform;
            var aabb = Tree.Get(t, "m_AABB");
            LocalBounds = new Bounds(Tree.Vec3(aabb, "m_Center"), Tree.Vec3(aabb, "m_Extent") * 2f);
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
            Mesh = s.Mesh; RootBone = Remap(s.RootBone, map); LocalBounds = s.LocalBounds;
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
                Matrix4x4 k;
                if (bt == null) k = Matrix4x4.identity;
                else { MathX.MulAffine(in toLocal, in bt.WorldRef, out var tw); MathX.Mul(in tw, in md.BindPoses[i], out k); }
                int o = i * 12;
                m[o] = k.m00; m[o + 1] = k.m01; m[o + 2] = k.m02; m[o + 3] = k.m03;
                m[o + 4] = k.m10; m[o + 5] = k.m11; m[o + 6] = k.m12; m[o + 7] = k.m13;
                m[o + 8] = k.m20; m[o + 9] = k.m21; m[o + 10] = k.m22; m[o + 11] = k.m23;
            }
            return nb;
        }

        /// <summary>
        /// The posed mesh's slot for a host that poses it (SkinOnHost): an id of its own, kept, apart from Posed()'s mesh.
        /// They were one object: Posed() (an outline's hull) bumping its Version onto the frame number told the host the
        /// frame's pose was made, and a hovered skinned object (the ringing phone) stopped moving on the console (rp07).
        /// </summary>
        public MeshData PosedSlot => hostSlot ??= new MeshData();

        // the bones' and its own world matrices' change counters at the last pose (BonesMoved)
        int[] boneVers = Array.Empty<int>();
        int selfVer = -1;

        /// <summary>Whether a bone's or its own world matrix was let go since the last call (no bone moved: the pose
        /// stands; a host poses again only then). Ints only: the reels' idle symbols' bone matrices were made and compared
        /// float by float every frame.</summary>
        public bool BonesMoved()
        {
            bool moved = false;
            if (boneVers.Length != Bones.Length) { boneVers = new int[Bones.Length]; moved = true; }
            var own = GameObject.Transform;
            if (own.WorldVersion != selfVer) { selfVer = own.WorldVersion; moved = true; }
            for (int i = 0; i < Bones.Length; i++)
            {
                int v = Objects.Of(Bones[i]) is NTransform bt ? bt.WorldVersion : -1;
                if (boneVers[i] != v) { boneVers[i] = v; moved = true; }
            }
            return moved;
        }
        MeshData hostSlot;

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
    /// A LineRenderer as serialized: its points, width curve, colour gradient, corner and cap vertices, alignment.
    /// Scene3D draws it as world-space quads per camera (kind 5). CloverPit's slot screen frame is one: an orange
    /// Unlit/Color loop around the reels, missing until it was drawn (rp06).
    /// </summary>
    public sealed class NLineRenderer : NRendererBase
    {
        public Vector3[] Positions = Array.Empty<Vector3>();
        public bool WorldSpace = true, Loop;
        public float WidthMultiplier = 1f;
        public float[] WidthTimes = Array.Empty<float>(), WidthValues = Array.Empty<float>();
        public Color[] ColorKeys = { Color.white };
        public float[] ColorTimes = { 0f }, AlphaKeys = { 1f }, AlphaTimes = { 0f };
        public bool FixedGradient;
        public int CornerVertices, CapVertices;
        /// <summary>0 View (faces the camera), 1 TransformZ (across the transform's Z axis).</summary>
        public int Alignment;

        public override void Added() { base.Added(); if (!Scene3D.lines.Contains(this)) Scene3D.lines.Add(this); }
        public override void Removed() { base.Removed(); Scene3D.lines.Remove(this); }

        public override void Load(ChobObject co, SceneBuild b)
        {
            base.Load(co, b);
            var t = co.Tree;
            var pts = Tree.List(t, "m_Positions");
            Positions = new Vector3[pts.Count];
            for (int i = 0; i < pts.Count; i++) Positions[i] = new Vector3(Tree.Float(pts[i], "x"), Tree.Float(pts[i], "y"), Tree.Float(pts[i], "z"));
            WorldSpace = Tree.Bool(t, "m_UseWorldSpace", true);
            Loop = Tree.Bool(t, "m_Loop");
            var p = Tree.Get(t, "m_Parameters");
            WidthMultiplier = Tree.Float(p, "widthMultiplier", 1f);
            var keys = Tree.List(Tree.Get(p, "widthCurve"), "m_Curve");
            WidthTimes = new float[keys.Count]; WidthValues = new float[keys.Count];
            for (int i = 0; i < keys.Count; i++) { WidthTimes[i] = Tree.Float(keys[i], "time"); WidthValues[i] = Tree.Float(keys[i], "value", 1f); }
            var g = Tree.Get(p, "colorGradient");
            if (g != null)
            {
                int nc = Math.Clamp((int)Tree.Int(g, "m_NumColorKeys", 2), 1, 8), na = Math.Clamp((int)Tree.Int(g, "m_NumAlphaKeys", 2), 1, 8);
                ColorKeys = new Color[nc]; ColorTimes = new float[nc]; AlphaKeys = new float[na]; AlphaTimes = new float[na];
                for (int i = 0; i < nc; i++) { ColorKeys[i] = Tree.Color(g, "key" + i); ColorTimes[i] = Tree.Int(g, "ctime" + i) / 65535f; }
                for (int i = 0; i < na; i++) { AlphaKeys[i] = Tree.Color(g, "key" + i).a; AlphaTimes[i] = Tree.Int(g, "atime" + i) / 65535f; }
                FixedGradient = Tree.Int(g, "m_Mode") == 1;
            }
            CornerVertices = (int)Tree.Int(p, "numCornerVertices");
            CapVertices = (int)Tree.Int(p, "numCapVertices");
            Alignment = (int)Tree.Int(p, "alignment");
            if (!Scene3D.lines.Contains(this)) Scene3D.lines.Add(this);
            if (Environment.GetEnvironmentVariable("U360_TRACE_LINES") == "1")
                Log.Line($"LINE {GameObject?.Name}: {Positions.Length} points world={WorldSpace} loop={Loop} width={WidthMultiplier} x [{string.Join(" ", WidthValues)}] colors {ColorKeys.Length} first {ColorKeys[0]} corners={CornerVertices} caps={CapVertices} align={Alignment}");
        }

        public override void CopyFrom(NComponent src, Dictionary<NObject, NObject> map)
        {
            base.CopyFrom(src, map);
            var s = (NLineRenderer)src;
            if (!Scene3D.lines.Contains(this)) Scene3D.lines.Add(this);
            Positions = (Vector3[])s.Positions.Clone(); WorldSpace = s.WorldSpace; Loop = s.Loop; WidthMultiplier = s.WidthMultiplier;
            WidthTimes = s.WidthTimes; WidthValues = s.WidthValues; ColorKeys = s.ColorKeys; ColorTimes = s.ColorTimes;
            AlphaKeys = s.AlphaKeys; AlphaTimes = s.AlphaTimes; FixedGradient = s.FixedGradient;
            CornerVertices = s.CornerVertices; CapVertices = s.CapVertices; Alignment = s.Alignment;
        }

        /// <summary>The width at t (0-1 along the line): the curve between its keys (straight), times the multiplier.</summary>
        public float WidthAt(float t)
        {
            int n = WidthValues.Length;
            if (n == 0) return WidthMultiplier;
            if (n == 1 || t <= WidthTimes[0]) return WidthValues[0] * WidthMultiplier;
            for (int i = 1; i < n; i++)
                if (t <= WidthTimes[i])
                {
                    float span = WidthTimes[i] - WidthTimes[i - 1];
                    float k = span > 1e-6f ? (t - WidthTimes[i - 1]) / span : 1f;
                    return (WidthValues[i - 1] + (WidthValues[i] - WidthValues[i - 1]) * k) * WidthMultiplier;
                }
            return WidthValues[n - 1] * WidthMultiplier;
        }

        /// <summary>Which pair of keys t falls between (lo, lo + 1) and how far (k; 1 for a fixed gradient's steps).</summary>
        static void Keyed(float[] times, int n, float t, bool step, out int lo, out float k)
        {
            lo = 0; k = 0f;
            if (n <= 1 || t <= times[0]) return;
            for (int i = 1; i < n; i++)
                if (t <= times[i])
                {
                    lo = i - 1;
                    float span = times[i] - times[i - 1];
                    k = step ? 1f : span > 1e-6f ? (t - times[i - 1]) / span : 1f;
                    return;
                }
            lo = n - 1;
        }

        /// <summary>The gradient's colour at t (its colour keys, then its alpha keys).</summary>
        public Color ColorAt(float t)
        {
            Keyed(ColorTimes, ColorKeys.Length, t, FixedGradient, out int ci, out float ck);
            var c = ci + 1 < ColorKeys.Length ? Color.Lerp(ColorKeys[ci], ColorKeys[ci + 1], ck) : ColorKeys[ci];
            Keyed(AlphaTimes, AlphaKeys.Length, t, FixedGradient, out int ai, out float ak);
            c.a = ai + 1 < AlphaKeys.Length ? AlphaKeys[ai] + (AlphaKeys[ai + 1] - AlphaKeys[ai]) * ak : AlphaKeys[ai];
            return c;
        }
    }

    /// <summary>
    /// The 3D part of a frame: per camera (by depth), its matrices, target, clear, fog, lights and
    /// the meshes, skinned meshes, sprites and world-space canvas meshes it sees, opaque first
    /// (front to back is not needed: depth test), then transparent back to front.
    /// </summary>
    public static partial class Scene3D
    {
        public sealed class Draw
        {
            public MeshData Mesh;
            public int SubMesh;
            public Matrix4x4 World;
            /// <summary>The view's projection x World when HasMvp (kept with the renderer's culling, Scene3D.CullSlots).</summary>
            public Matrix4x4 Mvp;
            public bool HasMvp;
            public Material Material;
            public MaterialState Mat;
            public Texture Texture;
            public Color Color = Color.white;
            public int Queue;
            public float Distance;
            /// <summary>0 mesh, 1 sprite, 2 canvas mesh (world space UI), 3 skinned (posed), 4 outline hull (world-space vertices, front faces culled),
            /// 5 line (a LineRenderer's world-space quads, unlit, not culled)</summary>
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
            /// <summary>The world centre of its bounds when known: transparent draws sort by it, as Unity's do (not by the pivot).</summary>
            public bool Centered;
            public Vector3 Center;
            /// <summary>Quick Outline's passes: 0 a plain draw; 1 its mask (the stencil marked over the object, nothing drawn,
            /// depth ignored); 2 its fill (drawn on top where the mask is not, depth ignored, both faces).</summary>
            public int Pass;

            internal void Reset()
            {
                Centered = false; Pass = 0; HasMvp = false;
                Mesh = null; SubMesh = 0; World = default; Material = null; Mat = null; Texture = null; Color = Color.white;
                Queue = 0; Distance = 0f; Kind = 0; Vertices = null; Uv = null; Colors = null; Triangles = null; Renderer = null;
                Skin = null; Name = null; Sequence = 0; SortLayer = SortOrder = 0;
            }
            /// <summary>Canvas meshes: hierarchy order within their canvas (drawn back to front by canvas, then in order).</summary>
            public int Sequence;
            /// <summary>Transparent draws: the renderer's sorting layer (its index in the tag manager's order) and order in
            /// layer, which Unity sorts by before the queue and the distance (canvas meshes: the default layer, 0).</summary>
            public int SortLayer, SortOrder;
        }

        public sealed class View
        {
            public NCamera Camera;
            /// <summary>The camera's culling mask, kept for the renderer-by-renderer gather.</summary>
            public int Mask;
            public Matrix4x4 ViewM, Proj, VP;
            public Rect Pixel;
            public RenderTexture Target;
            public CameraClearFlags Clear;
            public Color Background;
            public readonly List<Draw> Opaque = new List<Draw>(), Transparent = new List<Draw>();
            /// <summary>
            /// Opaque draws under one of this camera's screen-space canvases, drawn amid the camera's UI: Unity draws them
            /// first (queue 2000) and the canvas items behind them (queue 3000, ZTest LEqual) then fail where they cover. Hosts
            /// drawing the UI without depth draw the items farther than OverUiDepth (RenderList.Item.ZDepth), then these, then
            /// the rest. The phone call's handset was darkened by the phone UI's shadow and dimming images (rp08).
            /// </summary>
            public readonly List<Draw> OverUi = new List<Draw>();
            public float OverUiDepth;
            public readonly List<NLight> Lights = new List<NLight>();
            public Vector3 Eye;
            /// <summary>The view-projection's six clip planes in world space (x, y, z, w: inside where x·p + w >= 0), each with
            /// its normal's length (SphereOut).</summary>
            public readonly float[] Planes = new float[24], PlaneLen = new float[6];
            public void SetPlanes() => PlanesOf(in VP, Planes, PlaneLen);
            static void PlanesOf(in Matrix4x4 m, float[] planes, float[] lens)
            {
                // GL clip space, as Culled has it: -w <= x, y, z <= w
                Plane(planes, lens, 0, m.m30 + m.m00, m.m31 + m.m01, m.m32 + m.m02, m.m33 + m.m03);
                Plane(planes, lens, 1, m.m30 - m.m00, m.m31 - m.m01, m.m32 - m.m02, m.m33 - m.m03);
                Plane(planes, lens, 2, m.m30 + m.m10, m.m31 + m.m11, m.m32 + m.m12, m.m33 + m.m13);
                Plane(planes, lens, 3, m.m30 - m.m10, m.m31 - m.m11, m.m32 - m.m12, m.m33 - m.m13);
                Plane(planes, lens, 4, m.m30 + m.m20, m.m31 + m.m21, m.m32 + m.m22, m.m33 + m.m23);
                Plane(planes, lens, 5, m.m30 - m.m20, m.m31 - m.m21, m.m32 - m.m22, m.m33 - m.m23);
            }
            static void Plane(float[] planes, float[] lens, int i, float x, float y, float z, float w)
            {
                planes[i * 4] = x; planes[i * 4 + 1] = y; planes[i * 4 + 2] = z; planes[i * 4 + 3] = w;
                lens[i] = MathF.Sqrt(x * x + y * y + z * z);
            }
            /// <summary>
            /// A sphere wholly outside one of the cull planes (CullPlanes): then every corner of the box inside it is outside
            /// that plane too, and Culled with CullVP says culled. With a margin, so only what Culled would cull is left out
            /// here; the rest goes on to it.
            /// </summary>
            public bool SphereOut(float cx, float cy, float cz, float r)
            {
                var p = CullPlanes;
                for (int i = 0; i < 6; i++)
                {
                    float d = p[i * 4] * cx + p[i * 4 + 1] * cy + p[i * 4 + 2] * cz + p[i * 4 + 3];
                    float rr = r * CullPlaneLen[i];
                    if (d < -rr * 1.001f - 1e-4f * (MathF.Abs(p[i * 4 + 3]) + 1f)) return true;
                }
                return false;
            }

            /// <summary>
            /// What the view culls against (Scene3D.cullStamp): its view-projection itself, or while the camera only rolls
            /// about its view axis or zooms in a little in place, a wider frustum around its upright pose that holds every such
            /// view. CameraGame's screen shake turns the camera a random roll every frame through a pattern's or a jackpot's
            /// scoring: every renderer the camera's view held culled was culled again each of those frames, and a shaking
            /// frame's gather cost 5 times a still one's (rp17). What it holds and the view leaves out is drawn and clipped.
            /// </summary>
            public Matrix4x4 CullVP;
            public readonly float[] CullPlanes = new float[24], CullPlaneLen = new float[6];
            Vector3 refEye, refFwd, refRight, refUp;
            float refA, refB, refM22, refM23;
            bool refValid;
            /// <summary>The cull reference is the wider frustum (not the view itself).</summary>
            public bool CullWide;
            // the roll (radians) and the zoom (the half tangents' growth) the wider frustum holds
            const float RollTol = 3f * MathF.PI / 180f, ZoomTol = 0.03f;

            static bool Fits(float a, float b, float c, float s, float A, float B)
                => (a * c + b * s) * 1.001f + 1e-3f <= A && (b * c + a * s) * 1.001f + 1e-3f <= B;

            bool Perspective(out float a, out float b)
            {
                a = b = 0f;
                if (Proj.m32 != -1f || Proj.m33 != 0f || Proj.m02 != 0f || Proj.m12 != 0f || !(Proj.m00 > 0f) || !(Proj.m11 > 0f)) return false;
                a = 1f / Proj.m00; b = 1f / Proj.m11;   // the view's half tangents across and up
                return true;
            }

            bool Axes(out Vector3 right, out Vector3 up, out Vector3 fwd)
            {
                // the world-to-camera rows: right, up and the view direction turned round (camera space looks down -z)
                right = new Vector3(ViewM.m00, ViewM.m01, ViewM.m02);
                up = new Vector3(ViewM.m10, ViewM.m11, ViewM.m12);
                fwd = new Vector3(-ViewM.m20, -ViewM.m21, -ViewM.m22);
                return Math.Abs(right.sqrMagnitude - 1f) < 1e-3f && Math.Abs(up.sqrMagnitude - 1f) < 1e-3f && Math.Abs(fwd.sqrMagnitude - 1f) < 1e-3f;
            }

            /// <summary>The view-projection changed: whether the cull reference still holds all of the new view.</summary>
            public bool CullHolds()
            {
                if (!refValid || !CullWide || !Perspective(out float a, out float b) || Proj.m22 != refM22 || Proj.m23 != refM23 || !Eye.Equals(refEye)) return false;
                if (!Axes(out var right, out _, out var fwd) || Vector3.Dot(fwd, refFwd) < 1f - 1e-7f) return false;
                return Fits(a, b, Math.Abs(Vector3.Dot(right, refRight)), Math.Abs(Vector3.Dot(right, refUp)), refA, refB);
            }

            /// <summary>The view unchanged since the last frame, upright and wider culling still kept: the shake is over.</summary>
            public bool Unrolled() => CullWide && Axes(out var right, out _, out _) && Math.Abs(Vector3.Dot(right, refUp)) < 1e-6f;

            /// <summary>
            /// A new cull reference: the wider frustum when only the roll or the zoom changed since the last reference (the
            /// same eye, view direction and depth range) and exact is false, else the view itself.
            /// </summary>
            public void CullReset(bool exact)
            {
                bool inPlace = !exact && refValid && Perspective(out _, out _) && Proj.m22 == refM22 && Proj.m23 == refM23 && Eye.Equals(refEye)
                    && Axes(out _, out _, out var f0) && Vector3.Dot(f0, refFwd) >= 1f - 1e-7f;
                CullVP = VP; CullWide = false;
                Array.Copy(Planes, CullPlanes, 24); Array.Copy(PlaneLen, CullPlaneLen, 6);
                refValid = false;
                if (!Perspective(out float a, out float b) || !Axes(out var right, out var up, out var fwd)) return;
                refEye = Eye; refFwd = fwd; refM22 = Proj.m22; refM23 = Proj.m23; refRight = right; refUp = up; refA = a; refB = b;
                refValid = true;
                if (!inPlace) return;
                // the upright pose about the same view direction (the camera's own axes when it looks nearly straight up or down)
                var ur = Vector3.Cross(Vector3.up, fwd);
                float len = ur.magnitude;
                if (len < 0.1f) ur = right;
                else { ur /= len; if (Vector3.Dot(ur, right) < 0f) ur = -ur; }
                var uu = Vector3.Cross(fwd, ur).normalized;
                if (Vector3.Dot(uu, up) < 0f) uu = -uu;
                float cr = MathF.Cos(RollTol), sr = MathF.Sin(RollTol);
                float A = (a * cr + b * sr) * (1f + ZoomTol) + 2e-3f, B = (b * cr + a * sr) * (1f + ZoomTol) + 2e-3f;
                if (!Fits(a, b, Math.Abs(Vector3.Dot(right, ur)), Math.Abs(Vector3.Dot(right, uu)), A, B)) return;   // rolled too far: exact
                var vm = Matrix4x4.identity;
                vm.m00 = ur.x; vm.m01 = ur.y; vm.m02 = ur.z; vm.m03 = -Vector3.Dot(ur, Eye);
                vm.m10 = uu.x; vm.m11 = uu.y; vm.m12 = uu.z; vm.m13 = -Vector3.Dot(uu, Eye);
                vm.m20 = -fwd.x; vm.m21 = -fwd.y; vm.m22 = -fwd.z; vm.m23 = Vector3.Dot(fwd, Eye);
                var pw = Proj;
                pw.m00 = 1f / A; pw.m11 = 1f / B;
                CullVP = pw * vm;
                PlanesOf(in CullVP, CullPlanes, CullPlaneLen);
                refRight = ur; refUp = uu; refA = A; refB = B; CullWide = true;
            }
        }

        public static bool FogOn;
        public static Color FogColor = Color.gray, Ambient = new Color(0.2f, 0.2f, 0.2f, 1f);

        /// <summary>
        /// CloverPit renders in linear colour space (PlayerSettings m_ActiveColorSpace 1) with lightsUseLinearIntensity
        /// off: a light reaches the shaders as its colour x intensity taken to linear, the ambient as its linear value,
        /// and the lit result is encoded for the sRGB frame buffer. 2.2 both ways (the shaders' encode is 1/2.2).
        /// </summary>
        public static float Lin(float c) => c > 0f ? (float)Math.Pow(c, 2.2) : 0f;
        public static Color LightLinear(NLight l)
        {
            float i = Math.Max(0f, l.Intensity);
            return new Color(Lin(l.Color.r * i), Lin(l.Color.g * i), Lin(l.Color.b * i), 1f);
        }
        public static Color AmbientLinear => new Color(Lin(Ambient.r), Lin(Ambient.g), Lin(Ambient.b), 1f);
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
            Log.Line($"RENDERSETTINGS {rs.File?.Path}: fog {(FogOn ? FogMode.ToString() + " " + FogStart + "-" + FogEnd + " density " + FogDensity + " colour " + FogColor : "off")}; ambient mode {Tree.Int(t, "m_AmbientMode", 0)} {Ambient}");
        }

        static readonly List<View> views = new List<View>();
        static readonly int mainTexId = ShaderProps.Id("_MainTex"), colorId = ShaderProps.Id("_Color");

        static int QueueOf(MaterialState ms, Material m)
        {
            if (ms == null) return 2000;
            if (ms.RenderQueue >= 0) return ms.RenderQueue;
            if (ms.QueueKeyVersion == ms.Version && ReferenceEquals(ms.QueueKeyShader, ms.Shader)) return ms.QueueCached;
            var shader = ms.Shader != null ? Objects.Of(ms.Shader)?.Name ?? "" : "";
            int q = ms.Keywords.Contains("TRANSPARENT") || shader.StartsWith("Particles", StringComparison.Ordinal) || shader.StartsWith("Sprites", StringComparison.Ordinal)
                || shader.StartsWith("UI/", StringComparison.Ordinal) || shader.StartsWith("TextMeshPro", StringComparison.Ordinal) || shader.Contains("Transparent")
                ? 3000 : 2000;
            ms.QueueCached = q; ms.QueueKeyVersion = ms.Version; ms.QueueKeyShader = ms.Shader;
            return q;
        }

        static int defaultLayer = -1;

        /// <summary>
        /// The renderers of a list whose objects are scene objects and active, listed again only when the list's count,
        /// an object's activation or the hierarchy changes (each frame then asks only enabled and destroyed). The sprite
        /// renderers' scan, every pooled one asked its whole hierarchy, was most of 7% of a slot frame (rp09).
        /// </summary>
        sealed class ActiveList<T> where T : NRenderer
        {
            readonly List<T> active = new List<T>();
            int count = -1, activeAt = -1, hierAt = -1, assetAt = -1, createdAt = -1;
            object of;
            public List<T> Of(List<T> all)
            {
                if (all.Count != count || NGameObject.ActiveVersion != activeAt || NTransform.HierarchyVersion != hierAt
                    || NGameObject.AssetVersion != assetAt || NRenderer.Created != createdAt || !ReferenceEquals(of, all))
                {
                    active.Clear();
                    for (int i = 0; i < all.Count; i++)
                    {
                        var r = all[i];
                        var go = r.GameObject;
                        if (!r.Destroyed && go != null && !go.IsAsset && go.ActiveInHierarchy) active.Add(r);
                    }
                    count = all.Count; activeAt = NGameObject.ActiveVersion; hierAt = NTransform.HierarchyVersion; assetAt = NGameObject.AssetVersion;
                    createdAt = NRenderer.Created; of = all;
                }
                return active;
            }
        }
        static readonly ActiveList<NSkinnedMeshRenderer> activeSkinned = new ActiveList<NSkinnedMeshRenderer>();
        static readonly ActiveList<NLineRenderer> activeLines = new ActiveList<NLineRenderer>();
        static readonly ActiveList<NSpriteRenderer> activeSprites = new ActiveList<NSpriteRenderer>();
        static Matrix4x4 mvpNow;
        static bool hasMvpNow;

        static bool SameMatrix(in Matrix4x4 a, in Matrix4x4 b) =>
            a.m00 == b.m00 && a.m01 == b.m01 && a.m02 == b.m02 && a.m03 == b.m03 && a.m10 == b.m10 && a.m11 == b.m11 && a.m12 == b.m12 && a.m13 == b.m13
            && a.m20 == b.m20 && a.m21 == b.m21 && a.m22 == b.m22 && a.m23 == b.m23 && a.m30 == b.m30 && a.m31 == b.m31 && a.m32 == b.m32 && a.m33 == b.m33;

        /// <summary>One view slot's culling of a renderer, its fields side by side.</summary>
        struct CullSlot
        {
            public int WorldVer, VpStamp, CullStamp, MdVer;
            public bool Culled;
            public MeshData Md;
            public NTransform Frame;
            public Vector3 Center;
        }
        [System.Runtime.CompilerServices.InlineArray(8)]
        struct CullSlot8 { CullSlot first; }

        /// <summary>
        /// A renderer's culling kept per view slot. The slots sit inside the object, each one's fields together: the
        /// check that a renderer culled last frame is culled again (Gather's first test, ~1,650 a frame in a jackpot over
        /// four cameras) read five separate arrays before, five more cache lines a renderer a camera on the console
        /// (~2 MB a frame against Xenon's 1 MB L2; a miss is ~0.3 us). The same tests and values as before (rp18).
        /// </summary>
        sealed class CullSlots
        {
            public CullSlot8 S;
            public readonly Matrix4x4[] Mvp = new Matrix4x4[8];
            public CullSlots() { for (int i = 0; i < 8; i++) S[i].WorldVer = -1; }
            // the bounds' world sphere (SphereOut), kept while the world matrix and the mesh (or the root bone's frame) stay
            public int SphereWorldVer = -1, SphereMdVer;
            public object SphereOf;
            public float Sx, Sy, Sz, Sr;
            public void SphereFrom(in Matrix4x4 w, Bounds b)
            {
                var c = b.center; var e = b.extents;
                Sx = w.m00 * c.x + w.m01 * c.y + w.m02 * c.z + w.m03;
                Sy = w.m10 * c.x + w.m11 * c.y + w.m12 * c.z + w.m13;
                Sz = w.m20 * c.x + w.m21 * c.y + w.m22 * c.z + w.m23;
                // the box's half axes in the world; the sum of their lengths holds every corner (sheared ones too)
                float ax = w.m00 * e.x, ay = w.m10 * e.x, az = w.m20 * e.x;
                float bx = w.m01 * e.y, by = w.m11 * e.y, bz = w.m21 * e.y;
                float qx = w.m02 * e.z, qy = w.m12 * e.z, qz = w.m22 * e.z;
                Sr = MathF.Sqrt(ax * ax + ay * ay + az * az) + MathF.Sqrt(bx * bx + by * by + bz * bz) + MathF.Sqrt(qx * qx + qy * qy + qz * qz);
            }
        }
        static readonly bool sphereCull = Environment.GetEnvironmentVariable("U360_SPHERE_CULL") != "0";
        // each view slot's camera transform: a stamp that changes when its view-projection does
        static readonly Matrix4x4[] slotVp = new Matrix4x4[8];
        static readonly int[] vpStamp = { 1, 1, 1, 1, 1, 1, 1, 1 };
        /// <summary>Each view slot's cull reference (View.CullVP): changes when it is made again (culling kept per it).</summary>
        static readonly int[] cullStamp = { 1, 1, 1, 1, 1, 1, 1, 1 };
        // U360_ROLL_CULL=0: every view change culls again against the view itself (a PC A/B of the wider culling)
        static readonly bool rollCull = Environment.GetEnvironmentVariable("U360_ROLL_CULL") != "0";
        static readonly View[] slotOwner = new View[8];
        static readonly List<NMeshRenderer> sceneMeshes = new List<NMeshRenderer>();
        static int sceneMeshesCount = -1, sceneMeshesAssets = -1;
        static bool sceneMeshesDead;
        static int sceneMeshesBuilt, activeMeshesAt = -1, activeHierAt = -1, activeMeshesOf = -1, sceneMeshesCreated = -1;
        static readonly List<NMeshRenderer> activeMeshes = new List<NMeshRenderer>();

        static void Add(View v, Draw d)
        {
            // Unity sorts transparent renderers by their bounds' centres: by pivots, the ticket machine's wall shadow (a
            // transparent quad behind it) came in front of the machine from up close, a dark blob over it (rp06).
            Vector3 c = d.Centered ? d.Center : (Vector3)d.World.GetColumn(3);
            // an orthographic camera sorts along its view (Unity's TransparencySortMode.Default): the slot screen's camera,
            // whose scoring squares sorted by their straight distance came under the next columns' glows (one of three
            // shown, rp08)
            if (v.Camera != null && v.Camera.Ortho) { float z = v.ViewM.MultiplyPoint3x4(c).z; d.Distance = z * z; }
            else d.Distance = (c - v.Eye).sqrMagnitude;
            if (d.Queue >= 2500)
            {
                if (d.Renderer != null && Objects.Of(d.Renderer) is NRenderer nr) { d.SortLayer = SortingLayers.Index(nr.SortingLayerID); d.SortOrder = nr.SortingOrder; }
                else if (canvasLayer >= 0) { d.SortLayer = canvasLayer; d.SortOrder = canvasOrder; }
                else d.SortLayer = defaultLayer >= 0 ? defaultLayer : (defaultLayer = SortingLayers.Index(0));
                v.Transparent.Add(d);
            }
            else { d.Sequence = v.Opaque.Count; v.Opaque.Add(d); }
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
        // Unity's order for transparent renderers: sorting layer, order in layer, render queue, then farther first
        static readonly Comparison<Draw> transparentOrder = (a, b) => a.SortLayer != b.SortLayer ? a.SortLayer.CompareTo(b.SortLayer)
            : a.SortOrder != b.SortOrder ? a.SortOrder.CompareTo(b.SortOrder)
            : a.Queue != b.Queue ? a.Queue.CompareTo(b.Queue) : a.Distance != b.Distance ? b.Distance.CompareTo(a.Distance) : a.Sequence.CompareTo(b.Sequence);
        // Unity's order for opaque renderers: render queue, then roughly nearer first (Camera.opaqueSortMode Default on
        // desktop GPUs); gathered order among equals. By queue alone (an unstable sort) two surfaces the PS1 snap puts at
        // the same height came in any order: the desk polaroid 0.009 above the newspaper (a snap step is 1/64) went under
        // it as the view moved (rp15). Nearer first also lets the GPU's hierarchical depth skip hidden pixels.
        static readonly Comparison<Draw> opaqueOrder = (a, b) => a.Queue != b.Queue ? a.Queue.CompareTo(b.Queue)
            : a.Distance != b.Distance ? a.Distance.CompareTo(b.Distance) : a.Sequence.CompareTo(b.Sequence);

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

        /// <summary>The host builds the views every frame (the console): renderers' VisibleFrame is current, and animators
        /// cull by it (NAnimator's culling mode).</summary>
        public static bool EveryFrame;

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
            // the scene's mesh renderers (prefab assets' left out), listed again only when renderers come or go or an
            // object stops or starts being an asset: the scan over every renderer, assets too, was 5% of a slot frame
            var all = Typed.MeshRenderers;
            if (all.Count != sceneMeshesCount || NGameObject.AssetVersion != sceneMeshesAssets || sceneMeshesDead || NRenderer.Created != sceneMeshesCreated)
            {
                sceneMeshes.Clear();
                foreach (var r in all) if (!r.Destroyed && r.GameObject != null && !r.GameObject.IsAsset) sceneMeshes.Add(r);
                sceneMeshesCount = all.Count; sceneMeshesAssets = NGameObject.AssetVersion; sceneMeshesDead = false; sceneMeshesBuilt++;
                sceneMeshesCreated = NRenderer.Created;
            }
            // the ones whose objects are active, listed again only when an object's activation or the hierarchy changes
            // (each frame then asks only enabled and destroyed); the scan was 4% of a slot frame on host_native (rp09)
            if (activeMeshesAt != NGameObject.ActiveVersion || activeHierAt != NTransform.HierarchyVersion || activeMeshesOf != sceneMeshesBuilt)
            {
                activeMeshes.Clear();
                for (int i = 0; i < sceneMeshes.Count; i++)
                {
                    var r = sceneMeshes[i];
                    if (r.Destroyed) { sceneMeshesDead = true; continue; }
                    if (r.GameObject != null && !r.GameObject.IsAsset && r.GameObject.ActiveInHierarchy) activeMeshes.Add(r);
                }
                activeMeshesAt = NGameObject.ActiveVersion; activeHierAt = NTransform.HierarchyVersion; activeMeshesOf = sceneMeshesBuilt;
            }
            for (int i = 0; i < activeMeshes.Count; i++)
            {
                var r = activeMeshes[i];
                if (r.Destroyed) { sceneMeshesDead = true; continue; }
                if (r.Enabled) liveMeshes.Add(r);
            }
            var sk = activeSkinned.Of(skinned);
            for (int i = 0; i < sk.Count; i++) { var r = sk[i]; if (!r.Destroyed && r.Enabled) liveMeshes.Add(r); }
            var ln = activeLines.Of(lines);
            for (int i = 0; i < ln.Count; i++) { var r = ln[i]; if (!r.Destroyed && r.Enabled && r.Positions.Length >= 2) liveMeshes.Add(r); }
            // the playing particle systems' renderers (Particles.Live: few, not the room's every system)
            var pl = Particles.Live;
            for (int i = 0; i < pl.Count; i++)
            {
                var ps = pl[i];
                if (ps.Count > 0 && !ps.Destroyed && ps.GameObject != null && ps.GameObject.ActiveInHierarchy)
                {
                    var pr = ps.Renderer;
                    if (pr != null && !pr.Destroyed && pr.Enabled) liveMeshes.Add(pr);
                }
            }
            liveSprites.Clear();
            var sp = activeSprites.Of(Typed.SpriteRenderers);
            for (int i = 0; i < sp.Count; i++) { var r = sp[i]; if (!r.Destroyed && r.Enabled && r.Sprite != null) liveSprites.Add(r); }
            screenCanvases.Clear();
            liveCanvases.Clear();
            var cvs = Typed.Canvases;
            for (int i = 0; i < cvs.Count; i++)
            {
                var cv = cvs[i];
                if (cv.Destroyed || !cv.Enabled || cv.GameObject == null || cv.GameObject.IsAsset) continue;
                if (cv.Mode == RenderMode.ScreenSpaceCamera) { if (cv.WorldCamera != null && cv.GameObject.ActiveInHierarchy) screenCanvases.Add((cv, Objects.Of(cv.WorldCamera))); }
                else if (cv.Mode == RenderMode.WorldSpace && cv.GameObject.ActiveInHierarchy && IsRootCanvas(cv)) liveCanvases.Add(cv);
            }
            long tb0 = traceBuild ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
            bool byRenderer = gatherByRenderer && cams.Count <= 8;
            for (int ci = 0; ci < cams.Count; ci++)
            {
                var cam = cams[ci];
                long tc0 = traceBuild ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
                int culled0 = CulledDraws, passed = 0;
                View v;
                if (ci < viewPool.Count) v = viewPool[ci];
                else { v = new View(); viewPool.Add(v); }
                v.Camera = cam; v.ViewM = cam.WorldToCamera; v.Proj = cam.Projection; v.VP = v.Proj * v.ViewM; v.Pixel = cam.PixelRect; v.Target = cam.Target;
                v.Clear = cam.ClearFlags; v.Background = cam.Background; v.Eye = cam.GameObject.Transform.Position;
                v.SetPlanes();
                v.Opaque.Clear(); v.Transparent.Clear(); v.OverUi.Clear(); v.Lights.Clear();
                {
                    int slot = views.Count & 7;
                    // the culling kept per slot is this view's only while no other view used the slot since (past 8 cameras)
                    bool own = ReferenceEquals(slotOwner[slot], v);
                    slotOwner[slot] = v;
                    if (!SameMatrix(slotVp[slot], v.VP))
                    {
                        slotVp[slot] = v.VP; vpStamp[slot]++;
                        if (traceBuild) viewMoved = true;
                        if (!rollCull || !own || !v.CullHolds()) { v.CullReset(!rollCull || !own); cullStamp[slot]++; if (traceBuild) viewRecull = true; }
                    }
                    else if (!own || v.Unrolled()) { v.CullReset(true); cullStamp[slot]++; if (traceBuild) viewRecull = true; }
                }
                for (int li = 0; li < NLight.All.Count; li++)
                {
                    var l = NLight.All[li];
                    if (!l.Destroyed && l.Enabled && l.GameObject.ActiveInHierarchy && !l.GameObject.IsAsset && (l.CullingMask & cam.CullingMask) != 0) v.Lights.Add(l);
                }
                int mask = cam.CullingMask;
                v.Mask = mask;
                if (byRenderer) { views.Add(v); continue; }
                curSlot = views.Count & 7;
                // indexed loops: the translated List enumerators cost a call a step
                long tp0 = traceBuild ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
                for (int i = 0; i < liveMeshes.Count; i++) { var r = liveMeshes[i]; if ((mask & (1 << r.GameObject.Layer)) != 0) { Gather(v, r); passed++; } }
                long tp1 = traceBuild ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
                for (int i = 0; i < liveSprites.Count; i++) { var r = liveSprites[i]; if ((mask & (1 << r.GameObject.Layer)) != 0) GatherSprite(v, r); }
                long tp2 = traceBuild ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
                for (int i = 0; i < liveCanvases.Count; i++) { var cv = liveCanvases[i]; if ((mask & (1 << cv.GameObject.Layer)) != 0) GatherCanvas(v, cv); }
                long tp3 = traceBuild ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
                v.Transparent.Sort(transparentOrder);
                v.Opaque.Sort(opaqueOrder);
                SplitOverUi(v);
                if (traceBuild) { partTicks[0] = tp1 - tp0; partTicks[1] = tp2 - tp1; partTicks[2] = tp3 - tp2; partTicks[3] = System.Diagnostics.Stopwatch.GetTimestamp() - tp3; }
                views.Add(v);
                if (traceBuild) TraceView(cam, System.Diagnostics.Stopwatch.GetTimestamp() - tc0, passed, CulledDraws - culled0, v.Opaque.Count + v.Transparent.Count + v.OverUi.Count);
            }
            if (byRenderer) GatherByRenderer();
            if (traceBuild) TraceBuildEnd(tb0);
            if (EveryFrame) Animators.PoseNewlySeen();
            return views;
        }

        /// <summary>The view being gathered: its slot in the renderers' per-view caches (its index in views, past 8 shared).</summary>
        static int curSlot;
        /// <summary>
        /// U360_GATHER_BY_VIEW=1: the old order, each camera's pass over all the live renderers in turn. Otherwise each
        /// renderer is met once a frame for every camera (up to 8 of them): the slot room's ~1,000 renderers, their objects,
        /// transforms and cull caches, were read three times a frame (Game, Powerup Trigger Anim and Screen cameras), each
        /// pass missing the cache again on the console (views 12 ms of a 45 ms jackpot frame, rp20). Each view gets its
        /// renderers in the same order and each renderer meets the views in the same order as before: the same lists.
        /// The per-camera trace (U360_TRACE_BUILD) has only the total in this order.
        /// </summary>
        static readonly bool gatherByRenderer = Environment.GetEnvironmentVariable("U360_GATHER_BY_VIEW") != "1";

        static void GatherByRenderer()
        {
            int nv = views.Count;
            for (int i = 0; i < liveMeshes.Count; i++)
            {
                var r = liveMeshes[i];
                int bit = 1 << r.GameObject.Layer;
                for (int vi = 0; vi < nv; vi++) { var v = views[vi]; if ((v.Mask & bit) != 0) { curSlot = vi; Gather(v, r); } }
            }
            for (int i = 0; i < liveSprites.Count; i++)
            {
                var r = liveSprites[i];
                int bit = 1 << r.GameObject.Layer;
                for (int vi = 0; vi < nv; vi++) { var v = views[vi]; if ((v.Mask & bit) != 0) { curSlot = vi; GatherSprite(v, r); } }
            }
            for (int i = 0; i < liveCanvases.Count; i++)
            {
                var cv = liveCanvases[i];
                int bit = 1 << cv.GameObject.Layer;
                for (int vi = 0; vi < nv; vi++) { var v = views[vi]; if ((v.Mask & bit) != 0) { curSlot = vi; GatherCanvas(v, cv); } }
            }
            for (int vi = 0; vi < nv; vi++)
            {
                var v = views[vi];
                v.Transparent.Sort(transparentOrder);
                v.Opaque.Sort(opaqueOrder);
                SplitOverUi(v);
            }
        }

        // U360_TRACE_BUILD=1: Build's cost by camera every 300 frames (renderers met, past the layer mask, culled, draws
        // made), with the live lists' sizes and the set-up before the cameras
        static readonly bool traceBuild = Environment.GetEnvironmentVariable("U360_TRACE_BUILD") == "1";
        sealed class ViewTrace { public long Ticks; public long Passed, Culled, Draws; public int Frames, Moved, Reculled; public readonly long[] PartMoved = new long[4], PartStill = new long[4], PathMoved = new long[7], PathStill = new long[7]; }
        static bool viewMoved, viewRecull;
        static readonly long[] partTicks = new long[4];
        // Gather's paths: past the fast cull, sphere culled, box tested, skinned tested, drawn, particles, sphere made again
        static readonly long[] pathCount = new long[7];
        static readonly Dictionary<string, ViewTrace> viewTraces = new Dictionary<string, ViewTrace>();
        static long traceSetup, traceAll; static int traceFrames;
        static void TraceView(NCamera cam, long ticks, int passed, int culled, int draws)
        {
            string key = cam.GameObject.Name;
            if (!viewTraces.TryGetValue(key, out var vt)) viewTraces[key] = vt = new ViewTrace();
            vt.Ticks += ticks; vt.Passed += passed; vt.Culled += culled; vt.Draws += draws; vt.Frames++;
            if (viewMoved) vt.Moved++;
            if (viewRecull) vt.Reculled++;
            viewRecull = false;
            var parts = viewMoved ? vt.PartMoved : vt.PartStill;
            for (int i = 0; i < 4; i++) parts[i] += partTicks[i];
            var pc = viewMoved ? vt.PathMoved : vt.PathStill;
            for (int i = 0; i < pathCount.Length; i++) { pc[i] += pathCount[i]; pathCount[i] = 0; }
            viewMoved = false;
        }
        static string Paths(long[] t, int frames) => frames <= 0 ? "-" : string.Join("/", System.Linq.Enumerable.Select(t, x => (x / (double)frames).ToString("0")));
        static string Parts(long[] t, int frames)
        {
            if (frames <= 0) return "-";
            double k = 1000.0 / System.Diagnostics.Stopwatch.Frequency / frames;
            return $"{t[0] * k:0.00}/{t[1] * k:0.00}/{t[2] * k:0.00}/{t[3] * k:0.00}";
        }
        static readonly long[] outlineMiss = new long[6];
        static readonly Dictionary<string, int> outlineNames = new Dictionary<string, int>();
        static void TraceBuildEnd(long tb0)
        {
            if (traceFrames == 299)
            {
                Log.Line($"OUTLINE last 300 frames: made again for mesh {outlineMiss[0]}, transform {outlineMiss[1]}, view {outlineMiss[2]}, posed mesh {outlineMiss[3]}, width {outlineMiss[4]}; kept {outlineMiss[5]}; " + string.Join(", ", System.Linq.Enumerable.Select(outlineNames, kv => kv.Key + " " + kv.Value)));
                Array.Clear(outlineMiss); outlineNames.Clear();
            }
            traceAll += System.Diagnostics.Stopwatch.GetTimestamp() - tb0;
            if (++traceFrames < 300) return;
            double k = 1000.0 / System.Diagnostics.Stopwatch.Frequency / traceFrames;
            var sb = new System.Text.StringBuilder($"BUILD3D last {traceFrames} frames: cameras {traceAll * k:0.00} ms/frame; live meshes {liveMeshes.Count}, sprites {liveSprites.Count}, canvases {liveCanvases.Count}, scene meshes {sceneMeshes.Count} (all {Typed.MeshRenderers.Count}), skinned {skinned.Count};");
            foreach (var kv in viewTraces)
            {
                var vt = kv.Value; double f = Math.Max(1, vt.Frames);
                sb.Append($" [{kv.Key} x{vt.Frames}: {vt.Ticks * 1000.0 / System.Diagnostics.Stopwatch.Frequency / traceFrames:0.00} ms, past mask {vt.Passed / f:0}, culled {vt.Culled / f:0}, draws {vt.Draws / f:0}, moved {vt.Moved}, culled again {vt.Reculled}; meshes/sprites/canvases/sort ms a frame moved {Parts(vt.PartMoved, vt.Moved)} still {Parts(vt.PartStill, vt.Frames - vt.Moved)}; paths moved {Paths(vt.PathMoved, vt.Moved)} still {Paths(vt.PathStill, vt.Frames - vt.Moved)}]");
            }
            Log.Line(sb.ToString());
            viewTraces.Clear(); traceAll = 0; traceFrames = 0;
        }

        /// <summary>
        /// This frame's mesh draws of these renderers given their transforms' world matrices now: an animator whose writes
        /// were skipped off screen (Animators.PoseNewlySeen) wrote its pose after its renderers were gathered.
        /// </summary>
        public static void RefreshWorlds(HashSet<NRenderer> renderers)
        {
            foreach (var v in views)
            {
                Refresh(v, v.Opaque); Refresh(v, v.Transparent); Refresh(v, v.OverUi);
            }
            void Refresh(View v, List<Draw> list)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    var d = list[i];
                    if (d.Kind != 0 || d.Renderer == null || !(Objects.Of(d.Renderer) is NRenderer nr) || !renderers.Contains(nr)) continue;
                    var w = nr.GameObject.Transform.LocalToWorld;
                    d.World = w;
                    if (d.HasMvp) MathX.Mul(in v.VP, in w, out d.Mvp);
                    if (d.Centered && d.Mesh != null) d.Center = w.MultiplyPoint3x4(d.Mesh.Bounds.center);
                }
            }
        }

        /// <summary>A PC check (U360_TRACE_BUILD): this frame's mesh draws whose world matrix isn't their transform's now.</summary>
        public static int StaleWorlds()
        {
            int n = 0;
            foreach (var v in views)
                foreach (var list in new[] { v.Opaque, v.Transparent, v.OverUi })
                    foreach (var d in list)
                        if (d.Kind == 0 && d.Renderer != null && Objects.Of(d.Renderer) is NRenderer nr && !(nr is NParticleSystemRenderer)
                            && !SameMatrix(d.World, nr.GameObject.Transform.LocalToWorld))
                        {
                            if (n < 3) Log.Line($"STALE f{Clock.FrameCount} {nr.GameObject.Name}");
                            n++;
                        }
            return n;
        }

        static readonly List<NCanvas> camCanvases = new List<NCanvas>();
        // this frame's live ScreenSpaceCamera canvases and their cameras (listed once a Build, not per view)
        static readonly List<(NCanvas, NObject)> screenCanvases = new List<(NCanvas, NObject)>();

        /// <summary>View.OverUi: the opaque draws under the camera's own screen-space canvases, moved there in their order;
        /// OverUiDepth the nearest of their bounds' centres along the camera.</summary>
        static void SplitOverUi(View v)
        {
            if (v.Opaque.Count == 0 || screenCanvases.Count == 0) return;
            camCanvases.Clear();
            foreach (var (cv, cam) in screenCanvases) if (ReferenceEquals(cam, v.Camera)) camCanvases.Add(cv);
            if (camCanvases.Count == 0) return;
            int w = 0;
            v.OverUiDepth = float.MaxValue;
            for (int i = 0; i < v.Opaque.Count; i++)
            {
                var d = v.Opaque[i];
                if (OverCanvas(v, d, out float depth)) { v.OverUi.Add(d); v.OverUiDepth = Math.Min(v.OverUiDepth, depth); }
                else v.Opaque[w++] = d;
            }
            v.Opaque.RemoveRange(w, v.Opaque.Count - w);
        }

        static bool OverCanvas(View v, Draw d, out float depth)
        {
            depth = 0f;
            if (d.Renderer == null || d.Kind == 1 || d.Kind == 2 || d.Pass != 0) return false;
            var go = (Objects.Of(d.Renderer) as NComponent)?.GameObject;
            if (go == null) return false;
            var center = d.Centered ? d.Center : (Vector3)d.World.GetColumn(3);
            depth = -v.ViewM.MultiplyPoint3x4(center).z;   // camera space looks down -z
            // its parents that hold a canvas, kept per renderer while no parent and no object's components change (every
            // opaque draw walked its parents once per canvas of its camera, every frame)
            var nr = Objects.Of(d.Renderer) as NRenderer;
            if (nr == null) return false;
            if (nr.CanvasParentsHier != NTransform.HierarchyVersion || nr.CanvasParentsComps != NGameObject.AnyComponentsVersion || nr.CanvasParents == null)
            {
                canvasParentsScratch.Clear();
                for (var t = go.Transform.Parent; t != null; t = t.Parent)
                {
                    var comps = t.GameObject.Components;
                    for (int i = 0; i < comps.Count; i++) if (comps[i] is NCanvas) { canvasParentsScratch.Add(t); break; }
                }
                nr.CanvasParents = canvasParentsScratch.Count == 0 ? Array.Empty<NTransform>() : canvasParentsScratch.ToArray();
                nr.CanvasParentsHier = NTransform.HierarchyVersion; nr.CanvasParentsComps = NGameObject.AnyComponentsVersion;
            }
            var cps = nr.CanvasParents;
            if (cps.Length == 0) return false;
            for (int c = 0; c < camCanvases.Count; c++)
            {
                var ct = camCanvases[c].GameObject.Transform;
                for (int i = 0; i < cps.Length; i++) if (ReferenceEquals(cps[i], ct)) return true;
            }
            return false;
        }
        static readonly List<NTransform> canvasParentsScratch = new List<NTransform>();

        public static readonly List<NSkinnedMeshRenderer> skinned = new List<NSkinnedMeshRenderer>();
        public static readonly List<NLineRenderer> lines = new List<NLineRenderer>();

        /// <summary>U360_DEBUG_HIDE=name[,name]: renderers of those GameObject names are left out (a PC check of what darkens what).</summary>
        static readonly string[] debugHide = Environment.GetEnvironmentVariable("U360_DEBUG_HIDE")?.Split(',');

        // U360_GATHER_FAST=0: no early return for a renderer culled again (a PC A/B of it)
        static readonly bool gatherFast = Environment.GetEnvironmentVariable("U360_GATHER_FAST") != "0";
        static void Gather(View v, NRenderer r)
        {
            // Culled for this view last frame with nothing about it changed (its world version, the view's stamp, its mesh):
            // culled again, before the type tests and the world matrix's copy below (each float a stall on the console).
            // Most of the room's renderers are off each camera's view: 1,600 gathered a frame in slot play (rp14).
            if (gatherFast && r.CullCache is CullSlots fc && debugHide == null)
            {
                int fs = curSlot;
                ref var f = ref fc.S[fs];
                if (f.Culled && f.CullStamp == cullStamp[fs])
                {
                    var go0 = r.GameObject;
                    if (f.MdVer == -2)
                    {
                        // a skinned mesh, culled by its root bone's frame (as below)
                        if (r is NSkinnedMeshRenderer sk0)
                        {
                            var ft0 = Objects.Of(sk0.RootBone) is NTransform rb0 ? rb0 : go0.Transform;   // (Objects.Of: null for a null or destroyed one, as Unity's != null)
                            if (ReferenceEquals(f.Frame, ft0) && f.WorldVer == ft0.WorldVersion && sk0.LocalBounds.extents != Vector3.zero
                                && f.Md == null) { CulledDraws++; return; }
                        }
                    }
                    else if (f.Md is MeshData md0 && r.FilterAt == go0.ComponentsVersion && r.FilterCache is NMeshFilter mf0 && !mf0.Destroyed
                             && ReferenceEquals(mf0.Data, md0) && f.MdVer == md0.Version && f.WorldVer == go0.Transform.WorldVersion
                             && !(r is NSkinnedMeshRenderer))
                    { CulledDraws++; return; }
                }
            }
            if (traceBuild) pathCount[0]++;
            if (debugHide != null && Array.IndexOf(debugHide, r.GameObject.Name) >= 0) return;
            if (r is NLineRenderer line) { GatherLine(v, line); return; }
            if (r is NParticleSystemRenderer pr) { if (traceBuild) pathCount[5]++; GatherParticles(v, pr); return; }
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
                var go = r.GameObject;
                NMeshFilter mf = r.FilterCache;
                if (r.FilterAt != go.ComponentsVersion || (mf != null && mf.Destroyed))
                {
                    mf = null;
                    foreach (var c in go.Components) if (c is NMeshFilter f) { mf = f; break; }
                    r.FilterCache = mf; r.FilterAt = go.ComponentsVersion;
                }
                if (mf == null) return;
                md = mf.Data;
            }
            if (md == null || md.Vertices.Length == 0) return;
            var tr0 = r.GameObject.Transform;
            if (kind == 0 && sphereCull && md.Bounds.extents != Vector3.zero)
            {
                // a moving camera (free look) culls every renderer anew: its bounds' world sphere against the view's planes
                // first, kept while the world matrix and the mesh stay; only a sphere touching the view goes on to the world
                // matrix's copy, the MVP and the box's corners (the views were 10.7 ms of a late run's room frame, rp15)
                int sslot = curSlot;
                var sc = r.CullCache as CullSlots;
                if (sc == null) r.CullCache = sc = new CullSlots();
                if (sc.SphereWorldVer != tr0.WorldVersion || !ReferenceEquals(sc.SphereOf, md) || sc.SphereMdVer != md.Version)
                {
                    if (traceBuild) pathCount[6]++;
                    sc.SphereFrom(in tr0.WorldRef, md.Bounds);
                    sc.SphereWorldVer = tr0.WorldVersion; sc.SphereOf = md; sc.SphereMdVer = md.Version;
                }
                if (v.SphereOut(sc.Sx, sc.Sy, sc.Sz, sc.Sr))
                {
                    if (traceBuild) pathCount[1]++;
                    ref var ss = ref sc.S[sslot];
                    ss.Culled = true;
                    ss.WorldVer = tr0.WorldVersion; ss.CullStamp = cullStamp[sslot]; ss.VpStamp = -1; ss.Md = md; ss.MdVer = md.Version;
                    CulledDraws++;
                    return;
                }
            }
            var world = tr0.LocalToWorld;
            if (kind == 0)
            {
                // the culling kept while the world matrix, the mesh and the camera stay: the room's static meshes against
                // a still camera (slot play) were culled again every frame (5% of a slot frame on host_native, rp09)
                int slot = curSlot;
                var cs = r.CullCache as CullSlots;
                if (cs == null) r.CullCache = cs = new CullSlots();
                ref var s = ref cs.S[slot];
                if (s.WorldVer != tr0.WorldVersion || s.CullStamp != cullStamp[slot] || !ReferenceEquals(s.Md, md) || s.MdVer != md.Version)
                {
                    if (traceBuild) pathCount[2]++;
                    s.Culled = Culled(v.CullVP, world, md.Bounds);
                    s.WorldVer = tr0.WorldVersion; s.CullStamp = cullStamp[slot]; s.VpStamp = -1; s.Md = md; s.MdVer = md.Version;
                }
                if (s.Culled) { CulledDraws++; return; }
                // the MVP kept while the world matrix (above) and the view itself stay
                if (s.VpStamp != vpStamp[slot]) { MathX.Mul(in v.VP, in world, out cs.Mvp[slot]); s.VpStamp = vpStamp[slot]; }
                mvpNow = cs.Mvp[slot]; hasMvpNow = true;
            }
            else hasMvpNow = false;
            // Skinned meshes by their m_AABB in the root bone's space: the slot's 150 pooled reel symbols and the charms'
            // trigger animations were posed and drawn by every camera every frame (750-1,025 draws a frame in slot play).
            bool centered = false;
            Vector3 center = default;
            if (kind == 0 && md.Bounds.extents != Vector3.zero) { centered = true; center = world.MultiplyPoint3x4(md.Bounds.center); }
            if (kind == 3 && r is NSkinnedMeshRenderer skr && skr.LocalBounds.extents != Vector3.zero)
            {
                var ft = Objects.Of(skr.RootBone) is NTransform rb ? rb : tr0;
                // kept per view slot while the frame's world matrix and the camera stay (the reels' symbols at rest)
                int slot = curSlot;
                var cs = r.CullCache as CullSlots;
                if (cs == null) r.CullCache = cs = new CullSlots();
                ref var s = ref cs.S[slot];
                if (s.WorldVer != ft.WorldVersion || s.CullStamp != cullStamp[slot] || s.Md != null || s.MdVer != -2 || !ReferenceEquals(s.Frame, ft))
                {
                    if (traceBuild) pathCount[3]++;
                    ref readonly var frame = ref ft.WorldRef;
                    if (sphereCull && (cs.SphereWorldVer != ft.WorldVersion || !ReferenceEquals(cs.SphereOf, ft)))
                    {
                        cs.SphereFrom(in frame, skr.LocalBounds);
                        cs.SphereWorldVer = ft.WorldVersion; cs.SphereOf = ft; cs.SphereMdVer = -2;
                    }
                    s.Culled = (sphereCull && v.SphereOut(cs.Sx, cs.Sy, cs.Sz, cs.Sr)) || Culled(v.CullVP, frame, skr.LocalBounds);
                    s.Center = frame.MultiplyPoint3x4(skr.LocalBounds.center);
                    s.WorldVer = ft.WorldVersion; s.CullStamp = cullStamp[slot]; s.Md = null; s.MdVer = -2; s.Frame = ft;
                }
                if (s.Culled) { CulledDraws++; return; }
                centered = true; center = s.Center;
            }
            if (traceBuild) pathCount[4]++;
            r.VisibleFrame = Clock.FrameCount;
            // Unity draws a renderer's materials beyond its submeshes on its last submesh (Quick Outline adds its mask and fill
            // materials so, after a submesh of every triangle), and no submesh beyond its materials (charms carry spare
            // submeshes: Grandma's Purse's third, a coin-textured shell, drawn with its last material fought the purse for
            // depth and turned it yellow as the camera moved, rp09).
            int subs = md.SubMeshes.Count, draws = r.Materials.Length;
            for (int s = 0; s < draws; s++)
            {
                int sub = Math.Min(s, subs - 1);
                if (sub < 0 || md.Topologies[sub] != MeshTopology.Triangles || md.SubMeshes[sub].Length == 0) continue;
                var mat = s < r.Materials.Length ? r.Materials[s] : r.Materials.Length > 0 ? r.Materials[r.Materials.Length - 1] : null;
                if (mat == null) continue;
                var ms = r.StateOf(s, mat);
                int special = Special(ms);
                if (special == SpecialStencilOnly)
                {
                    // Quick Outline's mask: the object's own triangles marking the stencil the fill keeps off
                    var dm = NewDraw();
                    dm.Mesh = md; dm.SubMesh = sub; dm.World = world; dm.Material = mat; dm.Mat = ms; dm.Kind = kind; dm.Renderer = (Renderer)r.Managed; dm.Skin = skin;
                    dm.Queue = Math.Max(QueueOf(ms, mat), 3100); dm.Name = r.Name; dm.Pass = 1;   // Quick Outline's Transparent+100
                    dm.Centered = centered; dm.Center = center;
                    Add(v, dm);
                    continue;
                }
                if (special == SpecialOutlineFill)
                {
                    // posed on the host, md is the bind pose: the hull is made from the managed pose (a hovered object's only)
                    var hullMesh = skin != null ? skin.Posed() : md;
                    if (hullMesh != null && sub < hullMesh.SubMeshes.Count) AddOutline(v, r, hullMesh, md, sub, world, mat, ms);
                    continue;
                }
                var d = NewDraw();
                d.Mesh = md; d.SubMesh = sub; d.World = world; d.Material = mat; d.Mat = ms; d.Kind = kind; d.Renderer = (Renderer)r.Managed; d.Skin = skin;
                if (hasMvpNow) { d.Mvp = mvpNow; d.HasMvp = true; }
                d.Texture = ms != null && ms.Textures.TryGetValue(mainTexId, out var tx) ? tx : null;
                d.Color = ms != null && ms.Vectors.TryGetValue(colorId, out var col) ? (Color)col : Color.white;
                d.Queue = QueueOf(ms, mat); d.Name = r.Name;
                d.Centered = centered; d.Center = center;
                Add(v, d);
            }
        }

        // Shaders drawn otherwise than as a textured, lit surface: Quick Outline's (the asset CloverPit's hover outline uses).
        const int SpecialNone = 0, SpecialStencilOnly = 1, SpecialOutlineFill = 2;
        static readonly Dictionary<Shader, int> specialShaders = new Dictionary<Shader, int>();
        static int Special(MaterialState ms)
        {
            var sh = ms?.Shader;
            if (sh == null) return SpecialNone;
            if (specialShaders.TryGetValue(sh, out int k)) return k;
            string n = Objects.Of(sh)?.Name ?? "";
            // "Custom/Outline Mask" only marks the stencil (ColorMask 0): drawn as a surface it whitened the hovered object
            // (rp06's computer). "Custom/Outline Fill" draws the outline.
            k = n == "Custom/Outline Mask" ? SpecialStencilOnly : n == "Custom/Outline Fill" ? SpecialOutlineFill : SpecialNone;
            specialShaders[sh] = k;
            return k;
        }

        static readonly int outlineColorId = ShaderProps.Id("_OutlineColor"), outlineWidthId = ShaderProps.Id("_OutlineWidth"), zTestId = ShaderProps.Id("_ZTest");
        sealed class Hull
        {
            public Vector3[] Verts = Array.Empty<Vector3>(); public Color32[] Colors = Array.Empty<Color32>(); public Vector2[] Uv = Array.Empty<Vector2>();
            // what the vertices were pushed out for: kept while these stay (the outlines' vertex loops were 4% of a slot
            // frame with many charms, rp13)
            public int WorldVer = -1, VpStamp = -1, MdVer = -1; public MeshData Md; public float Width = -1f; public Color32 Color;
            public Matrix4x4 World;
        }
        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<NRenderer, Hull[]> hulls = new System.Runtime.CompilerServices.ConditionalWeakTable<NRenderer, Hull[]>();

        /// <summary>
        /// Quick Outline's fill: the mesh pushed out along its smooth normals (UV3, from Outline.LoadSmoothNormals; else its
        /// normals) by _OutlineWidth thousandths of each vertex's view distance, in _OutlineColor, as its vertex shader does.
        /// Without a stencil pass it is drawn as an inverted hull (front faces culled, depth tested): the object's own faces
        /// hide its inside. Kind 4, world-space vertices.
        /// </summary>
        static void AddOutline(View v, NRenderer r, MeshData md, MeshData asset, int sub, Matrix4x4 world, Material mat, MaterialState ms)
        {
            float width = ms.Floats.TryGetValue(outlineWidthId, out var w) ? w : 2f;
            if (width <= 0f) return;
            var color = ms.Vectors.TryGetValue(outlineColorId, out var c) ? (Color)c : Color.white;
            var src = md.Vertices;
            int n = src.Length;
            var smooth = asset.Uv[3] ?? md.Uv[3];
            var nrm = md.Normals;
            if (n == 0 || (nrm == null && (smooth == null || smooth.Length < n))) return;
            var list = hulls.GetValue(r, _ => new Hull[8]);
            int vi = curSlot;
            var h = list[vi] ??= new Hull();
            Color32 c32 = color;
            int worldVer = r.GameObject.Transform.WorldVersion;
            // a new world version with the same matrix (something above it invalidated, nothing moved): the slot's spin
            // control, outlined through slot play, was made again every frame
            if (h.WorldVer != worldVer && h.Verts.Length == n && SameMatrix(h.World, world)) h.WorldVer = worldVer;
            if (traceBuild)
            {
                if (h.Verts.Length != n || !ReferenceEquals(h.Md, md)) outlineMiss[0]++;
                else if (h.WorldVer != worldVer) outlineMiss[1]++;
                else if (h.VpStamp != vpStamp[vi]) outlineMiss[2]++;
                else if (h.MdVer != md.Version) outlineMiss[3]++;
                else if (h.Width != width) outlineMiss[4]++;
                else outlineMiss[5]++;
                outlineNames[r.Name] = outlineNames.TryGetValue(r.Name, out int on) ? on + 1 : 1;
            }
            if (h.Verts.Length != n || h.WorldVer != worldVer || h.VpStamp != vpStamp[vi] || !ReferenceEquals(h.Md, md) || h.MdVer != md.Version || h.Width != width)
            {
                if (h.Verts.Length != n) { h.Verts = new Vector3[n]; h.Colors = new Color32[n]; h.Uv = new Vector2[n]; }
                var mv = v.ViewM * world;
                var back = v.ViewM.inverse;
                float k = width / 1000f;
                for (int i = 0; i < n; i++)
                {
                    var p = mv.MultiplyPoint3x4(src[i]);
                    Vector3 on = smooth != null && smooth.Length == n && (smooth[i].x != 0f || smooth[i].y != 0f || smooth[i].z != 0f)
                        ? new Vector3(smooth[i].x, smooth[i].y, smooth[i].z) : nrm != null && i < nrm.Length ? nrm[i] : Vector3.zero;
                    var vn = mv.MultiplyVector(on);
                    float len = vn.magnitude;
                    if (len > 1e-8f) p += vn * (-p.z * k / len);
                    h.Verts[i] = back.MultiplyPoint3x4(p);
                }
                h.WorldVer = worldVer; h.VpStamp = vpStamp[vi]; h.Md = md; h.MdVer = md.Version; h.Width = width; h.World = world;
                h.Color = new Color32((byte)(c32.r ^ 1), c32.g, c32.b, c32.a);   // the colours below made again
            }
            if (!h.Color.Equals(c32))
            {
                for (int i = 0; i < n; i++) h.Colors[i] = c32;
                h.Color = c32;
            }
            var d = NewDraw();
            d.Kind = 4; d.World = Matrix4x4.identity; d.Material = mat; d.Mat = ms; d.Texture = null; d.Color = Color.white;
            // ZTest Always (Quick Outline's OutlineAll: CloverPit's): the fill on top outside the mask; else the old hull
            d.Pass = ms.Floats.TryGetValue(zTestId, out var zt) && zt >= 7.5f ? 2 : 0;
            d.Vertices = h.Verts; d.Colors = h.Colors; d.Uv = h.Uv; d.Triangles = md.SubMeshes[sub];
            d.Queue = d.Pass == 2 ? Math.Max(QueueOf(ms, mat), 3110) : QueueOf(ms, mat); d.Renderer = (Renderer)r.Managed; d.Name = r.Name;   // its Transparent+110
            d.Centered = true; d.Center = world.MultiplyPoint3x4(md.Bounds.center);
            Add(v, d);
        }

        // A line's strip for one view slot: built in the lists, handed to the draw in arrays of the exact counts (the
        // console host draws own vertices by their arrays' lengths), reallocated only when the counts change.
        sealed class Strip
        {
            public readonly List<Vector3> V = new List<Vector3>();
            public readonly List<Vector2> U = new List<Vector2>();
            public readonly List<Color32> C = new List<Color32>();
            public readonly List<int> T = new List<int>();
            public Vector3[] Va = Array.Empty<Vector3>(); public Vector2[] Ua = Array.Empty<Vector2>(); public Color32[] Ca = Array.Empty<Color32>(); public int[] Ta = Array.Empty<int>();
            public Vector3[] W = Array.Empty<Vector3>(); public float[] Along = Array.Empty<float>();
            // what the strip was made for: the transform's world matrix and the view (Scene3D.vpStamp); its culling and box
            public int WorldVer = -1, VpStamp = -1; public NTransform Tr; public bool Culled, Made; public Bounds Box;
        }
        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<NLineRenderer, Strip[]> strips = new System.Runtime.CompilerServices.ConditionalWeakTable<NLineRenderer, Strip[]>();
        static readonly Dictionary<Shader, bool> vertexColored = new Dictionary<Shader, bool>();

        /// <summary>
        /// A LineRenderer, as Unity builds its mesh: a quad per segment (a loop's closing one too), a fan of corner
        /// vertices on each joint's outer side (one triangle, a bevel, with none), round caps of its cap vertices, the
        /// width and colour taken along its length. Its quads face the camera (Alignment View) or lie across the
        /// transform's Z axis (TransformZ). Kind 5, world-space vertices, each material drawn.
        /// </summary>
        static readonly bool traceLines = Environment.GetEnvironmentVariable("U360_TRACE_LINES") == "1";

        static void GatherLine(View v, NLineRenderer r)
        {
            int n = r.Positions.Length;
            var tr = r.GameObject.Transform;
            var list = strips.GetValue(r, _ => new Strip[8]);
            int slot = curSlot;
            var s = list[slot] ??= new Strip();
            // The strip kept while the line's transform and the view stay (no LineRenderer setter is ever called: its
            // points are serialized; the slot frame and its column dividers were made again every frame, 2% of a slot
            // frame in host_native_lhs, rp10)
            if (s.Made && ReferenceEquals(s.Tr, tr) && s.WorldVer == tr.WorldVersion && s.VpStamp == vpStamp[slot] && s.W.Length == n)
            {
                if (s.Culled) { CulledDraws++; return; }
                if (s.Ta.Length == 0) return;
                r.VisibleFrame = Clock.FrameCount;
                LineDraws(v, r, s, s.Box);
                return;
            }
            s.Tr = tr; s.WorldVer = tr.WorldVersion; s.VpStamp = vpStamp[slot];
            if (s.W.Length != n) { s.W = new Vector3[n]; s.Along = new float[n + 1]; }
            var l2w = tr.LocalToWorld;
            Vector3 lo = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue), hi = -lo;
            for (int i = 0; i < n; i++)
            {
                var p = r.WorldSpace ? r.Positions[i] : l2w.MultiplyPoint3x4(r.Positions[i]);
                s.W[i] = p; lo = Vector3.Min(lo, p); hi = Vector3.Max(hi, p);
            }
            int segs = r.Loop ? n : n - 1;
            float total = 0f;
            s.Along[0] = 0f;
            for (int i = 0; i < segs; i++) { total += (s.W[(i + 1) % n] - s.W[i]).magnitude; s.Along[i + 1] = total; }
            float maxW = 0f;
            for (int i = 0; i < r.WidthValues.Length; i++) maxW = Math.Max(maxW, Math.Abs(r.WidthValues[i]));
            maxW = (r.WidthValues.Length == 0 ? 1f : maxW) * Math.Abs(r.WidthMultiplier);
            var bounds = new Bounds((lo + hi) * 0.5f, hi - lo + Vector3.one * maxW);
            bool culled = Culled(v.VP, Matrix4x4.identity, bounds);
            s.Culled = culled; s.Box = bounds; s.Made = true;
            if (traceLines && Clock.FrameCount % 30 == 0)
                Log.Line($"LINEDRAW f{Clock.FrameCount} {r.GameObject.Name} cam {v.Camera.Name} slot {curSlot} strip {System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(s)} at {s.W[0]} culled {culled}");
            if (culled) { CulledDraws++; return; }
            r.VisibleFrame = Clock.FrameCount;
            Vector3 forward = tr.Rotation * Vector3.forward;
            Vector3 Axis(Vector3 at) => r.Alignment == 1 ? forward : (v.Eye - at).normalized;
            Vector3 Side(Vector3 dir, Vector3 at) { var c = Vector3.Cross(dir, Axis(at)); float m = c.magnitude; return m > 1e-8f ? c / m : Vector3.zero; }
            float T(int i) => total > 1e-8f ? s.Along[i] / total : 0f;
            var mat0 = r.Materials.Length > 0 ? r.Materials[0] : null;
            bool vcol = true;
            var ms0 = mat0 != null ? r.StateOf(0, mat0) : null;
            if (ms0?.Shader != null && !vertexColored.TryGetValue(ms0.Shader, out vcol))
            {
                // Unlit/Color and other surface shaders leave vertex colours out; sprite, particle and UI shaders use them
                string sn = Objects.Of(ms0.Shader)?.Name ?? "";
                vcol = sn.StartsWith("Sprites/", StringComparison.Ordinal) || sn.Contains("Particles") || sn.StartsWith("UI/", StringComparison.Ordinal)
                    || sn.StartsWith("Legacy Shaders/Particles", StringComparison.Ordinal);
                vertexColored[ms0.Shader] = vcol;
            }
            Color32 ColorAt(float t) => vcol ? (Color32)r.ColorAt(t) : new Color32(255, 255, 255, 255);
            s.V.Clear(); s.U.Clear(); s.C.Clear(); s.T.Clear();
            int Vert(Vector3 p, float t, float vv) { s.V.Add(p); s.U.Add(new Vector2(t, vv)); s.C.Add(ColorAt(t)); return s.V.Count - 1; }
            // an arc of unit vectors a -> b (both across the axis) around centre c, radius h, in steps triangles
            void Fan(Vector3 c, Vector3 a, Vector3 b, float h, int steps, float t)
            {
                float cos = Math.Clamp(Vector3.Dot(a, b), -1f, 1f), ang = (float)Math.Acos(cos), sin = (float)Math.Sin(ang);
                int ci = Vert(c, t, 0.5f), prev = Vert(c + a * h, t, 0f);
                for (int k = 1; k <= steps; k++)
                {
                    float f = k / (float)steps;
                    var dir = sin > 1e-5f ? (a * (float)Math.Sin((1f - f) * ang) + b * (float)Math.Sin(f * ang)) / sin : Vector3.Lerp(a, b, f).normalized;
                    int cur = Vert(c + dir * h, t, 0f);
                    s.T.Add(ci); s.T.Add(prev); s.T.Add(cur);
                    prev = cur;
                }
            }
            for (int i = 0; i < segs; i++)
            {
                Vector3 a = s.W[i], b = s.W[(i + 1) % n];
                var dir = b - a;
                if (dir.sqrMagnitude < 1e-12f) continue;
                dir.Normalize();
                float ta = T(i), tb = T(i + 1);
                Vector3 sa = Side(dir, a) * (r.WidthAt(ta) * 0.5f), sb = Side(dir, b) * (r.WidthAt(tb) * 0.5f);
                int v0 = Vert(a - sa, ta, 0f), v1 = Vert(a + sa, ta, 1f), v2 = Vert(b - sb, tb, 0f), v3 = Vert(b + sb, tb, 1f);
                s.T.Add(v0); s.T.Add(v1); s.T.Add(v2);
                s.T.Add(v2); s.T.Add(v1); s.T.Add(v3);
            }
            // joints: the outer side's gap between a segment and the next
            for (int i = r.Loop ? 0 : 1; i < (r.Loop ? n : n - 1); i++)
            {
                Vector3 p = s.W[i], dp = p - s.W[(i - 1 + n) % n], dn = s.W[(i + 1) % n] - p;
                if (dp.sqrMagnitude < 1e-12f || dn.sqrMagnitude < 1e-12f) continue;
                dp.Normalize(); dn.Normalize();
                if (Vector3.Dot(dp, dn) > 0.9999f) continue;   // straight on
                Vector3 sp = Side(dp, p), sn = Side(dn, p);
                if (Vector3.Dot(sp, dn) > 0f) sp = -sp;   // the previous segment's outer side points away from the next
                if (Vector3.Dot(sn, dp) < 0f) sn = -sn;   // the next segment's outer side points back along the previous
                float t = T(i);
                Fan(p, sp, sn, r.WidthAt(t) * 0.5f, r.CornerVertices + 1, t);
            }
            if (!r.Loop && r.CapVertices > 0)
            {
                // round caps: half turns around each end, out past it
                for (int e = 0; e < 2; e++)
                {
                    Vector3 p = e == 0 ? s.W[0] : s.W[n - 1], dir = e == 0 ? s.W[0] - s.W[1] : s.W[n - 1] - s.W[n - 2];
                    if (dir.sqrMagnitude < 1e-12f) continue;
                    dir.Normalize();
                    var side = Side(dir, p);
                    float t = e == 0 ? 0f : 1f, h = r.WidthAt(t) * 0.5f;
                    int half = Math.Max(1, (r.CapVertices + 1) / 2);
                    Fan(p, side, dir, h, half, t);
                    Fan(p, dir, -side, h, half, t);
                }
            }
            if (s.T.Count == 0) { s.Ta = Array.Empty<int>(); return; }
            if (s.Va.Length != s.V.Count) { s.Va = new Vector3[s.V.Count]; s.Ua = new Vector2[s.V.Count]; s.Ca = new Color32[s.V.Count]; }
            if (s.Ta.Length != s.T.Count) s.Ta = new int[s.T.Count];
            s.V.CopyTo(s.Va); s.U.CopyTo(s.Ua); s.C.CopyTo(s.Ca); s.T.CopyTo(s.Ta);
            LineDraws(v, r, s, bounds);
        }

        static void LineDraws(View v, NLineRenderer r, Strip s, Bounds bounds)
        {
            for (int m = 0; m < r.Materials.Length; m++)
            {
                var mat = r.Materials[m];
                if (mat == null) continue;
                var ms = r.StateOf(m, mat);
                var d = NewDraw();
                d.Kind = 5; d.World = Matrix4x4.identity; d.Material = mat; d.Mat = ms;
                d.Texture = ms != null && ms.Textures.TryGetValue(mainTexId, out var tx) ? tx : null;
                d.Color = ms != null && ms.Vectors.TryGetValue(colorId, out var col) ? (Color)col : Color.white;
                d.Vertices = s.Va; d.Uv = s.Ua; d.Colors = s.Ca; d.Triangles = s.Ta;
                d.Queue = QueueOf(ms, mat); d.Renderer = (Renderer)r.Managed; d.Name = r.Name;
                d.Centered = true; d.Center = bounds.center;
                Add(v, d);
            }
        }

        public static int CulledDraws;
        static int canvasSeq;
        static readonly string traceCanvas = Environment.GetEnvironmentVariable("U360_TRACE_CANVAS3D");

        static bool IsRootCanvas(NCanvas cv)
        {
            // kept while no parent and no object's components changed (each world canvas's parents walked every frame)
            if (cv.RootCheckHier == NTransform.HierarchyVersion && cv.RootCheckComps == NGameObject.AnyComponentsVersion) return cv.RootCheck;
            bool root = true;
            for (var t = cv.GameObject.Transform.Parent; t != null && root; t = t.Parent)
            {
                var comps = t.GameObject.Components;
                for (int i = 0; i < comps.Count; i++) if (comps[i] is NCanvas) { root = false; break; }
            }
            cv.RootCheckHier = NTransform.HierarchyVersion; cv.RootCheckComps = NGameObject.AnyComponentsVersion; cv.RootCheck = root;
            return root;
        }

        /// <summary>A world-space canvas: its canvas renderers' meshes in hierarchy order, at the canvas's distance.</summary>
        static void GatherCanvas(View v, NCanvas cv)
        {
            var root = cv.GameObject.Transform;
            float dist = (root.Position - v.Eye).sqrMagnitude;
            clipDepth = 0;
            canvasLayer = SortingLayers.Index(cv.SortingLayerID); canvasOrder = cv.SortingOrder;   // its meshes sort as the canvas
            WalkCanvas(v, root, root, dist);
            canvasLayer = -1;
        }

        static int canvasLayer = -1, canvasOrder;

        // A canvas mesh's uv0 as Vector2s, kept while its mesh data and version stay (they were copied every frame).
        sealed class CanvasUv { public MeshData Mesh; public int Version = -1; public Vector2[] Uv; }

        static Vector2[] UvOf(NCanvasRenderer cr, MeshData md)
        {
            var c = cr.UvCache as CanvasUv ?? (CanvasUv)(cr.UvCache = new CanvasUv());
            if (ReferenceEquals(c.Mesh, md) && c.Version == md.Version && c.Uv != null && c.Uv.Length == md.Vertices.Length) return c.Uv;
            var u4 = md.Uv[0];
            var uv = c.Uv != null && c.Uv.Length == md.Vertices.Length ? c.Uv : new Vector2[md.Vertices.Length];
            for (int i = 0; i < uv.Length; i++) uv[i] = u4 != null && i < u4.Length ? new Vector2(u4[i].x, u4[i].y) : default;
            c.Mesh = md; c.Version = md.Version; c.Uv = uv;
            return uv;
        }

        // UGUI masks in world canvases. The 3D path has no stencil: a Mask's graphic (its material replaces the
        // stencil) is left out when it writes no colour (showMaskGraphic off: the slot machine's white "SlotMask"),
        // and the graphics under it that test the stencil, or carry a RectMask2D clip rect, have their triangles
        // clipped on the CPU to the mask's rectangle (its mesh's bounds in its own plane).
        struct Clip3D { public Matrix4x4 ToLocal; public Rect R; }
        static readonly Clip3D[] clips = new Clip3D[8];
        static int clipDepth;
        static readonly int stencilOpId3 = ShaderProps.Id("_StencilOp"), stencilCompId3 = ShaderProps.Id("_StencilComp"), colorMaskId3 = ShaderProps.Id("_ColorMask");

        sealed class Clipped
        {
            public MeshData Source; public int SourceVersion = -1; public readonly MeshData Out = new MeshData();
            public Matrix4x4 Key0, Key1; public Rect R0, R1; public int Count = -1;
            public Vector2[] Uv = Array.Empty<Vector2>();
        }
        static readonly List<Vector3> cpPos = new List<Vector3>();
        static readonly List<Vector4> cpUv = new List<Vector4>();
        static readonly List<Color32> cpCol = new List<Color32>();
        static readonly List<int> cpTri = new List<int>();
        static readonly Vector3[] polyL = new Vector3[16], polyC = new Vector3[16], tmpL = new Vector3[16], tmpC = new Vector3[16];
        static readonly Vector4[] polyU = new Vector4[16], tmpU = new Vector4[16];
        static readonly Color[] polyK = new Color[16], tmpK = new Color[16];

        /// <summary>The mesh under the first n clips, or md itself when none of it falls outside them (cached per renderer).</summary>
        static MeshData ClipCanvasMesh(NCanvasRenderer cr, MeshData md, Matrix4x4 world, int n)
        {
            var tris = md.SubMeshes[0];
            bool inside = true;
            for (int k = 0; k < n && inside; k++)
            {
                var m = clips[k].ToLocal * world; var r = clips[k].R;
                foreach (var p in md.Vertices)
                {
                    var q = m.MultiplyPoint3x4(p);
                    if (q.x < r.xMin - 1e-5f || q.x > r.xMax + 1e-5f || q.y < r.yMin - 1e-5f || q.y > r.yMax + 1e-5f) { inside = false; break; }
                }
            }
            if (inside) return md;
            var c = cr.ClipCache as Clipped ?? (Clipped)(cr.ClipCache = new Clipped());
            var m0 = clips[0].ToLocal * world; var m1 = n > 1 ? clips[1].ToLocal * world : default;
            if (ReferenceEquals(c.Source, md) && c.SourceVersion == md.Version && c.Count == n && c.Key0 == m0 && c.R0 == clips[0].R
                && (n < 2 || (c.Key1 == m1 && c.R1 == clips[1].R)))
                return c.Out;
            c.Source = md; c.SourceVersion = md.Version; c.Count = n; c.Key0 = m0; c.R0 = clips[0].R;
            if (n > 1) { c.Key1 = m1; c.R1 = clips[1].R; }
            cpPos.Clear(); cpUv.Clear(); cpCol.Clear(); cpTri.Clear();
            var uv0 = md.Uv[0]; var cols = md.Colors;
            for (int t = 0; t + 2 < tris.Length; t += 3)
            {
                int cnt = 3;
                for (int j = 0; j < 3; j++)
                {
                    int vi = tris[t + j];
                    polyL[j] = md.Vertices[vi];
                    polyU[j] = uv0 != null && vi < uv0.Length ? uv0[vi] : default;
                    polyK[j] = cols != null && vi < cols.Length ? (Color)cols[vi] : Color.white;
                }
                for (int k = 0; k < n && cnt > 0; k++)
                {
                    var m = clips[k].ToLocal * world; var r = clips[k].R;
                    for (int j = 0; j < cnt; j++) polyC[j] = m.MultiplyPoint3x4(polyL[j]);
                    for (int side = 0; side < 4 && cnt > 0; side++)
                    {
                        int outN = 0;
                        for (int j = 0; j < cnt; j++)
                        {
                            int j2 = (j + 1) % cnt;
                            float da = Dist(polyC[j], r, side), db = Dist(polyC[j2], r, side);
                            if (da >= 0 && outN < 15) { tmpL[outN] = polyL[j]; tmpC[outN] = polyC[j]; tmpU[outN] = polyU[j]; tmpK[outN] = polyK[j]; outN++; }
                            if ((da >= 0) != (db >= 0) && outN < 15)
                            {
                                float f = da / (da - db);
                                tmpL[outN] = Vector3.LerpUnclamped(polyL[j], polyL[j2], f); tmpC[outN] = Vector3.LerpUnclamped(polyC[j], polyC[j2], f);
                                tmpU[outN] = Vector4.LerpUnclamped(polyU[j], polyU[j2], f); tmpK[outN] = Color.LerpUnclamped(polyK[j], polyK[j2], f);
                                outN++;
                            }
                        }
                        cnt = outN;
                        for (int j = 0; j < cnt; j++) { polyL[j] = tmpL[j]; polyC[j] = tmpC[j]; polyU[j] = tmpU[j]; polyK[j] = tmpK[j]; }
                    }
                }
                if (cnt < 3) continue;
                int b = cpPos.Count;
                for (int j = 0; j < cnt; j++) { cpPos.Add(polyL[j]); cpUv.Add(polyU[j]); cpCol.Add(polyK[j]); }
                for (int j = 1; j + 1 < cnt; j++) { cpTri.Add(b); cpTri.Add(b + j); cpTri.Add(b + j + 1); }
            }
            var o = c.Out;
            o.Vertices = cpPos.ToArray(); o.Uv[0] = cpUv.ToArray(); o.Colors = cpCol.ToArray();
            o.SubMeshes[0] = cpTri.ToArray();
            o.Version++;
            if (c.Uv.Length != o.Vertices.Length) c.Uv = new Vector2[o.Vertices.Length];
            for (int i = 0; i < c.Uv.Length; i++) c.Uv[i] = new Vector2(o.Uv[0][i].x, o.Uv[0][i].y);
            return o;
        }

        /// <summary>How far inside one side of the rectangle a point lies (negative outside).</summary>
        static float Dist(Vector3 q, Rect r, int side) => side switch { 0 => q.x - r.xMin, 1 => r.xMax - q.x, 2 => q.y - r.yMin, _ => r.yMax - q.y };

        static void WalkCanvas(View v, NTransform root, NTransform t, float dist)
        {
            if (!t.GameObject.ActiveSelf || !t.CanvasRendererBelow()) return;
            int depthHere = clipDepth;
            // indexed loops: the translated List enumerators cost a call a step (per element, per camera, per frame)
            var comps = t.GameObject.Components;
            for (int ci = 0; ci < comps.Count; ci++)
            {
                if (!(comps[ci] is NCanvasRenderer cr)) continue;
                if (traceCanvas != null && cr.Name.Contains(traceCanvas))
                    Log.Line($"CANVAS3D {cr.Name}: mesh {(cr.Mesh == null ? "none" : cr.Mesh.Vertices.Length + " verts")} alpha {cr.InheritedAlpha} color {cr.Color} tex {cr.Texture?.name} cull {cr.Cull} materials {cr.Materials.Length}");
                if (cr.Mesh == null || cr.Mesh.Vertices.Length == 0) continue;
                var md = cr.Mesh;
                var tris = md.SubMeshes.Count > 0 ? md.SubMeshes[0] : null;
                if (tris == null || tris.Length == 0) continue;
                var mat = cr.Materials.Length > 0 ? cr.Materials[0] : null;
                var ms0 = MaterialState.Of(mat);
                int op = 0, comp3 = 8, colorMask = 15;
                if (ms0 != null)
                {
                    if (ms0.Floats.TryGetValue(stencilOpId3, out float fo)) op = (int)fo;
                    if (ms0.Floats.TryGetValue(stencilCompId3, out float fc)) comp3 = (int)fc;
                    if (ms0.Floats.TryGetValue(colorMaskId3, out float fm)) colorMask = (int)fm;
                }
                var world = t.LocalToWorld;
                int n = comp3 == 3 ? depthHere : 0;   // tested against the masks above (Equal)
                if (op == 2 && clipDepth < clips.Length)
                {
                    // a mask graphic: its mesh's rectangle clips what is under it
                    var b0 = md.Vertices[0]; float x0 = b0.x, x1 = b0.x, y0 = b0.y, y1 = b0.y;
                    foreach (var p in md.Vertices) { x0 = Math.Min(x0, p.x); x1 = Math.Max(x1, p.x); y0 = Math.Min(y0, p.y); y1 = Math.Max(y1, p.y); }
                    MathX.Invert(world, out var inv);
                    clips[clipDepth++] = new Clip3D { ToLocal = inv, R = Rect.MinMaxRect(x0, y0, x1, y1) };
                }
                if (colorMask == 0) continue;   // stencil only
                float alpha = cr.InheritedAlphaThisFrame;
                if (alpha <= 0.003f || cr.Color.a <= 0.003f) continue;
                if (mat == null && cr.Texture == null) continue;   // no material and no texture: Unity draws nothing
                // out of the view (its mesh's box): not drawn, and not counted as seen (PlayerLoop.OffScreen pauses the
                // room's poster texts' animators while the camera is on the slot)
                // its cull kept per view slot while its transform (world version), the view (stamp) and its mesh's box stay:
                // the room's world canvases (charms' charge counters, posters, the slot's screens) culled anew every frame
                int cvs = curSlot;
                bool off;
                if (cr.CullWv != null && cr.CullWv[cvs] == t.WorldVersion && cr.CullVp[cvs] == cullStamp[cvs] && cr.CullMin[cvs].Equals(cr.MeshMin) && cr.CullMax[cvs].Equals(cr.MeshMax))
                    off = cr.CullRes[cvs];
                else
                {
                    var mbox = new Bounds((cr.MeshMin + cr.MeshMax) * 0.5f, cr.MeshMax - cr.MeshMin);
                    off = Culled(v.CullVP, world, mbox);
                    if (cr.CullWv == null) { cr.CullWv = new int[8]; cr.CullVp = new int[8]; cr.CullMin = new Vector3[8]; cr.CullMax = new Vector3[8]; cr.CullRes = new bool[8]; }
                    cr.CullWv[cvs] = t.WorldVersion; cr.CullVp[cvs] = cullStamp[cvs]; cr.CullMin[cvs] = cr.MeshMin; cr.CullMax[cvs] = cr.MeshMax; cr.CullRes[cvs] = off;
                }
                if (traceCanvas != null && cr.Name.Contains(traceCanvas)) Log.Line($"CANVAS3D {cr.Name}: frame {Clock.FrameCount} view {v.Camera?.GameObject?.Name} {(off ? "culled" : "drawn")}, box {cr.MeshMin}..{cr.MeshMax}");
                if (off) { CulledDraws++; continue; }
                cr.DrawnFrame = Clock.FrameCount;
                if (cr.Clip is Rect rc && n < clips.Length)
                {
                    // RectMask2D: the rect is in the root canvas's space
                    MathX.Invert(root.LocalToWorld, out var rinv);
                    var keep = clips[n];
                    clips[n] = new Clip3D { ToLocal = rinv, R = rc };
                    md = ClipCanvasMesh(cr, md, world, n + 1);
                    clips[n] = keep;
                }
                else if (n > 0) md = ClipCanvasMesh(cr, md, world, n);
                tris = md.SubMeshes[0];
                if (tris.Length == 0) continue;
                var uv = ReferenceEquals(md, cr.Mesh) ? UvOf(cr, md) : (cr.ClipCache as Clipped ?? (Clipped)(cr.ClipCache = new Clipped())).Uv;
                var col = cr.Color; col.a *= alpha;
                var tex = cr.Texture;
                // TextMesh Pro hands its canvas renderers no texture: the font atlas is the material's
                if (tex == null && ms0 != null && ms0.Textures.TryGetValue(mainTexId, out var mt)) tex = mt;
                var d = NewDraw();
                if (SpritesAsMeshes) { d.Mesh = md; d.SubMesh = 0; }
                d.Kind = 2; d.World = world; d.Material = mat; d.Mat = ms0; d.Texture = tex;
                d.Color = col; d.Queue = 3000; d.Vertices = md.Vertices; d.Uv = uv; d.Colors = md.Colors; d.Triangles = tris; d.Name = cr.Name;
                d.Distance = dist;
                d.Sequence = canvasSeq++;
                v.Transparent.Add(d);
            }
            var kids = t.Children;
            for (int k = 0; k < kids.Count; k++) WalkCanvas(v, root, kids[k], dist);
            clipDepth = depthHere;
        }

        /// <summary>
        /// Whether a box (local bounds under a world matrix) lies wholly outside one of the camera's
        /// frustum planes: its 8 corners in clip space, all beyond the same side.
        /// </summary>
        /// <summary>
        /// Whether the box (in world's space) is wholly outside one of the view's clip planes. Its centre and half axes
        /// go to clip space once each and the corners are their sums: the view-projection times world product and eight
        /// corners through it (192 multiplies, each operand a load-hit-store on the console) were 4.5% of a slot frame
        /// (host_native_lhs, rp10).
        /// </summary>
        static bool Culled(in Matrix4x4 vp, in Matrix4x4 world, Bounds b)
        {
            var e = b.extents;
            if (e.x == 0f && e.y == 0f && e.z == 0f) return false;   // bounds not known
            var c = b.center;
            float w00 = world.m00, w01 = world.m01, w02 = world.m02, w03 = world.m03, w10 = world.m10, w11 = world.m11, w12 = world.m12, w13 = world.m13;
            float w20 = world.m20, w21 = world.m21, w22 = world.m22, w23 = world.m23, w30 = world.m30, w31 = world.m31, w32 = world.m32, w33 = world.m33;
            // world space: the centre (w 1) and the three half axes (w 0)
            float px = w00 * c.x + w01 * c.y + w02 * c.z + w03, py = w10 * c.x + w11 * c.y + w12 * c.z + w13;
            float pz = w20 * c.x + w21 * c.y + w22 * c.z + w23, pw = w30 * c.x + w31 * c.y + w32 * c.z + w33;
            float ax = w00 * e.x, ay = w10 * e.x, az = w20 * e.x, aw = w30 * e.x;
            float bx = w01 * e.y, by = w11 * e.y, bz = w21 * e.y, bw = w31 * e.y;
            float qx = w02 * e.z, qy = w12 * e.z, qz = w22 * e.z, qw = w32 * e.z;
            float v00 = vp.m00, v01 = vp.m01, v02 = vp.m02, v03 = vp.m03, v10 = vp.m10, v11 = vp.m11, v12 = vp.m12, v13 = vp.m13;
            float v20 = vp.m20, v21 = vp.m21, v22 = vp.m22, v23 = vp.m23, v30 = vp.m30, v31 = vp.m31, v32 = vp.m32, v33 = vp.m33;
            // clip space
            float c0 = v00 * px + v01 * py + v02 * pz + v03 * pw, c1 = v10 * px + v11 * py + v12 * pz + v13 * pw;
            float c2 = v20 * px + v21 * py + v22 * pz + v23 * pw, c3 = v30 * px + v31 * py + v32 * pz + v33 * pw;
            float a0 = v00 * ax + v01 * ay + v02 * az + v03 * aw, a1 = v10 * ax + v11 * ay + v12 * az + v13 * aw;
            float a2 = v20 * ax + v21 * ay + v22 * az + v23 * aw, a3 = v30 * ax + v31 * ay + v32 * az + v33 * aw;
            float b0 = v00 * bx + v01 * by + v02 * bz + v03 * bw, b1 = v10 * bx + v11 * by + v12 * bz + v13 * bw;
            float b2 = v20 * bx + v21 * by + v22 * bz + v23 * bw, b3 = v30 * bx + v31 * by + v32 * bz + v33 * bw;
            float d0 = v00 * qx + v01 * qy + v02 * qz + v03 * qw, d1 = v10 * qx + v11 * qy + v12 * qz + v13 * qw;
            float d2 = v20 * qx + v21 * qy + v22 * qz + v23 * qw, d3 = v30 * qx + v31 * qy + v32 * qz + v33 * qw;
            int outL = 0, outR = 0, outB = 0, outT = 0, outN = 0, outF = 0;
            for (int i = 0; i < 8; i++)
            {
                float sa = (i & 1) != 0 ? 1f : -1f, sb = (i & 2) != 0 ? 1f : -1f, sd = (i & 4) != 0 ? 1f : -1f;
                float cx = c0 + sa * a0 + sb * b0 + sd * d0;
                float cy = c1 + sa * a1 + sb * b1 + sd * d1;
                float cz = c2 + sa * a2 + sb * b2 + sd * d2;
                float cw = c3 + sa * a3 + sb * b3 + sd * d3;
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

        /// <summary>A sprite's cull per view slot, kept while its sprite, flips and world matrix (version) stay, with its
        /// world centre: every live sprite (316 with every charm out, the reels' symbols' shadows 150 a camera) had its
        /// world matrix copied and its box tested against every camera every frame (rp16).</summary>
        sealed class SpriteCull
        {
            public Sprite Sprite; public bool FlipX, FlipY, HasCenter; public int WorldVer = -1;
            public readonly int[] Stamp = { -1, -1, -1, -1, -1, -1, -1, -1 };   // the view slot's stamp its bit was made for
            public int Culled;   // a bit per view slot
            public Vector3 Center;
        }

        static void GatherSprite(View v, NSpriteRenderer r)
        {
            int slot = curSlot, bit = 1 << slot;
            var tr = r.GameObject.Transform;
            var sc = r.CullCache as SpriteCull;
            if (sc == null || !gatherFast || sc.WorldVer != tr.WorldVersion || !ReferenceEquals(sc.Sprite, r.Sprite) || sc.FlipX != r.FlipX || sc.FlipY != r.FlipY)
            {
                if (sc == null) r.CullCache = sc = new SpriteCull();
                sc.Sprite = r.Sprite; sc.FlipX = r.FlipX; sc.FlipY = r.FlipY; sc.WorldVer = tr.WorldVersion; sc.HasCenter = false; sc.Culled = 0;
                for (int k = 0; k < 8; k++) sc.Stamp[k] = -1;
            }
            else if (sc.Stamp[slot] == cullStamp[slot] && (sc.Culled & bit) != 0) { CulledDraws++; return; }
            var info = Sprites.Of(r.Sprite);
            if (info == null || info.Vertices.Length == 0) return;
            Vector3 spriteCenter;
            var world = tr.LocalToWorld;
            {
                // outside the view: not drawn (the slot's reel symbols' shadow sprites, 150 a camera)
                var box = info.LocalBounds;   // x0, y0, x1, y1
                var lb = new Bounds(new Vector3((box.x + box.z) * 0.5f, (box.y + box.w) * 0.5f, 0f), new Vector3(box.z - box.x, box.w - box.y, 0.0001f));
                if (r.FlipX || r.FlipY) { var c = lb.center; lb.center = new Vector3(r.FlipX ? -c.x : c.x, r.FlipY ? -c.y : c.y, c.z); }
                if (sc.Stamp[slot] != cullStamp[slot])
                {
                    sc.Stamp[slot] = cullStamp[slot];
                    if (Culled(v.CullVP, world, lb)) sc.Culled |= bit; else sc.Culled &= ~bit;
                }
                if ((sc.Culled & bit) != 0) { CulledDraws++; return; }
                if (!sc.HasCenter) { sc.Center = world.MultiplyPoint3x4(lb.center); sc.HasCenter = true; }
                spriteCenter = sc.Center;
                r.VisibleFrame = Clock.FrameCount;
            }
            var uv = Sprites.RenderUvs(r.Sprite);
            if (SpritesAsMeshes)
            {
                var sm = MeshOf(info, r.FlipX, r.FlipY, uv);
                var mat1 = r.Materials.Length > 0 ? r.Materials[0] : null;
                var d1 = NewDraw();
                d1.Kind = 1; d1.Mesh = sm.Mesh; d1.SubMesh = 0; d1.World = world; d1.Material = mat1; d1.Mat = MaterialState.Of(mat1);
                d1.Texture = Sprites.BoundTexture(r.Sprite); d1.Color = r.Color; d1.Queue = 3000; d1.Vertices = sm.Verts; d1.Uv = uv; d1.Triangles = sm.TrisFrom;
                d1.Renderer = (Renderer)r.Managed; d1.Name = r.Name; d1.Centered = true; d1.Center = spriteCenter;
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
            d.Kind = 1; d.World = world; d.Material = mat; d.Mat = ms; d.Texture = Sprites.BoundTexture(r.Sprite);
            d.Color = r.Color; d.Queue = 3000; d.Vertices = sv.Verts; d.Uv = uv; d.Triangles = info.Triangles32; d.Renderer = (Renderer)r.Managed; d.Name = r.Name;
            d.Centered = true; d.Center = spriteCenter;
            Add(v, d);
        }
    }

    public static unsafe partial class Icalls
    {
        static NLight L6(IntPtr p) => Objects.At(p) as NLight;
        public static float UnityEngine_Light__get_intensity_Injected(IntPtr self) => L6(self)?.Intensity ?? 0f;
        // Unity keeps a light's intensity at 0 or more: LightFlickerScript sets 0.2 + 0.4 sin, and the room's one
        // directional light took light away below 0 (the room pulsing dark every 2 s, rp05).
        public static void UnityEngine_Light__set_intensity_Injected(IntPtr self, float value) { var l = L6(self); if (l != null) l.Intensity = Math.Max(0f, value); }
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
