using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

#pragma warning disable CS0162, CS0168, CS0219, CS8321
namespace Unity360.Engine
{
    public static unsafe partial class Icalls
    {
        public static RenderTexture L_UnityEngine_RenderTexture__INTERNAL_CALL_GetTemporary_Internal(ref RenderTextureDescriptor desc)
            => Effects.GetTemporary(desc.width, desc.height);

        public static void L_UnityEngine_RenderTexture__ReleaseTemporary(RenderTexture temp) => Effects.ReleaseTemporary(temp);

        public static void L_UnityEngine_RenderTexture__Internal_CreateRenderTexture(RenderTexture rt)
        {
            if (Objects.Of(rt) == null) Objects.Register(rt, new NAsset(), "RenderTexture");
        }

        public static void L_UnityEngine_Graphics__Blit(Texture source, RenderTexture dest) => Effects.Blit(source, dest, null, -1);

        public static void L_UnityEngine_Graphics__INTERNAL_CALL_Blit(Texture source, RenderTexture dest, ref Vector2 scale, ref Vector2 offset) => Effects.Blit(source, dest, null, -1);

        public static void L_UnityEngine_Graphics__INTERNAL_CALL_Internal_BlitMaterial(Texture source, RenderTexture dest, Material mat, int pass, bool setRT, ref Vector2 scale, ref Vector2 offset)
            => Effects.Blit(source, dest, mat, pass);

    }
}
