using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;
using UnityEngine.Audio;

namespace Unity360.Engine
{
    /// <summary>
    /// AudioMixer parameter state, from the player-side mixer constant the
    /// converter keeps (m_MixerConstant): every snapshot is an array of
    /// parameter values (group volume/pitch, effect parameters), exposed
    /// parameters are CRC32 name hashes pointing into that array. The mixer
    /// starts at m_StartSnapshot; TransitionToSnapshots blends linearly to the
    /// weighted target over timeToReach (scaled time, or unscaled time in
    /// UnscaledTime update mode); SetFloat overrides an exposed parameter until
    /// ClearFloat. This is the state the audio renderer will read.
    /// </summary>
    public sealed class MixerState
    {
        public float[][] Snapshots;
        public Guid4[] SnapshotIds;
        public Dictionary<uint, int> Exposed = new Dictionary<uint, int>();
        public float[] From, To;
        public float Start, Length;
        public bool Unscaled;
        public Dictionary<int, float> Overrides = new Dictionary<int, float>();

        float Now => Unscaled ? Clock.UnscaledTime : Clock.Time;

        public float Value(int i) => Overrides.TryGetValue(i, out var o) ? o : Blended(i);

        float Blended(int i)
        {
            if (To == null || i >= To.Length) return 0f;
            float k = Length <= 0f ? 1f : Mathf.Clamp01((Now - Start) / Length);
            return From[i] + (To[i] - From[i]) * k;
        }

        public void Transition(float[] target, float time)
        {
            var cur = new float[target.Length];
            for (int i = 0; i < cur.Length; i++) cur[i] = Blended(i);
            From = cur; To = target; Start = Now; Length = time;
        }
    }

    public struct Guid4 : IEquatable<Guid4>
    {
        public long A, B, C, D;
        public static Guid4 Of(object t) => new Guid4
        {
            A = Tree.Int(t, "data[0]"), B = Tree.Int(t, "data[1]"), C = Tree.Int(t, "data[2]"), D = Tree.Int(t, "data[3]"),
        };
        public bool Equals(Guid4 o) => A == o.A && B == o.B && C == o.C && D == o.D;
    }

    public static partial class Icalls
    {
        static readonly ConditionalWeakTable<AudioMixer, MixerState> mixers = new ConditionalWeakTable<AudioMixer, MixerState>();

        static ChobObject AssetSource(UnityEngine.Object o) => (Objects.Of(o) as NAsset)?.Source;

        static float F(object v) => v switch { float f => f, double d => (float)d, long l => l, _ => 0f };

        public static uint Crc32(string s)
        {
            uint c = 0xFFFFFFFFu;
            foreach (byte b in System.Text.Encoding.UTF8.GetBytes(s))
            {
                c ^= b;
                for (int k = 0; k < 8; k++) c = (c >> 1) ^ (0xEDB88320u & (uint)-(int)(c & 1));
            }
            return ~c;
        }

        public static MixerState Mixer(AudioMixer m)
        {
            if (m == null) return null;
            return mixers.GetValue(m, mm =>
            {
                var st = new MixerState();
                var src = AssetSource(mm);
                var mc = src == null ? null : Tree.Get(src.Tree, "m_MixerConstant");
                if (mc == null)
                {
                    if (src != null) AssetDb.Problem("AudioMixer without m_MixerConstant: " + mm.name);
                    st.Snapshots = new float[0][]; st.SnapshotIds = new Guid4[0];
                    return st;
                }
                var snaps = Tree.List(mc, "snapshots");
                st.Snapshots = new float[snaps.Count][];
                for (int i = 0; i < snaps.Count; i++)
                {
                    var vals = Tree.List(snaps[i], "values");
                    st.Snapshots[i] = new float[vals.Count];
                    for (int j = 0; j < vals.Count; j++) st.Snapshots[i][j] = F(vals[j]);
                }
                var ids = Tree.List(mc, "snapshotGUIDs");
                st.SnapshotIds = new Guid4[ids.Count];
                for (int i = 0; i < ids.Count; i++) st.SnapshotIds[i] = Guid4.Of(ids[i]);
                var names = Tree.List(mc, "exposedParameterNames");
                var idx = Tree.List(mc, "exposedParameterIndices");
                for (int i = 0; i < names.Count && i < idx.Count; i++) st.Exposed[(uint)(long)names[i]] = (int)(long)idx[i];
                st.Unscaled = Tree.Int(src.Tree, "m_UpdateMode") == (long)AudioMixerUpdateMode.UnscaledTime;
                int start = SnapshotIndex(st, Resolve(src, Tree.Ptr(src.Tree, "m_StartSnapshot")));
                var first = start >= 0 ? st.Snapshots[start] : (st.Snapshots.Length > 0 ? st.Snapshots[0] : new float[0]);
                st.From = (float[])first.Clone(); st.To = (float[])first.Clone();
                return st;
            });
        }

        static UnityEngine.Object Resolve(ChobObject from, PPtr p) => p.IsNull ? null : AssetDb.Resolve(from.File, p, null);

        static int SnapshotIndex(MixerState st, UnityEngine.Object snapshot)
        {
            var s = snapshot == null ? null : AssetSource(snapshot);
            if (s == null) return -1;
            var id = Guid4.Of(Tree.Get(s.Tree, "m_SnapshotID"));
            return Array.IndexOf(st.SnapshotIds, id);
        }







    }
}
