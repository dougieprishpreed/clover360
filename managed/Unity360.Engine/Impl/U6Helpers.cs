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
