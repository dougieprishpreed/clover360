using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Video;

namespace Unity360.Engine
{
    /// <summary>
    /// VideoPlayer: clip, play state and time (in the player's time update mode), so scripts that
    /// wait for a clip's end see it end. Frames come from the clip's converted frames (tools/convert_video.py:
    /// GameData/video/key.v360, LZ4 RGBA frames read as they are shown, the file kept open while it plays) into a
    /// runtime texture of the player's own, which hosts draw wherever its target render texture is drawn
    /// (FrameFor); its sound (GameData/audio/key.ogg) plays from the start as a 2D voice at SetDirectAudioVolume's
    /// volume. CloverPit's logo intros were black screens (rp07).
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
            if (!on) { Playing = false; Paused = false; Time = 0; StopFrames(); }
        }

        public void Play()
        {
            if (Clip == null) return;
            Prepared = true;
            bool was = Playing;
            Playing = true;
            Paused = false;
            if (!was) StartFrames();
        }

        // ---- frames and sound ----
        sealed class Frames
        {
            public System.IO.FileStream F;
            public int W, H, N;
            public double Fps;
            public uint[] Off, Len;
            public byte[] Packed = Array.Empty<byte>(), Pixels, Delta;
            public Texture2D Tex;
            public int Shown = -1, Version;
        }
        Frames frames;
        public float AudioVolume = 1f;
        NAudioSource soundSource;

        static string KeyOf(VideoClip c)
        {
            var src = (Objects.Of(c) as NAsset)?.Source;
            if (src == null) return null;
            string k = src.File.Path.Replace('/', '_');
            if (k.EndsWith(".chob")) k = k.Substring(0, k.Length - 5);
            return k + "_" + IdText.Of(src.PathId);
        }

        void StartFrames()
        {
            StopFrames();
            string key = KeyOf(Clip);
            if (key == null || AssetDb.Root == null) return;
            string fn = System.IO.Path.Combine(AssetDb.Root, "video", key + ".v360");
            try
            {
                if (!System.IO.File.Exists(fn)) return;
                var f = new System.IO.FileStream(fn, System.IO.FileMode.Open, System.IO.FileAccess.Read, System.IO.FileShare.Read, 65536);
                var head = new byte[20];
                f.ReadExactly(head, 0, 20);
                if (head[0] != (byte)'V' || head[1] != (byte)'3') { f.Dispose(); return; }
                var fr = new Frames { F = f, W = BitConverter.ToInt32(head, 4), H = BitConverter.ToInt32(head, 8), N = BitConverter.ToInt32(head, 12) };
                fr.Fps = BitConverter.ToInt32(head, 16) / 1000.0;
                var table = new byte[fr.N * 8];
                f.ReadExactly(table, 0, table.Length);
                fr.Off = new uint[fr.N]; fr.Len = new uint[fr.N];
                for (int i = 0; i < fr.N; i++) { fr.Off[i] = BitConverter.ToUInt32(table, i * 8); fr.Len[i] = BitConverter.ToUInt32(table, i * 8 + 4); }
                fr.Pixels = new byte[fr.W * fr.H * 4];
                fr.Delta = new byte[fr.W * fr.H * 4];
                fr.Tex = Lifecycle.NewManaged<Texture2D>();   // as the fonts' atlases (no Texture2D creation icall here)
                Objects.Register(fr.Tex, new NAsset(), "Video Frame " + Clip.name);
                Icalls.RuntimeTexture(fr.Tex, fr.W, fr.H, (int)TextureFormat.RGBA32);
                frames = fr;
                ShowFrame(0);
            }
            catch (Exception e) { Log.Line("VIDEO " + fn + " not played: " + e.Message); frames = null; }
            // the soundtrack, 2D, from the start
            var clip = new Audio.Clip { Key = key, Name = Clip.name, Channels = 2, Frequency = 48000, Stream = true };
            clip.Frames = (long)(Length(Clip) * 48000);
            soundSource ??= new NAudioSource();
            soundSource.Volume = AudioVolume;
            Audio.PlayVoice(soundSource, clip);
        }

        public void StopFramesPublic() => StopFrames();
        public void SetVolume(float v) { AudioVolume = v; if (soundSource != null) soundSource.Volume = v; }

        void StopFrames()
        {
            if (frames != null) { try { frames.F.Dispose(); } catch { } frames = null; }
            if (soundSource != null) Audio.StopAll(soundSource);
        }

        void ShowFrame(int i)
        {
            var fr = frames;
            if (fr == null || fr.N == 0) return;
            i = Math.Clamp(i, 0, fr.N - 1);
            if (i == fr.Shown) return;
            // frames with bit 31 of their size are the last frame XOR'd (tools/convert_video.py): decoded in order from
            // the shown frame, or from the last full frame at or before i
            int from = fr.Shown + 1;
            if (fr.Shown < 0 || i < fr.Shown)
            {
                from = i;
                while (from > 0 && (fr.Len[from] & 0x80000000u) != 0) from--;
            }
            else
            {
                for (int k = i; k > from; k--) if ((fr.Len[k] & 0x80000000u) == 0) { from = k; break; }
            }
            for (int k = from; k <= i; k++)
            {
                bool delta = (fr.Len[k] & 0x80000000u) != 0;
                int len = (int)(fr.Len[k] & 0x7FFFFFFFu);
                if (fr.Packed.Length < len) fr.Packed = new byte[len];
                fr.F.Position = fr.Off[k];
                fr.F.ReadExactly(fr.Packed, 0, len);
                if (!delta) Lz4Block(fr.Packed, len, fr.Pixels);
                else
                {
                    Lz4Block(fr.Packed, len, fr.Delta);
                    var px = fr.Pixels; var dl = fr.Delta;
                    var p8 = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, ulong>(px.AsSpan());
                    var d8 = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, ulong>(dl.AsSpan());
                    for (int q = 0; q < p8.Length; q++) p8[q] ^= d8[q];
                }
            }
            fr.Shown = i;
            RuntimePixels.Set(fr.Tex, fr.Pixels, fr.W, fr.H, 4, ++fr.Version);
        }

        /// <summary>An LZ4 block (no frame header) into dst, which holds exactly its output.</summary>
        static void Lz4Block(byte[] src, int n, byte[] dst)
        {
            int s = 0, d = 0;
            while (s < n)
            {
                int token = src[s++];
                int lit = token >> 4;
                if (lit == 15) { int b; do { b = src[s++]; lit += b; } while (b == 255); }
                Buffer.BlockCopy(src, s, dst, d, lit); s += lit; d += lit;
                if (s >= n) break;
                int off = src[s] | (src[s + 1] << 8); s += 2;
                int m = token & 15;
                if (m == 15) { int b; do { b = src[s++]; m += b; } while (b == 255); }
                m += 4;
                int from = d - off;
                if (off >= m) { Buffer.BlockCopy(dst, from, dst, d, m); d += m; }
                else for (int k = 0; k < m; k++) dst[d++] = dst[from + k];
            }
        }

        /// <summary>The frame texture a playing video shows in rt, its target (hosts draw it in rt's place), or null.</summary>
        public static Texture FrameFor(RenderTexture rt)
        {
            if (rt == null) return null;
            for (int i = 0; i < All.Count; i++)
            {
                var p = All[i];
                if (!p.Destroyed && p.frames != null && ReferenceEquals(p.Target, rt)) return p.frames.Tex;
            }
            return null;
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
                if (p.frames != null)
                {
                    try { p.ShowFrame((int)(p.Time * p.frames.Fps)); }
                    catch (Exception e) { Log.Line("VIDEO frame not read: " + e.Message); p.StopFrames(); }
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
        public static void UnityEngine_Video_VideoPlayer__Stop_Injected(IntPtr self) { var p = VP(self); if (p != null) { p.Playing = false; p.Paused = false; p.Time = 0; p.StopFramesPublic(); } }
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
        public static void UnityEngine_Video_VideoPlayer__SetDirectAudioVolume_Injected(IntPtr self, ushort trackIndex, float volume) { var p = VP(self); if (p != null) p.SetVolume(volume); }
        public static void UnityEngine_Video_VideoPlayer__SetDirectAudioMute_Injected(IntPtr self, ushort trackIndex, bool mute) { }
    }
}
