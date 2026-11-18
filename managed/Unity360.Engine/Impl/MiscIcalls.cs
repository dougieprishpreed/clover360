using System;
using UnityEngine;

namespace Unity360.Engine
{
    public static partial class Icalls
    {
        // ------------------------------------------------------------ Random
        // Unity's generator is xorshift128 seeded through a Mersenne-style
        // initialiser. The float mapping and Range(float) formula still need the
        // V1 oracle (PORT_REVIEW A9); integer Range uses modulo as Unity does.
        static uint rx, ry, rz, rw;
        static int seed;

        public static void SeedRandom(int s)
        {
            seed = s;
            rx = (uint)s;
            ry = rx * 1812433253u + 1u;
            rz = ry * 1812433253u + 1u;
            rw = rz * 1812433253u + 1u;
        }

        static uint NextRandom()
        {
            uint t = rx ^ (rx << 11);
            rx = ry; ry = rz; rz = rw;
            rw = rw ^ (rw >> 19) ^ t ^ (t >> 8);
            return rw;
        }

        static float RandomValue() => (NextRandom() & 0x7FFFFFu) * (1f / 8388607f);

        public static int UnityEngine_Random__get_seed() => seed;
        public static void UnityEngine_Random__set_seed(int value) => SeedRandom(value);
        public static void UnityEngine_Random__InitState(int seed) => SeedRandom(seed);
        public static float UnityEngine_Random__get_value() => RandomValue();
        public static float UnityEngine_Random__Range(float min, float max) => min + (max - min) * RandomValue();
        public static int UnityEngine_Random__RandomRangeInt(int min, int max)
        {
            if (min < max) return min + (int)(NextRandom() % (uint)(max - min));
            if (min > max) return min - (int)(NextRandom() % (uint)(min - max));
            return min;
        }
        public static void UnityEngine_Random__GetRandomUnitCircle(out Vector2 output)
        {
            float a = RandomValue() * Mathf.PI * 2f, r = Mathf.Sqrt(RandomValue());
            output = new Vector2(Mathf.Cos(a) * r, Mathf.Sin(a) * r);
        }

        // ------------------------------------------------------------ Font
        public static void CreateFont(Font _font, string name)
        {
            if (Objects.Of(_font) == null) Objects.Register(_font, new NAsset(), name ?? "");
        }
        public static string[] UnityEngine_Font__GetOSInstalledFontNames() => new string[0];

        // List<T> internals, as Unity's NoAllocHelpers reach them natively.

        /// <summary>A list's backing array (its first Count items are the list's).</summary>
        static class ListItems<T>
        {
            [System.Runtime.CompilerServices.UnsafeAccessor(System.Runtime.CompilerServices.UnsafeAccessorKind.Field, Name = "_items")]
            static extern ref T[] Items(System.Collections.Generic.List<T> list);
            public static T[] Of(System.Collections.Generic.List<T> l) => Items(l);
        }
    }
}
