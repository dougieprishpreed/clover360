using System;
using UnityEngine;

#pragma warning disable CS0162, CS0168, CS0219, CS8321
namespace Unity360.Engine
{
    public static unsafe partial class Icalls
    {
        public static string L_UnityEngine_TextAsset__get_text(TextAsset self)
        {
            var b = TextAssetBytes(self);
            return b == null ? null : new System.Text.UTF8Encoding(false).GetString(b);
        }

        public static byte[] L_UnityEngine_TextAsset__get_bytes(TextAsset self) => TextAssetBytes(self) ?? new byte[0];

        public static void L_UnityEngine_TextAsset__Internal_CreateTextAsset(TextAsset @mono)
        {
            Objects.Register(@mono, new NAsset(), "", persistent: false);
        }

    }
}
