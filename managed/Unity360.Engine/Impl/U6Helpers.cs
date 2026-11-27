using System;
using UnityEngine;

namespace Unity360.Engine
{
    public static partial class Icalls
    {
        // Render textures' sizes: set by scripts and temporaries (Effects.GetTemporary), else the asset's.
        public static int RtWidth(RenderTexture mono)
            => Props.TryGet<int>(mono, "rt.width", out int w) ? w : (int)Tree.Int((Objects.Of(mono) as NAsset)?.Source?.Tree, "m_Width", ScreenWidth);
        public static int RtHeight(RenderTexture mono)
            => Props.TryGet<int>(mono, "rt.height", out int h) ? h : (int)Tree.Int((Objects.Of(mono) as NAsset)?.Source?.Tree, "m_Height", ScreenHeight);
        public static void RtSetWidth(RenderTexture mono, int width) => Props.Set(mono, "rt.width", width, "engine RenderTexture.width");
        public static void RtSetHeight(RenderTexture mono, int height) => Props.Set(mono, "rt.height", height, "engine RenderTexture.height");
    }

    public static partial class Scriptables
    {
        /// <summary>The ScriptableObject constructor registers the object; Unity then sends Awake and OnEnable.</summary>
        public static void RegisterScriptable(ScriptableObject self)
        {
            if (Objects.Of(self) != null) return;
            Objects.Register(self, new NAsset(), "");
            if (AssetDb.Loading > 0) return;   // a loaded asset gets its messages after its fields
            Icalls.ScriptableMessages(self);
        }

        public static ScriptableObject CreateScriptableInstance(Type type)
        {
            if (type == null || !typeof(ScriptableObject).IsAssignableFrom(type) || type.IsAbstract) return null;
            return (ScriptableObject)Lifecycle.NewManaged(type);
        }

    }
}

namespace Unity360.Engine
{
    // Unity 6's Sprite UV queries (UGUI's DataUtility reads them through the sprite now).
    public static partial class Icalls
    {
        public static void UnityEngine_Sprite__GetOuterUVs_Injected(System.IntPtr self, out UnityEngine.Vector4 ret)
            => L_UnityEngine_Sprites_DataUtility__INTERNAL_CALL_GetOuterUV(Bind.Obj<UnityEngine.Sprite>(self), out ret);
        public static void UnityEngine_Sprite__GetInnerUVs_Injected(System.IntPtr self, out UnityEngine.Vector4 ret)
            => L_UnityEngine_Sprites_DataUtility__INTERNAL_CALL_GetInnerUV(Bind.Obj<UnityEngine.Sprite>(self), out ret);
        public static void UnityEngine_Sprite__GetPadding_Injected(System.IntPtr self, out UnityEngine.Vector4 ret)
            => L_UnityEngine_Sprites_DataUtility__INTERNAL_CALL_GetPadding(Bind.Obj<UnityEngine.Sprite>(self), out ret);
    }
}

namespace Unity360.Engine
{
    // Unity 6's Texture size and sampler state (width/height read the data size now).
    public static partial class Icalls
    {
        public static int UnityEngine_Texture__GetDataWidth_Injected(System.IntPtr self)
        {
            var t = Bind.Obj<UnityEngine.Texture>(self);
            return t is UnityEngine.RenderTexture rt ? RtWidth(rt) : TextureWidth(t);
        }
        public static int UnityEngine_Texture__GetDataHeight_Injected(System.IntPtr self)
        {
            var t = Bind.Obj<UnityEngine.Texture>(self);
            return t is UnityEngine.RenderTexture rt ? RtHeight(rt) : TextureHeight(t);
        }
        public static void UnityEngine_Texture__set_filterMode_Injected(System.IntPtr self, UnityEngine.FilterMode value)
        {
            var t = Bind.Obj<UnityEngine.Texture>(self);
            Props.Set(t, "filterMode", value, "engine Texture.filterMode");
            var no = Objects.Of(t);
            if (no != null) no.Filter = -1;   // PointFiltered works it out again
        }
        public static void UnityEngine_Texture__set_wrapMode_Injected(System.IntPtr self, UnityEngine.TextureWrapMode value)
        {
            var t = Bind.Obj<UnityEngine.Texture>(self);
            Props.Set(t, "wrapMode", value, "engine Texture.wrapMode");
            var no = Objects.Of(t);
            if (no != null) no.Wrap = -1;   // RepeatBits works it out again
        }
        public static void UnityEngine_Texture__set_anisoLevel_Injected(System.IntPtr self, int value) { }
        public static bool UnityEngine_Texture__get_isReadable_Injected(System.IntPtr self) => true;
        // Unity 6.2: Texture2D's own isReadable; a sprite's and a UI renderer's secondary textures (none here)
        public static bool UnityEngine_Texture2D__get_isReadable_Injected(System.IntPtr self) => true;
        public static int UnityEngine_Sprite__GetSecondaryTextureCount_Injected(System.IntPtr self) => 0;
        public static void UnityEngine_CanvasRenderer__SetSecondaryTextureCount_Injected(System.IntPtr self, int size) { }
    }
}
