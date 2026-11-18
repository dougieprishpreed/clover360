using System;
using UnityEngine;

#pragma warning disable CS0162, CS0168, CS0219, CS8321
namespace Unity360.Engine
{
    public static unsafe partial class Icalls
    {
        public static void L_UnityEngine_Random__INTERNAL_get_state(out UnityEngine.Random.State value)
        {
            value = default;
            value.s0 = (int)rx; value.s1 = (int)ry; value.s2 = (int)rz; value.s3 = (int)rw;
        }

        public static void L_UnityEngine_Random__INTERNAL_set_state(ref UnityEngine.Random.State value)
        {
            rx = (uint)value.s0; ry = (uint)value.s1; rz = (uint)value.s2; rw = (uint)value.s3;
        }

        public static void L_UnityEngine_Random__INTERNAL_get_insideUnitSphere(out Vector3 value)
        {
            Vector3 v;
            do { v = new Vector3(RandomValue() * 2 - 1, RandomValue() * 2 - 1, RandomValue() * 2 - 1); } while (v.sqrMagnitude > 1f);
            value = v;
        }

        public static void L_UnityEngine_Random__INTERNAL_get_onUnitSphere(out Vector3 value)
        {
            L_UnityEngine_Random__INTERNAL_get_insideUnitSphere(out var v);
            value = v.sqrMagnitude > 1e-12f ? v.normalized : Vector3.up;
        }

        public static void L_UnityEngine_Random__INTERNAL_get_rotation(out Quaternion value)
            => value = MathX.Normalize(new Quaternion(RandomValue() * 2 - 1, RandomValue() * 2 - 1, RandomValue() * 2 - 1, RandomValue() * 2 - 1));

        public static void L_UnityEngine_Random__INTERNAL_get_rotationUniform(out Quaternion value) => L_UnityEngine_Random__INTERNAL_get_rotation(out value);

        public static void L_UnityEngine_Font__Internal_CreateFont(Font _font, string name)
        {
            if (Objects.Of(_font) == null) Objects.Register(_font, new NAsset(), name ?? "");
        }

        public static Array L_UnityEngine_NoAllocHelpers__ExtractArrayFromList(object list)
        {
            switch (list)
            {
                // UGUI's mesh channels, nine at every graphic's rebuild: no reflection for these.
                case System.Collections.Generic.List<Vector3> l3: return ListItems<Vector3>.Of(l3);
                case System.Collections.Generic.List<Vector2> l2: return ListItems<Vector2>.Of(l2);
                case System.Collections.Generic.List<Vector4> l4: return ListItems<Vector4>.Of(l4);
                case System.Collections.Generic.List<Color32> lc: return ListItems<Color32>.Of(lc);
                case System.Collections.Generic.List<int> li: return ListItems<int>.Of(li);
                case null: return null;
            }
            return list.GetType().GetField("_items", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.GetValue(list) as Array;
        }

        public static void L_UnityEngine_NoAllocHelpers__ResizeList(object list, int size)
        {
            if (list == null) return;
            var t = list.GetType();
            var bf = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            var items = t.GetField("_items", bf);
            var arr = items.GetValue(list) as Array;
            if (arr == null || arr.Length < size)
            {
                var n = Array.CreateInstance(t.GetGenericArguments()[0], size);
                if (arr != null) Array.Copy(arr, n, arr.Length);
                items.SetValue(list, n);
            }
            t.GetField("_size", bf).SetValue(list, size);
            var ver = t.GetField("_version", bf);
            if (ver != null) ver.SetValue(list, (int)ver.GetValue(list) + 1);
        }

    }
}
