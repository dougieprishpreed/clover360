using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace Unity360.Engine
{
    // Native-backed value classes (AnimationCurve, Gradient, RectOffset): their
    // state lives here, keyed by the managed object.
    public static partial class Icalls
    {
        /// <summary>The serialized m_PreInfinity / m_PostInfinity codes (0 ping-pong, 1 loop, 2 clamp).</summary>
        public static WrapMode CurveWrapFromInternal(int code) => code == 0 ? WrapMode.PingPong : code == 1 ? WrapMode.Loop : WrapMode.ClampForever;

        static void Sort(Curve c) => c.Keys.Sort((a, b) => a.time.CompareTo(b.time));


        public static float EvaluateCurve(List<Keyframe> keys, WrapMode pre, WrapMode post, float t)
        {
            int n = keys.Count;
            if (n == 0) return 0f;
            if (n == 1) return keys[0].value;
            float t0 = keys[0].time, t1 = keys[n - 1].time, len = t1 - t0;
            if (t < t0 || t > t1)
            {
                var mode = t < t0 ? pre : post;
                if (len > 0f && (mode == WrapMode.Loop || mode == WrapMode.PingPong))
                {
                    float x = (t - t0) / len;
                    if (mode == WrapMode.Loop) x -= MathF.Floor(x);
                    else { x = x - 2f * MathF.Floor(x / 2f); if (x > 1f) x = 2f - x; }
                    t = t0 + x * len;
                }
                else return t < t0 ? keys[0].value : keys[n - 1].value;
            }
            int i = 0;
            while (i < n - 2 && t > keys[i + 1].time) i++;
            var a = keys[i]; var b = keys[i + 1];
            float dt = b.time - a.time;
            if (dt <= 0f) return b.value;
            if (float.IsInfinity(a.outTangent) || float.IsInfinity(b.inTangent)) return a.value;
            float s = (t - a.time) / dt, s2 = s * s, s3 = s2 * s;
            float m0 = a.outTangent * dt, m1 = b.inTangent * dt;
            return (2 * s3 - 3 * s2 + 1) * a.value + (s3 - 2 * s2 + s) * m0 + (s3 - s2) * m1 + (-2 * s3 + 3 * s2) * b.value;
        }

    }
}
