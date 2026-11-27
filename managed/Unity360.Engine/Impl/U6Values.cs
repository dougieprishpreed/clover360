using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Bindings;

namespace Unity360.Engine
{
    /// <summary>
    /// A table of native halves: Unity 6's AnimationCurve, Gradient and RectOffset hold an m_Ptr
    /// made by Internal_Create / Init / InternalCreate; here that pointer is a slot number (1-based).
    /// Finalizers release slots from the finalizer thread, so the table is locked.
    /// </summary>
    public sealed class ValueTable<T> where T : class, new()
    {
        readonly List<T> items = new List<T> { null };
        readonly Stack<int> free = new Stack<int>();
        public IntPtr New(T v = null)
        {
            lock (items)
            {
                v ??= new T();
                if (free.Count > 0) { int i = free.Pop(); items[i] = v; return (IntPtr)i; }
                items.Add(v);
                return (IntPtr)(items.Count - 1);
            }
        }
        public T this[IntPtr p]
        {
            get { lock (items) { long i = (long)p; return i > 0 && i < items.Count ? items[(int)i] : null; } }
        }
        public void Free(IntPtr p)
        {
            lock (items) { long i = (long)p; if (i > 0 && i < items.Count && items[(int)i] != null) { items[(int)i] = null; free.Push((int)i); } }
        }
    }

    public static unsafe partial class Icalls
    {
        public sealed class Curve
        {
            public List<Keyframe> Keys = new List<Keyframe>();
            public WrapMode Pre = WrapMode.ClampForever, Post = WrapMode.ClampForever;
        }
        public static readonly ValueTable<Curve> Curves = new ValueTable<Curve>();
        static Curve C(IntPtr p) => Curves[p] ?? new Curve();
        static void SortKeys(Curve c) => c.Keys.Sort((a, b) => a.time.CompareTo(b.time));

        public static IntPtr UnityEngine_AnimationCurve__Internal_Create_Injected(ref ManagedSpanWrapper keys)
        {
            var c = new Curve();
            if (keys.begin != null) c.Keys.AddRange(new ReadOnlySpan<Keyframe>(keys.begin, keys.length).ToArray());
            SortKeys(c);
            return Curves.New(c);
        }
        public static void UnityEngine_AnimationCurve__Internal_Destroy(IntPtr ptr) => Curves.Free(ptr);
        public static bool UnityEngine_AnimationCurve__Internal_Equals_Injected(IntPtr self, IntPtr other) => self == other;
        public static void UnityEngine_AnimationCurve__Internal_CopyFrom_Injected(IntPtr self, IntPtr other)
        {
            var d = Curves[self]; var s = Curves[other];
            if (d == null || s == null) return;
            d.Keys = new List<Keyframe>(s.Keys); d.Pre = s.Pre; d.Post = s.Post;
        }
        public static float UnityEngine_AnimationCurve__Evaluate_Injected(IntPtr self, float time) { var c = C(self); return EvaluateCurve(c.Keys, c.Pre, c.Post, time); }
        public static int UnityEngine_AnimationCurve__AddKey_Injected(IntPtr self, float time, float value) => AddKey(C(self), new Keyframe(time, value));
        public static int UnityEngine_AnimationCurve__AddKey_Internal_Injected(IntPtr self, ref Keyframe key) => AddKey(C(self), key);
        static int AddKey(Curve c, Keyframe k)
        {
            foreach (var x in c.Keys) if (x.time == k.time) return -1;
            c.Keys.Add(k); SortKeys(c);
            return c.Keys.IndexOf(k);
        }
        public static int UnityEngine_AnimationCurve__MoveKey_Injected(IntPtr self, int index, ref Keyframe key)
        {
            var c = C(self);
            if (index < 0 || index >= c.Keys.Count) return -1;
            c.Keys[index] = key; SortKeys(c);
            return c.Keys.IndexOf(key);
        }
        public static void UnityEngine_AnimationCurve__ClearKeys_Injected(IntPtr self) => C(self).Keys.Clear();
        public static void UnityEngine_AnimationCurve__RemoveKey_Injected(IntPtr self, int index)
        {
            var c = C(self);
            if (index >= 0 && index < c.Keys.Count) c.Keys.RemoveAt(index);
        }
        public static int UnityEngine_AnimationCurve__get_length_Injected(IntPtr self) => C(self).Keys.Count;
        public static void UnityEngine_AnimationCurve__SetKeys_Injected(IntPtr self, ref ManagedSpanWrapper keys)
        {
            var c = C(self);
            c.Keys.Clear();
            if (keys.begin != null) c.Keys.AddRange(new ReadOnlySpan<Keyframe>(keys.begin, keys.length).ToArray());
            SortKeys(c);
        }
        public static void UnityEngine_AnimationCurve__GetKey_Injected(IntPtr self, int index, out Keyframe ret)
        {
            var c = C(self);
            if (index < 0 || index >= c.Keys.Count) throw new IndexOutOfRangeException("AnimationCurve key " + index);
            ret = c.Keys[index];
        }
        public static void UnityEngine_AnimationCurve__get_keys_Injected(IntPtr self, out BlittableArrayWrapper ret)
            => Bind.OutArray<Keyframe>(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(C(self).Keys), out ret);
        public static void UnityEngine_AnimationCurve__GetKeysArray_Injected(IntPtr self, out BlittableArrayWrapper ret)
            => UnityEngine_AnimationCurve__get_keys_Injected(self, out ret);
        public static void UnityEngine_AnimationCurve__set_keys_Injected(IntPtr self, ref ManagedSpanWrapper value)
            => UnityEngine_AnimationCurve__SetKeys_Injected(self, ref value);
        /// <summary>AnimationCurve.GetKeys(Span): the keys into the caller's span (it checked the length).</summary>
        public static void UnityEngine_AnimationCurve__GetKeysWithSpan_Injected(IntPtr self, ref ManagedSpanWrapper keys)
        {
            var src = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(C(self).Keys);
            if (keys.begin != null) src.Slice(0, Math.Min(src.Length, keys.length)).CopyTo(new Span<Keyframe>(keys.begin, keys.length));
        }
        public static int UnityEngine_AnimationCurve__GetHashCode_Injected(IntPtr self) => (int)self;
        public static void UnityEngine_AnimationCurve__SmoothTangents_Injected(IntPtr self, int index, float weight) { }
        public static WrapMode UnityEngine_AnimationCurve__get_preWrapMode_Injected(IntPtr self) => C(self).Pre;
        public static void UnityEngine_AnimationCurve__set_preWrapMode_Injected(IntPtr self, WrapMode value) => C(self).Pre = value;
        public static WrapMode UnityEngine_AnimationCurve__get_postWrapMode_Injected(IntPtr self) => C(self).Post;
        public static void UnityEngine_AnimationCurve__set_postWrapMode_Injected(IntPtr self, WrapMode value) => C(self).Post = value;
        /// <summary>The keys of a managed curve (the engine's own readers: animation clips, audio rolloff).</summary>
        public static List<Keyframe> CurveKeys(AnimationCurve a) => a == null ? null : C(a.m_Ptr).Keys;

        public sealed class Grad
        {
            public GradientColorKey[] Colors = { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) };
            public GradientAlphaKey[] Alphas = { new GradientAlphaKey(1, 0), new GradientAlphaKey(1, 1) };
            public GradientMode Mode;
            public ColorSpace Space = ColorSpace.Gamma;
        }
        public static readonly ValueTable<Grad> Gradients = new ValueTable<Grad>();
        static Grad G(IntPtr p) => Gradients[p] ?? new Grad();

        public static IntPtr UnityEngine_Gradient__Init() => Gradients.New();
        public static void UnityEngine_Gradient__Cleanup_Injected(IntPtr self) => Gradients.Free(self);
        public static bool UnityEngine_Gradient__Internal_Equals_Injected(IntPtr self, IntPtr other) => self == other;
        public static void UnityEngine_Gradient__Evaluate_Injected(IntPtr self, float time, out Color ret) => ret = EvaluateGradient(G(self), time);
        public static Color EvaluateGradient(Grad g, float t)
        {
            Color c = Color.white;
            var ck = g.Colors;
            if (ck.Length > 0)
            {
                if (t <= ck[0].time) c = ck[0].color;
                else if (t >= ck[ck.Length - 1].time) c = ck[ck.Length - 1].color;
                else
                    for (int i = 0; i + 1 < ck.Length; i++)
                        if (t <= ck[i + 1].time)
                        {
                            float d = ck[i + 1].time - ck[i].time;
                            c = g.Mode == GradientMode.Fixed ? ck[i + 1].color : Color.Lerp(ck[i].color, ck[i + 1].color, d > 0 ? (t - ck[i].time) / d : 1f);
                            break;
                        }
            }
            float a = 1f;
            var ak = g.Alphas;
            if (ak.Length > 0)
            {
                if (t <= ak[0].time) a = ak[0].alpha;
                else if (t >= ak[ak.Length - 1].time) a = ak[ak.Length - 1].alpha;
                else
                    for (int i = 0; i + 1 < ak.Length; i++)
                        if (t <= ak[i + 1].time)
                        {
                            float d = ak[i + 1].time - ak[i].time;
                            a = g.Mode == GradientMode.Fixed ? ak[i + 1].alpha : Mathf.Lerp(ak[i].alpha, ak[i + 1].alpha, d > 0 ? (t - ak[i].time) / d : 1f);
                            break;
                        }
            }
            c.a = a;
            return c;
        }
        public static Grad GradientOf(Gradient g) => g == null ? null : G(g.m_Ptr);
        public static void UnityEngine_Gradient__get_colorKeys_Injected(IntPtr self, out BlittableArrayWrapper ret) => Bind.OutArray<GradientColorKey>(G(self).Colors, out ret);
        public static void UnityEngine_Gradient__set_colorKeys_Injected(IntPtr self, ref ManagedSpanWrapper value)
        {
            var g = Gradients[self]; if (g == null) return;
            g.Colors = value.begin == null ? Array.Empty<GradientColorKey>() : new ReadOnlySpan<GradientColorKey>(value.begin, value.length).ToArray();
            Array.Sort(g.Colors, (x, y) => x.time.CompareTo(y.time));
        }
        public static void UnityEngine_Gradient__get_alphaKeys_Injected(IntPtr self, out BlittableArrayWrapper ret) => Bind.OutArray<GradientAlphaKey>(G(self).Alphas, out ret);
        public static void UnityEngine_Gradient__set_alphaKeys_Injected(IntPtr self, ref ManagedSpanWrapper value)
        {
            var g = Gradients[self]; if (g == null) return;
            g.Alphas = value.begin == null ? Array.Empty<GradientAlphaKey>() : new ReadOnlySpan<GradientAlphaKey>(value.begin, value.length).ToArray();
            Array.Sort(g.Alphas, (x, y) => x.time.CompareTo(y.time));
        }
        public static void UnityEngine_Gradient__SetKeys_Injected(IntPtr self, ref ManagedSpanWrapper colorKeys, ref ManagedSpanWrapper alphaKeys)
        {
            UnityEngine_Gradient__set_colorKeys_Injected(self, ref colorKeys);
            UnityEngine_Gradient__set_alphaKeys_Injected(self, ref alphaKeys);
        }
        public static GradientMode UnityEngine_Gradient__get_mode_Injected(IntPtr self) => G(self).Mode;
        public static void UnityEngine_Gradient__set_mode_Injected(IntPtr self, GradientMode value) => G(self).Mode = value;
        public static ColorSpace UnityEngine_Gradient__get_colorSpace_Injected(IntPtr self) => G(self).Space;
        public static void UnityEngine_Gradient__set_colorSpace_Injected(IntPtr self, ColorSpace value) => G(self).Space = value;

        public sealed class Offset { public int L, R, T, B; }
        public static readonly ValueTable<Offset> Offsets = new ValueTable<Offset>();
        static Offset O(IntPtr p) => Offsets[p] ?? new Offset();
        public static IntPtr UnityEngine_RectOffset__InternalCreate() => Offsets.New();
        public static void UnityEngine_RectOffset__InternalDestroy(IntPtr ptr) => Offsets.Free(ptr);
        public static int UnityEngine_RectOffset__get_left_Injected(IntPtr self) => O(self).L;
        public static void UnityEngine_RectOffset__set_left_Injected(IntPtr self, int value) => O(self).L = value;
        public static int UnityEngine_RectOffset__get_right_Injected(IntPtr self) => O(self).R;
        public static void UnityEngine_RectOffset__set_right_Injected(IntPtr self, int value) => O(self).R = value;
        public static int UnityEngine_RectOffset__get_top_Injected(IntPtr self) => O(self).T;
        public static void UnityEngine_RectOffset__set_top_Injected(IntPtr self, int value) => O(self).T = value;
        public static int UnityEngine_RectOffset__get_bottom_Injected(IntPtr self) => O(self).B;
        public static void UnityEngine_RectOffset__set_bottom_Injected(IntPtr self, int value) => O(self).B = value;
        public static int UnityEngine_RectOffset__get_horizontal_Injected(IntPtr self) { var o = O(self); return o.L + o.R; }
        public static int UnityEngine_RectOffset__get_vertical_Injected(IntPtr self) { var o = O(self); return o.T + o.B; }
        public static void UnityEngine_RectOffset__Add_Injected(IntPtr self, ref Rect rect, out Rect ret)
        { var o = O(self); ret = new Rect(rect.x - o.L, rect.y - o.T, rect.width + o.L + o.R, rect.height + o.T + o.B); }
        public static void UnityEngine_RectOffset__Remove_Injected(IntPtr self, ref Rect rect, out Rect ret)
        { var o = O(self); ret = new Rect(rect.x + o.L, rect.y + o.T, rect.width - o.L - o.R, rect.height - o.T - o.B); }
    }
}
