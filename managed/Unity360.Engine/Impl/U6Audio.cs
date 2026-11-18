using System;
using UnityEngine;

namespace Unity360.Engine
{
    // Unity 6 AudioSource methods whose names or forms changed: the clip is the source's
    // "resource" (an AudioResource), Play/Stop/pitch go through helpers taking the pointer.
    public static unsafe partial class Icalls
    {
        static AudioSource AS6(IntPtr p) => Bind.Obj<AudioSource>(p);

        public static IntPtr UnityEngine_AudioSource__get_resource_Injected(IntPtr self) => Objects.Ret(L_UnityEngine_AudioSource__get_clip(AS6(self)));
        public static void UnityEngine_AudioSource__set_resource_Injected(IntPtr self, IntPtr value)
            => L_UnityEngine_AudioSource__set_clip(AS6(self), Bind.Obj<UnityEngine.Object>(value) as AudioClip);
        public static void UnityEngine_AudioSource__PlayHelper_Injected(IntPtr source, ulong delay) => L_UnityEngine_AudioSource__Play(AS6(source), delay);
        public static void UnityEngine_AudioSource__Play_Injected(IntPtr self, double delay) => L_UnityEngine_AudioSource__PlayDelayed(AS6(self), (float)delay);
        public static void UnityEngine_AudioSource__PlayDelayed_Injected(IntPtr self, float delay) => L_UnityEngine_AudioSource__PlayDelayed(AS6(self), delay);
        public static void UnityEngine_AudioSource__Stop_Injected(IntPtr self, bool stopOneShots) => L_UnityEngine_AudioSource__Stop(AS6(self));
        public static void UnityEngine_AudioSource__SetPitch_Injected(IntPtr source, float pitch) => L_UnityEngine_AudioSource__set_pitch(AS6(source), pitch);
        public static float UnityEngine_AudioSource__GetPitch_Injected(IntPtr source) => L_UnityEngine_AudioSource__get_pitch(AS6(source));
        public static void UnityEngine_AudioSource__set_dopplerLevel_Injected(IntPtr self, float value) { }
        public static float UnityEngine_AudioSource__get_dopplerLevel_Injected(IntPtr self) => 0f;
        public static void UnityEngine_AudioSource__set_priority_Injected(IntPtr self, int value) { }
        public static int UnityEngine_AudioSource__get_priority_Injected(IntPtr self) => 128;
        public static void UnityEngine_AudioSource__set_bypassEffects_Injected(IntPtr self, bool value) { }
        public static void UnityEngine_AudioSource__set_bypassReverbZones_Injected(IntPtr self, bool value) { }
        public static void UnityEngine_AudioSource__set_reverbZoneMix_Injected(IntPtr self, float value) { }

        public static float UnityEngine_AudioReverbFilter__get_reverbLevel_Injected(IntPtr self)
            => Props.TryGet<float>(Bind.Obj<AudioReverbFilter>(self), "reverbLevel", out var v) ? v : 0f;
        public static void UnityEngine_AudioReverbFilter__set_reverbLevel_Injected(IntPtr self, float value)
            => Props.Set(Bind.Obj<AudioReverbFilter>(self), "reverbLevel", value, "engine AudioReverbFilter.reverbLevel (not mixed)");
    }
}
