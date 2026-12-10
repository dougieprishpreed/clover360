using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;
using UObject = UnityEngine.Object;

namespace Unity360.Engine
{
    // Native side of Unity UI: RectTransform layout, Canvas, CanvasGroup,
    // CanvasRenderer and Mesh data. UGUI and TextMesh Pro (managed, the
    // game's own) build meshes during Canvas.SendWillRenderCanvases and hand
    // them to CanvasRenderers; RenderList draws them.

    public sealed class NRectTransform : NTransform
    {
        public Vector2 AnchorMin = new Vector2(0.5f, 0.5f), AnchorMax = new Vector2(0.5f, 0.5f);
        public Vector2 SizeDelta = new Vector2(100, 100), Pivot = new Vector2(0.5f, 0.5f);

        public override void Load(ChobObject co, SceneBuild b)
        {
            var t = co.Tree;
            AnchorMin = Tree.Vec2(t, "m_AnchorMin"); AnchorMax = Tree.Vec2(t, "m_AnchorMax");
            SizeDelta = Tree.Vec2(t, "m_SizeDelta"); Pivot = Tree.Vec2(t, "m_Pivot");
            SerializedAnchored = Tree.Vec2(t, "m_AnchoredPosition");
        }

        /// <summary>The layout input as saved; localPosition is derived from it once the parents are laid out.</summary>
        public Vector2 SerializedAnchored;

        public override void CopyFrom(NComponent src, Dictionary<NObject, NObject> map)
        {
            var s = (NRectTransform)src;
            AnchorMin = s.AnchorMin; AnchorMax = s.AnchorMax; SizeDelta = s.SizeDelta; Pivot = s.Pivot;
        }

        public Rect ParentRect => Parent is NRectTransform p ? p.Rect : new Rect(0, 0, 0, 0);

        public Vector2 Size
        {
            get
            {
                var pr = ParentRect;
                return SizeDelta + Vector2.Scale(AnchorMax - AnchorMin, pr.size);
            }
        }

        /// <summary>The rect in local space (pivot at the origin).</summary>
        public Rect Rect
        {
            get
            {
                var s = Size;
                return new Rect(-Pivot.x * s.x, -Pivot.y * s.y, s.x, s.y);
            }
        }

        /// <summary>Where anchoredPosition is measured from, in the parent's local space.</summary>
        public Vector2 Reference
        {
            get
            {
                var pr = ParentRect;
                var a = new Vector2(Mathf.Lerp(AnchorMin.x, AnchorMax.x, Pivot.x), Mathf.Lerp(AnchorMin.y, AnchorMax.y, Pivot.y));
                return pr.position + Vector2.Scale(a, pr.size);
            }
        }

        public Vector2 AnchoredPosition
        {
            get => new Vector2(LocalPosition.x, LocalPosition.y) - Reference;
            set
            {
                var r = Reference;
                var lp = new Vector3(r.x + value.x, r.y + value.y, LocalPosition.z);
                if (lp.Equals(LocalPosition)) return;   // where it is: nothing below made new (a rect change re-sets the subtree's)
                LocalPosition = lp; Invalidate();
            }
        }

        /// <summary>Change layout inputs keeping every child's anchoredPosition (Unity re-lays out children).</summary>
        public void Change(Action change)
        {
            // The whole subtree is recorded first: a grandchild's anchoredPosition
            // depends on its parent's rect, which this change may resize.
            var snap = SnapshotPooled(this);
            change();
            Restore(snap, 0, true);
            Recycle(snap);
        }

        /// <summary>Unity's OnRectTransformDimensionsChange (UGUI graphics and layout react to it).</summary>
        void DimensionsChanged()
        {
            if (GameObject == null || !GameObject.ActiveInHierarchy) return;
            foreach (var c in GameObject.Components.ToArray())
                if (c is NBehaviour b && Behaviours.ActiveAndEnabled(b))
                {
                    var m = MessageSet.Find(b.Managed.GetType(), "OnRectTransformDimensionsChange");
                    if (m != null) Behaviours.Send(b, m);
                }
        }

        /// <summary>
        /// The anchored positions and sizes of every rect in a hierarchy, parents
        /// first. Unity stores anchoredPosition, not localPosition, so a rect that
        /// moves to another parent (SetParent, Instantiate under a parent) keeps
        /// it and its local position follows the new parent's rect.
        /// </summary>
        public static List<(NRectTransform t, Vector2 ap, Vector2 size)> Snapshot(NTransform root)
        {
            var list = new List<(NRectTransform, Vector2, Vector2)>();
            SnapWalk(list, root, true);
            return list;
        }

        static void SnapWalk(List<(NRectTransform t, Vector2 ap, Vector2 size)> list, NTransform t, bool top)
        {
            var r = t as NRectTransform;
            if (r != null) list.Add((r, r.AnchoredPosition, r.Size));
            // Only a stretching rect's size follows its parent, so only its children can move.
            if (top || r == null || r.AnchorMin != r.AnchorMax)
            {
                var children = t.Children;
                for (int i = 0; i < children.Count; i++) SnapWalk(list, children[i], false);
            }
        }

        /// <summary>
        /// Snapshot into a list from a pool (Recycle it after its Restore): SetParent made a list and a closure at every
        /// call (the reel symbols moved at each spin; 1.2 MB of lists a jackpot run's half minute, rp17). A pool, not one
        /// list: a Restore's OnRectTransformDimensionsChange can reparent again.
        /// </summary>
        public static List<(NRectTransform t, Vector2 ap, Vector2 size)> SnapshotPooled(NTransform root)
        {
            var list = snapPool.Count > 0 ? snapPool.Pop() : new List<(NRectTransform, Vector2, Vector2)>();
            SnapWalk(list, root, true);
            return list;
        }

        public static void Recycle(List<(NRectTransform t, Vector2 ap, Vector2 size)> list)
        {
            list.Clear();
            if (snapPool.Count < 16 && list.Capacity <= 4096) snapPool.Push(list);
        }
        static readonly Stack<List<(NRectTransform t, Vector2 ap, Vector2 size)>> snapPool = new Stack<List<(NRectTransform t, Vector2 ap, Vector2 size)>>();

        /// <summary>Re-apply a Snapshot (from entry <paramref name="from"/> on) after the hierarchy moved.</summary>
        public static void Restore(List<(NRectTransform t, Vector2 ap, Vector2 size)> snap, int from, bool notify)
        {
            for (int i = from; i < snap.Count; i++)
            {
                var (t, ap, size) = snap[i];
                t.AnchoredPosition = ap;
                var s = t.Size;
                if (notify && s != size) t.DimensionsChanged();
            }
        }
    }

    public sealed class NCanvas : NComponent
    {
        public RenderMode Mode;
        public Camera WorldCamera;
        public float PlaneDistance = 100f, ScaleFactor = 1f, ReferencePixelsPerUnit = 100f;
        public bool PixelPerfect, OverridePixelPerfect;
        bool overrideSorting;
        /// <summary>A nested canvas with its own sorting doesn't take its parents' group alpha (UiAlpha.ResetVersion).</summary>
        public bool OverrideSorting { get => overrideSorting; set { if (overrideSorting != value) { overrideSorting = value; UiAlpha.ResetVersion++; } } }
        public int SortingLayerID, SortingOrder, TargetDisplay;
        public NCanvas() => UiAlpha.ResetVersion++;
        public override void Removed() => UiAlpha.ResetVersion++;
        public AdditionalCanvasShaderChannels Channels;

        public override void Load(ChobObject co, SceneBuild b)
        {
            var t = co.Tree;
            Mode = (RenderMode)Tree.Int(t, "m_RenderMode");
            WorldCamera = b.Resolve(Tree.Ptr(t, "m_Camera")) as Camera;
            PlaneDistance = Tree.Float(t, "m_PlaneDistance", 100f);
            PixelPerfect = Tree.Bool(t, "m_PixelPerfect");
            OverrideSorting = Tree.Bool(t, "m_OverrideSorting");
            OverridePixelPerfect = Tree.Bool(t, "m_OverridePixelPerfect");
            SortingLayerID = (int)Tree.Int(t, "m_SortingLayerID");
            SortingOrder = (int)Tree.Int(t, "m_SortingOrder");
            TargetDisplay = (int)Tree.Int(t, "m_TargetDisplay");
            Channels = (AdditionalCanvasShaderChannels)Tree.Int(t, "m_AdditionalShaderChannelsFlag");
        }

        public override void CopyFrom(NComponent src, Dictionary<NObject, NObject> map)
        {
            var s = (NCanvas)src;
            Mode = s.Mode; PlaneDistance = s.PlaneDistance; ScaleFactor = s.ScaleFactor; ReferencePixelsPerUnit = s.ReferencePixelsPerUnit;
            PixelPerfect = s.PixelPerfect; OverrideSorting = s.OverrideSorting; OverridePixelPerfect = s.OverridePixelPerfect;
            SortingLayerID = s.SortingLayerID; SortingOrder = s.SortingOrder; TargetDisplay = s.TargetDisplay; Channels = s.Channels;
            WorldCamera = s.WorldCamera != null && map != null && Objects.Of(s.WorldCamera) is NObject wc && map.TryGetValue(wc, out var m) ? (Camera)m.Managed : s.WorldCamera;
        }

        /// <summary>Scene3D.IsRootCanvas's answer and what it was worked out for.</summary>
        internal int RootCheckHier = -1, RootCheckComps = -1;
        internal bool RootCheck;

        public NCanvas Parent
        {
            get
            {
                for (var t = GameObject.Transform.Parent; t != null; t = t.Parent)
                    foreach (var c in t.GameObject.Components)
                        if (c is NCanvas cv && !cv.Destroyed) return cv;
                return null;
            }
        }

        public NCanvas Root { get { var c = this; for (var p = c.Parent; p != null; p = p.Parent) c = p; return c; } }
        public bool IsRoot => Parent == null;

        /// <summary>Unity sizes a screen-space root canvas to its screen or camera every frame.</summary>
        // The canvas's rect driven to the screen (apart: FitRoot's every call made the change's closure at its start,
        // changed or not; each root canvas each frame, 2 MB a jackpot run's half minute, rp17)
        static void Refit(NRectTransform rt, Vector2 size) => rt.Change(() =>
        {
            rt.AnchorMin = Vector2.zero; rt.AnchorMax = Vector2.zero; rt.SizeDelta = size;
            rt.Pivot = new Vector2(0.5f, 0.5f);   // driven by the canvas
        });

        public void FitRoot()
        {
            if (!IsRoot || Mode == RenderMode.WorldSpace || !(GameObject.Transform is NRectTransform rt)) return;
            var cam = Mode == RenderMode.ScreenSpaceCamera ? Objects.Of(WorldCamera) as NCamera : null;
            Rect px = cam != null ? cam.PixelRect : new Rect(0, 0, Icalls.ScreenWidth, Icalls.ScreenHeight);
            float sf = ScaleFactor <= 0 ? 1f : ScaleFactor;
            var size = new Vector2(px.width / sf, px.height / sf);
            if (rt.AnchorMin != Vector2.zero || rt.AnchorMax != Vector2.zero || rt.SizeDelta != size || rt.Pivot != new Vector2(0.5f, 0.5f))
                Refit(rt, size);
            Vector3 pos; Quaternion rot; float scale;
            if (cam == null)
            {
                pos = new Vector3(px.x + px.width * rt.Pivot.x, px.y + px.height * rt.Pivot.y, 0);
                rot = Quaternion.identity;
                scale = sf;
            }
            else
            {
                var ct = cam.GameObject.Transform;
                float worldHeight = cam.Ortho ? cam.OrthoSize * 2f : 2f * PlaneDistance * Mathf.Tan(cam.Fov * 0.5f * Mathf.Deg2Rad);
                scale = size.y > 0 ? worldHeight / size.y : 1f;
                rot = ct.Rotation;
                pos = ct.Position + ct.Rotation * new Vector3(0, 0, PlaneDistance);
            }
            // The world pose goes through the parent (root canvases may sit under another object).
            var parent = rt.Parent;
            Vector3 lp, ls; Quaternion lr;
            if (parent == null) { lp = pos; lr = rot; ls = new Vector3(scale, scale, scale); }
            else
            {
                MathX.Invert(parent.LocalToWorld, out var inv);
                lp = inv.MultiplyPoint3x4(pos);
                lr = MathX.Inverse(parent.Rotation) * rot;
                var ps = parent.LossyScale;
                ls = new Vector3(ps.x != 0 ? scale / ps.x : scale, ps.y != 0 ? scale / ps.y : scale, ps.z != 0 ? scale / ps.z : scale);
            }
            // Only a pose that changed is set: every root canvas set again each frame made everything under it new (its
            // world matrices and its UI meshes' screen vertices worked out again every frame; the HUD canvas holds
            // thousands of objects once the room has many charms, rp13).
            if (rt.LocalPosition.Equals(lp) && rt.LocalRotation.Equals(lr) && rt.LocalScale.Equals(ls)) return;   // exact (== is approximate)
            rt.LocalPosition = lp; rt.LocalRotation = lr; rt.LocalScale = ls;
            rt.Invalidate();
        }
    }

    public sealed class NCanvasGroup : NComponent
    {
        public float Alpha = 1f;
        public bool Interactable = true, BlocksRaycasts = true;
        bool ignoreParentGroups;
        /// <summary>Its subtree doesn't take its parents' group alpha (UiAlpha.ResetVersion).</summary>
        public bool IgnoreParentGroups { get => ignoreParentGroups; set { if (ignoreParentGroups != value) { ignoreParentGroups = value; UiAlpha.ResetVersion++; } } }
        public NCanvasGroup() => UiAlpha.ResetVersion++;
        public override void Removed() => UiAlpha.ResetVersion++;

        public override void Load(ChobObject co, SceneBuild b)
        {
            Alpha = Tree.Float(co.Tree, "m_Alpha", 1f);
            Interactable = Tree.Bool(co.Tree, "m_Interactable", true);
            BlocksRaycasts = Tree.Bool(co.Tree, "m_BlocksRaycasts", true);
            IgnoreParentGroups = Tree.Bool(co.Tree, "m_IgnoreParentGroups");
        }

        public override void CopyFrom(NComponent src, Dictionary<NObject, NObject> map)
        {
            var s = (NCanvasGroup)src;
            Alpha = s.Alpha; Interactable = s.Interactable; BlocksRaycasts = s.BlocksRaycasts; IgnoreParentGroups = s.IgnoreParentGroups;
        }
    }

    /// <summary>
    /// Whether anything under a transform stops taking its parents' group alpha (a CanvasGroup ignoring
    /// parent groups, a canvas overriding sorting): with nothing, a subtree under a group at alpha 0 draws
    /// nothing and the render list skips it whole (the world map's hidden menus, hundreds of objects walked
    /// every frame). Cached per transform until the hierarchy or any such component changes.
    /// </summary>
    public static class UiAlpha
    {
        public static int ResetVersion;

        public static bool ResetBelow(NTransform t)
        {
            if (t.UiResetAt == NTransform.HierarchyVersion && t.UiResetUi == ResetVersion) return t.UiResetBelow;
            bool r = false;
            var kids = t.Children;
            for (int k = 0; k < kids.Count && !r; k++)
            {
                var comps = kids[k].GameObject.Components;
                for (int i = 0; i < comps.Count && !r; i++)
                    if ((comps[i] is NCanvasGroup g && g.IgnoreParentGroups) || (comps[i] is NCanvas cv && cv.OverrideSorting)) r = true;
                if (!r) r = ResetBelow(kids[k]);
            }
            t.UiResetBelow = r;
            t.UiResetAt = NTransform.HierarchyVersion;
            t.UiResetUi = ResetVersion;
            return r;
        }
    }

    /// <summary>Vertex and index data of a Mesh (as the native object keeps it).</summary>
    public sealed class MeshData
    {
        public Vector3[] Vertices = new Vector3[0];
        public Vector3[] Normals;
        public Vector4[] Tangents;
        public Color32[] Colors;
        public Vector4[][] Uv = new Vector4[4][];
        public List<int[]> SubMeshes = new List<int[]> { new int[0] };
        public List<MeshTopology> Topologies = new List<MeshTopology> { MeshTopology.Triangles };
        public Bounds Bounds;
        public BoneWeight[] BoneWeights;
        public Matrix4x4[] BindPoses;
        /// <summary>Bumped by every change of the data (render caches key on it: the console keeps meshes on the GPU).</summary>
        public int Version;
        /// <summary>A number for this mesh data, unique for the run (the console host's mesh slot).</summary>
        public readonly int Id = System.Threading.Interlocked.Increment(ref nextId);
        static int nextId;
        /// <summary>Mesh data made so far this run (the ids given).</summary>
        public static int Made => nextId;
        /// <summary>U360_TRACE_MESHDATA=1: every mesh data made, weakly (a PC check of how many outlive their run).</summary>
        public static readonly List<WeakReference<MeshData>> Traced =
            System.Environment.GetEnvironmentVariable("U360_TRACE_MESHDATA") == "1" ? new List<WeakReference<MeshData>>() : null;
        /// <summary>U360_TRACE_MESHDATA=2: where each was made (by Id).</summary>
        public static readonly Dictionary<int, string> TracedWhere =
            System.Environment.GetEnvironmentVariable("U360_TRACE_MESHDATA") == "2" ? new Dictionary<int, string>() : null;
        public MeshData()
        {
            if (Traced == null && TracedWhere == null) return;
            (Traced ?? (tracedAll ??= new List<WeakReference<MeshData>>())).Add(new WeakReference<MeshData>(this));
            if (TracedWhere != null) TracedWhere[Id] = new System.Diagnostics.StackTrace(1, false).ToString();
        }
        static List<WeakReference<MeshData>> tracedAll;
        /// <summary>The traced mesh data alive with ids in (from, to], by where they were made.</summary>
        public static string TracedSurvivors(int from, int to)
        {
            var list = Traced ?? tracedAll;
            if (list == null || TracedWhere == null) return "";
            var by = new Dictionary<string, int>();
            foreach (var w in list)
                if (w.TryGetTarget(out var m) && m.Id > from && m.Id <= to)
                {
                    string k = $"verts {m.Vertices.Length} subs {m.SubMeshes.Count} bones {(m.BoneWeights?.Length ?? 0) > 0}\n{TracedWhere[m.Id]}";
                    by[k] = by.TryGetValue(k, out int c) ? c + 1 : 1;
                }
            var sb = new System.Text.StringBuilder();
            foreach (var kv in by) sb.Append($"--- {kv.Value} x {kv.Key}\n");
            return sb.ToString();
        }
        /// <summary>How many traced mesh data are still alive (after a full collection), and how many of them have no Mesh.</summary>
        public static int TracedAlive()
        {
            var list = Traced ?? tracedAll;
            if (list == null) return -1;
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            int n = 0;
            foreach (var w in list) if (w.TryGetTarget(out _)) n++;
            return n;
        }
        // Clear's arrays, for the next sets of the same sizes: UGUI's VertexHelper.FillMesh clears a
        // graphic's mesh and sets every channel again at each rebuild (the HUD's, every frame).
        public Vector3[] SpareVertices, SpareNormals;
        public Vector4[] SpareTangents;
        public Color32[] SpareColors;
        public readonly Vector4[][] SpareUv = new Vector4[4][];
        public int[] SpareIndices;

        /// <summary>An array of n for a channel: the one it has, its spare from Clear, or a new one.</summary>
        public static T[] Take<T>(T[] current, ref T[] spare, int n)
        {
            if (n == 0) return Array.Empty<T>();
            if (current != null && current.Length == n) return current;
            if (spare != null && spare.Length == n) { var s = spare; spare = null; return s; }
            return new T[n];
        }

        static readonly ConditionalWeakTable<Mesh, MeshData> meshes = new ConditionalWeakTable<Mesh, MeshData>();

        public static MeshData Of(Mesh m)
        {
            if (m == null) return null;
            return meshes.GetValue(m, k => FromAsset(k) ?? new MeshData());
        }

        /// <summary>A destroyed Mesh: its data no longer kept through it (Objects.Release).</summary>
        public static void Forget(Mesh m) { if (m != null) meshes.Remove(m); }

        /// <summary>Instantiate of a Mesh: the copy's own data.</summary>
        public static void Set(Mesh m, MeshData d) { if (m != null) meshes.AddOrUpdate(m, d); }

        public MeshData Clone()
        {
            var c = new MeshData
            {
                Vertices = (Vector3[])Vertices.Clone(), Normals = (Vector3[])Normals?.Clone(), Tangents = (Vector4[])Tangents?.Clone(),
                Colors = (Color32[])Colors?.Clone(), Bounds = Bounds,
                SubMeshes = SubMeshes.ConvertAll(t => (int[])t.Clone()), Topologies = new List<MeshTopology>(Topologies),
            };
            for (int i = 0; i < Uv.Length; i++) c.Uv[i] = (Vector4[])Uv[i]?.Clone();
            return c;
        }

        // Unity 2019+ vertex formats: 0 Float32, 1 Float16, 2 UNorm8, 3 SNorm8, 4 UNorm16, 5 SNorm16,
        // 6 UInt8, 7 SInt8, 8 UInt16, 9 SInt16, 10 UInt32, 11 SInt32
        static readonly int[] formatSize = { 4, 2, 1, 1, 2, 2, 1, 1, 2, 2, 4, 4 };
        // Unity 2019+ channels: 0 position, 1 normal, 2 tangent, 3 colour, 4-11 uv0-uv7, 12 blend weights, 13 blend indices
        public const int ChPosition = 0, ChNormal = 1, ChTangent = 2, ChColor = 3, ChUv0 = 4, ChWeights = 12, ChIndices = 13;

        /// <summary>
        /// A mesh asset's positions, colours, first uvs and triangles from its converted tree. A
        /// MeshFilter's mesh read empty (only meshes made at run time had data): Saltbaker's table
        /// skews its vertices every frame and threw on the empty array.
        /// </summary>
        static MeshData FromAsset(Mesh m)
        {
            var src = (Objects.Of(m) as NAsset)?.Source;
            if (src == null || src.Type != "Mesh") return null;
            var t = src.Tree;
            var vd = Tree.Get(t, "m_VertexData");
            int count = (int)Tree.Int(vd, "m_VertexCount");
            var dataRaw = Tree.Get(vd, "m_DataSize");
            var data = dataRaw as byte[];
            if (data == null && dataRaw is List<object> dataList)
            {
                data = new byte[dataList.Count];
                for (int i = 0; i < data.Length; i++) data[i] = (byte)Convert.ToInt32(dataList[i]);
            }
            var channels = Tree.List(vd, "m_Channels");
            if (data == null || count == 0 || channels.Count == 0) return null;
            // Streams one after another (16-byte aligned); a stream's channels interleave.
            int streams = 0;
            foreach (var c in channels) if ((Tree.Int(c, "dimension") & 0xF) > 0) streams = Math.Max(streams, (int)Tree.Int(c, "stream") + 1);
            var stride = new int[streams];
            foreach (var c in channels)
            {
                int dim = (int)(Tree.Int(c, "dimension") & 0xF);
                if (dim == 0) continue;
                int s = (int)Tree.Int(c, "stream");
                stride[s] = Math.Max(stride[s], (int)Tree.Int(c, "offset") + dim * formatSize[Math.Min(12, (int)Tree.Int(c, "format"))]);
            }
            var start = new int[streams];
            for (int s = 1; s < streams; s++) start[s] = (start[s - 1] + stride[s - 1] * count + 15) & ~15;
            var md = new MeshData { Vertices = new Vector3[count] };
            // Each channel's stream, format, offset and dimension, read from its tree once (Comp looked them up for
            // every component of every vertex: most of a mesh's decode).
            int nch = channels.Count;
            var chStream = new int[nch]; var chFmt = new int[nch]; var chOff = new int[nch]; var chDim = new int[nch];
            for (int i = 0; i < nch; i++)
            {
                var c = channels[i];
                chStream[i] = (int)Tree.Int(c, "stream");
                chFmt[i] = Math.Min(11, (int)Tree.Int(c, "format"));
                chOff[i] = (int)Tree.Int(c, "offset");
                chDim[i] = (int)(Tree.Int(c, "dimension") & 0xF);
            }
            // (channel, float components wanted): 0 position, 2 colour, 3 the first uvs
            float Comp(int ch, int v, int k)
            {
                int s = chStream[ch], fmt = chFmt[ch];
                int at = start[s] + v * stride[s] + chOff[ch] + k * formatSize[fmt];
                if (at + formatSize[fmt] > data.Length) return 0f;
                switch (fmt)
                {
                    case 0: return BitConverter.ToSingle(data, at);
                    case 1: return (float)BitConverter.ToHalf(data, at);
                    case 2: return data[at] / 255f;
                    case 3: return Math.Max(-1f, (sbyte)data[at] / 127f);
                    case 4: return BitConverter.ToUInt16(data, at) / 65535f;
                    case 5: return Math.Max(-1f, BitConverter.ToInt16(data, at) / 32767f);
                    case 6: return data[at];
                    case 7: return (sbyte)data[at];
                    case 8: return BitConverter.ToUInt16(data, at);
                    case 9: return BitConverter.ToInt16(data, at);
                    case 10: return BitConverter.ToUInt32(data, at);
                    default: return BitConverter.ToInt32(data, at);
                }
            }
            int Dim(int ch) => ch < nch ? chDim[ch] : 0;
            int pd = Dim(ChPosition);
            for (int v = 0; v < count; v++)
                md.Vertices[v] = new Vector3(pd > 0 ? Comp(ChPosition, v, 0) : 0, pd > 1 ? Comp(ChPosition, v, 1) : 0, pd > 2 ? Comp(ChPosition, v, 2) : 0);
            if (Dim(ChNormal) >= 3)
            {
                md.Normals = new Vector3[count];
                for (int v = 0; v < count; v++) md.Normals[v] = new Vector3(Comp(ChNormal, v, 0), Comp(ChNormal, v, 1), Comp(ChNormal, v, 2));
            }
            if (Dim(ChColor) >= 4)
            {
                md.Colors = new Color32[count];
                for (int v = 0; v < count; v++)
                    md.Colors[v] = new Color(Comp(ChColor, v, 0), Comp(ChColor, v, 1), Comp(ChColor, v, 2), Comp(ChColor, v, 3));
            }
            for (int u = 0; u < 2; u++)
            {
                int ud = Dim(ChUv0 + u);
                if (ud == 0) continue;
                md.Uv[u] = new Vector4[count];
                for (int v = 0; v < count; v++) md.Uv[u][v] = new Vector4(Comp(ChUv0 + u, v, 0), ud > 1 ? Comp(ChUv0 + u, v, 1) : 0, 0, 0);
            }
            // one bone a vertex (SkinWeights.OneBone): indices alone, no weight channel (the alarm siren, whose idle pose
            // scales its light's bone to 0: drawn unposed, its orange light covered the dome, rp08)
            int wd = Dim(ChWeights), id = Dim(ChIndices);
            if (id > 0)
            {
                md.BoneWeights = new BoneWeight[count];
                for (int v = 0; v < count; v++)
                {
                    var bw = new BoneWeight();
                    bw.weight0 = wd <= 1 ? 1f : Comp(ChWeights, v, 0); bw.boneIndex0 = (int)Comp(ChIndices, v, 0);
                    if (wd > 1) { bw.weight1 = Comp(ChWeights, v, 1); bw.boneIndex1 = (int)Comp(ChIndices, v, Math.Min(1, id - 1)); }
                    if (wd > 2) { bw.weight2 = Comp(ChWeights, v, 2); bw.boneIndex2 = (int)Comp(ChIndices, v, Math.Min(2, id - 1)); }
                    if (wd > 3) { bw.weight3 = Comp(ChWeights, v, 3); bw.boneIndex3 = (int)Comp(ChIndices, v, Math.Min(3, id - 1)); }
                    md.BoneWeights[v] = bw;
                }
            }
            var bp = Tree.List(t, "m_BindPose");
            if (bp.Count > 0)
            {
                md.BindPoses = new Matrix4x4[bp.Count];
                for (int i = 0; i < bp.Count; i++)
                {
                    var bm = new Matrix4x4();
                    for (int r = 0; r < 4; r++) for (int c = 0; c < 4; c++) bm[r, c] = Tree.Float(bp[i], "e" + r + c);
                    md.BindPoses[i] = bm;
                }
            }
            // Bytes, or (files converted before byte data was kept as bytes: the built-in Quad) a list of numbers.
            var ibRaw = Tree.Get(t, "m_IndexBuffer");
            var ib = ibRaw as byte[];
            if (ib == null && ibRaw is List<object> ibList)
            {
                ib = new byte[ibList.Count];
                for (int i = 0; i < ib.Length; i++) ib[i] = (byte)Convert.ToInt32(ibList[i]);
            }
            bool wide = Tree.Int(t, "m_IndexFormat") == 1;
            md.SubMeshes.Clear(); md.Topologies.Clear();
            foreach (var sm in Tree.List(t, "m_SubMeshes"))
            {
                int first = (int)Tree.Int(sm, "firstByte"), n = (int)Tree.Int(sm, "indexCount");
                var idx = new int[ib == null ? 0 : n];
                for (int i = 0; i < idx.Length; i++)
                {
                    int at = first + i * (wide ? 4 : 2);
                    idx[i] = at + (wide ? 4 : 2) > ib.Length ? 0 : wide ? BitConverter.ToInt32(ib, at) : BitConverter.ToUInt16(ib, at);
                }
                md.SubMeshes.Add(idx);
                md.Topologies.Add((MeshTopology)(int)Tree.Int(sm, "topology"));
            }
            if (md.SubMeshes.Count == 0) { md.SubMeshes.Add(new int[0]); md.Topologies.Add(MeshTopology.Triangles); }
            md.RecalculateBounds();
            return md;
        }

        /// <summary>A copy in dst's arrays where their sizes match (UGUI hands every graphic the same worker mesh).</summary>
        public MeshData CopyInto(MeshData dst)
        {
            if (dst == null || dst == this) return Copy();
            dst.Vertices = Reuse(dst.Vertices, Vertices);
            dst.Normals = Normals == null ? null : Reuse(dst.Normals, Normals);
            dst.Tangents = Tangents == null ? null : Reuse(dst.Tangents, Tangents);
            dst.Colors = Colors == null ? null : Reuse(dst.Colors, Colors);
            for (int i = 0; i < 4; i++) dst.Uv[i] = Uv[i] == null ? null : Reuse(dst.Uv[i], Uv[i]);
            dst.Bounds = Bounds;
            for (int s = 0; s < SubMeshes.Count; s++)
            {
                if (s < dst.SubMeshes.Count) dst.SubMeshes[s] = Reuse(dst.SubMeshes[s], SubMeshes[s]);
                else dst.SubMeshes.Add((int[])SubMeshes[s].Clone());
            }
            if (dst.SubMeshes.Count > SubMeshes.Count) dst.SubMeshes.RemoveRange(SubMeshes.Count, dst.SubMeshes.Count - SubMeshes.Count);
            dst.Topologies.Clear();
            dst.Topologies.AddRange(Topologies);
            // New contents: the caches keyed on the version see them (the console's GPU copy of a world canvas's
            // mesh was never sent again: the slot machine's top screen showed its first text, "7 7", for good).
            dst.Version++;
            return dst;
        }

        static T[] Reuse<T>(T[] dst, T[] src)
        {
            if (dst == null || dst.Length != src.Length) dst = new T[src.Length];
            Array.Copy(src, dst, src.Length);
            return dst;
        }

        public MeshData Copy()
        {
            var c = new MeshData
            {
                Vertices = (Vector3[])Vertices.Clone(), Normals = (Vector3[])Normals?.Clone(), Tangents = (Vector4[])Tangents?.Clone(),
                Colors = (Color32[])Colors?.Clone(), Bounds = Bounds,
            };
            for (int i = 0; i < 4; i++) c.Uv[i] = (Vector4[])Uv[i]?.Clone();
            c.SubMeshes = SubMeshes.ConvertAll(s => (int[])s.Clone());
            c.Topologies = new List<MeshTopology>(Topologies);
            return c;
        }

        public void RecalculateBounds()
        {
            if (Vertices.Length == 0) { Bounds = default; return; }
            Vector3 min = Vertices[0], max = Vertices[0];
            foreach (var v in Vertices) { min = Vector3.Min(min, v); max = Vector3.Max(max, v); }
            Bounds = new Bounds((min + max) * 0.5f, max - min);
        }
    }

    public sealed class NCanvasRenderer : NComponent
    {
        /// <summary>The last frame a view drew it in the scene (Scene3D.WalkCanvas, a world-space canvas's: not culled).</summary>
        public int DrawnFrame = int.MinValue / 2;
        public MeshData Mesh;
        public Material[] Materials = new Material[0];
        public Material[] PopMaterials = new Material[0];
        public Texture Texture, AlphaTexture;
        public Color Color = Color.white;
        public bool Cull, IsMask, HasPopInstruction;
        /// <summary>Its place in its canvas's last walk (absoluteDepth), -1 before one.</summary>
        public int Depth = -1;
        public Rect? Clip;
        /// <summary>Its mesh's corners in its own space, set with the mesh (RenderList leaves out a mesh wholly off the view).</summary>
        public Vector3 MeshMin, MeshMax;
        /// <summary>RenderList's screen vertices and uvs of its mesh, kept while the mesh, its place and the camera stay.</summary>
        public object ScreenCache;
        /// <summary>Scene3D.WalkCanvas's cull per view slot and what it was worked out for (world version, view stamp, box).</summary>
        internal int[] CullWv, CullVp;
        internal Vector3[] CullMin, CullMax;
        internal bool[] CullRes;
        /// <summary>Scene3D's uv copy and CPU-clipped mesh of it (fields: the weak tables' lookups were per element per camera).</summary>
        internal object UvCache, ClipCache;

        public override void CopyFrom(NComponent src, Dictionary<NObject, NObject> map)
        {
            var s = (NCanvasRenderer)src;
            Color = s.Color; Cull = s.Cull;
        }

        /// <summary>Alpha after the CanvasGroups above it (Unity's inherited alpha).</summary>
        public float InheritedAlpha => AlphaFrom(GameObject.Transform);

        int alphaFrame = int.MinValue;
        float alphaThisFrame;
        /// <summary>InheritedAlpha worked out once a frame (Scene3D walks a world canvas once per camera, and each element's
        /// alpha walked its parents' components to the root every time).</summary>
        public float InheritedAlphaThisFrame
        {
            get
            {
                int f = Clock.FrameCount;
                if (alphaFrame != f) { alphaThisFrame = AlphaFrom(GameObject.Transform); alphaFrame = f; }
                return alphaThisFrame;
            }
        }

        /// <summary>The CanvasGroups' alpha for renderers on t (InheritedAlpha from t up).</summary>
        public static float AlphaFrom(NTransform t)
        {
            float a = 1f;
            // indexed: the translated List enumerators cost a call a step (rp18)
            for (; t != null; t = t.Parent)
            {
                var comps = t.GameObject.Components;
                for (int i = 0; i < comps.Count; i++)
                    if (comps[i] is NCanvasGroup g && g.Enabled)
                    {
                        a *= g.Alpha;
                        if (g.IgnoreParentGroups) return a;
                    }
                for (int i = 0; i < comps.Count; i++)
                    if (comps[i] is NCanvas cv && cv.OverrideSorting) return a;
            }
            return a;
        }

        /// <summary>
        /// AlphaFrom worked out top-down: go's own groups, then (unless one
        /// ignores its parents or go overrides its canvas's sorting) the alpha
        /// above. The products are in another order than AlphaFrom's, so
        /// only good for telling zero from not.
        /// </summary>
        public static float AlphaBelow(NGameObject go, float above)
        {
            float a = 1f;
            var comps = go.Components;
            for (int i = 0; i < comps.Count; i++)
                if (comps[i] is NCanvasGroup g && g.Enabled)
                {
                    a *= g.Alpha;
                    if (g.IgnoreParentGroups) return a;
                }
            for (int i = 0; i < comps.Count; i++)
                if (comps[i] is NCanvas cv && cv.OverrideSorting) return a;
            return a * above;
        }

        public NCanvas Canvas
        {
            get
            {
                for (var t = GameObject.Transform; t != null; t = t.Parent)
                    foreach (var c in t.GameObject.Components)
                        if (c is NCanvas cv && !cv.Destroyed && cv.Enabled) return cv;
                return null;
            }
        }
    }

    public static class UI
    {
        /// <summary>Before rendering: fit root canvases, then let UGUI/TMP rebuild layout and meshes.</summary>
        static readonly List<NCanvas> canvases = new List<NCanvas>();

        public static void WillRender()
        {
            canvases.Clear();
            canvases.AddRange(Typed.Canvases);
            foreach (var c in canvases)
                if (c.Enabled && c.GameObject != null && c.GameObject.ActiveInHierarchy) c.FitRoot();
            canvases.Clear();
            try { Canvas.SendWillRenderCanvases(); }
            catch (Exception e) { Exceptions.Report(e, null, "Canvas.willRenderCanvases"); }
        }

        static Material defaultMaterial;

        public static Material DefaultMaterial()
        {
            if (defaultMaterial != null) return defaultMaterial;
            var m = Lifecycle.NewManaged<Material>();
            Objects.Register(m, new NObject(), "Default UI Material", persistent: true);
            MaterialState.Set(m, new MaterialState { Shader = Shaders.Find("UI/Default") });
            defaultMaterial = m;
            return m;
        }
    }

    public static partial class Icalls
    {
        // ------------------------------------------------------------ RectTransform

        static NRectTransform RT(RectTransform t) => Objects.Of(t) as NRectTransform;

        static readonly string traceRt = Environment.GetEnvironmentVariable("U360_TRACE_RT");


        // ------------------------------------------------------------ Canvas

        static NCanvas Cv(Canvas c) => Objects.Of(c) as NCanvas;

        public static void UnityEngine_UISystemProfilerApi__BeginSample(UISystemProfilerApi.SampleType type) { }
        public static void UnityEngine_UISystemProfilerApi__EndSample(UISystemProfilerApi.SampleType type) { }

        // ------------------------------------------------------------ CanvasGroup

        static NCanvasGroup CG(CanvasGroup g) => Objects.Of(g) as NCanvasGroup;

        // ------------------------------------------------------------ CanvasRenderer

        static NCanvasRenderer CR(CanvasRenderer r) => Objects.Of(r) as NCanvasRenderer;


        // UIVertex stream helpers (VertexHelper): split/merge List<T> streams.
        public static void UnityEngine_CanvasRenderer__SplitUIVertexStreamsInternal(object verts, object positions, object colors, object uv0S, object uv1S, object uv2S, object uv3S, object normals, object tangents)
        {
            var v = (List<UIVertex>)verts;
            var p = (List<Vector3>)positions; var c = (List<Color32>)colors; var u0 = (List<Vector2>)uv0S; var u1 = (List<Vector2>)uv1S;
            var u2 = (List<Vector2>)uv2S; var u3 = (List<Vector2>)uv3S; var n = (List<Vector3>)normals; var t = (List<Vector4>)tangents;
            p.Clear(); c.Clear(); u0.Clear(); u1.Clear(); u2.Clear(); u3.Clear(); n.Clear(); t.Clear();
            foreach (var x in v) { p.Add(x.position); c.Add(x.color); u0.Add(x.uv0); u1.Add(x.uv1); u2.Add(x.uv2); u3.Add(x.uv3); n.Add(x.normal); t.Add(x.tangent); }
        }
        public static void UnityEngine_CanvasRenderer__SplitIndicesStreamsInternal(object verts, object indices)
        {
            var v = (List<UIVertex>)verts; var i = (List<int>)indices;
            i.Clear();
            for (int k = 0; k < v.Count; k++) i.Add(k);
        }
        public static void UnityEngine_CanvasRenderer__CreateUIVertexStreamInternal(object verts, object positions, object colors, object uv0S, object uv1S, object uv2S, object uv3S, object normals, object tangents, object indices)
        {
            var v = (List<UIVertex>)verts;
            var p = (List<Vector3>)positions; var c = (List<Color32>)colors; var u0 = (List<Vector2>)uv0S; var u1 = (List<Vector2>)uv1S;
            var u2 = (List<Vector2>)uv2S; var u3 = (List<Vector2>)uv3S; var n = (List<Vector3>)normals; var t = (List<Vector4>)tangents; var ind = (List<int>)indices;
            v.Clear();
            foreach (int k in ind)
            {
                var x = new UIVertex
                {
                    position = p[k], color = k < c.Count ? c[k] : (Color32)Color.white, uv0 = k < u0.Count ? u0[k] : Vector2.zero, uv1 = k < u1.Count ? u1[k] : Vector2.zero,
                    uv2 = k < u2.Count ? u2[k] : Vector2.zero, uv3 = k < u3.Count ? u3[k] : Vector2.zero,
                    normal = k < n.Count ? n[k] : Vector3.back, tangent = k < t.Count ? t[k] : new Vector4(1, 0, 0, -1),
                };
                v.Add(x);
            }
        }

        // ------------------------------------------------------------ Mesh

        static MeshData MD(Mesh m) => MeshData.Of(m);

        public static void UnityEngine_Mesh__Internal_Create(Mesh mono)
        {
            if (Objects.Of(mono) == null) Objects.Register(mono, new NObject(), "");
            MD(mono);
        }
        public static void UnityEngine_Mesh__get_bounds_Injected(IntPtr self, out Bounds ret) => ret = MD(Bind.Obj<Mesh>(self))?.Bounds ?? default;
        public static void UnityEngine_Mesh__set_bounds_Injected(IntPtr self, ref Bounds value) { var d = MD(Bind.Obj<Mesh>(self)); if (d != null) d.Bounds = value; }

        /// <summary>Element i of a vector array as a Vector4, without boxing.</summary>
        static Vector4 At(Array values, int i) => values switch
        {
            Vector3[] a3 => a3[i],
            Vector2[] a2 => new Vector4(a2[i].x, a2[i].y, 0, 0),
            Vector4[] a4 => a4[i],
            float[] f => new Vector4(f[i], 0, 0, 0),
            _ => V4(values.GetValue(i)),
        };

        static Vector4 V4(object o)
        {
            switch (o)
            {
                case Vector2 v2: return new Vector4(v2.x, v2.y, 0, 0);
                case Vector3 v3: return new Vector4(v3.x, v3.y, v3.z, 0);
                case Vector4 v4: return v4;
                case float f: return new Vector4(f, 0, 0, 0);
                default: return default;
            }
        }




        static int[] Indices(Mesh self, int submesh)
        {
            var d = MD(self);
            if (d != null && submesh < 0)
            {
                var all = new List<int>();
                foreach (var sm in d.SubMeshes) all.AddRange(sm);
                return all.ToArray();
            }
            return d != null && submesh >= 0 && submesh < d.SubMeshes.Count ? d.SubMeshes[submesh] : new int[0];
        }
    }
}
