using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;
using UObject = UnityEngine.Object;

#pragma warning disable CS0162, CS0168, CS0219, CS8321
namespace Unity360.Engine
{
    public static unsafe partial class Icalls
    {
        public static void L_UnityEngine_RectTransform__INTERNAL_get_rect(RectTransform self, out Rect value) => value = RT(self)?.Rect ?? default;

        public static void L_UnityEngine_RectTransform__INTERNAL_get_anchorMin(RectTransform self, out Vector2 value) => value = RT(self)?.AnchorMin ?? default;

        public static void L_UnityEngine_RectTransform__INTERNAL_set_anchorMin(RectTransform self, ref Vector2 value) { var t = RT(self); var v = value; t?.Change(() => t.AnchorMin = v); }

        public static void L_UnityEngine_RectTransform__INTERNAL_get_anchorMax(RectTransform self, out Vector2 value) => value = RT(self)?.AnchorMax ?? default;

        public static void L_UnityEngine_RectTransform__INTERNAL_set_anchorMax(RectTransform self, ref Vector2 value) { var t = RT(self); var v = value; t?.Change(() => t.AnchorMax = v); }

        public static void L_UnityEngine_RectTransform__INTERNAL_get_anchoredPosition(RectTransform self, out Vector2 value) => value = RT(self)?.AnchoredPosition ?? default;

        public static void L_UnityEngine_RectTransform__INTERNAL_set_anchoredPosition(RectTransform self, ref Vector2 value) { var t = RT(self); if (t != null) t.AnchoredPosition = value; }

        public static void L_UnityEngine_RectTransform__INTERNAL_get_sizeDelta(RectTransform self, out Vector2 value) => value = RT(self)?.SizeDelta ?? default;

        public static void L_UnityEngine_RectTransform__INTERNAL_set_sizeDelta(RectTransform self, ref Vector2 value)
        {
            var t = RT(self); var v = value;
            if (traceRt != null && t?.GameObject?.Name == traceRt) Log.Line($"TRACE rt {traceRt} sizeDelta {t.SizeDelta} -> {v} frame {Clock.FrameCount} {Environment.StackTrace}");
            t?.Change(() => t.SizeDelta = v);
        }

        public static void L_UnityEngine_RectTransform__INTERNAL_get_pivot(RectTransform self, out Vector2 value) => value = RT(self)?.Pivot ?? default;

        public static void L_UnityEngine_RectTransform__INTERNAL_set_pivot(RectTransform self, ref Vector2 value)
        {
            // Changing the pivot keeps anchoredPosition (the rect moves around the new pivot).
            var t = RT(self); var v = value; t?.Change(() => t.Pivot = v);
        }

        public static UObject L_UnityEngine_RectTransform__get_drivenByObject(RectTransform self) => null;

        public static void L_UnityEngine_RectTransform__set_drivenByObject(RectTransform self, UObject value) { }

        public static DrivenTransformProperties L_UnityEngine_RectTransform__get_drivenProperties(RectTransform self) => 0;

        public static void L_UnityEngine_RectTransform__set_drivenProperties(RectTransform self, DrivenTransformProperties value) { }

        public static void L_UnityEngine_RectTransform__ForceUpdateRectTransforms(RectTransform self) { }

        public static bool L_UnityEngine_RectTransformUtility__INTERNAL_CALL_RectangleContainsScreenPoint(RectTransform rect, ref Vector2 screenPoint, Camera cam)
        {
            var t = RT(rect);
            if (t == null) return false;
            var c = Objects.Of(cam) as NCamera;
            var r = t.Rect;
            var m = t.LocalToWorld;
            Vector3 world;
            if (c == null) world = new Vector3(screenPoint.x, screenPoint.y, 0);
            else { var sp = new Vector3(screenPoint.x, screenPoint.y, 0); L_UnityEngine_Camera__INTERNAL_CALL_ScreenToWorldPoint(cam, ref sp, out world); }
            MathX.Invert(m, out var inv);
            var local = inv.MultiplyPoint3x4(world);
            return r.Contains(new Vector2(local.x, local.y));
        }

        public static void L_UnityEngine_RectTransformUtility__INTERNAL_CALL_PixelAdjustPoint(ref Vector2 point, Transform elementTransform, Canvas canvas, out Vector2 value) => value = point;

        public static void L_UnityEngine_RectTransformUtility__INTERNAL_CALL_PixelAdjustRect(RectTransform rectTransform, Canvas canvas, out Rect value) => value = RT(rectTransform)?.Rect ?? default;

        public static RenderMode L_UnityEngine_Canvas__get_renderMode(Canvas self) => Cv(self)?.Mode ?? 0;

        public static void L_UnityEngine_Canvas__set_renderMode(Canvas self, RenderMode value) { var c = Cv(self); if (c != null) c.Mode = value; }

        public static bool L_UnityEngine_Canvas__get_isRootCanvas(Canvas self) => Cv(self)?.IsRoot ?? true;

        public static Canvas L_UnityEngine_Canvas__get_rootCanvas(Canvas self) => (Canvas)(Cv(self)?.Root.Managed ?? self);

        public static Camera L_UnityEngine_Canvas__get_worldCamera(Canvas self) => Cv(self)?.WorldCamera;

        public static void L_UnityEngine_Canvas__set_worldCamera(Canvas self, Camera value) { var c = Cv(self); if (c != null) c.WorldCamera = value; }

        public static void L_UnityEngine_Canvas__INTERNAL_get_pixelRect(Canvas self, out Rect value)
        {
            var c = Cv(self);
            var cam = c != null && c.Mode == RenderMode.ScreenSpaceCamera ? Objects.Of(c.WorldCamera) as NCamera : null;
            value = cam != null ? cam.PixelRect : new Rect(0, 0, ScreenWidth, ScreenHeight);
        }

        public static float L_UnityEngine_Canvas__get_scaleFactor(Canvas self) => Cv(self)?.ScaleFactor ?? 1f;

        public static void L_UnityEngine_Canvas__set_scaleFactor(Canvas self, float value) { var c = Cv(self); if (c != null) c.ScaleFactor = value; }

        public static float L_UnityEngine_Canvas__get_referencePixelsPerUnit(Canvas self) => Cv(self)?.ReferencePixelsPerUnit ?? 100f;

        public static void L_UnityEngine_Canvas__set_referencePixelsPerUnit(Canvas self, float value) { var c = Cv(self); if (c != null) c.ReferencePixelsPerUnit = value; }

        public static bool L_UnityEngine_Canvas__get_pixelPerfect(Canvas self) => Cv(self)?.PixelPerfect ?? false;

        public static void L_UnityEngine_Canvas__set_pixelPerfect(Canvas self, bool value) { var c = Cv(self); if (c != null) c.PixelPerfect = value; }

        public static bool L_UnityEngine_Canvas__get_overridePixelPerfect(Canvas self) => Cv(self)?.OverridePixelPerfect ?? false;

        public static void L_UnityEngine_Canvas__set_overridePixelPerfect(Canvas self, bool value) { var c = Cv(self); if (c != null) c.OverridePixelPerfect = value; }

        public static float L_UnityEngine_Canvas__get_planeDistance(Canvas self) => Cv(self)?.PlaneDistance ?? 100f;

        public static void L_UnityEngine_Canvas__set_planeDistance(Canvas self, float value) { var c = Cv(self); if (c != null) c.PlaneDistance = value; }

        public static bool L_UnityEngine_Canvas__get_overrideSorting(Canvas self) => Cv(self)?.OverrideSorting ?? false;

        public static void L_UnityEngine_Canvas__set_overrideSorting(Canvas self, bool value) { var c = Cv(self); if (c != null) c.OverrideSorting = value; }

        public static int L_UnityEngine_Canvas__get_sortingOrder(Canvas self) => Cv(self)?.SortingOrder ?? 0;

        public static void L_UnityEngine_Canvas__set_sortingOrder(Canvas self, int value) { var c = Cv(self); if (c != null) c.SortingOrder = value; }

        public static int L_UnityEngine_Canvas__get_sortingLayerID(Canvas self) => Cv(self)?.SortingLayerID ?? 0;

        public static void L_UnityEngine_Canvas__set_sortingLayerID(Canvas self, int value) { var c = Cv(self); if (c != null) c.SortingLayerID = value; }

        public static string L_UnityEngine_Canvas__get_sortingLayerName(Canvas self) => SortingLayers.Name(Cv(self)?.SortingLayerID ?? 0);

        public static void L_UnityEngine_Canvas__set_sortingLayerName(Canvas self, string value) { var c = Cv(self); if (c != null && SortingLayers.TryId(value, out int id)) c.SortingLayerID = id; }

        public static int L_UnityEngine_Canvas__get_cachedSortingLayerValue(Canvas self) => SortingLayers.Index(Cv(self)?.SortingLayerID ?? 0);

        public static int L_UnityEngine_Canvas__get_targetDisplay(Canvas self) => Cv(self)?.TargetDisplay ?? 0;

        public static void L_UnityEngine_Canvas__set_targetDisplay(Canvas self, int value) { var c = Cv(self); if (c != null) c.TargetDisplay = value; }

        public static AdditionalCanvasShaderChannels L_UnityEngine_Canvas__get_additionalShaderChannels(Canvas self) => Cv(self)?.Channels ?? 0;

        public static void L_UnityEngine_Canvas__set_additionalShaderChannels(Canvas self, AdditionalCanvasShaderChannels value) { var c = Cv(self); if (c != null) c.Channels = value; }

        public static int L_UnityEngine_Canvas__get_renderOrder(Canvas self) => 0;

        public static Material L_UnityEngine_Canvas__GetDefaultCanvasMaterial() => UI.DefaultMaterial();

        public static Material L_UnityEngine_Canvas__GetETC1SupportedCanvasMaterial() => UI.DefaultMaterial();

        public static Material L_UnityEngine_Canvas__GetDefaultCanvasTextMaterial() => UI.DefaultMaterial();

        public static void L_UnityEngine_UISystemProfilerApi__AddMarker(string name, UObject obj) { }

        public static float L_UnityEngine_CanvasGroup__get_alpha(CanvasGroup self) => CG(self)?.Alpha ?? 1f;

        public static void L_UnityEngine_CanvasGroup__set_alpha(CanvasGroup self, float value) { var g = CG(self); if (g != null) g.Alpha = value; }

        public static bool L_UnityEngine_CanvasGroup__get_interactable(CanvasGroup self) => CG(self)?.Interactable ?? true;

        public static void L_UnityEngine_CanvasGroup__set_interactable(CanvasGroup self, bool value) { var g = CG(self); if (g != null) g.Interactable = value; }

        public static bool L_UnityEngine_CanvasGroup__get_blocksRaycasts(CanvasGroup self) => CG(self)?.BlocksRaycasts ?? true;

        public static void L_UnityEngine_CanvasGroup__set_blocksRaycasts(CanvasGroup self, bool value) { var g = CG(self); if (g != null) g.BlocksRaycasts = value; }

        public static bool L_UnityEngine_CanvasGroup__get_ignoreParentGroups(CanvasGroup self) => CG(self)?.IgnoreParentGroups ?? false;

        public static void L_UnityEngine_CanvasGroup__set_ignoreParentGroups(CanvasGroup self, bool value) { var g = CG(self); if (g != null) g.IgnoreParentGroups = value; }

        public static void L_UnityEngine_CanvasRenderer__INTERNAL_CALL_SetColor(CanvasRenderer self, ref Color color) { var r = CR(self); if (r != null) r.Color = color; }

        public static void L_UnityEngine_CanvasRenderer__INTERNAL_CALL_GetColor(CanvasRenderer self, out Color value) => value = CR(self)?.Color ?? Color.white;

        public static float L_UnityEngine_CanvasRenderer__GetAlpha(CanvasRenderer self) => CR(self)?.Color.a ?? 1f;

        public static void L_UnityEngine_CanvasRenderer__SetAlpha(CanvasRenderer self, float alpha) { var r = CR(self); if (r != null) { var c = r.Color; c.a = alpha; r.Color = c; } }

        public static bool L_UnityEngine_CanvasRenderer__get_isMask(CanvasRenderer self) => CR(self)?.IsMask ?? false;

        public static void L_UnityEngine_CanvasRenderer__set_isMask(CanvasRenderer self, bool value) { var r = CR(self); if (r != null) r.IsMask = value; }

        public static void L_UnityEngine_CanvasRenderer__INTERNAL_CALL_EnableRectClipping(CanvasRenderer self, ref Rect rect) { var r = CR(self); if (r != null) r.Clip = rect; }

        public static void L_UnityEngine_CanvasRenderer__DisableRectClipping(CanvasRenderer self) { var r = CR(self); if (r != null) r.Clip = null; }

        public static bool L_UnityEngine_CanvasRenderer__get_hasRectClipping(CanvasRenderer self) => CR(self)?.Clip.HasValue ?? false;

        public static bool L_UnityEngine_CanvasRenderer__get_hasPopInstruction(CanvasRenderer self) => CR(self)?.HasPopInstruction ?? false;

        public static void L_UnityEngine_CanvasRenderer__set_hasPopInstruction(CanvasRenderer self, bool value) { var r = CR(self); if (r != null) r.HasPopInstruction = value; }

        public static int L_UnityEngine_CanvasRenderer__get_materialCount(CanvasRenderer self) => CR(self)?.Materials.Length ?? 0;

        public static void L_UnityEngine_CanvasRenderer__set_materialCount(CanvasRenderer self, int value) { var r = CR(self); if (r != null) Array.Resize(ref r.Materials, Math.Max(0, value)); }

        public static void L_UnityEngine_CanvasRenderer__SetMaterial(CanvasRenderer self, Material material, int index)
        {
            var r = CR(self);
            if (r == null || index < 0) return;
            if (index >= r.Materials.Length) Array.Resize(ref r.Materials, index + 1);
            r.Materials[index] = material;
        }

        public static Material L_UnityEngine_CanvasRenderer__GetMaterial(CanvasRenderer self, int index) { var r = CR(self); return r != null && index >= 0 && index < r.Materials.Length ? r.Materials[index] : null; }

        public static int L_UnityEngine_CanvasRenderer__get_popMaterialCount(CanvasRenderer self) => CR(self)?.PopMaterials.Length ?? 0;

        public static void L_UnityEngine_CanvasRenderer__set_popMaterialCount(CanvasRenderer self, int value) { var r = CR(self); if (r != null) Array.Resize(ref r.PopMaterials, Math.Max(0, value)); }

        public static void L_UnityEngine_CanvasRenderer__SetPopMaterial(CanvasRenderer self, Material material, int index)
        {
            var r = CR(self);
            if (r == null || index < 0) return;
            if (index >= r.PopMaterials.Length) Array.Resize(ref r.PopMaterials, index + 1);
            r.PopMaterials[index] = material;
        }

        public static Material L_UnityEngine_CanvasRenderer__GetPopMaterial(CanvasRenderer self, int index) { var r = CR(self); return r != null && index >= 0 && index < r.PopMaterials.Length ? r.PopMaterials[index] : null; }

        public static void L_UnityEngine_CanvasRenderer__SetTexture(CanvasRenderer self, Texture texture) { var r = CR(self); if (r != null) r.Texture = texture; }

        public static void L_UnityEngine_CanvasRenderer__SetAlphaTexture(CanvasRenderer self, Texture texture) { var r = CR(self); if (r != null) r.AlphaTexture = texture; }

        static readonly string traceSetMesh = Environment.GetEnvironmentVariable("U360_TRACE_SETMESH");
        // U360_TRACE_SETMESH=@count (PC): canvas mesh uploads per object, and how many came from TextMesh Pro's full
        // regeneration (GenerateTextMesh on the stack), every 300 frames
        static readonly Dictionary<string, int[]> setMeshCounts = new Dictionary<string, int[]>();
        static int setMeshFrame, stacksShown;
        static void CountSetMesh(string name)
        {
            if (!setMeshCounts.TryGetValue(name, out var c)) setMeshCounts[name] = c = new int[2];
            c[0]++;
            if (new System.Diagnostics.StackTrace().ToString().Contains("GenerateTextMesh")) c[1]++;
            if (Clock.FrameCount / 300 != setMeshFrame)
            {
                setMeshFrame = Clock.FrameCount / 300;
                var l = new List<KeyValuePair<string, int[]>>(setMeshCounts);
                l.Sort((a, b) => b.Value[0].CompareTo(a.Value[0]));
                var sb = new System.Text.StringBuilder($"SETMESHES f{Clock.FrameCount}:");
                for (int i = 0; i < l.Count && i < 20; i++) sb.Append($" {l[i].Key} {l[i].Value[0]}/{l[i].Value[1]};");
                Log.Line(sb.ToString());
                setMeshCounts.Clear();
            }
        }

        public static void L_UnityEngine_CanvasRenderer__SetMesh(CanvasRenderer self, Mesh mesh)
        {
            var r = CR(self);
            if (r == null) return;
            var src = MeshData.Of(mesh);
            r.Mesh = src == null ? null : src.CopyInto(r.Mesh);
            if (traceSetMesh == "@count") CountSetMesh(r.Name);
            else if (traceSetMesh != null && traceSetMesh.StartsWith("@stack:") && r.Name == traceSetMesh.Substring(7) && Clock.FrameCount > 1300 && stacksShown < 3)
            { stacksShown++; Log.Line($"SETMESH stack {r.Name} f{Clock.FrameCount}: {new System.Diagnostics.StackTrace()}"); }
            else if (traceSetMesh != null && r.Name.Contains(traceSetMesh))
                Log.Line($"SETMESH {r.Name}: src verts {src?.Vertices.Length} uv0 {(src?.Uv[0] == null ? "null" : src.Uv[0].Length + " first " + src.Uv[0][0] + " third " + (src.Uv[0].Length > 2 ? src.Uv[0][2].ToString() : ""))}; copy uv0 {(r.Mesh?.Uv[0] == null ? "null" : r.Mesh.Uv[0][0].ToString())} frame {Clock.FrameCount}");
            if (r.Mesh != null && r.Mesh.Vertices.Length > 0)
            {
                var vs = r.Mesh.Vertices;
                Vector3 min = vs[0], max = vs[0];
                for (int i = 1; i < vs.Length; i++) { min = Vector3.Min(min, vs[i]); max = Vector3.Max(max, vs[i]); }
                r.MeshMin = min; r.MeshMax = max;
            }
        }

        public static void L_UnityEngine_CanvasRenderer__Clear(CanvasRenderer self) { var r = CR(self); if (r != null) { r.Mesh = null; r.Materials = new Material[0]; r.Texture = null; } }

        public static bool L_UnityEngine_CanvasRenderer__get_cull(CanvasRenderer self) => CR(self)?.Cull ?? false;

        public static void L_UnityEngine_CanvasRenderer__set_cull(CanvasRenderer self, bool value) { var r = CR(self); if (r != null) r.Cull = value; }

        public static int L_UnityEngine_CanvasRenderer__get_absoluteDepth(CanvasRenderer self) => RenderList.DepthOf(CR(self));

        public static int L_UnityEngine_CanvasRenderer__get_relativeDepth(CanvasRenderer self) => RenderList.DepthOf(CR(self));

        public static bool L_UnityEngine_CanvasRenderer__get_hasMoved(CanvasRenderer self) => false;

        public static int L_UnityEngine_Mesh__get_vertexCount(Mesh self) => MD(self)?.Vertices.Length ?? 0;

        public static int L_UnityEngine_Mesh__get_subMeshCount(Mesh self) => MD(self)?.SubMeshes.Count ?? 0;

        public static void L_UnityEngine_Mesh__set_subMeshCount(Mesh self, int value)
        {
            var d = MD(self);
            if (d == null) return;
            while (d.SubMeshes.Count < value) { d.SubMeshes.Add(Array.Empty<int>()); d.Topologies.Add(MeshTopology.Triangles); }
            while (d.SubMeshes.Count > Math.Max(1, value)) { d.SubMeshes.RemoveAt(d.SubMeshes.Count - 1); d.Topologies.RemoveAt(d.Topologies.Count - 1); }
        }

        public static bool L_UnityEngine_Mesh__get_isReadable(Mesh self) => true;

        public static bool L_UnityEngine_Mesh__get_canAccess(Mesh self) => true;

        public static int L_UnityEngine_Mesh__get_vertexBufferCount(Mesh self) => 1;

        public static UnityEngine.Rendering.IndexFormat L_UnityEngine_Mesh__get_indexFormat(Mesh self) => UnityEngine.Rendering.IndexFormat.UInt16;

        public static void L_UnityEngine_Mesh__set_indexFormat(Mesh self, UnityEngine.Rendering.IndexFormat value) { }

        public static int L_UnityEngine_Mesh__get_blendShapeCount(Mesh self) => 0;

        public static void L_UnityEngine_Mesh__ClearImpl(Mesh self, bool keepVertexLayout)
        {
            var d = MD(self);
            if (d == null) return;
            if (d.Vertices.Length > 0) d.SpareVertices = d.Vertices;
            if (d.Normals != null && d.Normals.Length > 0) d.SpareNormals = d.Normals;
            if (d.Tangents != null && d.Tangents.Length > 0) d.SpareTangents = d.Tangents;
            if (d.Colors != null && d.Colors.Length > 0) d.SpareColors = d.Colors;
            for (int i = 0; i < 4; i++) if (d.Uv[i] != null && d.Uv[i].Length > 0) d.SpareUv[i] = d.Uv[i];
            if (d.SubMeshes.Count > 0 && d.SubMeshes[0].Length > 0) d.SpareIndices = d.SubMeshes[0];
            d.Vertices = Array.Empty<Vector3>(); d.Normals = null; d.Tangents = null; d.Colors = null;
            for (int i = 0; i < 4; i++) d.Uv[i] = null;
            d.SubMeshes.Clear(); d.SubMeshes.Add(Array.Empty<int>());
            d.Topologies.Clear(); d.Topologies.Add(MeshTopology.Triangles);
            d.Bounds = default;
        }

        public static void L_UnityEngine_Mesh__RecalculateBoundsImpl(Mesh self) => MD(self)?.RecalculateBounds();

        public static void L_UnityEngine_Mesh__RecalculateNormalsImpl(Mesh self) { }

        public static void L_UnityEngine_Mesh__RecalculateTangentsImpl(Mesh self) { }

        public static void L_UnityEngine_Mesh__MarkDynamicImpl(Mesh self) { }

        public static void L_UnityEngine_Mesh__UploadMeshDataImpl(Mesh self, bool markNoLogerReadable) { }

        public static MeshTopology L_UnityEngine_Mesh__GetTopologyImpl(Mesh self, int submesh) { var d = MD(self); return d != null && submesh >= 0 && submesh < d.Topologies.Count ? d.Topologies[submesh] : MeshTopology.Triangles; }









        public static void L_UnityEngine_Mesh__SetIndicesImpl(Mesh self, int submesh, MeshTopology topology, Array indices, int arraySize, bool calculateBounds, int baseVertex)
        {
            var d = MD(self);
            if (d == null) return;
            // submesh -1 (Mesh.triangles): the whole mesh becomes one submesh.
            if (submesh < 0) { L_UnityEngine_Mesh__set_subMeshCount(self, 1); submesh = 0; }
            L_UnityEngine_Mesh__set_subMeshCount(self, Math.Max(d.SubMeshes.Count, submesh + 1));
            int n = indices == null ? 0 : Math.Min(arraySize, indices.Length);
            var old = submesh < d.SubMeshes.Count ? d.SubMeshes[submesh] : null;
            var a = MeshData.Take(old, ref d.SpareIndices, n);
            if (indices is int[] ii) for (int i = 0; i < n; i++) a[i] = ii[i] + baseVertex;
            else if (indices is ushort[] us) for (int i = 0; i < n; i++) a[i] = us[i] + baseVertex;
            else for (int i = 0; i < n; i++) a[i] = Convert.ToInt32(indices.GetValue(i)) + baseVertex;
            d.SubMeshes[submesh] = a;
            d.Topologies[submesh] = topology;
            if (calculateBounds) d.RecalculateBounds();
        }

        public static int[] L_UnityEngine_Mesh__GetTrianglesImpl(Mesh self, int submesh, bool applyBaseVertex) => (int[])Indices(self, submesh).Clone();

        public static int[] L_UnityEngine_Mesh__GetIndicesImpl(Mesh self, int submesh, bool applyBaseVertex) => (int[])Indices(self, submesh).Clone();

        public static void L_UnityEngine_Mesh__GetTrianglesNonAllocImpl(Mesh self, Array values, int submesh, bool applyBaseVertex)
        {
            var s = Indices(self, submesh);
            for (int i = 0; i < s.Length && i < values.Length; i++) values.SetValue(s[i], i);
        }

        public static void L_UnityEngine_Mesh__GetIndicesNonAllocImpl(Mesh self, Array values, int submesh, bool applyBaseVertex) => L_UnityEngine_Mesh__GetTrianglesNonAllocImpl(self, values, submesh, applyBaseVertex);

        public static uint L_UnityEngine_Mesh__GetIndexStartImpl(Mesh self, int submesh) => 0;

        public static uint L_UnityEngine_Mesh__GetIndexCountImpl(Mesh self, int submesh) => (uint)Indices(self, submesh).Length;

        public static uint L_UnityEngine_Mesh__GetBaseVertexImpl(Mesh self, int submesh) => 0;

    }
}
