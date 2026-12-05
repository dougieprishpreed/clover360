using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Bindings;
using UObject = UnityEngine.Object;

namespace Unity360.Engine
{
    /// <summary>
    /// Unity 6's binding conventions, from the engine side:
    ///   object arguments  IntPtr = the object's m_CachedPtr (Objects.At)
    ///   object results    IntPtr = a GCHandle to the managed object (Objects.Ret)
    ///   strings in        ref ManagedSpanWrapper (char*, length; begin 0 = null, 1 = "")
    ///   strings out       out ManagedSpanWrapper, freed by the caller through BindingsAllocator.Free
    ///   arrays out        BlittableArrayWrapper (Bind.OutArray: a scratch copy the caller copies at once)
    /// </summary>
    public static unsafe class Bind
    {
        public static string Str(ref ManagedSpanWrapper s)
        {
            if (s.begin == null) return null;
            if (s.length == 0) return string.Empty;
            return new string((char*)s.begin, 0, s.length);
        }

        /// <summary>
        /// Str for names asked again and again (input axes and buttons): the same string each time for the same
        /// characters, not a new one a call (Rewired asks for its axes every frame: 2.8 MB a jackpot run's half minute,
        /// rp17). The first 128 names are kept.
        /// </summary>
        public static string Name(ref ManagedSpanWrapper s)
        {
            if (s.begin == null) return null;
            if (s.length == 0) return string.Empty;
            var span = new ReadOnlySpan<char>(s.begin, s.length);
            for (int i = 0; i < names.Count; i++)
            {
                var n = names[i];
                if (n.Length == span.Length && span.SequenceEqual(n)) return n;
            }
            var str = new string(span);
            if (names.Count < 128) names.Add(str);
            return str;
        }
        static readonly System.Collections.Generic.List<string> names = new System.Collections.Generic.List<string>();

        public static ReadOnlySpan<char> Span(ref ManagedSpanWrapper s) =>
            s.begin == null || s.length == 0 ? ReadOnlySpan<char>.Empty : new ReadOnlySpan<char>(s.begin, s.length);

        /// <summary>An out string: a copy in memory the caller frees (OutStringMarshaller.GetStringAndDispose).</summary>
        public static void OutStr(string v, out ManagedSpanWrapper ret)
        {
            if (v == null) { ret = default; return; }
            if (v.Length == 0) { ret = new ManagedSpanWrapper((void*)1, 0); return; }
            var p = (char*)NativeMemory.Alloc((nuint)(v.Length * 2));
            v.AsSpan().CopyTo(new Span<char>(p, v.Length));
            ret = new ManagedSpanWrapper(p, v.Length);
        }

        // One scratch block for array results: BlittableArrayWrapper.Unmarshal copies it into a new
        // managed array straight after the engine method returns (DataIsNativePointer).
        static byte* scratch;
        static int scratchSize;

        public static void OutArray<T>(ReadOnlySpan<T> v, out BlittableArrayWrapper ret) where T : unmanaged
        {
            int bytes = v.Length * sizeof(T);
            if (bytes > scratchSize)
            {
                if (scratch != null) NativeMemory.Free(scratch);
                scratchSize = Math.Max(bytes, 4096);
                scratch = (byte*)NativeMemory.Alloc((nuint)scratchSize);
            }
            v.CopyTo(new Span<T>(scratch, v.Length));
            ret = new BlittableArrayWrapper(scratch, v.Length);
            ret.updateFlags = v.Length == 0 ? BlittableArrayWrapper.UpdateFlags.DataIsEmpty : BlittableArrayWrapper.UpdateFlags.DataIsNativePointer;
        }

        public static void OutNullArray(out BlittableArrayWrapper ret)
        {
            ret = new BlittableArrayWrapper(null, 0);
            ret.updateFlags = BlittableArrayWrapper.UpdateFlags.DataIsNull;
        }

        /// <summary>The managed object behind an object argument (null for none or destroyed).</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static T Obj<T>(IntPtr p) where T : UObject => (T)Objects.At(p)?.Managed;

        public static Type TypeByName(ReadOnlySpan<char> name) => Find.TypeByName(name.ToString());
    }

    public static unsafe partial class Icalls
    {
        public static void* UnityEngine_Bindings_BindingsAllocator__Malloc(int size) => NativeMemory.Alloc((nuint)Math.Max(size, 1));
        public static void UnityEngine_Bindings_BindingsAllocator__Free(void* ptr)
        {
            if ((nuint)ptr > 1) NativeMemory.Free(ptr);
        }
        public static void UnityEngine_Bindings_BindingsAllocator__FreeNativeOwnedMemory(void* ptr)
        {
            if ((nuint)ptr > 1) NativeMemory.Free(ptr);
        }
    }
}
