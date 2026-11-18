using System;
using System.Collections.Generic;
using System.IO;
using NVorbis;
using UnityEngine;
using UnityEngine.Audio;

#pragma warning disable CS0162, CS0168, CS0219, CS8321
namespace Unity360.Engine
{
    public static unsafe partial class Icalls
    {
        public static float L_UnityEngine_AudioClip__get_length(AudioClip self) { var c = Audio.ClipOf(self); return c == null ? 0f : c.Frames / (float)c.Frequency; }

        public static int L_UnityEngine_AudioClip__get_samples(AudioClip self) => (int)(Audio.ClipOf(self)?.Frames ?? 0);

        public static int L_UnityEngine_AudioClip__get_channels(AudioClip self) => Audio.ClipOf(self)?.Channels ?? 0;

        public static int L_UnityEngine_AudioClip__get_frequency(AudioClip self) => Audio.ClipOf(self)?.Frequency ?? 0;

        public static bool L_UnityEngine_AudioClip__get_isReadyToPlay(AudioClip self) => true;

        public static AudioClipLoadType L_UnityEngine_AudioClip__get_loadType(AudioClip self) => (AudioClipLoadType)Tree.Int((Objects.Of(self) as NAsset)?.Source?.Tree, "m_LoadType");

        public static bool L_UnityEngine_AudioClip__get_preloadAudioData(AudioClip self) => Tree.Bool((Objects.Of(self) as NAsset)?.Source?.Tree, "m_PreloadAudioData");

        public static bool L_UnityEngine_AudioClip__get_ambisonic(AudioClip self) => false;

        public static AudioDataLoadState L_UnityEngine_AudioClip__get_loadState(AudioClip self) => AudioDataLoadState.Loaded;

        public static bool L_UnityEngine_AudioClip__get_loadInBackground(AudioClip self) => Tree.Bool((Objects.Of(self) as NAsset)?.Source?.Tree, "m_LoadInBackground");

        public static bool L_UnityEngine_AudioClip__LoadAudioData(AudioClip self) => true;

        public static bool L_UnityEngine_AudioClip__UnloadAudioData(AudioClip self) => true;

        public static int L_UnityEngine_AudioSettings__get_outputSampleRate() => Audio.Rate;

        public static void L_UnityEngine_AudioSettings__set_outputSampleRate(int value) { }

        public static float L_UnityEngine_AudioSource__get_volume(AudioSource self) => AS(self)?.Volume ?? 1f;

        public static void L_UnityEngine_AudioSource__set_volume(AudioSource self, float value) { var s = AS(self); if (s != null) s.Volume = Mathf.Clamp01(value); }

        public static float L_UnityEngine_AudioSource__get_pitch(AudioSource self) => AS(self)?.Pitch ?? 1f;

        public static void L_UnityEngine_AudioSource__set_pitch(AudioSource self, float value) { var s = AS(self); if (s != null) s.Pitch = Mathf.Clamp(value, -3f, 3f); }

        public static float L_UnityEngine_AudioSource__get_time(AudioSource self) { var s = AS(self); var c = Audio.ClipOf(s?.Clip); return c == null ? 0f : (float)(Audio.Time(s) / c.Frequency); }

        public static void L_UnityEngine_AudioSource__set_time(AudioSource self, float value) { var s = AS(self); var c = Audio.ClipOf(s?.Clip); if (c != null) Audio.Seek(s, value * c.Frequency); }

        public static int L_UnityEngine_AudioSource__get_timeSamples(AudioSource self) => (int)Audio.Time(AS(self));

        public static void L_UnityEngine_AudioSource__set_timeSamples(AudioSource self, int value) => Audio.Seek(AS(self), value);

        public static AudioClip L_UnityEngine_AudioSource__get_clip(AudioSource self) => AS(self)?.Clip;

        public static void L_UnityEngine_AudioSource__set_clip(AudioSource self, AudioClip value) { var s = AS(self); if (s != null && s.Clip != value) { Audio.Stop(s); s.Clip = value; s.PendingFrame = 0; } }

        public static AudioMixerGroup L_UnityEngine_AudioSource__get_outputAudioMixerGroup(AudioSource self) => AS(self)?.Group;

        public static void L_UnityEngine_AudioSource__set_outputAudioMixerGroup(AudioSource self, AudioMixerGroup value) { var s = AS(self); if (s != null) s.Group = value; }

        public static void L_UnityEngine_AudioSource__Play(AudioSource self, ulong delay) => Audio.Play(AS(self), delay / 44100.0);

        public static void L_UnityEngine_AudioSource__PlayDelayed(AudioSource self, float delay) => Audio.Play(AS(self), Math.Max(0f, delay));

        public static void L_UnityEngine_AudioSource__Stop(AudioSource self) => Audio.Stop(AS(self));

        public static void L_UnityEngine_AudioSource__INTERNAL_CALL_Pause(AudioSource self) => Audio.Pause(AS(self), true);

        public static void L_UnityEngine_AudioSource__INTERNAL_CALL_UnPause(AudioSource self) => Audio.Pause(AS(self), false);

        public static bool L_UnityEngine_AudioSource__get_isPlaying(AudioSource self) => Audio.IsPlaying(AS(self));

        public static void L_UnityEngine_AudioSource__PlayOneShotHelper(AudioSource self, AudioClip clip, float volumeScale) => Audio.PlayOneShot(AS(self), clip, volumeScale);

        public static bool L_UnityEngine_AudioSource__get_loop(AudioSource self) => AS(self)?.Loop ?? false;

        public static void L_UnityEngine_AudioSource__set_loop(AudioSource self, bool value) { var s = AS(self); if (s != null) s.Loop = value; }

        public static bool L_UnityEngine_AudioSource__get_ignoreListenerVolume(AudioSource self) => AS(self)?.IgnoreListenerVolume ?? false;

        public static void L_UnityEngine_AudioSource__set_ignoreListenerVolume(AudioSource self, bool value) { var s = AS(self); if (s != null) s.IgnoreListenerVolume = value; }

        public static bool L_UnityEngine_AudioSource__get_playOnAwake(AudioSource self) => AS(self)?.PlayOnAwake ?? false;

        public static void L_UnityEngine_AudioSource__set_playOnAwake(AudioSource self, bool value) { var s = AS(self); if (s != null) s.PlayOnAwake = value; }

        public static bool L_UnityEngine_AudioSource__get_ignoreListenerPause(AudioSource self) => AS(self)?.IgnoreListenerPause ?? false;

        public static void L_UnityEngine_AudioSource__set_ignoreListenerPause(AudioSource self, bool value) { var s = AS(self); if (s != null) s.IgnoreListenerPause = value; }

        public static float L_UnityEngine_AudioSource__get_panStereo(AudioSource self) => AS(self)?.Pan ?? 0f;

        public static void L_UnityEngine_AudioSource__set_panStereo(AudioSource self, float value) { var s = AS(self); if (s != null) s.Pan = Mathf.Clamp(value, -1f, 1f); }

        public static float L_UnityEngine_AudioSource__get_spatialBlend(AudioSource self) => AS(self)?.SpatialBlend ?? 0f;

        public static void L_UnityEngine_AudioSource__set_spatialBlend(AudioSource self, float value) { var s = AS(self); if (s != null) { s.SpatialBlend = Mathf.Clamp01(value); s.BlendCurve = null; } }

        public static float L_UnityEngine_AudioSource__get_minDistance(AudioSource self) => AS(self)?.MinDistance ?? 1f;

        public static void L_UnityEngine_AudioSource__set_minDistance(AudioSource self, float value) { var s = AS(self); if (s != null) s.MinDistance = Math.Max(0f, value); }

        public static float L_UnityEngine_AudioSource__get_maxDistance(AudioSource self) => AS(self)?.MaxDistance ?? 500f;

        public static void L_UnityEngine_AudioSource__set_maxDistance(AudioSource self, float value) { var s = AS(self); if (s != null) s.MaxDistance = Math.Max(0f, value); }

        public static AudioRolloffMode L_UnityEngine_AudioSource__get_rolloffMode(AudioSource self) => (AudioRolloffMode)(AS(self)?.Rolloff ?? 0);

        public static void L_UnityEngine_AudioSource__set_rolloffMode(AudioSource self, AudioRolloffMode value) { var s = AS(self); if (s != null) s.Rolloff = (int)value; }

        public static float L_UnityEngine_AudioSource__get_spread(AudioSource self) => AS(self)?.Spread ?? 0f;

        public static void L_UnityEngine_AudioSource__set_spread(AudioSource self, float value) { var s = AS(self); if (s != null) { s.Spread = Mathf.Clamp(value, 0f, 360f); s.SpreadCurve = null; } }

        public static bool L_UnityEngine_AudioSource__get_mute(AudioSource self) => AS(self)?.Mute ?? false;

        public static void L_UnityEngine_AudioSource__set_mute(AudioSource self, bool value) { var s = AS(self); if (s != null) s.Mute = value; }

    }
}
