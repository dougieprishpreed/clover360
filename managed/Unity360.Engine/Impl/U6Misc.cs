using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Bindings;

namespace Unity360.Engine
{
    /// <summary>
    /// Unity 6 engine calls the first console C runs reached unbound (MISSING icall lines): text assets, the UI's
    /// screen-point test, animator state info, material arrays, and engine services the game only touches
    /// (IMGUI events, Burst's shared statics, compute buffers, particles' Play/Stop).
    /// </summary>
    public static unsafe partial class Icalls
    {
        // ---- TextAsset: the converted m_Script bytes, or a run-time asset's own

        static readonly ConditionalWeakTable<TextAsset, byte[]> runtimeText = new ConditionalWeakTable<TextAsset, byte[]>();
        static readonly Dictionary<TextAsset, GCHandle> pinnedText = new Dictionary<TextAsset, GCHandle>();

        static byte[] TextBytes6(IntPtr self)
        {
            var ta = Bind.Obj<TextAsset>(self);
            if (ta == null) return Array.Empty<byte>();
            if (runtimeText.TryGetValue(ta, out var own)) return own;
            return TextAssetBytes(ta) ?? Array.Empty<byte>();
        }

        public static byte[] UnityEngine_TextAsset__get_bytes_Injected(IntPtr self) => TextBytes6(self);

        public static byte[] UnityEngine_TextAsset__GetPreviewBytes_Injected(IntPtr self, int maxByteCount)
        {
            var b = TextBytes6(self);
            if (maxByteCount < 0 || b.Length <= maxByteCount) return b;
            var r = new byte[maxByteCount];
            Array.Copy(b, r, maxByteCount);
            return r;
        }

        public static long UnityEngine_TextAsset__GetDataSize_Injected(IntPtr self) => TextBytes6(self).Length;

        /// <summary>GetData&lt;T&gt;: the bytes pinned for as long as the asset lives (few, small).</summary>
        public static IntPtr UnityEngine_TextAsset__GetDataPtr_Injected(IntPtr self)
        {
            var ta = Bind.Obj<TextAsset>(self);
            if (ta == null) return IntPtr.Zero;
            if (!pinnedText.TryGetValue(ta, out var h))
            {
                h = GCHandle.Alloc(TextBytes6(self), GCHandleType.Pinned);
                pinnedText[ta] = h;
            }
            return h.AddrOfPinnedObject();
        }

        public static void UnityEngine_TextAsset__Internal_CreateInstance_Injected(TextAsset self, ref ManagedSpanWrapper text)
        {
            Objects.Register(self, new NAsset(), "", persistent: false);
            runtimeText.AddOrUpdate(self, new System.Text.UTF8Encoding(false).GetBytes(Bind.Str(ref text) ?? ""));
        }

        public static void UnityEngine_TextAsset__Internal_CreateInstanceFromBytes_Injected(TextAsset self, ref ManagedSpanWrapper bytes)
        {
            Objects.Register(self, new NAsset(), "", persistent: false);
            var b = bytes.begin == null || bytes.length <= 0 ? Array.Empty<byte>() : new ReadOnlySpan<byte>(bytes.begin, bytes.length).ToArray();
            runtimeText.AddOrUpdate(self, b);
        }

        // ---- RectTransformUtility: a screen point on a rect, through its camera onto the rect's plane

        public static bool UnityEngine_RectTransformUtility__PointInRectangle_Injected(ref Vector2 screenPoint, IntPtr rect, IntPtr cam, ref Vector4 offset)
        {
            var t = Objects.At(rect) as NRectTransform;
            if (t == null) return false;
            var r = t.Rect;
            var m = t.LocalToWorld;
            var inv = t.WorldToLocal;
            Vector3 local;
            var c = Objects.At(cam) as NCamera;
            if (c == null)
                local = inv.MultiplyPoint3x4(new Vector3(screenPoint.x, screenPoint.y, 0f));
            else
            {
                var sp = screenPoint;
                UnityEngine_Camera__ScreenPointToRay_Injected(cam, ref sp, Camera.MonoOrStereoscopicEye.Mono, out var ray);
                var n = m.MultiplyVector(Vector3.forward);
                var p0 = m.MultiplyPoint3x4(Vector3.zero);
                float den = Vector3.Dot(n, ray.direction);
                if (Math.Abs(den) < 1e-8f) return false;
                float dist = Vector3.Dot(p0 - ray.origin, n) / den;
                local = inv.MultiplyPoint3x4(ray.origin + ray.direction * dist);
            }
            // offset: padding (left, bottom, right, top) taken off the rect
            float xMin = r.xMin + offset.x, yMin = r.yMin + offset.y, xMax = r.xMax - offset.z, yMax = r.yMax - offset.w;
            return local.x >= xMin && local.x <= xMax && local.y >= yMin && local.y <= yMax;
        }

        // ---- Animator

        public static void UnityEngine_Animator__GetAnimatorStateInfo_Injected(IntPtr self, int layerIndex, StateInfoIndex stateInfoIndex, out AnimatorStateInfo info)
        {
            var a = Bind.Obj<Animator>(self);
            info = (int)stateInfoIndex == 0 ? L_UnityEngine_Animator__GetCurrentAnimatorStateInfo(a, layerIndex)
                : (int)stateInfoIndex == 1 ? L_UnityEngine_Animator__GetNextAnimatorStateInfo(a, layerIndex) : default;
        }

        // ---- Renderer / CanvasRenderer

        public static void UnityEngine_Renderer__SetMaterialArray_Injected(IntPtr self, Material[] m, int length)
        {
            Material[] use = m;
            if (m != null && length >= 0 && length < m.Length) { use = new Material[length]; Array.Copy(m, use, length); }
            L_UnityEngine_Renderer__SetMaterialArrayImpl(Bind.Obj<Renderer>(self), use);
        }

        static readonly HashSet<NObject> cullTransparent = new HashSet<NObject>();
        public static bool UnityEngine_CanvasRenderer__get_cullTransparentMesh_Injected(IntPtr self) { var o = Objects.At(self); return o != null && cullTransparent.Contains(o); }
        public static void UnityEngine_CanvasRenderer__set_cullTransparentMesh_Injected(IntPtr self, bool value)
        {
            var o = Objects.At(self);
            if (o == null) return;
            if (value) cullTransparent.Add(o); else cullTransparent.Remove(o);
        }

        // ---- services the game only touches

        public static IntPtr UnityEngine_Event__Internal_Create(int displayIndex) => (IntPtr)NativeMemory.AllocZeroed(64);
        public static void UnityEngine_Event__Internal_Destroy(IntPtr ptr) { if (ptr != IntPtr.Zero) NativeMemory.Free((void*)ptr); }

        public static void UnityEngine_ParticleSystem__Play_Injected(IntPtr self, bool withChildren) { }
        public static void UnityEngine_ParticleSystem__Stop_Injected(IntPtr self, bool withChildren, ParticleSystemStopBehavior stopBehavior) { }

        public static void UnityEngine_Shader__SetGlobalBufferImpl_Injected(int name, IntPtr value) { }
        public static IntPtr UnityEngine_ComputeBuffer__InitBuffer(int count, int stride, ComputeBufferType type, ComputeBufferMode usage) => (IntPtr)NativeMemory.AllocZeroed(16);
        public static void UnityEngine_ComputeBuffer__DestroyBuffer_Injected(IntPtr buf) { if (buf != IntPtr.Zero) NativeMemory.Free((void*)buf); }

        public static void Unity_Jobs_LowLevel_Unsafe_JobsUtility__set_JobCompilerEnabled(bool value) { }

        /// <summary>Burst's SharedStatic&lt;T&gt;: one zeroed block per key, for the run.</summary>
        static readonly Dictionary<Hash128, IntPtr> sharedStatics = new Dictionary<Hash128, IntPtr>();
        public static void* Unity_Burst_LowLevel_BurstCompilerService__GetOrCreateSharedMemory(ref Hash128 key, uint size_of, uint alignment)
        {
            if (sharedStatics.TryGetValue(key, out var p)) return (void*)p;
            nuint align = alignment < 16 ? 16u : alignment;
            void* mem = NativeMemory.AlignedAlloc(Math.Max(size_of, 1u), align);
            NativeMemory.Clear(mem, Math.Max(size_of, 1u));
            sharedStatics[key] = (IntPtr)mem;
            return mem;
        }
    }
}
