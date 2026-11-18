using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UObject = UnityEngine.Object;

#pragma warning disable CS0162, CS0168, CS0219, CS8321
namespace Unity360.Engine
{
    public static unsafe partial class Icalls
    {
        public static int L_UnityEngine_Animator__StringToHash(string name) => (int)Crc32(name ?? "");

        public static AnimatorStateInfo L_UnityEngine_Animator__GetCurrentAnimatorStateInfo(Animator self, int layerIndex)
        {
            var a = Ready(self);
            if (a == null || layerIndex < 0 || layerIndex >= a.Layers.Length) return default;
            return StateInfo(a, layerIndex, a.Layers[layerIndex].Current);
        }

        public static AnimatorStateInfo L_UnityEngine_Animator__GetNextAnimatorStateInfo(Animator self, int layerIndex)
        {
            var a = Ready(self);
            if (a == null || layerIndex < 0 || layerIndex >= a.Layers.Length || a.Layers[layerIndex].Next == null) return default;
            return StateInfo(a, layerIndex, a.Layers[layerIndex].Next);
        }

        public static bool L_UnityEngine_Animator__IsInTransition(Animator self, int layerIndex)
        {
            var a = Ready(self);
            return a != null && layerIndex >= 0 && layerIndex < a.Layers.Length && a.Layers[layerIndex].Next != null;
        }

        public static void L_UnityEngine_Animator__GetAnimatorTransitionInfo(Animator self, int layerIndex, out AnimatorTransitionInfo info)
        {
            info = default;
            var a = Ready(self);
            if (a == null || layerIndex < 0 || layerIndex >= a.Layers.Length) return;
            var l = a.Layers[layerIndex];
            if (l.Next == null || l.Transition == null) return;
            info.m_FullPath = (int)l.Transition.FullPath; info.m_Name = (int)l.Transition.Name; info.m_UserName = (int)l.Transition.UserName;
            info.m_Duration = l.Transition.Duration; info.m_HasFixedDuration = l.Transition.FixedDuration;
            info.m_NormalizedTime = l.TransitionLength > 0 ? l.TransitionTime / l.TransitionLength : 1f;
        }

        public static string L_UnityEngine_Animator__GetLayerName(Animator self, int layerIndex)
        {
            var a = Ready(self);
            return a != null && a.Data != null && layerIndex >= 0 && layerIndex < a.Data.Layers.Length ? a.Data.Layers[layerIndex].Name : null;
        }

        public static int L_UnityEngine_Animator__GetLayerIndex(Animator self, string layerName)
        {
            var a = Ready(self);
            if (a?.Data == null) return -1;
            for (int i = 0; i < a.Data.Layers.Length; i++) if (a.Data.Layers[i].Name == layerName) return i;
            return -1;
        }

        public static int L_UnityEngine_Animator__get_layerCount(Animator self) => Ready(self)?.Layers.Length ?? 0;

        public static float L_UnityEngine_Animator__GetLayerWeight(Animator self, int layerIndex)
        {
            var a = Ready(self);
            return a != null && layerIndex >= 0 && layerIndex < a.Layers.Length ? a.Layers[layerIndex].Weight : 0f;
        }

        public static void L_UnityEngine_Animator__SetLayerWeight(Animator self, int layerIndex, float weight)
        {
            var a = Ready(self);
            if (a != null && layerIndex > 0 && layerIndex < a.Layers.Length)
            {
                if (a.TraceNow && a.Layers[layerIndex].Weight != weight) Log.Line($"TRACE anim frame {Clock.FrameCount} {a.GameObject.Name} layer {layerIndex} weight {weight}");
                a.Layers[layerIndex].Weight = weight;
            }
        }

        public static bool L_UnityEngine_Animator__HasState(Animator self, int layerIndex, int stateID) => Ready(self)?.FindState(layerIndex, (uint)stateID) >= 0;

        public static void L_UnityEngine_Animator__Play(Animator self, int stateNameHash, int layer, float normalizedTime) => PlayRequest(self, stateNameHash, layer, normalizedTime, null, 0, false);

        public static void L_UnityEngine_Animator__PlayInFixedTime(Animator self, int stateNameHash, int layer, float fixedTime) => PlayRequest(self, stateNameHash, layer, fixedTime, null, 0, true);

        public static void L_UnityEngine_Animator__CrossFade(Animator self, int stateHashName, float normalizedTransitionDuration, int layer, float normalizedTimeOffset, float normalizedTransitionTime)
            => PlayRequest(self, stateHashName, layer, 0, normalizedTransitionDuration, normalizedTimeOffset, false);

        public static void L_UnityEngine_Animator__CrossFadeInFixedTime(Animator self, int stateHashName, float fixedTransitionDuration, int layer, float fixedTimeOffset, float normalizedTransitionTime)
            => PlayRequest(self, stateHashName, layer, 0, fixedTransitionDuration, fixedTimeOffset, true);

        public static void L_UnityEngine_Animator__Update(Animator self, float deltaTime) => Ready(self)?.Update(deltaTime);

        public static void L_UnityEngine_Animator__Rebind(Animator self) => Anim(self)?.Rebind(false);

        public static bool L_UnityEngine_Animator__get_isInitialized(Animator self) => Anim(self)?.Initialized ?? false;

        public static bool L_UnityEngine_Animator__get_hasBoundPlayables(Animator self) => false;

        public static float L_UnityEngine_Animator__get_speed(Animator self) => Anim(self)?.Speed ?? 1f;

        public static void L_UnityEngine_Animator__set_speed(Animator self, float value) { var a = Anim(self); if (a != null) a.Speed = value; }

        public static AnimatorUpdateMode L_UnityEngine_Animator__get_updateMode(Animator self) => Anim(self)?.UpdateMode ?? 0;

        public static void L_UnityEngine_Animator__set_updateMode(Animator self, AnimatorUpdateMode value) { var a = Anim(self); if (a != null) a.UpdateMode = value; }

        public static AnimatorCullingMode L_UnityEngine_Animator__get_cullingMode(Animator self) => Anim(self)?.CullingMode ?? 0;

        public static void L_UnityEngine_Animator__set_cullingMode(Animator self, AnimatorCullingMode value) { var a = Anim(self); if (a != null) a.CullingMode = value; }

        public static bool L_UnityEngine_Animator__get_applyRootMotion(Animator self) => Anim(self)?.ApplyRootMotion ?? false;

        public static void L_UnityEngine_Animator__set_applyRootMotion(Animator self, bool value) { var a = Anim(self); if (a != null) a.ApplyRootMotion = value; }

        public static bool L_UnityEngine_Animator__get_hasRootMotion(Animator self) => false;

        public static bool L_UnityEngine_Animator__get_isHuman(Animator self) => false;

        public static bool L_UnityEngine_Animator__get_hasTransformHierarchy(Animator self) => true;

        public static RuntimeAnimatorController L_UnityEngine_Animator__get_runtimeAnimatorController(Animator self) => Anim(self)?.Controller;

        public static void L_UnityEngine_Animator__set_runtimeAnimatorController(Animator self, RuntimeAnimatorController value)
        {
            var a = Anim(self);
            if (a == null || a.Controller == value) return;
            a.Controller = value;
            a.Rebind(false);
        }

        public static void L_UnityEngine_Animator__StartPlayback(Animator self) { }

        public static void L_UnityEngine_Animator__StopPlayback(Animator self) { }

        public static void L_UnityEngine_Animator__SetFloatID(Animator self, int id, float value) { var a = Ready(self); int i = Param(a, id, null, "SetFloat"); if (i >= 0) a.Floats[i] = value; }

        public static void L_UnityEngine_Animator__SetFloatString(Animator self, string name, float value) => L_UnityEngine_Animator__SetFloatID(self, (int)Crc32(name ?? ""), value);

        public static void L_UnityEngine_Animator__SetFloatIDDamp(Animator self, int id, float value, float dampTime, float deltaTime)
        {
            var a = Ready(self); int i = Param(a, id, null, "SetFloat");
            if (i < 0) return;
            // Unity's damper: critically damped approach over dampTime.
            float cur = a.Floats[i];
            a.Floats[i] = dampTime <= 0f ? value : cur + (value - cur) * Math.Min(1f, deltaTime / dampTime);
        }

        public static void L_UnityEngine_Animator__SetFloatStringDamp(Animator self, string name, float value, float dampTime, float deltaTime)
            => L_UnityEngine_Animator__SetFloatIDDamp(self, (int)Crc32(name ?? ""), value, dampTime, deltaTime);

        public static float L_UnityEngine_Animator__GetFloatID(Animator self, int id) { var a = Ready(self); int i = Param(a, id, null, "GetFloat"); return i >= 0 ? a.Floats[i] : 0f; }

        public static float L_UnityEngine_Animator__GetFloatString(Animator self, string name) => L_UnityEngine_Animator__GetFloatID(self, (int)Crc32(name ?? ""));

        public static void L_UnityEngine_Animator__SetIntegerID(Animator self, int id, int value) { var a = Ready(self); int i = Param(a, id, null, "SetInteger"); if (i >= 0) a.Ints[i] = value; }

        public static void L_UnityEngine_Animator__SetIntegerString(Animator self, string name, int value) => L_UnityEngine_Animator__SetIntegerID(self, (int)Crc32(name ?? ""), value);

        public static int L_UnityEngine_Animator__GetIntegerID(Animator self, int id) { var a = Ready(self); int i = Param(a, id, null, "GetInteger"); return i >= 0 ? a.Ints[i] : 0; }

        public static int L_UnityEngine_Animator__GetIntegerString(Animator self, string name) => L_UnityEngine_Animator__GetIntegerID(self, (int)Crc32(name ?? ""));

        public static void L_UnityEngine_Animator__SetBoolID(Animator self, int id, bool value)
        {
            var a = Ready(self); int i = Param(a, id, null, "SetBool");
            if (NAnimator.TraceName != null && a?.GameObject != null && a.GameObject.Name.Contains(NAnimator.TraceName)) Log.Line($"TRACE animator {a.GameObject.Name} SetBool/Trigger {id}={value} index {i} frame {Clock.FrameCount}");
            else if (a != null && a.TraceNow && i >= 0 && a.Bools[i] != value) Log.Line($"TRACE anim frame {Clock.FrameCount} {a.GameObject.Name} bool {id:X8} {value}");
            if (i >= 0) a.Bools[i] = value;
        }

        public static void L_UnityEngine_Animator__SetBoolString(Animator self, string name, bool value) => L_UnityEngine_Animator__SetBoolID(self, (int)Crc32(name ?? ""), value);

        public static bool L_UnityEngine_Animator__GetBoolID(Animator self, int id) { var a = Ready(self); int i = Param(a, id, null, "GetBool"); return i >= 0 && a.Bools[i]; }

        public static bool L_UnityEngine_Animator__GetBoolString(Animator self, string name) => L_UnityEngine_Animator__GetBoolID(self, (int)Crc32(name ?? ""));

        public static void L_UnityEngine_Animator__SetTriggerID(Animator self, int id) => L_UnityEngine_Animator__SetBoolID(self, id, true);

        public static void L_UnityEngine_Animator__SetTriggerString(Animator self, string name) => L_UnityEngine_Animator__SetBoolID(self, (int)Crc32(name ?? ""), true);

        public static void L_UnityEngine_Animator__ResetTriggerID(Animator self, int id) => L_UnityEngine_Animator__SetBoolID(self, id, false);

        public static void L_UnityEngine_Animator__ResetTriggerString(Animator self, string name) => L_UnityEngine_Animator__SetBoolID(self, (int)Crc32(name ?? ""), false);

        public static int L_UnityEngine_Animator__get_parameterCount(Animator self) => Ready(self)?.Data?.Params.Length ?? 0;

        public static AnimatorControllerParameter[] L_UnityEngine_Animator__get_parameters(Animator self)
        {
            var a = Ready(self);
            if (a?.Data == null) return new AnimatorControllerParameter[0];
            var r = new AnimatorControllerParameter[a.Data.Params.Length];
            for (int i = 0; i < r.Length; i++)
            {
                var p = a.Data.Params[i];
                r[i] = new AnimatorControllerParameter { m_Name = p.Name, m_Type = p.Type, m_DefaultFloat = p.DefaultFloat, m_DefaultInt = p.DefaultInt, m_DefaultBool = p.DefaultBool };
            }
            return r;
        }

        public static bool L_UnityEngine_Animator__IsParameterControlledByCurveID(Animator self, int id) => false;

        public static bool L_UnityEngine_Animator__IsParameterControlledByCurveString(Animator self, string name) => false;

        public static AnimatorClipInfo[] L_UnityEngine_Animator__GetCurrentAnimatorClipInfo(Animator self, int layerIndex) => ClipInfos(self, layerIndex, true).ToArray();

        public static AnimatorClipInfo[] L_UnityEngine_Animator__GetNextAnimatorClipInfo(Animator self, int layerIndex) => ClipInfos(self, layerIndex, false).ToArray();

        public static int L_UnityEngine_Animator__GetCurrentAnimatorClipInfoCount(Animator self, int layerIndex) => ClipInfos(self, layerIndex, true).Count;

        public static int L_UnityEngine_Animator__GetNextAnimatorClipInfoCount(Animator self, int layerIndex) => ClipInfos(self, layerIndex, false).Count;

        public static void L_UnityEngine_Animator__GetAnimatorClipInfoInternal(Animator self, int layerIndex, bool isCurrent, object clips)
        {
            if (clips is List<AnimatorClipInfo> l) { l.Clear(); l.AddRange(ClipInfos(self, layerIndex, isCurrent)); }
        }

        public static AnimationClip L_UnityEngine_AnimatorClipInfo__ClipInstanceToScriptingObject(int instanceID) => Objects.ByInstanceId(instanceID)?.Managed as AnimationClip;

        public static AnimationClip[] L_UnityEngine_RuntimeAnimatorController__get_animationClips(RuntimeAnimatorController self)
        {
            var d = ControllerData.Of(self);
            if (d == null) return new AnimationClip[0];
            var list = new List<AnimationClip>();
            foreach (var o in d.ClipObjects) if (o is AnimationClip c && !list.Contains(c)) list.Add(c);
            return list.ToArray();
        }

        public static float L_UnityEngine_AnimationClip__get_length(AnimationClip self) => ClipData.Of(self)?.Length ?? 0f;

        public static float L_UnityEngine_AnimationClip__get_frameRate(AnimationClip self) => ClipData.Of(self)?.SampleRate ?? 60f;

        public static float L_UnityEngine_AnimationClip__get_startTime(AnimationClip self) => ClipData.Of(self)?.Start ?? 0f;

        public static float L_UnityEngine_AnimationClip__get_stopTime(AnimationClip self) => ClipData.Of(self)?.Stop ?? 0f;

        public static bool L_UnityEngine_AnimationClip__get_legacy(AnimationClip self) => Tree.Bool((Objects.Of(self) as NAsset)?.Source?.Tree, "m_Legacy");

        public static bool L_UnityEngine_AnimationClip__get_empty(AnimationClip self) => (ClipData.Of(self)?.CurveCount ?? 0) == 0;

        public static bool L_UnityEngine_AnimationClip__get_humanMotion(AnimationClip self) => false;

        public static bool L_UnityEngine_AnimationClip__get_hasRootMotion(AnimationClip self) => false;

        public static WrapMode L_UnityEngine_AnimationClip__get_wrapMode(AnimationClip self) => (WrapMode)Tree.Int((Objects.Of(self) as NAsset)?.Source?.Tree, "m_WrapMode");

        public static bool L_UnityEngine_Motion__get_isLooping(Motion self) => self is AnimationClip c && (ClipData.Of(c)?.Loop ?? false);

        public static bool L_UnityEngine_Motion__get_legacy(Motion self) => self is AnimationClip c && L_UnityEngine_AnimationClip__get_legacy(c);

        public static bool L_UnityEngine_Motion__get_isHumanMotion(Motion self) => false;

        public static float L_UnityEngine_Motion__get_averageDuration(Motion self) => self is AnimationClip c ? L_UnityEngine_AnimationClip__get_length(c) : 0f;

        public static Array L_UnityEngine_AnimationClip__GetEventsInternal(AnimationClip self)
        {
            var d = ClipData.Of(self);
            var list = new List<AnimationEvent>();
            if (d != null)
                foreach (var e in d.Events)
                {
                    var ev = new AnimationEvent();
                    ev.m_Time = e.Time; ev.m_FunctionName = e.Function; ev.m_StringParameter = e.Str; ev.m_FloatParameter = e.Float;
                    ev.m_IntParameter = e.Int; ev.m_ObjectReferenceParameter = e.Obj; ev.m_MessageOptions = e.Options;
                    list.Add(ev);
                }
            return list.ToArray();
        }

        public static void L_UnityEngine_AnimatorOverrideController__Internal_CreateAnimatorOverrideController(AnimatorOverrideController self, RuntimeAnimatorController controller)
        {
            if (Objects.Of(self) == null) Objects.Register(self, new NAsset(), "");
            Overrides.StateOf(self).Base = controller;
            Overrides.Changed(self);
        }

        public static RuntimeAnimatorController L_UnityEngine_AnimatorOverrideController__get_runtimeAnimatorController(AnimatorOverrideController self) => Overrides.StateOf(self).Base;

        public static void L_UnityEngine_AnimatorOverrideController__set_runtimeAnimatorController(AnimatorOverrideController self, RuntimeAnimatorController value)
        {
            var s = Overrides.StateOf(self);
            s.Base = value; s.Map.Clear();
            Overrides.Changed(self);
        }

        public static AnimationClip L_UnityEngine_AnimatorOverrideController__Internal_GetClip(AnimatorOverrideController self, AnimationClip originalClip, bool returnEffectiveClip)
        {
            var s = Overrides.StateOf(self);
            return originalClip != null && s.Map.TryGetValue(originalClip, out var r) ? r as AnimationClip : (returnEffectiveClip ? originalClip : null);
        }

        public static AnimationClip L_UnityEngine_AnimatorOverrideController__Internal_GetClipByName(AnimatorOverrideController self, string name, bool returnEffectiveClip)
        {
            var s = Overrides.StateOf(self);
            var b = ControllerData.Of(s.Base);
            if (b == null) return null;
            foreach (var o in b.ClipObjects)
                if (o is AnimationClip c && Objects.Of(c)?.Name == name) return L_UnityEngine_AnimatorOverrideController__Internal_GetClip(self, c, returnEffectiveClip);
            return null;
        }

        public static void L_UnityEngine_AnimatorOverrideController__Internal_SetClip(AnimatorOverrideController self, AnimationClip originalClip, AnimationClip overrideClip, bool notify)
        {
            if (originalClip == null) return;
            var s = Overrides.StateOf(self);
            if (overrideClip == null) s.Map.Remove(originalClip); else s.Map[originalClip] = overrideClip;
            if (notify) Overrides.Changed(self); else s.Data = null;
        }

        public static void L_UnityEngine_AnimatorOverrideController__Internal_SetClipByName(AnimatorOverrideController self, string name, AnimationClip clip)
        {
            var s = Overrides.StateOf(self);
            var b = ControllerData.Of(s.Base);
            if (b == null) return;
            foreach (var o in b.ClipObjects)
                if (o is AnimationClip c && Objects.Of(c)?.Name == name) { L_UnityEngine_AnimatorOverrideController__Internal_SetClip(self, c, clip, true); return; }
        }

        public static void L_UnityEngine_AnimatorOverrideController__SendNotification(AnimatorOverrideController self) => Overrides.Changed(self);

        public static int L_UnityEngine_AnimatorOverrideController__get_overridesCount(AnimatorOverrideController self) => ControllerData.Of(Overrides.StateOf(self).Base)?.ClipObjects.Length ?? 0;

        public static AnimationClip L_UnityEngine_AnimatorOverrideController__Internal_GetOriginalClip(AnimatorOverrideController self, int index)
        {
            var b = ControllerData.Of(Overrides.StateOf(self).Base);
            return b != null && index >= 0 && index < b.ClipObjects.Length ? b.ClipObjects[index] as AnimationClip : null;
        }

        public static AnimationClip L_UnityEngine_AnimatorOverrideController__Internal_GetOverrideClip(AnimatorOverrideController self, AnimationClip originalClip)
            => L_UnityEngine_AnimatorOverrideController__Internal_GetClip(self, originalClip, false);

    }
}
