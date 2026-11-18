using System;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;
using UObject = UnityEngine.Object;

namespace Unity360.Engine
{
    // Engine methods of UnityEngine.Object, GameObject, Component, Transform,
    // Behaviour, MonoBehaviour and Time. Names are the patcher's mangled ids.
    public static unsafe partial class Icalls
    {
        // ------------------------------------------------------------ Object

        public static int UnityEngine_Object__GetOffsetOfInstanceIDInCPlusPlusObject() => Objects.InstanceIdOffset;
        public static bool UnityEngine_Object__DoesObjectWithInstanceIDExist(int instanceID) => Objects.ByInstanceId(instanceID) != null;

        static readonly string traceDestroy = Environment.GetEnvironmentVariable("U360_TRACE_RELEASE");


        public static UObject[] UnityEngine_Object__FindObjectsOfType(Type type, bool includeInactive) => Find.ObjectsOfType(type, false, includeInactive);
        public static UObject[] UnityEngine_Object__FindObjectsOfTypeIncludingAssets(Type type) => Find.ObjectsOfType(type, true);


        // ------------------------------------------------------------ GameObject




        /// <summary>
        /// Unity's GetComponent&lt;T&gt; fast path: the result is written into the
        /// caller's CastHelper&lt;T&gt; one pointer before the address it passes.
        /// </summary>
        static void WriteResult(IntPtr oneFurther, Component c)
        {
            Unsafe.AsRef<object>((void*)(oneFurther - IntPtr.Size)) = c;
        }

        // ------------------------------------------------------------ Component


        // ------------------------------------------------------------ Behaviour / MonoBehaviour


        public static void UnityEngine_Coroutine__ReleaseCoroutine(IntPtr ptr) { }

        // ------------------------------------------------------------ Transform

        static void Sibling(Transform self, int index)
        {
            var t = Objects.Tr(self);
            if (t?.Parent == null) return;
            var l = t.Parent.Children;
            l.Remove(t);
            l.Insert(Math.Max(0, Math.Min(index, l.Count)), t);
        }

        // ------------------------------------------------------------ Time

        public static float UnityEngine_Time__get_time() => Clock.InFixedTimeStep ? Clock.FixedTime : Clock.Time;
        public static float UnityEngine_Time__get_timeSinceLevelLoad() => Clock.Time - Clock.TimeSinceLevelLoadBase;
        public static float UnityEngine_Time__get_deltaTime() => Clock.InFixedTimeStep ? Clock.FixedDeltaTime * 1f : Clock.DeltaTime;
        public static float UnityEngine_Time__get_fixedTime() => Clock.FixedTime;
        public static float UnityEngine_Time__get_unscaledTime() => Clock.UnscaledTime;
        public static float UnityEngine_Time__get_fixedUnscaledTime() => Clock.FixedUnscaledTime;
        public static float UnityEngine_Time__get_unscaledDeltaTime() => Clock.UnscaledDeltaTime;
        public static float UnityEngine_Time__get_fixedUnscaledDeltaTime() => Clock.FixedDeltaTime;
        public static float UnityEngine_Time__get_fixedDeltaTime() => Clock.FixedDeltaTime;
        public static void UnityEngine_Time__set_fixedDeltaTime(float value) => Clock.FixedDeltaTime = value;
        public static float UnityEngine_Time__get_maximumDeltaTime() => Clock.MaximumDeltaTime;
        public static void UnityEngine_Time__set_maximumDeltaTime(float value) => Clock.MaximumDeltaTime = value;
        public static float UnityEngine_Time__get_smoothDeltaTime() => Clock.DeltaTime;
        public static float UnityEngine_Time__get_timeScale() => Clock.TimeScale;
        public static void UnityEngine_Time__set_timeScale(float value) => Clock.TimeScale = Math.Max(0f, value);
        public static int UnityEngine_Time__get_frameCount() => Clock.FrameCount;
        public static int UnityEngine_Time__get_renderedFrameCount() => Clock.FrameCount;
        public static float UnityEngine_Time__get_realtimeSinceStartup() => Clock.RealtimeSinceStartup;
        public static bool UnityEngine_Time__get_inFixedTimeStep() => Clock.InFixedTimeStep;

        // ------------------------------------------------------------ math



        /// <summary>A unit vector at right angles to n (Unity's OrthoNormalVectorFast).</summary>
        static Vector3 OrthoNormalFast(Vector3 n)
        {
            if (Math.Abs(n.z) > 0.70710678f)
            {
                float k = 1f / (float)Math.Sqrt(n.y * n.y + n.z * n.z);
                return new Vector3(0f, -n.z * k, n.y * k);
            }
            float k2 = 1f / (float)Math.Sqrt(n.x * n.x + n.y * n.y);
            return new Vector3(-n.y * k2, n.x * k2, 0f);
        }


        static Matrix4x4 Transpose(Matrix4x4 m) { var r = m; for (int i = 0; i < 4; i++) for (int j = 0; j < 4; j++) r[i, j] = m[j, i]; return r; }
        public static float UnityEngine_Mathf__GammaToLinearSpace(float value) => value <= 0.04045f ? value / 12.92f : MathF.Pow((value + 0.055f) / 1.055f, 2.4f);
        public static float UnityEngine_Mathf__LinearToGammaSpace(float value) => value <= 0.0031308f ? value * 12.92f : 1.055f * MathF.Pow(value, 1f / 2.4f) - 0.055f;
        public static float UnityEngine_Mathf__PerlinNoise(float x, float y) => Perlin.Noise(x, y);
    }
}
