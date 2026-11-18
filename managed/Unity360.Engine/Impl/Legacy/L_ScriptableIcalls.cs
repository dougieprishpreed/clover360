using System;
using UnityEngine;

#pragma warning disable CS0162, CS0168, CS0219, CS8321
namespace Unity360.Engine
{
    public static unsafe partial class Icalls
    {
        public static void L_UnityEngine_ScriptableObject__Internal_CreateScriptableObject(ScriptableObject self)
        {
            if (Objects.Of(self) != null) return;
            Objects.Register(self, new NAsset(), "");
            if (AssetDb.Loading > 0) return;   // a loaded asset gets its messages after its fields
            ScriptableMessages(self);
        }

        public static ScriptableObject L_UnityEngine_ScriptableObject__CreateInstanceFromType(Type type)
        {
            if (type == null || !typeof(ScriptableObject).IsAssignableFrom(type) || type.IsAbstract) return null;
            return (ScriptableObject)Lifecycle.NewManaged(type);
        }

        public static ScriptableObject L_UnityEngine_ScriptableObject__CreateInstance(string className)
            => L_UnityEngine_ScriptableObject__CreateInstanceFromType(Find.TypeByName(className));

        public static void L_UnityEngine_ScriptableObject__INTERNAL_CALL_SetDirty(ScriptableObject self) { }

    }
}
