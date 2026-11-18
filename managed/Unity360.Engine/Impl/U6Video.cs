using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Video;

namespace Unity360.Engine
{
    /// <summary>
    /// VideoPlayer: clip, play state and time (in the player's time update mode), so scripts that
    /// wait for a clip's end see it end. Frames are not decoded yet (the target stays as it was).
    /// </summary>
    public sealed class NVideoPlayer : NComponent
    {
        public static readonly List<NVideoPlayer> All = new List<NVideoPlayer>();
        public VideoClip Clip;
        public RenderTexture Target;
        public bool PlayOnAwake, Looping, Playing, Paused, Prepared;
        public double Time;
        public float Speed = 1f;
        public VideoRenderMode RenderMode;
        public VideoTimeUpdateMode TimeMode = VideoTimeUpdateMode.GameTime;

        public override void Load(ChobObject co, SceneBuild b)
        {
            var t = co.Tree;
            Clip = b.Resolve(Tree.Ptr(t, "m_VideoClip")) as VideoClip;
            Target = b.Resolve(Tree.Ptr(t, "m_TargetTexture")) as RenderTexture;
            PlayOnAwake = Tree.Bool(t, "m_PlayOnAwake", true);
            Looping = Tree.Bool(t, "m_Looping");
            Speed = Tree.Float(t, "m_PlaybackSpeed", 1f);
            RenderMode = (VideoRenderMode)Tree.Int(t, "m_RenderMode", 2);
            TimeMode = (VideoTimeUpdateMode)Tree.Int(t, "m_TimeUpdateMode", 2);
            if (!All.Contains(this)) All.Add(this);
        }

        public override void CopyFrom(NComponent src, Dictionary<NObject, NObject> map)
        {
            var s = (NVideoPlayer)src;
            Clip = s.Clip; Target = s.Target; PlayOnAwake = s.PlayOnAwake; Looping = s.Looping; Speed = s.Speed; RenderMode = s.RenderMode; TimeMode = s.TimeMode;
        }

        public override void Added() { if (!All.Contains(this)) All.Add(this); }
        public override void Removed() { All.Remove(this); }

        public override void Activated(bool on)
        {
            if (on && PlayOnAwake && !Playing) Play();
            if (!on) { Playing = false; Paused = false; Time = 0; }
        }

        public void Play()
        {
            if (Clip == null) return;
            Prepared = true;
            Playing = true;
            Paused = false;
        }

        public static double Length(VideoClip c)
        {
            var src = (Objects.Of(c) as NAsset)?.Source?.Tree;
            double rate = Tree.Float(src, "m_FrameRate", 30f);
            long n = Tree.Int(src, "m_FrameCount", 0);
            return rate > 0 ? n / rate : 0;
        }

        public static void StepAll(float scaled, float unscaled)
        {
            for (int i = 0; i < All.Count; i++)
            {
                var p = All[i];
                if (p.Destroyed || !p.Playing || p.Paused || p.Clip == null) continue;
                p.Time += (p.TimeMode == VideoTimeUpdateMode.GameTime ? scaled : unscaled) * p.Speed;
                double len = Length(p.Clip);
                if (p.Time >= len)
                {
                    if (p.Looping) p.Time = len > 0 ? p.Time % len : 0;
                    else { p.Time = len; p.Playing = false; }
                }
            }
        }
    }

    public static partial class Icalls
    {
        static NVideoPlayer VP(IntPtr p) => Objects.At(p) as NVideoPlayer;
        static VideoClip VC(IntPtr p) => Bind.Obj<VideoClip>(p);

        public static ulong UnityEngine_Video_VideoClip__get_frameCount_Injected(IntPtr self) => (ulong)Tree.Int((Objects.At(self) as NAsset)?.Source?.Tree, "m_FrameCount", 0);
        public static double UnityEngine_Video_VideoClip__get_frameRate_Injected(IntPtr self) => Tree.Float((Objects.At(self) as NAsset)?.Source?.Tree, "m_FrameRate", 30f);
        public static double UnityEngine_Video_VideoClip__get_length_Injected(IntPtr self) => NVideoPlayer.Length(VC(self));
        public static uint UnityEngine_Video_VideoClip__get_width_Injected(IntPtr self) => (uint)Tree.Int((Objects.At(self) as NAsset)?.Source?.Tree, "Width", 0);
        public static uint UnityEngine_Video_VideoClip__get_height_Injected(IntPtr self) => (uint)Tree.Int((Objects.At(self) as NAsset)?.Source?.Tree, "Height", 0);

        public static ushort UnityEngine_Video_VideoPlayer__get_controlledAudioTrackMaxCount() => 64;
        public static VideoSource UnityEngine_Video_VideoPlayer__get_source_Injected(IntPtr self) => VideoSource.VideoClip;
        public static void UnityEngine_Video_VideoPlayer__set_source_Injected(IntPtr self, VideoSource value) { }
        public static VideoTimeUpdateMode UnityEngine_Video_VideoPlayer__get_timeUpdateMode_Injected(IntPtr self) => VP(self)?.TimeMode ?? VideoTimeUpdateMode.GameTime;
        public static void UnityEngine_Video_VideoPlayer__set_timeUpdateMode_Injected(IntPtr self, VideoTimeUpdateMode value) { var p = VP(self); if (p != null) p.TimeMode = value; }
        public static IntPtr UnityEngine_Video_VideoPlayer__get_clip_Injected(IntPtr self) => Objects.Ret(VP(self)?.Clip);
        public static void UnityEngine_Video_VideoPlayer__set_clip_Injected(IntPtr self, IntPtr value) { var p = VP(self); if (p != null) { p.Clip = VC(value); p.Time = 0; } }
        public static VideoRenderMode UnityEngine_Video_VideoPlayer__get_renderMode_Injected(IntPtr self) => VP(self)?.RenderMode ?? VideoRenderMode.RenderTexture;
        public static void UnityEngine_Video_VideoPlayer__set_renderMode_Injected(IntPtr self, VideoRenderMode value) { var p = VP(self); if (p != null) p.RenderMode = value; }
        public static IntPtr UnityEngine_Video_VideoPlayer__get_targetTexture_Injected(IntPtr self) => Objects.Ret(VP(self)?.Target);
        public static void UnityEngine_Video_VideoPlayer__set_targetTexture_Injected(IntPtr self, IntPtr value) { var p = VP(self); if (p != null) p.Target = Bind.Obj<RenderTexture>(value); }
        public static IntPtr UnityEngine_Video_VideoPlayer__get_texture_Injected(IntPtr self) => Objects.Ret(VP(self)?.Target);
        public static void UnityEngine_Video_VideoPlayer__Prepare_Injected(IntPtr self) { var p = VP(self); if (p != null) p.Prepared = true; }
        public static bool UnityEngine_Video_VideoPlayer__get_isPrepared_Injected(IntPtr self) => VP(self)?.Prepared ?? false;
        public static bool UnityEngine_Video_VideoPlayer__get_waitForFirstFrame_Injected(IntPtr self) => true;
        public static void UnityEngine_Video_VideoPlayer__set_waitForFirstFrame_Injected(IntPtr self, bool value) { }
        public static bool UnityEngine_Video_VideoPlayer__get_playOnAwake_Injected(IntPtr self) => VP(self)?.PlayOnAwake ?? false;
        public static void UnityEngine_Video_VideoPlayer__set_playOnAwake_Injected(IntPtr self, bool value) { var p = VP(self); if (p != null) p.PlayOnAwake = value; }
        public static void UnityEngine_Video_VideoPlayer__Play_Injected(IntPtr self) => VP(self)?.Play();
        public static void UnityEngine_Video_VideoPlayer__Pause_Injected(IntPtr self) { var p = VP(self); if (p != null) p.Paused = true; }
        public static void UnityEngine_Video_VideoPlayer__Stop_Injected(IntPtr self) { var p = VP(self); if (p != null) { p.Playing = false; p.Paused = false; p.Time = 0; } }
        public static bool UnityEngine_Video_VideoPlayer__get_isPlaying_Injected(IntPtr self) => VP(self) is NVideoPlayer p && p.Playing && !p.Paused;
        public static bool UnityEngine_Video_VideoPlayer__get_isPaused_Injected(IntPtr self) => VP(self)?.Paused ?? false;
        public static bool UnityEngine_Video_VideoPlayer__get_canSetTime_Injected(IntPtr self) => true;
        public static double UnityEngine_Video_VideoPlayer__get_time_Injected(IntPtr self) => VP(self)?.Time ?? 0;
        public static void UnityEngine_Video_VideoPlayer__set_time_Injected(IntPtr self, double value) { var p = VP(self); if (p != null) p.Time = Math.Max(0, value); }
        public static long UnityEngine_Video_VideoPlayer__get_frame_Injected(IntPtr self)
        {
            var p = VP(self); if (p?.Clip == null) return -1;
            return (long)(p.Time * UnityEngine_Video_VideoClip__get_frameRate_Injected(p.Clip.m_CachedPtr));
        }
        public static void UnityEngine_Video_VideoPlayer__set_frame_Injected(IntPtr self, long value)
        {
            var p = VP(self); if (p?.Clip == null) return;
            double r = UnityEngine_Video_VideoClip__get_frameRate_Injected(p.Clip.m_CachedPtr);
            p.Time = r > 0 ? value / r : 0;
        }
        public static double UnityEngine_Video_VideoPlayer__get_clockTime_Injected(IntPtr self) => VP(self)?.Time ?? 0;
        public static bool UnityEngine_Video_VideoPlayer__get_canStep_Injected(IntPtr self) => false;
        public static bool UnityEngine_Video_VideoPlayer__get_canSetPlaybackSpeed_Injected(IntPtr self) => true;
        public static float UnityEngine_Video_VideoPlayer__get_playbackSpeed_Injected(IntPtr self) => VP(self)?.Speed ?? 1f;
        public static void UnityEngine_Video_VideoPlayer__set_playbackSpeed_Injected(IntPtr self, float value) { var p = VP(self); if (p != null) p.Speed = value; }
        public static bool UnityEngine_Video_VideoPlayer__get_isLooping_Injected(IntPtr self) => VP(self)?.Looping ?? false;
        public static void UnityEngine_Video_VideoPlayer__set_isLooping_Injected(IntPtr self, bool value) { var p = VP(self); if (p != null) p.Looping = value; }
        public static ulong UnityEngine_Video_VideoPlayer__get_frameCount_Injected(IntPtr self) => VP(self)?.Clip is VideoClip c ? UnityEngine_Video_VideoClip__get_frameCount_Injected(c.m_CachedPtr) : 0;
        public static float UnityEngine_Video_VideoPlayer__get_frameRate_Injected(IntPtr self) => VP(self)?.Clip is VideoClip c ? (float)UnityEngine_Video_VideoClip__get_frameRate_Injected(c.m_CachedPtr) : 0;
        public static double UnityEngine_Video_VideoPlayer__get_length_Injected(IntPtr self) => VP(self)?.Clip is VideoClip c ? NVideoPlayer.Length(c) : 0;
        public static void UnityEngine_Video_VideoPlayer__SetDirectAudioVolume_Injected(IntPtr self, ushort trackIndex, float volume) { }
        public static void UnityEngine_Video_VideoPlayer__SetDirectAudioMute_Injected(IntPtr self, ushort trackIndex, bool mute) { }
    }
}
