using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;
using UnityEngine.Audio;

#pragma warning disable CS0162, CS0168, CS0219, CS8321
namespace Unity360.Engine
{
    public static unsafe partial class Icalls
    {
        public static bool L_UnityEngine_Audio_AudioMixer__GetFloat(AudioMixer self, string @name, out float @value)
        {
            var st = Mixer(self);
            if (st != null && @name != null && st.Exposed.TryGetValue(Crc32(@name), out int i)) { @value = st.Value(i); return true; }
            @value = 0f;
            return false;
        }

        public static bool L_UnityEngine_Audio_AudioMixer__SetFloat(AudioMixer self, string @name, float @value)
        {
            var st = Mixer(self);
            if (st == null || @name == null || !st.Exposed.TryGetValue(Crc32(@name), out int i)) return false;
            st.Overrides[i] = @value;
            return true;
        }

        public static bool L_UnityEngine_Audio_AudioMixer__ClearFloat(AudioMixer self, string @name)
        {
            var st = Mixer(self);
            if (st == null || @name == null || !st.Exposed.TryGetValue(Crc32(@name), out int i)) return false;
            st.Overrides.Remove(i);
            return true;
        }

        public static AudioMixerSnapshot L_UnityEngine_Audio_AudioMixer__FindSnapshot(AudioMixer self, string @name)
        {
            var src = AssetSource(self);
            if (src == null || @name == null) return null;
            foreach (var p in Tree.List(src.Tree, "m_Snapshots"))
                if (p is PPtr pp && Resolve(src, pp) is AudioMixerSnapshot s && s.name == @name) return s;
            return null;
        }

        public static AudioMixerGroup[] L_UnityEngine_Audio_AudioMixer__FindMatchingGroups(AudioMixer self, string @subPath)
        {
            // Unity matches group paths ("Master/SFX/...") by substring.
            var r = new List<AudioMixerGroup>();
            var src = AssetSource(self);
            if (src == null) return r.ToArray();
            void Walk(UnityEngine.Object g, string path)
            {
                if (!(g is AudioMixerGroup grp)) return;
                string p = path.Length == 0 ? grp.name : path + "/" + grp.name;
                if (string.IsNullOrEmpty(@subPath) || p.IndexOf(@subPath, StringComparison.OrdinalIgnoreCase) >= 0) r.Add(grp);
                var gs = AssetSource(grp);
                if (gs != null) foreach (var c in Tree.List(gs.Tree, "m_Children")) if (c is PPtr cp) Walk(Resolve(gs, cp), p);
            }
            Walk(Resolve(src, Tree.Ptr(src.Tree, "m_MasterGroup")), "");
            return r.ToArray();
        }

        public static void L_UnityEngine_Audio_AudioMixer__TransitionToSnapshots(AudioMixer self, AudioMixerSnapshot[] @snapshots, float[] @weights, float @timeToReach)
        {
            var st = Mixer(self);
            if (st == null || @snapshots == null || @weights == null || st.To == null) return;
            var target = new float[st.To.Length];
            float total = 0f;
            for (int k = 0; k < @snapshots.Length && k < @weights.Length; k++)
            {
                int i = SnapshotIndex(st, @snapshots[k]);
                if (i < 0) continue;
                float w = Mathf.Max(0f, @weights[k]);
                total += w;
                for (int j = 0; j < target.Length && j < st.Snapshots[i].Length; j++) target[j] += st.Snapshots[i][j] * w;
            }
            if (total <= 0f) return;
            for (int j = 0; j < target.Length; j++) target[j] /= total;
            st.Transition(target, @timeToReach);
        }

        public static void L_UnityEngine_Audio_AudioMixerSnapshot__TransitionTo(AudioMixerSnapshot self, float @timeToReach)
        {
            var mixer = self?.audioMixer;
            if (mixer != null) L_UnityEngine_Audio_AudioMixer__TransitionToSnapshots(mixer, new[] { self }, new[] { 1f }, @timeToReach);
        }

    }
}
