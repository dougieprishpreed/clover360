using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Bindings;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UObject = UnityEngine.Object;

namespace Unity360.Engine
{
    // Unity 6 engine methods of Camera (3D matrices), Shader/Material keywords and creation,
    // RenderTexture, CommandBuffer (recorded for the render list), GraphicsFormatUtility,
    // Resources and the legacy Input axes.
    public static unsafe partial class Icalls
    {
        static NCamera Cam6(IntPtr p) => Objects.At(p) as NCamera;

        // ------------------------------------------------------------ Camera

        public static int UnityEngine_Camera__GetAllCamerasCount() => LiveCameras().Count;
        public static int UnityEngine_Camera__GetAllCamerasImpl_Injected(Camera[] cam)
        {
            var l = LiveCameras();
            int n = Math.Min(l.Count, cam?.Length ?? 0);
            for (int i = 0; i < n; i++) cam[i] = (Camera)l[i].Managed;
            return n;
        }
        public static RenderingPath UnityEngine_Camera__get_actualRenderingPath_Injected(IntPtr self) => RenderingPath.Forward;
        public static bool UnityEngine_Camera__get_allowHDR_Injected(IntPtr self) => false;
        public static bool UnityEngine_Camera__get_allowDynamicResolution_Injected(IntPtr self) => false;
        public static int UnityEngine_Camera__get_eventMask_Injected(IntPtr self) => Cam6(self)?.CullingMask ?? -1;
        public static CameraType UnityEngine_Camera__get_cameraType_Injected(IntPtr self) => CameraType.Game;
        public static DepthTextureMode UnityEngine_Camera__get_depthTextureMode_Injected(IntPtr self) => Cam6(self)?.DepthMode ?? DepthTextureMode.None;
        public static void UnityEngine_Camera__set_depthTextureMode_Injected(IntPtr self, DepthTextureMode value) { var c = Cam6(self); if (c != null) c.DepthMode = value; }
        public static bool UnityEngine_Camera__get_usePhysicalProperties_Injected(IntPtr self) => false;
        public static void UnityEngine_Camera__set_usePhysicalProperties_Injected(IntPtr self, bool value) { }
        public static int UnityEngine_Camera__get_targetDisplay_Injected(IntPtr self) => 0;
        public static void UnityEngine_Camera__set_projectionMatrix_Injected(IntPtr self, ref Matrix4x4 value) { var c = Cam6(self); if (c != null) c.ProjectionOverride = value; }
        public static void UnityEngine_Camera__set_nonJitteredProjectionMatrix_Injected(IntPtr self, ref Matrix4x4 value) { }
        public static void UnityEngine_Camera__get_nonJitteredProjectionMatrix_Injected(IntPtr self, out Matrix4x4 ret) => ret = Cam6(self)?.Projection ?? Matrix4x4.identity;
        public static void UnityEngine_Camera__set_useJitteredProjectionMatrixForTransparentRendering_Injected(IntPtr self, bool value) { }
        public static void UnityEngine_Camera__ResetProjectionMatrix_Injected(IntPtr self) { var c = Cam6(self); if (c != null) c.ProjectionOverride = null; }
        public static void UnityEngine_Camera__get_projectionMatrix_Injected(IntPtr self, out Matrix4x4 ret) => ret = Cam6(self)?.Projection ?? Matrix4x4.identity;
        public static void UnityEngine_Camera__get_worldToCameraMatrix_Injected(IntPtr self, out Matrix4x4 ret) => ret = Cam6(self)?.WorldToCamera ?? Matrix4x4.identity;
        public static void UnityEngine_Camera__get_cameraToWorldMatrix_Injected(IntPtr self, out Matrix4x4 ret)
        {
            ret = Matrix4x4.identity;
            var c = Cam6(self);
            if (c != null) MathX.Invert(c.WorldToCamera, out ret);
        }
        public static void UnityEngine_Camera__WorldToViewportPoint_Injected(IntPtr self, ref Vector3 position, Camera.MonoOrStereoscopicEye eye, out Vector3 ret)
            => ret = Cam6(self)?.WorldToViewport(position) ?? default;
        public static void UnityEngine_Camera__ViewportToWorldPoint_Injected(IntPtr self, ref Vector3 position, Camera.MonoOrStereoscopicEye eye, out Vector3 ret)
            => ret = Cam6(self)?.ViewportToWorld(position) ?? default;
        public static void UnityEngine_Camera__WorldToScreenPoint_Injected(IntPtr self, ref Vector3 position, Camera.MonoOrStereoscopicEye eye, out Vector3 ret)
        {
            var c = Cam6(self);
            if (c == null) { ret = default; return; }
            var v = c.WorldToViewport(position);
            var r = c.PixelRect;
            ret = new Vector3(r.x + v.x * r.width, r.y + v.y * r.height, v.z);
        }
        public static void UnityEngine_Camera__ScreenToWorldPoint_Injected(IntPtr self, ref Vector3 position, Camera.MonoOrStereoscopicEye eye, out Vector3 ret)
        {
            var c = Cam6(self);
            if (c == null) { ret = default; return; }
            var r = c.PixelRect;
            ret = c.ViewportToWorld(new Vector3(r.width > 0 ? (position.x - r.x) / r.width : 0, r.height > 0 ? (position.y - r.y) / r.height : 0, position.z));
        }
        public static void UnityEngine_Camera__ScreenToViewportPoint_Injected(IntPtr self, ref Vector3 position, out Vector3 ret)
        {
            var r = Cam6(self)?.PixelRect ?? new Rect(0, 0, ScreenWidth, ScreenHeight);
            ret = new Vector3(r.width > 0 ? (position.x - r.x) / r.width : 0, r.height > 0 ? (position.y - r.y) / r.height : 0, position.z);
        }
        public static void UnityEngine_Camera__ViewportToScreenPoint_Injected(IntPtr self, ref Vector3 position, out Vector3 ret)
        {
            var r = Cam6(self)?.PixelRect ?? new Rect(0, 0, ScreenWidth, ScreenHeight);
            ret = new Vector3(r.x + position.x * r.width, r.y + position.y * r.height, position.z);
        }
        public static void UnityEngine_Camera__ViewportPointToRay_Injected(IntPtr self, ref Vector2 pos, Camera.MonoOrStereoscopicEye eye, out Ray ret)
        {
            var c = Cam6(self);
            if (c == null) { ret = default; return; }
            // the last ray of this camera again while its transform, lens and the point stay: every running diegetic menu
            // element asks for the same aim ray each frame (2.6% of a room frame in host_native_lhs, rp10)
            var tr = c.GameObject?.Transform;
            int ver = tr?.WorldVersion ?? -1;
            float aspect = c.Aspect;
            if (c.RayVer == ver && c.RayPos == pos && c.RayFov == c.Fov && c.RayNear == c.Near && c.RayAspect == aspect && c.RayOrtho == c.Ortho && c.RaySize == c.OrthoSize && ver >= 0)
            { ret = c.RayLast; return; }
            var a = c.ViewportToWorld(new Vector3(pos.x, pos.y, c.Near));
            var b = c.ViewportToWorld(new Vector3(pos.x, pos.y, c.Near + 1f));
            ret = new Ray(a, (b - a).normalized);
            c.RayVer = ver; c.RayPos = pos; c.RayFov = c.Fov; c.RayNear = c.Near; c.RayAspect = aspect; c.RayOrtho = c.Ortho; c.RaySize = c.OrthoSize; c.RayLast = ret;
        }
        public static void UnityEngine_Camera__ScreenPointToRay_Injected(IntPtr self, ref Vector2 pos, Camera.MonoOrStereoscopicEye eye, out Ray ret)
        {
            var c = Cam6(self);
            if (c == null) { ret = default; return; }
            var r = c.PixelRect;
            var vp = new Vector2(r.width > 0 ? (pos.x - r.x) / r.width : 0, r.height > 0 ? (pos.y - r.y) / r.height : 0);
            UnityEngine_Camera__ViewportPointToRay_Injected(self, ref vp, eye, out ret);
        }
        public static IntPtr UnityEngine_Camera__get_currentInternal_Injected() => Objects.Ret(RenderList.Current);
        public static void UnityEngine_Camera__SetupCurrent_Injected(IntPtr cur) { }
        public static IntPtr UnityEngine_Camera__get_main_Injected() => Objects.Ret(L_UnityEngine_Camera__get_main());
        public static bool UnityEngine_Camera__get_stereoEnabled_Injected(IntPtr self) => false;
        public static StereoTargetEyeMask UnityEngine_Camera__get_stereoTargetEyeInternal_Injected(IntPtr self) => StereoTargetEyeMask.None;
        public static Camera.MonoOrStereoscopicEye UnityEngine_Camera__get_stereoActiveEye_Injected(IntPtr self) => Camera.MonoOrStereoscopicEye.Mono;
        public static void UnityEngine_Camera__GetStereoNonJitteredProjectionMatrix_Injected(IntPtr self, Camera.StereoscopicEye eye, out Matrix4x4 ret) => ret = Cam6(self)?.Projection ?? Matrix4x4.identity;
        public static void UnityEngine_Camera__CopyStereoDeviceProjectionMatrixToNonJittered_Injected(IntPtr self, Camera.StereoscopicEye eye) { }
        public static void UnityEngine_Camera__GetStereoProjectionMatrix_Injected(IntPtr self, Camera.StereoscopicEye eye, out Matrix4x4 ret) => ret = Cam6(self)?.Projection ?? Matrix4x4.identity;
        public static void UnityEngine_Camera__SetStereoProjectionMatrix_Injected(IntPtr self, Camera.StereoscopicEye eye, ref Matrix4x4 matrix) { }
        public static void UnityEngine_Camera__ResetStereoProjectionMatrices_Injected(IntPtr self) { }
        public static void UnityEngine_Camera__AddCommandBufferImpl_Injected(IntPtr self, CameraEvent evt, IntPtr buffer)
        {
            var c = Cam6(self); var b = CmdBuffers[buffer];
            if (c != null && b != null && !c.CommandBuffers.Exists(x => x.evt == evt && x.buffer == b)) c.CommandBuffers.Add((evt, b));
        }
        public static void UnityEngine_Camera__RemoveCommandBufferImpl_Injected(IntPtr self, CameraEvent evt, IntPtr buffer)
        {
            var c = Cam6(self); var b = CmdBuffers[buffer];
            if (c != null && b != null) c.CommandBuffers.RemoveAll(x => x.evt == evt && x.buffer == b);
        }
        public static void UnityEngine_Camera__RemoveAllCommandBuffers_Injected(IntPtr self) => Cam6(self)?.CommandBuffers.Clear();

        // ------------------------------------------------------------ Shader / Material

        public static readonly HashSet<string> GlobalKeywords = new HashSet<string>(StringComparer.Ordinal);
        public static void UnityEngine_Shader__set_globalRenderPipeline_Injected(ref ManagedSpanWrapper value) { }
        public static void UnityEngine_Shader__EnableKeyword_Injected(ref ManagedSpanWrapper keyword) => GlobalKeywords.Add(Bind.Str(ref keyword) ?? "");
        public static void UnityEngine_Shader__DisableKeyword_Injected(ref ManagedSpanWrapper keyword) => GlobalKeywords.Remove(Bind.Str(ref keyword) ?? "");
        public static bool UnityEngine_Shader__IsKeywordEnabled_Injected(ref ManagedSpanWrapper keyword) => GlobalKeywords.Contains(Bind.Str(ref keyword) ?? "");
        public static int UnityEngine_Shader__TagToID_Injected(ref ManagedSpanWrapper name) => ShaderProps.Id("tag:" + Bind.Str(ref name));

        public static void UnityEngine_Material__CreateWithShader_Injected(Material self, IntPtr shader) => L_UnityEngine_Material__Internal_CreateWithShader(self, Bind.Obj<Shader>(shader));
        public static void UnityEngine_Material__CreateWithMaterial_Injected(Material self, IntPtr source) => L_UnityEngine_Material__Internal_CreateWithMaterial(self, Bind.Obj<Material>(source));
        public static void UnityEngine_Material__CreateWithString(Material self)
        {
            if (Objects.Of(self) == null) Objects.Register(self, new NObject(), "");
            MaterialState.Set(self, new MaterialState());
        }
        public static int UnityEngine_Material__GetFirstPropertyNameIdByAttribute_Injected(IntPtr self, ShaderPropertyFlags attributeFlag) => -1;
        public static bool UnityEngine_Material__HasFloatImpl_Injected(IntPtr self, int name) => MaterialState.Of(Bind.Obj<Material>(self))?.Floats.ContainsKey(name) ?? false;
        public static bool UnityEngine_Material__HasProperty_Injected(IntPtr self, int nameID) => MaterialState.Of(Bind.Obj<Material>(self))?.Has(nameID) ?? false;
        public static MaterialGlobalIlluminationFlags UnityEngine_Material__get_globalIlluminationFlags_Injected(IntPtr self) => MaterialGlobalIlluminationFlags.None;
        public static void UnityEngine_Material__set_globalIlluminationFlags_Injected(IntPtr self, MaterialGlobalIlluminationFlags value) { }
        public static string[] UnityEngine_Material__GetShaderKeywords_Injected(IntPtr self) => MaterialState.Of(Bind.Obj<Material>(self))?.Keywords.ToArray() ?? Array.Empty<string>();
        public static void UnityEngine_Material__SetShaderKeywords_Injected(IntPtr self, string[] names)
        {
            var s = MaterialState.Of(Bind.Obj<Material>(self));
            if (s == null) return;
            s.Keywords.Clear();
            if (names != null) foreach (var n in names) if (!string.IsNullOrEmpty(n) && !s.Keywords.Contains(n)) s.Keywords.Add(n);
            s.Version++;
        }
        public static void UnityEngine_Material__EnableKeyword_Injected(IntPtr self, ref ManagedSpanWrapper keyword)
        {
            var s = MaterialState.Of(Bind.Obj<Material>(self)); string k = Bind.Str(ref keyword);
            if (s != null && !s.Keywords.Contains(k)) { s.Keywords.Add(k); s.Version++; }
        }
        public static void UnityEngine_Material__DisableKeyword_Injected(IntPtr self, ref ManagedSpanWrapper keyword)
        {
            var s = MaterialState.Of(Bind.Obj<Material>(self));
            if (s != null && s.Keywords.Remove(Bind.Str(ref keyword))) s.Version++;
        }
        public static bool UnityEngine_Material__IsKeywordEnabled_Injected(IntPtr self, ref ManagedSpanWrapper keyword)
            => MaterialState.Of(Bind.Obj<Material>(self))?.Keywords.Contains(Bind.Str(ref keyword)) ?? false;
        public static int UnityEngine_Material__ComputeCRC_Injected(IntPtr self) => (int)self;
        public static void UnityEngine_Material__SetMatrixImpl_Injected(IntPtr self, int name, ref Matrix4x4 value)
        {
            var s = MaterialState.Of(Bind.Obj<Material>(self));
            if (s == null) return;
            s.Matrices[name] = value; s.Version++;
        }

        // ------------------------------------------------------------ RenderTexture

        public static void UnityEngine_RenderTexture__Internal_Create(RenderTexture rt)
        {
            if (Objects.Of(rt) == null) Objects.Register(rt, new NAsset(), "RenderTexture");
        }
        public static GraphicsFormat UnityEngine_RenderTexture__GetColorFormat_Injected(IntPtr self, bool suppressWarnings)
            => Props.TryGet<GraphicsFormat>(Bind.Obj<RenderTexture>(self), "rt.format", out var f) ? f : GraphicsFormat.R8G8B8A8_UNorm;
        public static void UnityEngine_RenderTexture__SetColorFormat_Injected(IntPtr self, GraphicsFormat format) => Props.Set(Bind.Obj<RenderTexture>(self), "rt.format", format, "engine RenderTexture.format");
        public static void UnityEngine_RenderTexture__set_useMipMap_Injected(IntPtr self, bool value) { }
        public static void UnityEngine_RenderTexture__set_depthStencilFormat_Injected(IntPtr self, GraphicsFormat value) => Props.Set(Bind.Obj<RenderTexture>(self), "rt.depthFormat", value, "engine RenderTexture.depthStencilFormat");
        public static GraphicsFormat UnityEngine_RenderTexture__get_depthStencilFormat_Injected(IntPtr self)
            => Props.TryGet<GraphicsFormat>(Bind.Obj<RenderTexture>(self), "rt.depthFormat", out var f) ? f : GraphicsFormat.None;
        public static void UnityEngine_RenderTexture__set_autoGenerateMips_Injected(IntPtr self, bool value) { }
        public static void UnityEngine_RenderTexture__set_volumeDepth_Injected(IntPtr self, int value) { }
        public static void UnityEngine_RenderTexture__set_enableRandomWrite_Injected(IntPtr self, bool value) { }
        public static bool UnityEngine_RenderTexture__get_useDynamicScale_Injected(IntPtr self) => false;
        public static void UnityEngine_RenderTexture__set_useDynamicScale_Injected(IntPtr self, bool value) { }
        static RenderTexture activeRT;
        public static IntPtr UnityEngine_RenderTexture__GetActive_Injected() => Objects.Ret(activeRT);
        public static void UnityEngine_RenderTexture__SetActive_Injected(IntPtr rt) => activeRT = Bind.Obj<RenderTexture>(rt);
        public static void UnityEngine_RenderTexture__GetColorBuffer_Injected(IntPtr self, out RenderBuffer ret) { ret = default; ret.m_BufferPtr = self; }
        public static void UnityEngine_RenderTexture__GetDepthBuffer_Injected(IntPtr self, out RenderBuffer ret) { ret = default; ret.m_BufferPtr = self; }
        public static void UnityEngine_RenderTexture__SetMipMapCount_Injected(IntPtr self, int count) { }
        public static void UnityEngine_RenderTexture__SetShadowSamplingMode_Injected(IntPtr self, ShadowSamplingMode samplingMode) { }
        public static void UnityEngine_RenderTexture__DiscardContents_Injected(IntPtr self, bool discardColor, bool discardDepth) { }
        public static bool UnityEngine_RenderTexture__Create_Injected(IntPtr self) => true;
        public static void UnityEngine_RenderTexture__Release_Injected(IntPtr self) { }
        public static bool UnityEngine_RenderTexture__IsCreated_Injected(IntPtr self) => true;
        public static void UnityEngine_RenderTexture__SetSRGBReadWrite_Injected(IntPtr self, bool srgb) { }
        public static int UnityEngine_RenderTexture__get_depth_Injected(IntPtr self) => 24;
        public static void UnityEngine_RenderTexture__set_depth_Injected(IntPtr self, int value) { }
        public static int UnityEngine_RenderTexture__get_width_Injected(IntPtr self) => RtWidth(Bind.Obj<RenderTexture>(self));
        public static int UnityEngine_RenderTexture__get_height_Injected(IntPtr self) => RtHeight(Bind.Obj<RenderTexture>(self));
        public static void UnityEngine_RenderTexture__set_width_Injected(IntPtr self, int value) => RtSetWidth(Bind.Obj<RenderTexture>(self), value);
        public static void UnityEngine_RenderTexture__set_height_Injected(IntPtr self, int value) => RtSetHeight(Bind.Obj<RenderTexture>(self), value);
        public static void UnityEngine_RenderTexture__GetDescriptor_Injected(IntPtr self, out RenderTextureDescriptor ret)
        {
            var rt = Bind.Obj<RenderTexture>(self);
            ret = new RenderTextureDescriptor(RtWidth(rt), RtHeight(rt), RenderTextureFormat.ARGB32, 24);
        }
        public static void UnityEngine_RenderTexture__SetRenderTextureDescriptor_Injected(IntPtr self, ref RenderTextureDescriptor desc)
        {
            var rt = Bind.Obj<RenderTexture>(self);
            RtSetWidth(rt, desc.width); RtSetHeight(rt, desc.height);
        }
        public static IntPtr UnityEngine_RenderTexture__GetTemporary_Internal_Injected(ref RenderTextureDescriptor desc) => Objects.Ret(Effects.GetTemporary(desc.width, desc.height));
        public static void UnityEngine_RenderTexture__ReleaseTemporary_Injected(IntPtr temp) => Effects.ReleaseTemporary(Bind.Obj<RenderTexture>(temp));

        // ------------------------------------------------------------ CommandBuffer (recorded; RenderList plays what it knows)

        public sealed class CmdBuffer
        {
            public string Name = "";
            public readonly List<(string op, object a, object b, object c, object d)> Ops = new List<(string, object, object, object, object)>();
        }
        public static readonly ValueTable<CmdBuffer> CmdBuffers = new ValueTable<CmdBuffer>();
        static CmdBuffer CB(IntPtr p) => CmdBuffers[p] ?? new CmdBuffer();

        public static IntPtr UnityEngine_Rendering_CommandBuffer__InitBuffer() => CmdBuffers.New();
        public static void UnityEngine_Rendering_CommandBuffer__ReleaseBuffer_Injected(IntPtr self) => CmdBuffers.Free(self);
        public static void UnityEngine_Rendering_CommandBuffer__set_name_Injected(IntPtr self, ref ManagedSpanWrapper value) => CB(self).Name = Bind.Str(ref value) ?? "";
        public static void UnityEngine_Rendering_CommandBuffer__get_name_Injected(IntPtr self, out ManagedSpanWrapper ret) => Bind.OutStr(CB(self).Name, out ret);
        public static void UnityEngine_Rendering_CommandBuffer__Clear_Injected(IntPtr self) => CB(self).Ops.Clear();
        public static int UnityEngine_Rendering_CommandBuffer__get_sizeInBytes_Injected(IntPtr self) => CB(self).Ops.Count * 16;
        public static void UnityEngine_Rendering_CommandBuffer__Internal_SetSinglePassStereo_Injected(IntPtr self, SinglePassStereoMode mode) { }
        public static void UnityEngine_Rendering_CommandBuffer__SetComputeVectorParam_Injected(IntPtr self, IntPtr computeShader, int nameID, ref Vector4 val) { }
        public static void UnityEngine_Rendering_CommandBuffer__Internal_SetComputeFloats_Injected(IntPtr self, IntPtr computeShader, int nameID, ref ManagedSpanWrapper values) { }
        public static void UnityEngine_Rendering_CommandBuffer__Internal_DrawMesh_Injected(IntPtr self, IntPtr mesh, ref Matrix4x4 matrix, IntPtr material, int submeshIndex, int shaderPass, IntPtr properties)
            => CB(self).Ops.Add(("drawmesh", Bind.Obj<Mesh>(mesh), matrix, Bind.Obj<Material>(material), shaderPass));
        public static void UnityEngine_Rendering_CommandBuffer__SetViewport_Injected(IntPtr self, ref Rect pixelRect) => CB(self).Ops.Add(("viewport", pixelRect, null, null, null));
        public static void UnityEngine_Rendering_CommandBuffer__Blit_Identifier_Injected(IntPtr self, ref RenderTargetIdentifier source, ref RenderTargetIdentifier dest, IntPtr mat, int pass, ref Vector2 scale, ref Vector2 offset, int sourceDepthSlice, int destDepthSlice)
            => CB(self).Ops.Add(("blit", source, dest, Bind.Obj<Material>(mat), pass));
        public static void UnityEngine_Rendering_CommandBuffer__GetTemporaryRT_Injected(IntPtr self, int nameID, int width, int height, FilterMode filter, GraphicsFormat colorFormat, GraphicsFormat depthStencilFormat, int antiAliasing, bool enableRandomWrite, RenderTextureMemoryless memorylessMode, bool useDynamicScale, ShadowSamplingMode shadowSamplingMode)
            => CB(self).Ops.Add(("temp", nameID, width, height, null));
        public static void UnityEngine_Rendering_CommandBuffer__GetTemporaryRTWithDescriptor_Injected(IntPtr self, int nameID, ref RenderTextureDescriptor desc, FilterMode filter)
            => CB(self).Ops.Add(("temp", nameID, desc.width, desc.height, null));
        public static void UnityEngine_Rendering_CommandBuffer__ReleaseTemporaryRT_Injected(IntPtr self, int nameID) => CB(self).Ops.Add(("releasetemp", nameID, null, null, null));
        public static void UnityEngine_Rendering_CommandBuffer__SetGlobalFloat_Injected(IntPtr self, int nameID, float value) => CB(self).Ops.Add(("gfloat", nameID, value, null, null));
        public static void UnityEngine_Rendering_CommandBuffer__SetGlobalVector_Injected(IntPtr self, int nameID, ref Vector4 value) => CB(self).Ops.Add(("gvector", nameID, value, null, null));
        public static void UnityEngine_Rendering_CommandBuffer__EnableShaderKeyword_Injected(IntPtr self, ref ManagedSpanWrapper keyword) => CB(self).Ops.Add(("kwon", Bind.Str(ref keyword), null, null, null));
        public static void UnityEngine_Rendering_CommandBuffer__DisableShaderKeyword_Injected(IntPtr self, ref ManagedSpanWrapper keyword) => CB(self).Ops.Add(("kwoff", Bind.Str(ref keyword), null, null, null));
        public static bool UnityEngine_Rendering_CommandBuffer__ValidateAgainstExecutionFlags_Injected(IntPtr self, CommandBufferExecutionFlags requiredFlags, CommandBufferExecutionFlags invalidFlags) => true;
        public static void UnityEngine_Rendering_CommandBuffer__SetGlobalTexture_Impl_Injected(IntPtr self, int nameID, ref RenderTargetIdentifier rt, RenderTextureSubElement element)
            => CB(self).Ops.Add(("gtex", nameID, rt, null, null));
        public static void UnityEngine_Rendering_CommandBuffer__BeginSample_Injected(IntPtr self, ref ManagedSpanWrapper name) { }
        public static void UnityEngine_Rendering_CommandBuffer__EndSample_Injected(IntPtr self, ref ManagedSpanWrapper name) { }
        public static void UnityEngine_Rendering_CommandBuffer__ClearRenderTargetSingle_Internal_Injected(IntPtr self, RTClearFlags clearFlags, ref Color backgroundColor, float depth, uint stencil)
            => CB(self).Ops.Add(("clear", clearFlags, backgroundColor, depth, null));
        public static void UnityEngine_Rendering_CommandBuffer__SetRenderTargetSingle_Internal_Injected(IntPtr self, ref RenderTargetIdentifier rt, RenderBufferLoadAction colorLoadAction, RenderBufferStoreAction colorStoreAction, RenderBufferLoadAction depthLoadAction, RenderBufferStoreAction depthStoreAction)
            => CB(self).Ops.Add(("target", rt, null, null, null));
        public static void UnityEngine_Rendering_CommandBuffer__CopyTexture_Internal_Injected(IntPtr self, ref RenderTargetIdentifier src, int srcElement, int srcMip, int srcX, int srcY, int srcWidth, int srcHeight, ref RenderTargetIdentifier dst, int dstElement, int dstMip, int dstX, int dstY, int mode)
            => CB(self).Ops.Add(("copy", src, dst, null, null));

        // ------------------------------------------------------------ GraphicsFormatUtility

        public static GraphicsFormat UnityEngine_Experimental_Rendering_GraphicsFormatUtility__GetGraphicsFormat_Native_TextureFormat(TextureFormat format, bool isSRGB)
            => format switch
            {
                TextureFormat.Alpha8 => GraphicsFormat.R8_UNorm,
                TextureFormat.RGB24 => isSRGB ? GraphicsFormat.R8G8B8_SRGB : GraphicsFormat.R8G8B8_UNorm,
                TextureFormat.DXT1 => isSRGB ? GraphicsFormat.RGBA_DXT1_SRGB : GraphicsFormat.RGBA_DXT1_UNorm,
                TextureFormat.DXT5 => isSRGB ? GraphicsFormat.RGBA_DXT5_SRGB : GraphicsFormat.RGBA_DXT5_UNorm,
                TextureFormat.RHalf => GraphicsFormat.R16_SFloat,
                TextureFormat.RGBAHalf => GraphicsFormat.R16G16B16A16_SFloat,
                TextureFormat.RFloat => GraphicsFormat.R32_SFloat,
                TextureFormat.BGRA32 => isSRGB ? GraphicsFormat.B8G8R8A8_SRGB : GraphicsFormat.B8G8R8A8_UNorm,
                _ => isSRGB ? GraphicsFormat.R8G8B8A8_SRGB : GraphicsFormat.R8G8B8A8_UNorm,
            };
        public static GraphicsFormat UnityEngine_Experimental_Rendering_GraphicsFormatUtility__GetGraphicsFormat_Native_RenderTextureFormat(RenderTextureFormat format, bool isSRGB)
            => format switch
            {
                RenderTextureFormat.Depth or RenderTextureFormat.Shadowmap => GraphicsFormat.None,
                RenderTextureFormat.ARGBHalf or RenderTextureFormat.DefaultHDR => GraphicsFormat.R16G16B16A16_SFloat,
                RenderTextureFormat.ARGBFloat => GraphicsFormat.R32G32B32A32_SFloat,
                RenderTextureFormat.RHalf => GraphicsFormat.R16_SFloat,
                RenderTextureFormat.R8 => GraphicsFormat.R8_UNorm,
                RenderTextureFormat.RGB111110Float => GraphicsFormat.B10G11R11_UFloatPack32,
                _ => isSRGB ? GraphicsFormat.R8G8B8A8_SRGB : GraphicsFormat.R8G8B8A8_UNorm,
            };
        public static GraphicsFormat UnityEngine_Experimental_Rendering_GraphicsFormatUtility__GetDepthStencilFormatFromBitsLegacy_Native(int minimumDepthBits)
            => minimumDepthBits <= 0 ? GraphicsFormat.None : minimumDepthBits <= 16 ? GraphicsFormat.D16_UNorm : GraphicsFormat.D24_UNorm_S8_UInt;
        public static int UnityEngine_Experimental_Rendering_GraphicsFormatUtility__GetDepthBits(GraphicsFormat format)
            => format == GraphicsFormat.D16_UNorm ? 16 : format == GraphicsFormat.D24_UNorm_S8_UInt || format == GraphicsFormat.D24_UNorm ? 24 : format == GraphicsFormat.D32_SFloat || format == GraphicsFormat.D32_SFloat_S8_UInt ? 32 : 0;
        public static bool UnityEngine_Experimental_Rendering_GraphicsFormatUtility__IsSRGBFormat(GraphicsFormat format) => format.ToString().Contains("SRGB");
        public static GraphicsFormat UnityEngine_Experimental_Rendering_GraphicsFormatUtility__GetSRGBFormat(GraphicsFormat format)
            => Enum.TryParse<GraphicsFormat>(format.ToString().Replace("UNorm", "SRGB"), out var f) ? f : format;
        public static GraphicsFormat UnityEngine_Experimental_Rendering_GraphicsFormatUtility__GetLinearFormat(GraphicsFormat format)
            => Enum.TryParse<GraphicsFormat>(format.ToString().Replace("SRGB", "UNorm"), out var f) ? f : format;
        public static RenderTextureFormat UnityEngine_Experimental_Rendering_GraphicsFormatUtility__GetRenderTextureFormat(GraphicsFormat format)
            => format switch
            {
                GraphicsFormat.R16G16B16A16_SFloat => RenderTextureFormat.ARGBHalf,
                GraphicsFormat.R32G32B32A32_SFloat => RenderTextureFormat.ARGBFloat,
                GraphicsFormat.R8_UNorm => RenderTextureFormat.R8,
                GraphicsFormat.R16_SFloat => RenderTextureFormat.RHalf,
                GraphicsFormat.B10G11R11_UFloatPack32 => RenderTextureFormat.RGB111110Float,
                GraphicsFormat.None => RenderTextureFormat.Depth,
                _ => RenderTextureFormat.ARGB32,
            };
        public static bool UnityEngine_Experimental_Rendering_GraphicsFormatUtility__IsCompressedFormat_Native_TextureFormat(TextureFormat format)
            => format is TextureFormat.DXT1 or TextureFormat.DXT5 or TextureFormat.BC4 or TextureFormat.BC5 or TextureFormat.BC6H or TextureFormat.BC7 or TextureFormat.DXT1Crunched or TextureFormat.DXT5Crunched;
        public static bool UnityEngine_Experimental_Rendering_GraphicsFormatUtility__CanDecompressFormat(GraphicsFormat format, bool wholeImage) => true;
        public static bool UnityEngine_Experimental_Rendering_GraphicsFormatUtility__HasAlphaChannel(GraphicsFormat format) => !format.ToString().Contains("R8G8B8_") && format != GraphicsFormat.R8_UNorm;
        public static bool UnityEngine_Experimental_Rendering_GraphicsFormatUtility__IsDepthStencilFormat(GraphicsFormat format) => format.ToString().StartsWith("D", StringComparison.Ordinal) && format != GraphicsFormat.None;
        public static bool UnityEngine_Experimental_Rendering_GraphicsFormatUtility__IsPVRTCFormat(GraphicsFormat format) => false;
        public static bool UnityEngine_Experimental_Rendering_GraphicsFormatUtility__IsCrunchFormat(TextureFormat format) => format is TextureFormat.DXT1Crunched or TextureFormat.DXT5Crunched;
        public static uint UnityEngine_Experimental_Rendering_GraphicsFormatUtility__GetBlockSize(GraphicsFormat format) => 4;

        public static bool UnityEngine_Rendering_GraphicsSettings__get_lightsUseLinearIntensity() => false;
        public static IntPtr UnityEngine_Rendering_GraphicsSettings__get_INTERNAL_currentRenderPipeline_Injected() => IntPtr.Zero;
        public static IntPtr UnityEngine_Rendering_GraphicsSettings__get_INTERNAL_defaultRenderPipeline_Injected() => IntPtr.Zero;
        public static IntPtr UnityEngine_Rendering_GraphicsSettings__Internal_GetSettingsForRenderPipeline_Injected(ref ManagedSpanWrapper renderpipelineName) => IntPtr.Zero;
        /// <summary>
        /// Unity: the size of what the canvas draws into. A camera canvas whose camera renders into a texture gets
        /// that texture's size (CanvasScaler scales the slot machine's reels for its 640x480 screen texture by it).
        /// </summary>
        public static void UnityEngine_Canvas__get_renderingDisplaySize_Injected(IntPtr self, out Vector2 ret)
        {
            var cv = Cv(Bind.Obj<Canvas>(self))?.Root;
            var cam = cv != null && cv.Mode == RenderMode.ScreenSpaceCamera ? Objects.Of(cv.WorldCamera) as NCamera : null;
            ret = cam?.Target != null ? new Vector2(RtWidth(cam.Target), RtHeight(cam.Target)) : new Vector2(ScreenWidth, ScreenHeight);
        }

        // ------------------------------------------------------------ Resources

        public static UObject[] UnityEngine_ResourcesAPIInternal__FindObjectsOfTypeAll(Type type) => Find.ObjectsOfType(type, true);
        public static IntPtr UnityEngine_ResourcesAPIInternal__FindShaderByName_Injected(ref ManagedSpanWrapper name) => Objects.Ret(Shaders.Find(Bind.Str(ref name)));
        public static IntPtr UnityEngine_ResourcesAPIInternal__Load_Injected(ref ManagedSpanWrapper path, Type systemTypeInstance) => Objects.Ret(L_UnityEngine_Resources__Load(Bind.Str(ref path), systemTypeInstance));
        public static UObject[] UnityEngine_ResourcesAPIInternal__LoadAll_Injected(ref ManagedSpanWrapper path, Type systemTypeInstance) => L_UnityEngine_Resources__LoadAll(Bind.Str(ref path), systemTypeInstance);
        public static IntPtr UnityEngine_ResourcesAPIInternal__LoadAsyncInternal_Injected(ref ManagedSpanWrapper path, Type type)
        {
            // ResourceRequest.asset is Resources.Load(m_Path, m_Type); the load itself is synchronous.
            var op = Scenes.NewOperation(new Scenes.Operation { Done = true, Progress = 1 });
            return op.m_Ptr;
        }
        public static void UnityEngine_ResourcesAPIInternal__UnloadAsset_Injected(IntPtr assetToUnload) { }

        // ------------------------------------------------------------ Input (legacy axes and buttons)

        public static float UnityEngine_Internal_InputUnsafeUtility__GetAxis_Injected(ref ManagedSpanWrapper axisName) => Inputs.AxisRaw(Bind.Name(ref axisName), true);
        public static float UnityEngine_Internal_InputUnsafeUtility__GetAxisRaw_Injected(ref ManagedSpanWrapper axisName) => Inputs.AxisRaw(Bind.Name(ref axisName), false);
        public static bool UnityEngine_Internal_InputUnsafeUtility__GetButton_Injected(ref ManagedSpanWrapper buttonName) => Inputs.Button(Bind.Name(ref buttonName), 0);
        public static bool UnityEngine_Internal_InputUnsafeUtility__GetButtonDown_Injected(ref ManagedSpanWrapper buttonName) => Inputs.Button(Bind.Name(ref buttonName), 1);
        public static bool UnityEngine_Internal_InputUnsafeUtility__GetButtonUp_Injected(ref ManagedSpanWrapper buttonName) => Inputs.Button(Bind.Name(ref buttonName), -1);
        // Icalls.MousePresent (false on the console, as Unity's Xbox players report): the Unity 6 icall answered true, so
        // UGUI's StandaloneInputModule raycast every canvas for the mouse each frame on the console (2.5% of a jackpot
        // frame on host_native_lhs, rp17) though the console's switch meant it off since rp09
        public static bool UnityEngine_Input__GetMousePresentInternal() => MousePresent;
        public static bool UnityEngine_Input__GetTouchSupportedInternal() => false;
        public static bool UnityEngine_Input__get_touchPressureSupported() => false;
        public static bool UnityEngine_Input__CheckDisabled() => false;
        public static void UnityEngine_Input__set_imeCompositionMode(IMECompositionMode value) { }
        public static void UnityEngine_Input__GetTouch_Injected(int index, out Touch ret) => ret = default;
        public static void UnityEngine_Input__GetLastPenContactEvent_Injected(out PenData ret) => ret = default;
        public static void UnityEngine_Input__set_compositionCursorPos_Injected(ref Vector2 value) { }
        public static void UnityEngine_Input__get_acceleration_Injected(out Vector3 ret) => ret = default;
    }
}
