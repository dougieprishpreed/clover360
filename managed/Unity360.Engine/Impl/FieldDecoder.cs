using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UObject = UnityEngine.Object;

namespace Unity360.Engine
{
    /// <summary>
    /// Decodes a script's serialized field bytes (Unity 6 binary format,
    /// no type tree) by walking the real managed type with Unity's
    /// serialization rules. Every object must consume its bytes exactly; a
    /// mismatch is reported once per type and the object keeps its defaults
    /// from that field on.
    /// </summary>
    public static class FieldDecoder
    {
        public static int Decoded, Mismatched;
        static readonly HashSet<Type> reported = new HashSet<Type>();

        sealed class Bin
        {
            public readonly byte[] D; public int P;
            public readonly ChobFile File; public readonly SceneBuild Scene;
            public Bin(byte[] d, ChobFile f, SceneBuild s) { D = d; File = f; Scene = s; }
            public void Need(int n) { if (P + n > D.Length) throw new FormatException("read past end at " + P + "+" + n + " of " + D.Length); }
            public int I32() { Need(4); int v = D[P] | D[P + 1] << 8 | D[P + 2] << 16 | D[P + 3] << 24; P += 4; return v; }
            public long I64() { long lo = (uint)I32(), hi = (uint)I32(); return lo | hi << 32; }
            public float F32() => BitConverter.Int32BitsToSingle(I32());
            public double F64() => BitConverter.Int64BitsToDouble(I64());
            public byte U8() { Need(1); return D[P++]; }
            public short I16() { Need(2); short v = (short)(D[P] | D[P + 1] << 8); P += 2; return v; }
            public void Align() { P = (P + 3) & ~3; }
        }

        public static void Apply(object target, ChobObject co, SceneBuild scene)
        {
            if (!(Tree.Get(co.Tree, "_raw") is byte[] raw)) return;
            var b = new Bin(raw, co.File, scene);
            var t = target.GetType();
            try
            {
                ReadFields(b, target, t, 0);
                if (b.P != raw.Length) Mismatch(t, $"consumed {b.P} of {raw.Length} bytes");
                else Decoded++;
            }
            catch (Exception e) { Mismatch(t, e.GetType().Name + " at byte " + b.P + " of " + raw.Length + ": " + e.Message); }
        }

        static string Show(object v)
        {
            if (v == null) return "null";
            if (v is string s) return "\"" + (s.Length > 40 ? s.Substring(0, 40) + "..." : s) + "\"";
            if (v is Array a) return v.GetType().GetElementType().Name + "[" + a.Length + "]";
            if (v is IList l) return "List[" + l.Count + "]";
            return v.ToString();
        }

        static void Mismatch(Type t, string what)
        {
            Mismatched++;
            if (reported.Add(t)) AssetDb.Problem("serialized fields of " + t.FullName + ": " + what);
        }

        static void ReadFields(Bin b, object obj, Type t, int depth)
        {
            var plan = PlanOf(t);
            var fields = plan.Fields ??= Serialization.Fields(t);
            var fplans = plan.FieldPlans ??= Array.ConvertAll(fields, f => PlanOf(f.FieldType));
            for (int i = 0; i < fields.Length; i++)
            {
                var f = fields[i];
                if (depth > 7 && !Serialization.DepthAllows(f.FieldType, depth)) continue;
                int at = b.P;
                object v = Read(b, fplans[i], depth, true);
                Trace?.Invoke(new string(' ', depth * 2) + at + " " + f.DeclaringType.Name + "." + f.Name + " : " + f.FieldType.Name + " = " + Show(v));
                f.SetValue(obj, v);
            }
        }

        // What a type is to the decoder, worked out once: the decoder asked the type system for each value read
        // (IsEnum, GetTypeCode, IsAssignableFrom, IsArray, Namespace, Name), and NativeAOT decodes its metadata at
        // each such question: the loading scene's controller maps, fonts and languages took the console 5 s.
        enum Kind : byte { Composite, Enum, Bool, U8, I8, I16, U16, Char, I32, U32, I64, U64, F32, F64, String, Object, Array, List, Unity }

        sealed class Plan
        {
            public Kind Kind;
            public Type Type, Elem;
            public Plan Under, ElemPlan;     // an enum's underlying type; an array's or list's elements
            public string Unity;             // a UnityEngine struct or native class read by UnityStruct
            public FieldInfo[] Fields;
            public Plan[] FieldPlans;
            public ConstructorInfo Ctor;     // a class's parameterless constructor (null: made uninitialised)
            public bool CtorKnown;
        }

        static readonly Dictionary<Type, Plan> plans = new Dictionary<Type, Plan>();

        static Plan PlanOf(Type t)
        {
            if (plans.TryGetValue(t, out var p)) return p;
            p = new Plan { Type = t };
            plans[t] = p;
            if (t.IsEnum) { p.Kind = Kind.Enum; p.Under = PlanOf(Enum.GetUnderlyingType(t)); return p; }
            switch (Type.GetTypeCode(t))
            {
                case TypeCode.Boolean: p.Kind = Kind.Bool; return p;
                case TypeCode.Byte: p.Kind = Kind.U8; return p;
                case TypeCode.SByte: p.Kind = Kind.I8; return p;
                case TypeCode.Int16: p.Kind = Kind.I16; return p;
                case TypeCode.UInt16: p.Kind = Kind.U16; return p;
                case TypeCode.Char: p.Kind = Kind.Char; return p;
                case TypeCode.Int32: p.Kind = Kind.I32; return p;
                case TypeCode.UInt32: p.Kind = Kind.U32; return p;
                case TypeCode.Int64: p.Kind = Kind.I64; return p;
                case TypeCode.UInt64: p.Kind = Kind.U64; return p;
                case TypeCode.Single: p.Kind = Kind.F32; return p;
                case TypeCode.Double: p.Kind = Kind.F64; return p;
                case TypeCode.String: p.Kind = Kind.String; return p;
            }
            if (typeof(UObject).IsAssignableFrom(t)) { p.Kind = Kind.Object; return p; }
            if (t.IsArray) { p.Kind = Kind.Array; p.Elem = t.GetElementType(); return p; }
            if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(List<>)) { p.Kind = Kind.List; p.Elem = t.GetGenericArguments()[0]; return p; }
            if (t.Namespace == "UnityEngine" && UnityNames.Contains(t.Name)) { p.Kind = Kind.Unity; p.Unity = t.Name; return p; }
            p.Kind = Kind.Composite;
            return p;
        }

        static readonly HashSet<string> UnityNames = new HashSet<string>
        {
            "Vector2", "Vector3", "Vector4", "Quaternion", "Color", "Color32", "Rect", "Bounds", "LayerMask", "Vector2Int", "Vector3Int",
            "Matrix4x4", "AnimationCurve", "Gradient", "RectOffset",
        };

        static object Read(Bin b, Type t, int depth, bool aligned) => Read(b, PlanOf(t), depth, aligned);

        static object Read(Bin b, Plan p, int depth, bool aligned)
        {
            switch (p.Kind)
            {
                case Kind.Enum: return Enum.ToObject(p.Type, Read(b, p.Under, depth, aligned));
                case Kind.Bool: { var v = b.U8() != 0; if (aligned) b.Align(); return v ? True : False; }
                case Kind.U8: { var v = b.U8(); if (aligned) b.Align(); return v; }
                case Kind.I8: { var v = (sbyte)b.U8(); if (aligned) b.Align(); return v; }
                case Kind.I16: { var v = b.I16(); if (aligned) b.Align(); return v; }
                case Kind.U16: { var v = (ushort)b.I16(); if (aligned) b.Align(); return v; }
                case Kind.Char: { var v = (char)b.I16(); if (aligned) b.Align(); return v; }
                case Kind.I32: { int v = b.I32(); return v >= -128 && v < 1024 ? SmallInts[v + 128] : v; }
                case Kind.U32: return (uint)b.I32();
                case Kind.I64: return b.I64();
                case Kind.U64: return (ulong)b.I64();
                case Kind.F32:
                    {
                        float v = b.F32();
                        return BitConverter.SingleToInt32Bits(v) switch { 0 => FloatZero, 0x3F800000 => FloatOne, _ => v };
                    }
                case Kind.F64: return b.F64();
                case Kind.String: return Str(b);
                case Kind.Object:
                    {
                        var ptr = new PPtr(b.I32(), b.I64());
                        if (ptr.IsNull) return null;
                        var o = AssetDb.Resolve(b.File, ptr, b.Scene);
                        return o != null && p.Type.IsInstanceOfType(o) ? o : null;
                    }
                case Kind.Array:
                    {
                        int n = Count(b);
                        var arr = Array.CreateInstance(p.Elem, n);
                        if (!FillPrimitives(b, arr, n))
                        {
                            var ep = p.ElemPlan ??= PlanOf(p.Elem);
                            for (int i = 0; i < n; i++) arr.SetValue(Read(b, ep, depth + 1, false), i);
                        }
                        b.Align();
                        return arr;
                    }
                case Kind.List:
                    {
                        int n = Count(b);
                        var list = (IList)Activator.CreateInstance(p.Type);
                        var ep = p.ElemPlan ??= PlanOf(p.Elem);
                        for (int i = 0; i < n; i++) list.Add(Read(b, ep, depth + 1, false));
                        b.Align();
                        return list;
                    }
                case Kind.Unity:
                    UnityStruct(b, p.Unity, out var us);
                    return us;
            }
            // [Serializable] class or struct, inline. Unity runs a parameterless
            // constructor when the class has one, else makes it uninitialised.
            var inst = New(p);
            ReadFields(b, inst, p.Type, depth + 1);
            return inst;
        }

        // Shared boxes for the values decoded most (boxes can't change; SetValue unboxes them): every field's value
        // was boxed anew, 15 MB of the boot's and the room's garbage in ints, floats and flags.
        static readonly object True = true, False = false, FloatZero = 0f, FloatOne = 1f;
        static readonly object[] SmallInts = MakeSmallInts();
        static object[] MakeSmallInts() { var a = new object[1152]; for (int i = 0; i < a.Length; i++) a[i] = i - 128; return a; }

        static string Str(Bin b)
        {
            int n = b.I32();
            b.Need(n);
            var s = System.Text.Encoding.UTF8.GetString(b.D, b.P, n);
            b.P += n; b.Align();
            return s;
        }

        /// <summary>An array of numbers, flags or strings read straight into its elements (no box per element).</summary>
        static bool FillPrimitives(Bin b, Array arr, int n)
        {
            switch (arr)
            {
                case int[] a: for (int i = 0; i < n; i++) a[i] = b.I32(); return true;
                case float[] a: for (int i = 0; i < n; i++) a[i] = b.F32(); return true;
                case byte[] a: b.Need(n); Buffer.BlockCopy(b.D, b.P, a, 0, n); b.P += n; return true;
                case bool[] a: for (int i = 0; i < n; i++) a[i] = b.U8() != 0; return true;
                case uint[] a: for (int i = 0; i < n; i++) a[i] = (uint)b.I32(); return true;
                case short[] a: for (int i = 0; i < n; i++) a[i] = b.I16(); return true;
                case ushort[] a: for (int i = 0; i < n; i++) a[i] = (ushort)b.I16(); return true;
                case long[] a: for (int i = 0; i < n; i++) a[i] = b.I64(); return true;
                case string[] a: for (int i = 0; i < n; i++) a[i] = Str(b); return true;
                case Vector2[] a: for (int i = 0; i < n; i++) a[i] = new Vector2(b.F32(), b.F32()); return true;
                case Vector3[] a: for (int i = 0; i < n; i++) a[i] = new Vector3(b.F32(), b.F32(), b.F32()); return true;
                case Color[] a: for (int i = 0; i < n; i++) a[i] = new Color(b.F32(), b.F32(), b.F32(), b.F32()); return true;
            }
            return false;
        }

        public static object New(Type t) => New(PlanOf(t));

        static object New(Plan p)
        {
            var t = p.Type;
            if (t.IsValueType) return Activator.CreateInstance(t);
            if (!p.CtorKnown)
            {
                p.Ctor = t.GetConstructor(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, Type.EmptyTypes, null);
                p.CtorKnown = true;
            }
            return p.Ctor != null ? p.Ctor.Invoke(null) : System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(t);
        }

        /// <summary>When set, every decoded field is reported (offset, name, type, value).</summary>
        public static Action<string> Trace;

        static int Count(Bin b)
        {
            int n = b.I32();
            if (n < 0 || n > b.D.Length - b.P + 1 && n > 1 << 20) throw new FormatException("bad element count " + n);
            return n;
        }

        static bool UnityStruct(Bin b, string name, out object v)
        {
            v = null;
            switch (name)
            {
                case "Vector2": v = new Vector2(b.F32(), b.F32()); return true;
                case "Vector3": v = new Vector3(b.F32(), b.F32(), b.F32()); return true;
                case "Vector4": v = new Vector4(b.F32(), b.F32(), b.F32(), b.F32()); return true;
                case "Quaternion": v = new Quaternion(b.F32(), b.F32(), b.F32(), b.F32()); return true;
                case "Color": v = new Color(b.F32(), b.F32(), b.F32(), b.F32()); return true;
                case "Color32": v = new Color32(b.U8(), b.U8(), b.U8(), b.U8()); return true;
                case "Rect": v = new Rect(b.F32(), b.F32(), b.F32(), b.F32()); return true;
                case "Bounds":
                    {
                        var c = new Vector3(b.F32(), b.F32(), b.F32());
                        var e = new Vector3(b.F32(), b.F32(), b.F32());
                        v = new Bounds(c, e * 2f); return true;
                    }
                case "LayerMask": { LayerMask m = b.I32(); v = m; return true; }
                case "Vector2Int": v = new Vector2Int(b.I32(), b.I32()); return true;
                case "Vector3Int": v = new Vector3Int(b.I32(), b.I32(), b.I32()); return true;
                case "Matrix4x4":
                    {
                        var m = new Matrix4x4();
                        for (int r = 0; r < 4; r++) for (int c = 0; c < 4; c++) m[r, c] = b.F32();
                        v = m; return true;
                    }
                case "AnimationCurve":
                    {
                        int n = Count(b);
                        var keys = new Keyframe[n];
                        // Unity 2018+: time, value, inSlope, outSlope, weightedMode, inWeight, outWeight
                        for (int i = 0; i < n; i++)
                        {
                            float kt = b.F32(), kv = b.F32(), ki = b.F32(), ko = b.F32();
                            int wm = b.I32(); float wi = b.F32(), wo = b.F32();
                            keys[i] = new Keyframe(kt, kv, ki, ko, wi, wo) { weightedMode = (WeightedMode)wm };
                        }
                        int pre = b.I32(), post = b.I32(); b.I32();   // rotation order
                        var curve = new AnimationCurve(keys);
                        curve.preWrapMode = Icalls.CurveWrapFromInternal(pre);
                        curve.postWrapMode = Icalls.CurveWrapFromInternal(post);
                        v = curve; return true;
                    }
                case "Gradient":
                    {
                        var cols = new Color[8];
                        for (int i = 0; i < 8; i++) cols[i] = new Color(b.F32(), b.F32(), b.F32(), b.F32());
                        var ct = new ushort[8]; var at = new ushort[8];
                        for (int i = 0; i < 8; i++) ct[i] = (ushort)b.I16();
                        for (int i = 0; i < 8; i++) at[i] = (ushort)b.I16();
                        int mode = b.I32();
                        b.I32();   // m_ColorSpace (Unity 2022.2+)
                        int nc = b.U8(), na = b.U8(); b.Align();
                        var g = new Gradient();
                        var ck = new GradientColorKey[nc];
                        for (int i = 0; i < nc; i++) ck[i] = new GradientColorKey(cols[i], ct[i] / 65535f);
                        var ak = new GradientAlphaKey[na];
                        for (int i = 0; i < na; i++) ak[i] = new GradientAlphaKey(cols[i].a, at[i] / 65535f);
                        g.SetKeys(ck, ak);
                        g.mode = (GradientMode)mode;
                        v = g; return true;
                    }
                case "RectOffset": v = new RectOffset(b.I32(), b.I32(), b.I32(), b.I32()); return true;
            }
            return false;
        }
    }
}
