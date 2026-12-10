using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UObject = UnityEngine.Object;

namespace Unity360.Engine
{
    // Mecanim for the player: controller state machines (states, transitions,
    // parameters), clip sampling (streamed, dense and constant curves) and
    // bindings (sprites, transforms, active/enabled, script floats), plus
    // animation events. Read from the converted runtime constants
    // (AnimatorController.m_Controller, AnimationClip.m_MuscleClip).

    /// <summary>A sampled AnimationClip: curves, bindings and events.</summary>
    public sealed class ClipData
    {
        public UObject Clip;
        public string Name = "";
        public float Start, Stop, SampleRate = 60f;
        public bool Loop;
        public float Length => Math.Max(Stop - Start, 0f);
        public Binding[] Bindings = new Binding[0];
        public UObject[] PPtrs = new UObject[0];
        public Event[] Events = new Event[0];
        /// <summary>The frame its sprites' textures were last asked to be read ahead (RenderList.ReadAhead).</summary>
        public int AheadFrame = int.MinValue / 2;
        // Streamed: per curve, key times and cubic coefficients.
        float[][] keyTimes = new float[0][];
        float[][] keyCoeffs = new float[0][];
        int streamedCount, denseCount, constCount;
        float denseBegin, denseRate; int denseFrames; float[] dense = new float[0];
        float[] constants = new float[0];
        public int CurveCount => streamedCount + denseCount + constCount;
        /// <summary>Its curves are all constants (a pose held, not moved).</summary>
        public bool Still => streamedCount == 0 && denseCount == 0;
        internal string Kinds => $"streamed {streamedCount} dense {denseCount} const {constCount}";

        public struct Binding
        {
            public uint Path, Attribute;
            public int TypeId, CustomType, FirstCurve, CurveCount;
            public bool IsPPtr;
            public Type Script;
        }

        public struct Event
        {
            public float Time;
            public string Function, Str;
            public float Float;
            public int Int, Options;
            public UObject Obj;
        }

        static readonly Dictionary<ChobObject, ClipData> cache = new Dictionary<ChobObject, ClipData>();
        /// <summary>Whether the clip has been read (ControllerData's warm-up skips those).</summary>
        internal static bool Cached(ChobObject clip) => cache.ContainsKey(clip);

        /// <summary>AssetUnload: only the clips live animators use stay cached (their frames' sprites with them).</summary>
        public static void Retain(HashSet<ClipData> keep)
        {
            var drop = new List<ChobObject>();
            foreach (var kv in cache) if (!keep.Contains(kv.Value)) drop.Add(kv.Key);
            foreach (var k in drop) cache.Remove(k);
        }

        /// <summary>A controller's clips cached again (ControllerData.Of: its data kept with its asset).</summary>
        internal static void Restore(ClipData[] clips)
        {
            foreach (var d in clips)
                if (d?.Clip != null && (Objects.Of(d.Clip) as NAsset)?.Source is ChobObject src && !cache.ContainsKey(src)) cache[src] = d;
        }

        public static ClipData Of(UObject clip)
        {
            var src = (Objects.Of(clip) as NAsset)?.Source;
            if (src == null) return null;
            if (cache.TryGetValue(src, out var d)) { if (d.Clip == null) d.Clip = clip; return d; }
            d = new ClipData { Clip = clip };
            d.Read(src);
            cache[src] = d;
            return d;
        }

        void Read(ChobObject co)
        {
            var t = co.Tree;
            Name = Tree.Str(t, "m_Name");
            SampleRate = Tree.Float(t, "m_SampleRate", 60f);
            var mc = Tree.Get(t, "m_MuscleClip");
            Start = Tree.Float(mc, "m_StartTime");
            Stop = Tree.Float(mc, "m_StopTime");
            Loop = Tree.Bool(mc, "m_LoopTime");
            var clip = Tree.Get(Tree.Get(mc, "m_Clip"), "data");

            // Streamed curves: frames of (time, keys (curve, 4 coefficients)).
            var sc = Tree.Get(clip, "m_StreamedClip");
            streamedCount = (int)Tree.Int(sc, "curveCount");
            var words = Tree.Longs(sc, "data");
            var times = new List<float>[streamedCount];
            var coeffs = new List<float>[streamedCount];
            for (int i = 0; i < streamedCount; i++) { times[i] = new List<float>(); coeffs[i] = new List<float>(); }
            int p = 0;
            float F(int at) => BitConverter.Int32BitsToSingle((int)(uint)words[at]);
            while (p + 2 <= words.Length)
            {
                float time = F(p);
                int n = (int)words[p + 1];
                p += 2;
                for (int k = 0; k < n && p + 5 <= words.Length; k++, p += 5)
                {
                    int ci = (int)words[p];
                    if (ci < 0 || ci >= streamedCount) continue;
                    times[ci].Add(time);
                    coeffs[ci].Add(F(p + 1)); coeffs[ci].Add(F(p + 2)); coeffs[ci].Add(F(p + 3)); coeffs[ci].Add(F(p + 4));
                }
            }
            keyTimes = new float[streamedCount][];
            keyCoeffs = new float[streamedCount][];
            for (int i = 0; i < streamedCount; i++) { keyTimes[i] = times[i].ToArray(); keyCoeffs[i] = coeffs[i].ToArray(); }

            var dc = Tree.Get(clip, "m_DenseClip");
            denseCount = (int)Tree.Int(dc, "m_CurveCount");
            denseFrames = (int)Tree.Int(dc, "m_FrameCount");
            denseRate = Tree.Float(dc, "m_SampleRate", SampleRate);
            denseBegin = Tree.Float(dc, "m_BeginTime");
            dense = Tree.Floats(dc, "m_SampleArray");
            constants = Tree.Floats(Tree.Get(clip, "m_ConstantClip"), "data");
            constCount = constants.Length;

            var cb = Tree.Get(t, "m_ClipBindingConstant");
            var pp = Tree.List(cb, "pptrCurveMapping");
            PPtrs = new UObject[pp.Count];
            for (int i = 0; i < pp.Count; i++) if (pp[i] is PPtr ptr) PPtrs[i] = AssetDb.Resolve(co.File, ptr);
            var gb = Tree.List(cb, "genericBindings");
            var list = new List<Binding>();
            int curve = 0;
            foreach (var b in gb)
            {
                var bd = new Binding
                {
                    Path = (uint)Tree.Int(b, "path"), Attribute = (uint)Tree.Int(b, "attribute"),
                    TypeId = (int)Tree.Int(b, "typeID"), CustomType = (int)Tree.Int(b, "customType"),
                    IsPPtr = Tree.Int(b, "isPPtrCurve") != 0, FirstCurve = curve,
                };
                bd.CurveCount = bd.TypeId == 4 ? (bd.Attribute == 2 ? 4 : bd.Attribute >= 1 && bd.Attribute <= 4 ? 3 : 1) : 1;
                var sp = Tree.Ptr(b, "script");
                if (!sp.IsNull && AssetDb.Lookup(co.File, sp) is ChobObject ms)
                {
                    string ns = Tree.Str(ms.Tree, "m_Namespace"), cls = Tree.Str(ms.Tree, "m_ClassName");
                    bd.Script = Find.TypeByName(ns.Length > 0 ? ns + "." + cls : cls);
                }
                curve += bd.CurveCount;
                list.Add(bd);
            }
            Bindings = list.ToArray();

            var evs = new List<Event>();
            foreach (var e in Tree.List(t, "m_Events"))
                evs.Add(new Event
                {
                    Time = Tree.Float(e, "time"), Function = Tree.Str(e, "functionName"), Str = Tree.Str(e, "data"),
                    Float = Tree.Float(e, "floatParameter"), Int = (int)Tree.Int(e, "intParameter"),
                    Options = (int)Tree.Int(e, "messageOptions"), Obj = AssetDb.Resolve(co.File, Tree.Ptr(e, "objectReferenceParameter")),
                });
            evs.Sort((a, b) => a.Time.CompareTo(b.Time));
            Events = evs.ToArray();
        }


        /// <summary>Value of curve i at clip time t (seconds from the clip's start time).</summary>
        public float Sample(int i, float t)
        {
            float time = t + Start;
            if (i < streamedCount)
            {
                var kt = keyTimes[i];
                if (kt.Length == 0) return 0f;
                int lo = 0, hi = kt.Length - 1;
                if (time < kt[0]) lo = 0;
                else
                {
                    while (lo < hi) { int mid = (lo + hi + 1) >> 1; if (kt[mid] <= time) lo = mid; else hi = mid - 1; }
                }
                var c = keyCoeffs[i];
                float dt = float.IsInfinity(kt[lo]) || kt[lo] < -1e30f ? 0f : time - kt[lo];
                return ((c[lo * 4] * dt + c[lo * 4 + 1]) * dt + c[lo * 4 + 2]) * dt + c[lo * 4 + 3];
            }
            i -= streamedCount;
            if (i < denseCount)
            {
                if (denseFrames == 0) return 0f;
                float f = (time - denseBegin) * denseRate;
                int f0 = Math.Max(0, Math.Min(denseFrames - 1, (int)Math.Floor(f)));
                int f1 = Math.Min(denseFrames - 1, f0 + 1);
                float a = Math.Max(0f, Math.Min(1f, f - f0));
                float v0 = dense[f0 * denseCount + i], v1 = dense[f1 * denseCount + i];
                return v0 + (v1 - v0) * a;
            }
            i -= denseCount;
            return i < constCount ? constants[i] : 0f;
        }
    }

    /// <summary>The runtime constant of an AnimatorController (or an override of one).</summary>
    public sealed class ControllerData
    {
        /// <summary>
        /// A layer: a state machine and which of its states' motion sets it plays. A synced layer (motion set
        /// above 0) has no states of its own: it shows its source layer's state (the layer playing set 0 of
        /// the same machine) with the set's motion, nothing where that set has none. The player's ShootRun
        /// layers are Run's shooting versions over the base layer; played as layers of their own they kept
        /// the plain run over the EX, the dash and the run-shoot.
        /// </summary>
        public sealed class Layer
        {
            public string Name = "";
            public int Machine;
            public float DefaultWeight;
            public uint Binding;
            public int MotionSet;
            public bool SyncedTiming;   // a synced layer whose clips' lengths count in the state's (by its weight)
            public int Source = -1;     // a synced layer's source layer
            public bool TimedBySync;    // a source layer with a SyncedTiming layer
        }
        /// <summary>A state's motion in one motion set: a clip, or a 1D blend tree's parameter, thresholds and clips.</summary>
        public sealed class Motion
        {
            public int Clip = -1;
            public uint BlendParam;
            public float[] BlendThresholds;
            public int[] BlendClips;
        }
        public sealed class Condition { public int Mode; public uint Param; public float Threshold; }
        public sealed class Transition
        {
            public int Destination;
            public uint FullPath, Name, UserName;
            public float Duration, Offset, ExitTime;
            public bool HasExitTime, FixedDuration, CanToSelf;
            public Condition[] Conditions = new Condition[0];
        }
        public sealed class State
        {
            public uint NameId, PathId, FullPathId, TagId, SpeedParam;
            public float Speed = 1f, CycleOffset;
            public bool Loop, WriteDefaults = true;
            public Transition[] Transitions = new Transition[0];
            /// <summary>The motion of each motion set (null: none in that set).</summary>
            public Motion[] Sets = new Motion[0];
            public Motion MotionOf(int set) => set >= 0 && set < Sets.Length ? Sets[set] : null;
        }
        public sealed class Selector { public Transition[] Transitions = new Transition[0]; public bool IsEntry; public uint FullPath; }
        public sealed class Machine
        {
            public State[] States = new State[0];
            public Transition[] AnyState = new Transition[0];
            public Selector[] Selectors = new Selector[0];
            public int DefaultState;
        }
        public sealed class Param { public uint Id; public string Name = ""; public AnimatorControllerParameterType Type; public int Index; public float DefaultFloat; public int DefaultInt; public bool DefaultBool; }

        public Layer[] Layers = new Layer[0];
        public Machine[] Machines = new Machine[0];
        public Param[] Params = new Param[0];
        public ClipData[] Clips = new ClipData[0];
        public UObject[] ClipObjects = new UObject[0];
        public readonly Dictionary<uint, string> Names = new Dictionary<uint, string>();

        static readonly Dictionary<ChobObject, ControllerData> cache = new Dictionary<ChobObject, ControllerData>();
        /// <summary>U360_NO_SYNCED=1 (a PC check): synced layers played as layers of their own with the base motions, as before.</summary>
        static readonly bool NoSynced = Environment.GetEnvironmentVariable("U360_NO_SYNCED") == "1";

        /// <summary>
        /// AssetUnload: only the controllers live animators use stay cached (their clips with them). The others'
        /// data stays with their controller asset while that lives (a prefab still referenced): a level's restart
        /// destroyed the player before the pass, its data went, and its controller and clips were read again from
        /// the drive as it came back and as it first ran (the thirty-sixth run's restart hitches).
        /// </summary>
        public static void Retain(HashSet<ControllerData> keep)
        {
            var drop = new List<ChobObject>();
            foreach (var kv in cache) if (!keep.Contains(kv.Value)) drop.Add(kv.Key);
            if (!KeepWithAsset) withAsset.Clear();
            foreach (var k in drop)
            {
                if (KeepWithAsset && AssetDb.TryBuilt(k.File, k.PathId, out var asset) && asset != null) withAsset.AddOrUpdate(asset, cache[k]);
                cache.Remove(k);
            }
        }

        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<UObject, ControllerData> withAsset =
            new System.Runtime.CompilerServices.ConditionalWeakTable<UObject, ControllerData>();

        /// <summary>AssetUnload: whether a pass keeps the data it drops with live controllers (a level came: a restart's
        /// player) or lets all of it go (any other scene).</summary>
        public static bool KeepWithAsset = true;

        // Controllers built (prefabs' animators', as a scene's build resolves them) whose states and
        // clips aren't read yet: the loads read them (WarmNext) under the loading screen, not the frame
        // a prefab first spawns (Forest Follies' first explosion read 12 MB of clip trees on PC).
        static readonly List<RuntimeAnimatorController> unread = new List<RuntimeAnimatorController>();
        public static int Warmed;

        public static void Built(RuntimeAnimatorController c) => unread.Add(c);
        /// <summary>AssetUnload: the queue holds nothing past a pass (it would keep its controllers loaded).</summary>
        public static void ForgetBuilt()
        {
            unread.Clear();
            warming.Clear();
            warmClips = null;
            warmSprites = null;
            warmStage = warmAt = 0;
        }

        /// <summary>
        /// The clips an animator with this controller plays first: each layer's default state's (all of a blend
        /// tree's) and the states it can go to from there.
        /// </summary>
        public List<ClipData> StartClips()
        {
            var list = new List<ClipData>();
            void Add(State s, int set)
            {
                var mo = s?.MotionOf(set);
                if (mo == null) return;
                if (mo.BlendClips != null) foreach (int ci in mo.BlendClips) { if (ci >= 0 && ci < Clips.Length && Clips[ci] != null) list.Add(Clips[ci]); }
                else if (mo.Clip >= 0 && mo.Clip < Clips.Length && Clips[mo.Clip] != null) list.Add(Clips[mo.Clip]);
            }
            foreach (var l in Layers)
            {
                if (l.Machine < 0 || l.Machine >= Machines.Length) continue;
                var m = Machines[l.Machine];
                if (m.DefaultState < 0 || m.DefaultState >= m.States.Length) continue;
                var s = m.States[m.DefaultState];
                Add(s, l.MotionSet);
                foreach (var tr in s.Transitions)
                    if (tr.Destination >= 0 && tr.Destination < m.States.Length) Add(m.States[tr.Destination], l.MotionSet);
            }
            return list;
        }

        /// <summary>
        /// Whether a scene's load reads its controllers: the levels', whose first spawns hitched in play, and
        /// the title's and the slot select's (the title screen's first update built its dancers' controllers:
        /// StartScreen.Update 199 ms as the logo ended, the slot select 240 ms, the twenty-seventh run). Not
        /// the maps' and cutscenes': every controller the world map references read up front raised its heap
        /// 68 -> 96 MB on the PC host (most of them never play there), and the linear memory a step (151 ->
        /// 167 MB over the Hilda Berg run), which the console's textures would have given up.
        /// </summary>
        public static bool WarmScene(string scene) =>
            scene != null && (scene.StartsWith("scene_level_") || scene == "scene_title" || scene == "scene_slot_select");

        // The warm-up in the files' order: the queued controllers' clips, then their sprites, each built in the
        // order their bytes lie in their file, then the controllers. Built controller by controller, a level's
        // load read its objects in no order through the 8 MB cache of 32 KB blocks: the Frogs' read 2,607 blocks
        // on the console (~83 MB from the drive for 13,000 objects lying in ~1,200 blocks, 38 MB) and took 8 s
        // more than before the warm-up (the twenty-seventh run: Hilda Berg's 7.3 s, Forest Follies' 11.8 s).
        static readonly List<RuntimeAnimatorController> warming = new List<RuntimeAnimatorController>();
        // What the load in progress warmed: kept through the unload pass of its own activation (RetainLiveData).
        // A scene loaded on its own (the title) runs that pass after its build, and the pass kept only live
        // animators' data: the DLC title animation's, inactive until the logo ended, was read again then
        // (a 241 ms frame as the title screen appeared, the twenty-eighth run).
        static readonly List<ControllerData> warmedKeep = new List<ControllerData>();
        internal static List<ControllerData> WarmedKeep => warmedKeep;
        /// <summary>A scene load begins: what the last one warmed is no longer kept by the unload pass.</summary>
        public static void NewLoad() => warmedKeep.Clear();
        static List<ChobObject> warmClips;
        static List<(ChobFile from, PPtr p, ChobObject at)> warmSprites;
        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<UObject, Texture> spriteTextures =
            new System.Runtime.CompilerServices.ConditionalWeakTable<UObject, Texture>();
        static int warmStage, warmAt;

        static int FileOrder(ChobObject a, ChobObject b)
        {
            int f = string.CompareOrdinal(a.File?.Name, b.File?.Name);
            return f != 0 ? f : a.Offset.CompareTo(b.Offset);
        }

        /// <summary>Does the next step of the queued controllers' reading (false: none left).</summary>
        public static bool WarmNext()
        {
            switch (warmStage)
            {
                case 0:
                    {
                        if (unread.Count == 0) return false;
                        warming.Clear();
                        warming.AddRange(unread);
                        unread.Clear();
                        var clips = new HashSet<ChobObject>();
                        foreach (var c in warming)
                        {
                            if (c == null || !(Objects.Of(c) is NAsset a) || a.Destroyed || !(a.Source is ChobObject co) || co.Type != "AnimatorController" || cache.ContainsKey(co)) continue;
                            foreach (var e in Tree.List(co.Tree, "m_AnimationClips"))
                                if (e is PPtr p && AssetDb.Lookup(co.File, p) is ChobObject clip && !ClipData.Cached(clip)) clips.Add(clip);
                        }
                        warmClips = new List<ChobObject>(clips);
                        warmClips.Sort(FileOrder);
                        warmSprites = new List<(ChobFile, PPtr, ChobObject)>();
                        warmAt = 0;
                        warmStage = 1;
                        return true;
                    }
                case 1:
                    if (warmAt < warmClips.Count)
                    {
                        // the sprites a clip's curves show (its tree is read again when the clip is built)
                        var clip = warmClips[warmAt++];
                        foreach (var e in Tree.List(Tree.Get(clip.Tree, "m_ClipBindingConstant"), "pptrCurveMapping"))
                            if (e is PPtr p && AssetDb.Lookup(clip.File, p) is ChobObject sp && sp.Type == "Sprite") warmSprites.Add((clip.File, p, sp));
                        return true;
                    }
                    {
                        var once = new HashSet<ChobObject>();
                        warmSprites.RemoveAll(x => !once.Add(x.at));
                        warmSprites.Sort((x, y) => FileOrder(x.at, y.at));
                    }
                    warmClips = null;
                    warmAt = 0;
                    warmStage = 2;
                    return true;
                case 2:
                    // a few sprites a step (each is short), and the texture each is drawn from: built as a sprite first
                    // showed, its record came from the drive in that frame (Forest Follies' first visit read eight)
                    for (int k = 0; k < 8 && warmAt < warmSprites.Count; k++, warmAt++)
                    {
                        var (from, p, at) = warmSprites[warmAt];
                        var sprite = AssetDb.Resolve(from, p);
                        var tex = Tree.Ptr(Tree.Get(at.Tree, "m_RD"), "texture");
                        // kept while the sprite is (the load's unload pass let a texture nothing held go again)
                        if (!tex.IsNull && AssetDb.Resolve(at.File, tex) is Texture t)
                        {
                            Icalls.FileSize(t);
                            if (sprite != null) spriteTextures.AddOrUpdate(sprite, t);
                        }
                    }
                    if (warmAt < warmSprites.Count) return true;
                    warmSprites = null;
                    warmAt = 0;
                    warmStage = 3;
                    return true;
                default:
                    while (warmAt < warming.Count)
                    {
                        var c = warming[warmAt++];
                        if (c == null || !(Objects.Of(c) is NAsset a) || a.Destroyed) continue;
                        if (Of(c) is ControllerData d) warmedKeep.Add(d);
                        Warmed++;
                        return true;
                    }
                    warming.Clear();
                    warmAt = 0;
                    warmStage = 0;
                    return unread.Count > 0;
            }
        }

        /// <summary>A controller's data if it is built already (null otherwise): nothing read, nothing cached.</summary>
        public static ControllerData Peek(RuntimeAnimatorController c)
        {
            if (c == null || c is AnimatorOverrideController) return null;
            var src = (Objects.Of(c) as NAsset)?.Source;
            return src != null && cache.TryGetValue(src, out var d) ? d : null;
        }

        public static ControllerData Of(RuntimeAnimatorController c)
        {
            if (c == null) return null;
            if (c is AnimatorOverrideController oc) return Overrides.Of(oc);
            var src = (Objects.Of(c) as NAsset)?.Source;
            if (src == null || src.Type != "AnimatorController") return null;
            if (cache.TryGetValue(src, out var d)) return d;
            if (withAsset.TryGetValue(c, out d))
            {
                withAsset.Remove(c);
                cache[src] = d;
                ClipData.Restore(d.Clips);
                return d;
            }
            d = new ControllerData();
            d.Read(src);
            cache[src] = d;
            return d;
        }

        static Condition[] Conditions(object tr)
        {
            var list = new List<Condition>();
            foreach (var c in Tree.List(tr, "m_ConditionConstantArray"))
            {
                var cd = Tree.Get(c, "data");
                list.Add(new Condition { Mode = (int)Tree.Int(cd, "m_ConditionMode"), Param = (uint)Tree.Int(cd, "m_EventID"), Threshold = Tree.Float(cd, "m_EventThreshold") });
            }
            return list.ToArray();
        }

        static Transition ReadTransition(object x)
        {
            var d = Tree.Get(x, "data");
            return new Transition
            {
                Destination = (int)Tree.Int(d, "m_DestinationState"), FullPath = (uint)Tree.Int(d, "m_FullPathID"),
                Name = (uint)Tree.Int(d, "m_ID"), UserName = (uint)Tree.Int(d, "m_UserID"),
                Duration = Tree.Float(d, "m_TransitionDuration"), Offset = Tree.Float(d, "m_TransitionOffset"),
                ExitTime = Tree.Float(d, "m_ExitTime"), HasExitTime = Tree.Bool(d, "m_HasExitTime"),
                FixedDuration = Tree.Bool(d, "m_HasFixedDuration"), CanToSelf = Tree.Bool(d, "m_CanTransitionToSelf", true),
                Conditions = Conditions(d),
            };
        }

        static Motion ReadMotion(object bt, ChobObject co)
        {
            var nodes = Tree.List(Tree.Get(bt, "data"), "m_NodeArray");
            if (nodes.Count == 0) return null;
            var mo = new Motion();
            var root = Tree.Get(nodes[0], "data");
            long clipId = Tree.Int(root, "m_ClipID", -1);
            if (clipId >= 0 && clipId < 0xFFFFFFFFL) mo.Clip = (int)clipId;
            var kids = Tree.List(root, "m_ChildIndices");
            var thresholds = Tree.List(Tree.Get(Tree.Get(root, "m_Blend1dData"), "data"), "m_ChildThresholdArray");
            if (nodes.Count > 1 && Tree.Int(root, "m_BlendType") == 0 && kids.Count > 0 && thresholds.Count == kids.Count)
            {
                // A 1D blend tree of clips (Werner Werman's saw blade, six by a float): the
                // child weighing most plays (what a sprite animation shows of a blend).
                mo.BlendParam = (uint)Tree.Int(root, "m_BlendEventID");
                mo.BlendThresholds = new float[kids.Count];
                mo.BlendClips = new int[kids.Count];
                for (int k = 0; k < kids.Count; k++)
                {
                    int node = (int)Convert.ToInt64(kids[k]);
                    long cid = node >= 0 && node < nodes.Count ? Tree.Int(Tree.Get(nodes[node], "data"), "m_ClipID", -1) : -1;
                    mo.BlendClips[k] = cid >= 0 && cid < 0xFFFFFFFFL ? (int)cid : -1;
                    mo.BlendThresholds[k] = Convert.ToSingle(thresholds[k]);
                }
                if (mo.Clip < 0) mo.Clip = mo.BlendClips[0];
            }
            else if (nodes.Count > 1) AssetDb.Problem("blend tree with " + nodes.Count + " nodes in " + co.File.Name + " " + co.PathId + " (first clip only)");
            return mo;
        }

        void Read(ChobObject co)
        {
            var t = co.Tree;
            foreach (var e in Tree.List(t, "m_TOS"))
                if (e is List<object> pair && pair.Count == 2 && pair[0] is long h) Names[(uint)h] = pair[1] as string ?? "";
            var clips = Tree.List(t, "m_AnimationClips");
            ClipObjects = new UObject[clips.Count];
            Clips = new ClipData[clips.Count];
            for (int i = 0; i < clips.Count; i++)
                if (clips[i] is PPtr p) { ClipObjects[i] = AssetDb.Resolve(co.File, p); Clips[i] = ClipObjects[i] != null ? ClipData.Of(ClipObjects[i]) : null; }
            var ctl = Tree.Get(t, "m_Controller");
            var layers = new List<Layer>();
            foreach (var l in Tree.List(ctl, "m_LayerArray"))
            {
                var d = Tree.Get(l, "data");
                var layer = new Layer
                {
                    Machine = (int)Tree.Int(d, "m_StateMachineIndex"), DefaultWeight = Tree.Float(d, "m_DefaultWeight"), Binding = (uint)Tree.Int(d, "m_Binding"),
                    MotionSet = (int)Tree.Int(d, "m_StateMachineMotionSetIndex"), SyncedTiming = Tree.Bool(d, "m_SyncedLayerAffectsTiming"),
                };
                layer.Name = Names.TryGetValue(layer.Binding, out var n) ? n : "";
                layers.Add(layer);
            }
            Layers = layers.ToArray();
            if (NoSynced) foreach (var l in Layers) l.MotionSet = 0;
            for (int i = 0; i < Layers.Length; i++)
                if (Layers[i].MotionSet > 0)
                    for (int j = 0; j < Layers.Length; j++)
                        if (j != i && Layers[j].Machine == Layers[i].Machine && Layers[j].MotionSet == 0)
                        {
                            Layers[i].Source = j;
                            if (Layers[i].SyncedTiming) Layers[j].TimedBySync = true;
                            break;
                        }
            if (Layers.Length > 0) Layers[0].DefaultWeight = 1f;   // the base layer always has full weight
            var machines = new List<Machine>();
            foreach (var m in Tree.List(ctl, "m_StateMachineArray"))
            {
                var d = Tree.Get(m, "data");
                var mach = new Machine { DefaultState = (int)Tree.Int(d, "m_DefaultState") };
                var states = new List<State>();
                foreach (var s in Tree.List(d, "m_StateConstantArray"))
                {
                    var sd = Tree.Get(s, "data");
                    var st = new State
                    {
                        NameId = (uint)Tree.Int(sd, "m_NameID"), PathId = (uint)Tree.Int(sd, "m_PathID"), FullPathId = (uint)Tree.Int(sd, "m_FullPathID"),
                        TagId = (uint)Tree.Int(sd, "m_TagID"), SpeedParam = (uint)Tree.Int(sd, "m_SpeedParamID"),
                        Speed = Tree.Float(sd, "m_Speed", 1f), CycleOffset = Tree.Float(sd, "m_CycleOffset"),
                        Loop = Tree.Bool(sd, "m_Loop"), WriteDefaults = Tree.Bool(sd, "m_WriteDefaultValues", true),
                    };
                    var trs = new List<Transition>();
                    foreach (var x in Tree.List(sd, "m_TransitionConstantArray")) trs.Add(ReadTransition(x));
                    st.Transitions = trs.ToArray();
                    // Motions: a blend tree constant per motion set (the index array says which, -1 none);
                    // plain states have one node with a clip id.
                    var bts = Tree.List(sd, "m_BlendTreeConstantArray");
                    var sets = Tree.Longs(sd, "m_BlendTreeConstantIndexArray");
                    if (sets.Length == 0 && bts.Count > 0) sets = new long[] { 0 };
                    st.Sets = new Motion[sets.Length];
                    for (int k = 0; k < sets.Length; k++)
                        if (sets[k] >= 0 && sets[k] < bts.Count) st.Sets[k] = ReadMotion(bts[(int)sets[k]], co);
                    states.Add(st);
                }
                mach.States = states.ToArray();
                var any = new List<Transition>();
                foreach (var x in Tree.List(d, "m_AnyStateTransitionConstantArray")) any.Add(ReadTransition(x));
                mach.AnyState = any.ToArray();
                var sels = new List<Selector>();
                foreach (var x in Tree.List(d, "m_SelectorStateConstantArray"))
                {
                    var sd = Tree.Get(x, "data");
                    var sel = new Selector { IsEntry = Tree.Bool(sd, "m_IsEntry"), FullPath = (uint)Tree.Int(sd, "m_FullPathID") };
                    var trs = new List<Transition>();
                    foreach (var y in Tree.List(sd, "m_TransitionConstantArray"))
                    {
                        var yd = Tree.Get(y, "data");
                        trs.Add(new Transition { Destination = (int)Tree.Int(yd, "m_Destination"), Conditions = Conditions(yd) });
                    }
                    sel.Transitions = trs.ToArray();
                    sels.Add(sel);
                }
                mach.Selectors = sels.ToArray();
                machines.Add(mach);
            }
            Machines = machines.ToArray();

            var values = Tree.List(Tree.Get(Tree.Get(ctl, "m_Values"), "data"), "m_ValueArray");
            var defs = Tree.Get(Tree.Get(ctl, "m_DefaultValues"), "data");
            var df = Tree.List(defs, "m_FloatValues"); var di = Tree.List(defs, "m_IntValues"); var db = Tree.List(defs, "m_BoolValues");
            var ps = new List<Param>();
            foreach (var v in values)
            {
                var p = new Param { Id = (uint)Tree.Int(v, "m_ID"), Type = (AnimatorControllerParameterType)Tree.Int(v, "m_Type"), Index = (int)Tree.Int(v, "m_Index") };
                p.Name = Names.TryGetValue(p.Id, out var n) ? n : "";
                if (p.Type == AnimatorControllerParameterType.Float && p.Index < df.Count) p.DefaultFloat = df[p.Index] switch { float f => f, double dd => (float)dd, long l => l, _ => 0f };
                if (p.Type == AnimatorControllerParameterType.Int && p.Index < di.Count) p.DefaultInt = (int)(di[p.Index] is long l2 ? l2 : 0);
                if ((p.Type == AnimatorControllerParameterType.Bool || p.Type == AnimatorControllerParameterType.Trigger) && p.Index < db.Count) p.DefaultBool = db[p.Index] is bool b && b;
                ps.Add(p);
            }
            Params = ps.ToArray();
        }

        public ControllerData WithClips(UObject[] objs)
        {
            var d = (ControllerData)MemberwiseClone();
            d.ClipObjects = objs;
            d.Clips = new ClipData[objs.Length];
            for (int i = 0; i < objs.Length; i++) d.Clips[i] = objs[i] != null ? ClipData.Of(objs[i]) : null;
            return d;
        }

        public string NameOf(uint hash) => Names.TryGetValue(hash, out var n) ? n : "";
    }

    /// <summary>AnimatorOverrideController: the base controller's constant with clips replaced.</summary>
    public static class Overrides
    {
        public sealed class State { public RuntimeAnimatorController Base; public readonly Dictionary<UObject, UObject> Map = new Dictionary<UObject, UObject>(); public ControllerData Data; }
        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<AnimatorOverrideController, State> states = new System.Runtime.CompilerServices.ConditionalWeakTable<AnimatorOverrideController, State>();

        public static State StateOf(AnimatorOverrideController oc)
        {
            if (states.TryGetValue(oc, out var s)) return s;
            s = new State();
            var src = (Objects.Of(oc) as NAsset)?.Source;
            if (src != null)
            {
                s.Base = AssetDb.Resolve(src.File, Tree.Ptr(src.Tree, "m_Controller")) as RuntimeAnimatorController;
                foreach (var e in Tree.List(src.Tree, "m_Clips"))
                {
                    var o = AssetDb.Resolve(src.File, Tree.Ptr(e, "m_OriginalClip"));
                    var r = AssetDb.Resolve(src.File, Tree.Ptr(e, "m_OverrideClip"));
                    if (o != null && r != null) s.Map[o] = r;
                }
            }
            states.Add(oc, s);
            return s;
        }

        public static ControllerData Of(AnimatorOverrideController oc)
        {
            var s = StateOf(oc);
            if (s.Data != null) return s.Data;
            var b = ControllerData.Of(s.Base);
            if (b == null) return null;
            var objs = new UObject[b.ClipObjects.Length];
            for (int i = 0; i < objs.Length; i++) objs[i] = b.ClipObjects[i] != null && s.Map.TryGetValue(b.ClipObjects[i], out var r) ? r : b.ClipObjects[i];
            s.Data = b.WithClips(objs);
            return s.Data;
        }

        public static void Changed(AnimatorOverrideController oc)
        {
            StateOf(oc).Data = null;
            foreach (var o in Objects.Live())
                if (o is NAnimator a && a.Controller == oc) a.Rebind(keepState: true);
        }
    }

    public sealed class NAnimator : NComponent
    {
        public RuntimeAnimatorController Controller;
        public ControllerData Data;
        public AnimatorUpdateMode UpdateMode;
        public AnimatorCullingMode CullingMode;
        internal bool SkipWrite;
        List<NRenderer> cullRenderers;
        int cullRenderersAt = -1, cullCreatedAt = -1;

        /// <summary>One of the renderers under it was drawn last frame (or it has none, so it never culls).</summary>
        /// <summary>Its renderers are all skinned meshes (posed from its bones when drawn: Animators.OffScreenSkinned).</summary>
        internal bool OnlySkinned()
        {
            SeenLastFrame();   // the renderer list kept up to date
            if (cullRenderers.Count == 0) return false;
            foreach (var r in cullRenderers) if (!(r is NSkinnedMeshRenderer)) return false;
            return true;
        }

        int transformsOnlyAt = -1;
        bool transformsOnly;
        /// <summary>
        /// Everything it animates is a Transform's position, rotation or scale (no script field, no activation, no sprite,
        /// no material): skipping its writes while nothing of it is drawn changes nothing but those transforms
        /// (Animators.OffScreenSkinned). Kept while its bound targets stay (they are bound as clips are first played).
        /// </summary>
        internal bool TransformsOnly()
        {
            if (transformsOnlyAt == controlled.Count) return transformsOnly;
            bool only = controlled.Count > 0;
            for (int ci = 0; ci < controlled.Count; ci++)
                if (controlled[ci] is var tg && (tg.B.TypeId != 4 || tg.B.IsPPtr || tg.Set != null || tg.SetObj != null || tg.Transform == null)) { only = false; break; }
            transformsOnly = only; transformsOnlyAt = controlled.Count;
            return only;
        }

        /// <summary>Its renderers, for Scene3D to bring its draws up to the pose written late (Animators.PoseNewlySeen).</summary>
        internal List<NRenderer> CullRenderers => cullRenderers;

        /// <summary>Animators.OffScreenSkinned's skip, asked again after the states moved on (UpdateNow): written anyway unless Steady.</summary>
        internal bool SkipIfSteady;
        /// <summary>Each layer's clip at the last pose written (a blend tree's child weighing most can change with its parameter).</summary>
        ClipData[] appliedClips = new ClipData[0];
        /// <summary>A frame offset of its own: the skipped animators' every-16th-frame pose (Animators.Step) spread over the frames.</summary>
        internal readonly int Stagger = System.Threading.Interlocked.Increment(ref staggerNext);
        static readonly bool steadyCheck = Environment.GetEnvironmentVariable("U360_ANIM_STEADY") != "0";
        static int staggerNext;

        /// <summary>
        /// Its pose goes nowhere new: every weighted layer sits in one state with no transition or play pending, the
        /// state's clip is the one last written, and it loops (an idle) or has played to its end (holding its last key),
        /// or the state has no motion. A clip that moves its object, such as the charm sliding in from the right when it
        /// triggers (PowerupTriggerAnimController's "play", off screen at its start), is never steady while it plays, so
        /// it is written every frame (rp15: skipped while nothing of it was drawn, it stayed off screen).
        /// </summary>
        internal bool Steady()
        {
            if (!steadyCheck) return true;   // U360_ANIM_STEADY=0: rp14's skip (any pose, seen or not), for A/B checks
            for (int li = 0; li < Layers.Length; li++)
            {
                var l = Layers[li];
                if (li > 0 && l.Weight <= 0f) continue;
                if (l.Next != null || l.PendingPlay != null || l.PendingCross != null || l.EntryPending) return false;
                if (l.Current == null) continue;
                var st = StateAt(li, l.Current.State);
                var clip = st != null ? ClipAt(li, st) : null;
                if (clip == null) continue;   // no motion: writes nothing
                if (li >= appliedClips.Length || !ReferenceEquals(appliedClips[li], clip)) return false;
                if (clip.Loop || st.Loop) continue;
                // played once: steady when the time it samples (Accumulate's clamp) is last frame's: held at its end, or
                // at a time that doesn't move (the reels' 160 pooled symbols sit at speed 0 in their one-shot clips)
                float scale = ClipScale(li, l.Current.State, clip), len = clip.Length;
                float t0 = l.Current.Prev * scale, t1 = l.Current.Time * scale;
                t0 = t0 < 0f ? Math.Max(0f, len + t0) : Math.Min(len, t0);
                t1 = t1 < 0f ? Math.Max(0f, len + t1) : Math.Min(len, t1);
                if (t0 == t1) continue;
                return false;
            }
            return true;
        }

        /// <summary>One of its renderers was drawn this frame (Scene3D.Build just ran).</summary>
        internal bool SeenThisFrame()
        {
            if (cullRenderers == null) return false;
            int f = Clock.FrameCount;
            for (int i = 0; i < cullRenderers.Count; i++) { var r = cullRenderers[i]; if (!r.Destroyed && r.VisibleFrame == f) return true; }
            return false;
        }

        /// <summary>Animators.PoseNewlySeen: the pose its step left out, written now.</summary>
        internal void PoseNow() { if (Initialized) Apply(); }

        internal bool SeenLastFrame()
        {
            if (cullRenderers == null || cullRenderersAt != NTransform.HierarchyVersion || cullCreatedAt != NRenderer.Created)
            {
                cullRenderers ??= new List<NRenderer>();
                cullRenderers.Clear();
                void Walk(NTransform t)
                {
                    var comps = t.GameObject.Components;
                    for (int i = 0; i < comps.Count; i++) if (comps[i] is NRenderer r) cullRenderers.Add(r);
                    for (int i = 0; i < t.Children.Count; i++) Walk(t.Children[i]);
                }
                if (GameObject != null) Walk(GameObject.Transform);
                cullRenderersAt = NTransform.HierarchyVersion; cullCreatedAt = NRenderer.Created;
            }
            if (cullRenderers.Count == 0) return true;
            int f = Clock.FrameCount;
            for (int i = 0; i < cullRenderers.Count; i++) { var r = cullRenderers[i]; if (!r.Destroyed && r.VisibleFrame >= f - 1) return true; }
            return false;
        }
        public bool ApplyRootMotion;
        public float Speed = 1f;
        public bool Initialized;
        public LayerState[] Layers = new LayerState[0];
        public float[] Floats = new float[0];
        public int[] Ints = new int[0];
        public bool[] Bools = new bool[0];
        // Bound targets and their default values (write defaults).
        Dictionary<(uint path, uint attr, int type, int custom, Type script), Target> targets = new Dictionary<(uint, uint, int, int, Type), Target>();
        readonly List<Target> controlled = new List<Target>();
        // The targets of the two binds before this one (Rebind turns them round): the older one's are made over for this
        // bind's same keys, where every activation made all its targets new (each reel symbol at every spin: 4 MB a
        // jackpot run's half minute, rp17). The last bind's stay as they were: a write going on as the animator was
        // activated again (a script told of its value) goes on with those.
        Dictionary<(uint path, uint attr, int type, int custom, Type script), Target> lastTargets, spareTargets;

        public sealed class StatePlay
        {
            public int State = -1;
            public float Time;          // seconds into the state (speed applied)
            public float Prev;          // last frame's time, for events and exit times
            public float Start;         // the time it was entered at (a state played backwards counts its progress from there)
            public bool Fresh = true;   // entered this frame: events at its start fire
        }

        public sealed class LayerState
        {
            public float Weight;
            public StatePlay Current = new StatePlay();
            public StatePlay Next;      // during a transition
            public readonly List<StatePlay> Retired = new List<StatePlay>();   // left this update: their events still fire
            public ControllerData.Transition Transition;
            public float TransitionTime, TransitionLength;
            public (int state, float normalizedTime)? PendingPlay;
            public (int state, float duration, float offset, bool fixedDuration)? PendingCross;
            /// <summary>Entered at Rebind: the entry's conditions are looked at again on the first update.</summary>
            public bool EntryPending;
        }

        public override void Load(ChobObject co, SceneBuild b)
        {
            var t = co.Tree;
            Controller = b.Resolve(Tree.Ptr(t, "m_Controller")) as RuntimeAnimatorController;
            UpdateMode = (AnimatorUpdateMode)Tree.Int(t, "m_UpdateMode");
            CullingMode = (AnimatorCullingMode)Tree.Int(t, "m_CullingMode");
            ApplyRootMotion = Tree.Bool(t, "m_ApplyRootMotion");
        }

        public override void CopyFrom(NComponent src, Dictionary<NObject, NObject> map)
        {
            var s = (NAnimator)src;
            Controller = s.Controller; UpdateMode = s.UpdateMode; CullingMode = s.CullingMode; ApplyRootMotion = s.ApplyRootMotion; Speed = s.Speed;
        }

        public override void Added() => Animators.Register(this);
        public override void Activated(bool on)
        {
            Animators.Register(this);
            if (on) Rebind(keepState: false);
            else if (TraceName != null && GameObject != null && GameObject.Name.Contains(TraceName))
                Log.Line($"TRACE animator {GameObject.Name} off frame {Clock.FrameCount}, sprite {FirstSprite(GameObject.Transform)?.Sprite?.name ?? "-"}");
        }

        /// <summary>
        /// The component turned off and on again (Animator.enabled) is a pause: Unity's animator keeps its
        /// states, parameters and a Play asked for before; only its object's activation starts it over. The
        /// super's hit pause (DamageReceiver.pauseAnim_cr) turned a Hilda Berg enemy's animator off in the
        /// frame its death played Enemy_Explode, and the rebind on enable dropped that: the enemy idled,
        /// dead and out of reach, waiting for the explosion to end.
        /// </summary>
        public override void Toggled(bool on)
        {
            if (on && !Initialized) { Activated(true); return; }
            Animators.Register(this);
            if (!on && TraceName != null && GameObject != null && GameObject.Name.Contains(TraceName))
                Log.Line($"TRACE animator {GameObject.Name} disabled frame {Clock.FrameCount}, sprite {FirstSprite(GameObject.Transform)?.Sprite?.name ?? "-"}");
        }

        static NSpriteRenderer FirstSprite(NTransform t)
        {
            foreach (var c in t.GameObject.Components) if (c is NSpriteRenderer sr) return sr;
            foreach (var ch in t.Children) { var s = FirstSprite(ch); if (s != null) return s; }
            return null;
        }
        public override void Removed() { }

        /// <summary>Bind the controller: default states at time 0, default parameter values, captured defaults.</summary>
        public void Rebind(bool keepState)
        {
            if (TraceName != null && GameObject != null && GameObject.Name.Contains(TraceName)) Log.Line($"TRACE animator {GameObject.Name} Rebind(keep={keepState}) frame {Clock.FrameCount} {Environment.StackTrace}");
            if (targets.Count > 0)
            {
                var fresh = spareTargets ?? new Dictionary<(uint, uint, int, int, Type), Target>();
                spareTargets = lastTargets;
                lastTargets = targets;
                targets = fresh;
            }
            targets.Clear();
            clipTargets.Clear();
            controlled.Clear();
            Data = ControllerData.Of(Controller);
            Initialized = Data != null;
            if (Data == null) { Layers = new LayerState[0]; return; }
            // The parameters before the entries: an entry transition's conditions read them (a new
            // animator's empty arrays threw there, and its object's activation stopped: the plane's
            // Peashooter bullets).
            if (!keepState || Floats.Length != Data.Params.Length)
            {
                int n = Data.Params.Length;
                Floats = new float[n]; Ints = new int[n]; Bools = new bool[n];
                for (int i = 0; i < n; i++) { var p = Data.Params[i]; Floats[i] = p.DefaultFloat; Ints[i] = p.DefaultInt; Bools[i] = p.DefaultBool; }
            }
            var old = Layers;
            Layers = new LayerState[Data.Layers.Length];
            for (int i = 0; i < Layers.Length; i++)
            {
                var l = Layers[i] = new LayerState { Weight = Data.Layers[i].DefaultWeight };
                if (keepState && old != null && i < old.Length) { l.Current = old[i].Current; l.Weight = old[i].Weight; }
                else { l.Current = new StatePlay { State = Entry(Data.Machines[Data.Layers[i].Machine]) }; l.EntryPending = true; }
            }
            Mirror();
            // Every property any clip of the controller animates is under the animator's control.
            bool walk = pathWalkOwner == null && GameObject != null;
            if (walk) { pathWalkOwner = this; pathSeen.Clear(); pathStack.Clear(); pathStack.Add((GameObject.Transform, 0, 0xFFFFFFFFu, true)); }
            try
            {
                foreach (var c in Data.Clips)
                    if (c != null) foreach (var b in c.Bindings) Bind(b);
            }
            finally
            {
                if (walk) { pathWalkOwner = null; pathSeen.Clear(); pathStack.Clear(); }
            }
        }

        int Entry(ControllerData.Machine m)
        {
            foreach (var sel in m.Selectors)
                if (sel.IsEntry)
                {
                    int d = Resolve(m, sel);
                    if (d >= 0) return d;
                }
            return m.DefaultState;
        }

        int Resolve(ControllerData.Machine m, ControllerData.Selector sel)
        {
            for (int guard = 0; guard < 16; guard++)
            {
                ControllerData.Transition pick = null;
                foreach (var tr in sel.Transitions) if (ConditionsHold(tr.Conditions, null, 0, false)) { pick = tr; break; }
                if (pick == null) return -1;
                if (pick.Destination < 30000) return pick.Destination;
                int si = pick.Destination - 30000;
                if (si < 0 || si >= m.Selectors.Length) return -1;
                // An exit selector leads back to the machine's entry.
                sel = m.Selectors[si];
                if (!sel.IsEntry && sel.Transitions.Length == 0) return m.DefaultState;
            }
            return -1;
        }

        public int ParamIndex(uint id)
        {
            if (Data == null) return -1;
            for (int i = 0; i < Data.Params.Length; i++) if (Data.Params[i].Id == id) return i;
            return -1;
        }

        bool ConditionsHold(ControllerData.Condition[] conds, List<int> triggers, float normalizedTime, bool exitReached)
        {
            foreach (var c in conds)
            {
                int i = ParamIndex(c.Param);
                if (c.Mode == 5) { if (!exitReached) return false; continue; }   // legacy exit-time condition
                if (i < 0) return false;
                var type = Data.Params[i].Type;
                float f = type == AnimatorControllerParameterType.Float ? Floats[i] : type == AnimatorControllerParameterType.Int ? Ints[i] : (Bools[i] ? 1 : 0);
                bool ok;
                switch (c.Mode)
                {
                    case 1: ok = Bools[i]; if (ok && type == AnimatorControllerParameterType.Trigger) triggers?.Add(i); break;
                    case 2: ok = !Bools[i]; break;
                    case 3: ok = f > c.Threshold; break;
                    case 4: ok = f < c.Threshold; break;
                    case 6: ok = Ints[i] == (int)c.Threshold; break;
                    case 7: ok = Ints[i] != (int)c.Threshold; break;
                    default: ok = false; break;
                }
                if (!ok) return false;
            }
            return true;
        }

        public ControllerData.State StateAt(int layer, int index)
        {
            var m = Data.Machines[Data.Layers[layer].Machine];
            return index >= 0 && index < m.States.Length ? m.States[index] : null;
        }

        /// <summary>The clip a state plays now on a layer (its motion set's): the clip, or for a 1D blend tree the child weighing most.</summary>
        public int ClipIndex(int layer, ControllerData.State s)
        {
            var mo = s?.MotionOf(layer >= 0 && layer < Data.Layers.Length ? Data.Layers[layer].MotionSet : 0);
            if (mo == null) return -1;
            var th = mo.BlendThresholds;
            if (th == null) return mo.Clip;
            int pi = ParamIndex(mo.BlendParam);
            float v = pi >= 0 ? Floats[pi] : 0f;
            if (v <= th[0]) return mo.BlendClips[0];
            for (int k = 0; k + 1 < th.Length; k++)
                if (v < th[k + 1])
                {
                    // between two thresholds: the nearer one carries half the weight or more
                    float w = th[k + 1] > th[k] ? (th[k + 1] - v) / (th[k + 1] - th[k]) : 1f;
                    return w >= 0.5f ? mo.BlendClips[k] : mo.BlendClips[k + 1];
                }
            return mo.BlendClips[th.Length - 1];
        }

        int[] aheadStates;

        /// <summary>
        /// When a layer's state changes, the clips of the states it can go to next are read ahead (the host
        /// reads their sprite pages if memory allows). Only clips already playing were read ahead: in the
        /// twenty-fifth run most of the fights' texture loads came on demand (the Frogs 162 of 194), an
        /// attack's first frame waiting for its pages.
        /// </summary>
        /// <summary>The clips its layers play now read ahead (a level's first frames: ConsoleHost's level hold).</summary>
        internal void ReadAheadCurrent()
        {
            if (RenderList.ReadAhead == null || Data == null || Layers.Length == 0) return;
            for (int li = 0; li < Layers.Length && li < Data.Layers.Length; li++)
            {
                int src = Data.Layers[li].Source >= 0 ? Data.Layers[li].Source : li;
                var cur = Layers[src].Current;
                if (cur != null) RenderList.AheadClipOf(ClipAt(li, StateAt(src, cur.State)));
            }
        }

        internal void ReadAheadNext()
        {
            if (RenderList.ReadAhead == null || Data == null || Layers.Length == 0) return;
            if (aheadStates == null || aheadStates.Length != Layers.Length) { aheadStates = new int[Layers.Length]; for (int i = 0; i < aheadStates.Length; i++) aheadStates[i] = -1; }
            int near = -1;   // within the read-ahead's reach (RenderList.InReach): asked once, when a state changed
            for (int li = 0; li < Layers.Length && li < Data.Layers.Length; li++)
            {
                int src = Data.Layers[li].Source >= 0 ? Data.Layers[li].Source : li;
                var cur = Layers[src].Current;
                if (cur == null || cur.State == aheadStates[li]) continue;
                // out of reach: not yet (its state stays unread, so its next clips are read as it comes near)
                if (near < 0) near = GameObject != null && RenderList.InReach(GameObject.Transform.Position) ? 1 : 0;
                if (near == 0) return;
                aheadStates[li] = cur.State;
                var s = StateAt(src, cur.State);
                if (s == null) continue;
                var m = Data.Machines[Data.Layers[src].Machine];
                // The states it can go to next, and the machine's from any state (form changes, hits, deaths), then
                // the ones after those, nearest first: two steps of lead. With one, a boss's attack reached the state
                // after its windup with the pages still being read (Hilda Berg: 70 frames waited on pages asked for
                // and not yet read, the Frogs 42; the thirty-eighth run).
                aheadNext.Clear();
                Destinations(m, s.Transitions);
                Destinations(m, m.AnyState);
                for (int k = 0, first = aheadNext.Count; k < first && aheadNext.Count < MaxAheadStates; k++)
                    if (StateAt(src, aheadNext[k]) is ControllerData.State ns) Destinations(m, ns.Transitions);
                for (int k = 0; k < aheadNext.Count && k < MaxAheadStates; k++) RenderList.AheadClipOf(ClipAt(li, StateAt(src, aheadNext[k])));
            }
        }

        const int MaxAheadStates = 16;
        static readonly List<int> aheadNext = new List<int>();

        // The states transitions lead to (through selectors), each once, onto aheadNext.
        static void Destinations(ControllerData.Machine m, ControllerData.Transition[] transitions)
        {
            foreach (var tr in transitions)
            {
                if (tr.Destination < 30000) { if (!aheadNext.Contains(tr.Destination)) aheadNext.Add(tr.Destination); continue; }
                int si = tr.Destination - 30000;
                if (si < 0 || si >= m.Selectors.Length) continue;
                foreach (var st in m.Selectors[si].Transitions)
                    if (st.Destination < 30000 && !aheadNext.Contains(st.Destination)) aheadNext.Add(st.Destination);
            }
        }

        ClipData ClipAt(int layer, ControllerData.State s)
        {
            int ci = ClipIndex(layer, s);
            return ci >= 0 && ci < Data.Clips.Length ? Data.Clips[ci] : null;
        }

        /// <summary>
        /// A state's length on a layer: its clip's; a synced layer keeps its source layer's timing; synced
        /// layers that affect timing (Ms. Chalice's) pull it toward their own clip's length by their weight.
        /// </summary>
        public float StateLength(int layer, int index)
        {
            var dl = Data.Layers[layer];
            if (dl.Source >= 0) { layer = dl.Source; dl = Data.Layers[layer]; }
            var s = StateAt(layer, index);
            var c = ClipAt(layer, s);
            float len = c == null ? 1f : Math.Max(c.Length, 1e-4f);
            if (dl.TimedBySync && s != null)
                for (int k = 0; k < Data.Layers.Length && k < Layers.Length; k++)
                {
                    var sk = Data.Layers[k];
                    if (sk.Source != layer || !sk.SyncedTiming || Layers[k].Weight <= 0f) continue;
                    var ck = ClipAt(k, s);
                    if (ck != null) len += (Math.Max(ck.Length, 1e-4f) - len) * Math.Min(1f, Layers[k].Weight);
                }
            return len;
        }

        /// <summary>
        /// The sprite layer 0's current state shows at a fraction (0..1) of its cycle, or null: the console's
        /// loading screen records the hourglass's frames ahead (ConsoleHost.RecordHourglass).
        /// </summary>
        public static Sprite SpriteAt(Animator animator, float fraction)
        {
            var a = Objects.Of(animator) as NAnimator;
            if (a == null || a.Data == null || a.Layers.Length == 0 || a.Layers[0].Current == null) return null;
            int st = a.Layers[0].Current.State;
            var s = a.StateAt(0, st);
            var clip = s == null ? null : a.ClipAt(0, s);
            if (clip == null) return null;
            float t = fraction * a.StateLength(0, st) * a.ClipScale(0, st, clip);
            if (clip.Length > 0f) t = Math.Max(0f, Math.Min(clip.Length, t));
            foreach (var b in clip.Bindings)
                if (b.IsPPtr)
                {
                    int idx = (int)Math.Floor(clip.Sample(b.FirstCurve, t) + 0.0001f);
                    return idx >= 0 && idx < clip.PPtrs.Length ? clip.PPtrs[idx] as Sprite : null;
                }
            return null;
        }

        /// <summary>Clip seconds per state second on a layer: 1, but for a synced layer (or a state whose length its synced layers change) the clip is stretched over the state.</summary>
        float ClipScale(int layer, int state, ClipData clip)
        {
            var dl = Data.Layers[layer];
            if (dl.Source < 0 && !dl.TimedBySync) return 1f;
            float eff = StateLength(layer, state), len = Math.Max(clip.Length, 1e-4f);
            return Math.Abs(eff - len) <= 1e-6f * len ? 1f : len / eff;
        }

        /// <summary>Synced layers show their source layer's states: the same plays, transitions and times.</summary>
        void Mirror()
        {
            if (Data == null) return;
            for (int i = 0; i < Layers.Length && i < Data.Layers.Length; i++)
            {
                int src = Data.Layers[i].Source;
                if (src < 0 || src >= Layers.Length) continue;
                var l = Layers[i]; var s = Layers[src];
                l.Current = s.Current; l.Next = s.Next; l.Transition = s.Transition;
                l.TransitionTime = s.TransitionTime; l.TransitionLength = s.TransitionLength;
                l.PendingPlay = null; l.PendingCross = null; l.EntryPending = false;
                l.Retired.Clear();
            }
        }

        float StateSpeed(int layer, int index)
        {
            var s = StateAt(layer, index);
            if (s == null) return 1f;
            float sp = s.Speed;
            if (s.SpeedParam != 0) { int pi = ParamIndex(s.SpeedParam); if (pi >= 0) sp *= Floats[pi]; }
            return sp;
        }

        public float Normalized(int layer, StatePlay p) => p.Time / StateLength(layer, p.State);

        public int FindState(int layer, uint hash)
        {
            if (Data == null || layer < 0 || layer >= Data.Layers.Length) return -1;
            var m = Data.Machines[Data.Layers[layer].Machine];
            for (int i = 0; i < m.States.Length; i++) if (m.States[i].FullPathId == hash) return i;
            for (int i = 0; i < m.States.Length; i++) if (m.States[i].PathId == hash) return i;
            for (int i = 0; i < m.States.Length; i++) if (m.States[i].NameId == hash) return i;
            return -1;
        }

        // ---------------------------------------------------------------- update

        public static string TraceName = Environment.GetEnvironmentVariable("U360_TRACE_ANIM");
        // U360_TRACE_ANIM_FRAMES=a-b: every update of the traced animator's layers in those frames.
        static readonly (int from, int to) traceFrames = ParseRange(Environment.GetEnvironmentVariable("U360_TRACE_ANIM_FRAMES"));
        static (int, int) ParseRange(string v)
        {
            var p = (v ?? "").Split('-');
            return p.Length == 2 && int.TryParse(p[0], out int a) && int.TryParse(p[1], out int b) ? (a, b) : (-1, -1);
        }
        /// <summary>A trace window a host opens at run time (the console's EX check): WindowName's animator until frame WindowUntil.</summary>
        public static string WindowName;
        public static int WindowUntil = -1;
        /// <summary>State name hashes whose Play on WindowName's animator opens the window (WindowFrames frames, WindowsLeft times).</summary>
        public static HashSet<int> WindowOnPlay;
        public static int WindowFrames = 30, WindowsLeft;
        internal bool TraceNow => GameObject != null && (
            (TraceName != null && GameObject.Name.Contains(TraceName) && Clock.FrameCount >= traceFrames.from && Clock.FrameCount <= traceFrames.to)
            || (WindowName != null && Clock.FrameCount <= WindowUntil && GameObject.Name == WindowName));

        int updateDepth;

        /// <summary>U360_TRACE_ANIM=2: what an animator plays now (its object, layer 0's state's clip and its curves' kinds).</summary>
        internal string CensusKey()
        {
            if (!Initialized || Layers.Length == 0 || Layers[0].Current == null) return GameObject?.Name + " | -";
            var st = StateAt(0, Layers[0].Current.State);
            var clip = st != null ? ClipAt(0, st) : null;
            return $"{GameObject?.Name} | {clip?.Name ?? "-"} | {(clip == null ? "-" : clip.Kinds)} | layers {Layers.Length} next {(Layers[0].Next != null)} | cull {CullingMode} skip {SkipWrite} skinned {OnlySkinned()} seen {SeenLastFrame()} targets {controlled.Count}";
        }

        public void Update(float dt)
        {
            if (!Initialized) { Rebind(false); if (!Initialized) return; }
            // Animator.Update from an animation event re-enters here (Moonshine Mob's anteater updates its
            // hands at once after a Play): allowed, but not without end.
            if (updateDepth >= 4) return;
            updateDepth++;
            try { UpdateNow(dt); }
            finally { updateDepth--; }
        }

        readonly List<int> consumedTriggers = new List<int>();
        static readonly List<int> triggerScratch = new List<int>();

        void UpdateNow(float dt)
        {
            int mark = consumedTriggers.Count;
            for (int li = 0; li < Layers.Length; li++)
                if (li >= Data.Layers.Length || Data.Layers[li].Source < 0) UpdateLayer(li, dt * Speed);
            Mirror();
            for (int i = mark; i < consumedTriggers.Count; i++) Bools[consumedTriggers[i]] = false;
            consumedTriggers.RemoveRange(mark, consumedTriggers.Count - mark);
            if (TraceNow)
            {
                // One line a frame: each weighted layer's state (name hash), its clip, time / length, and a transition's target.
                var sb = new System.Text.StringBuilder($"TRACE anim frame {Clock.FrameCount} {GameObject.Name} dt {dt:0.0000}:");
                for (int li = 0; li < Layers.Length; li++)
                {
                    var l = Layers[li];
                    if (li > 0 && l.Weight <= 0f) continue;
                    var cs = StateAt(li, l.Current.State);
                    var ns = l.Next != null ? StateAt(li, l.Next.State) : null;
                    sb.Append($" L{li} w{l.Weight:0.##} {cs?.NameId:X8} {ClipAt(li, cs)?.Name ?? "-"} {l.Current.Time:0.000}/{StateLength(li, l.Current.State):0.000}");
                    if (ns != null) sb.Append($" ->{ns.NameId:X8} {l.TransitionTime:0.000}/{l.TransitionLength:0.000}");
                }
                sb.Append($" | cull {CullingMode} skip {SkipWrite} steady-skip {SkipIfSteady} seen {SeenLastFrame()}");
                // the current clip's first bindings: what each is bound to (or why not) and its last value
                var tc = Layers.Length > 0 ? ClipAt(0, StateAt(0, Layers[0].Current.State)) : null;
                if (tc != null)
                {
                    var tt = TargetsOf(tc);
                    for (int bi = 0; bi < tt.Length && bi < 4; bi++)
                    {
                        var tb = tt[bi];
                        sb.Append($" | b{bi} path {tc.Bindings[bi].Path:X8} type {tc.Bindings[bi].TypeId} attr {tc.Bindings[bi].Attribute}: ");
                        sb.Append(tb.Unbound != null ? "unbound " + tb.Unbound
                            : $"{tb.Transform?.GameObject?.Name ?? "-"} v {tb.Value[0]:0.###},{tb.Value[1]:0.###},{tb.Value[2]:0.###},{tb.Value[3]:0.###} wv {tb.Transform?.WorldVersion}");
                    }
                }
                Log.Line(sb.ToString());
            }
            if (SkipWrite && SkipIfSteady && !Steady()) SkipWrite = false;   // its pose moves: written, seen or not
            if (!SkipWrite) Apply();   // culled (CullUpdateTransforms, off screen): its states move on, nothing written
            for (int li = 0; li < Layers.Length; li++) FireEvents(li);
        }

        void Enter(LayerState l, StatePlay p, int state, float time)
        {
            p.State = state; p.Time = time; p.Prev = time; p.Start = time; p.Fresh = true;
        }

        void UpdateLayer(int li, float dt)
        {
            var l = Layers[li];
            if (l.EntryPending)
            {
                // Unity takes the entry's transitions at the animator's first update, so parameters
                // set since it was enabled (Awake, OnEnable, Start: a bullet's variant) choose the state.
                l.EntryPending = false;
                if (l.PendingPlay == null && l.PendingCross == null && l.Next == null && l.Current.Time == 0f)
                {
                    int e = Entry(Data.Machines[Data.Layers[li].Machine]);
                    if (e != l.Current.State) l.Current.State = e;
                }
            }
            l.Current.Prev = l.Current.Time;
            if (l.Next != null) l.Next.Prev = l.Next.Time;
            if (l.PendingPlay is (int ps, float pn))
            {
                l.PendingPlay = null;
                l.Next = null; l.Transition = null;
                bool same = ps == l.Current.State;
                if (float.IsNegativeInfinity(pn))
                {
                    // Unity: Play of the state already playing, without a time, leaves it running. Returning here
                    // held it at its first frame for as long as a script played it each frame: Dr. Kahl's bomb bots,
                    // replayed by every touch, never got past their blast's first frame, whose collider kept them
                    // touching (four death sounds a frame, the console's audio 60 ms a frame and its loud distortion).
                    if (!same) { Enter(l, l.Current, ps, 0f); return; }
                }
                else
                {
                    Enter(l, l.Current, ps, pn * StateLength(li, ps));
                    return;   // the requested state is evaluated at its start this frame
                }
            }
            if (l.PendingCross is (int cs, float cd, float co, bool cf))
            {
                l.PendingCross = null;
                l.Next = new StatePlay();
                Enter(l, l.Next, cs, float.IsNegativeInfinity(co) ? 0f : (cf ? co : co * StateLength(li, cs)));
                l.Transition = new ControllerData.Transition { Duration = cd, FixedDuration = cf };
                l.TransitionTime = 0f;
                l.TransitionLength = cf ? cd : cd * StateLength(li, l.Current.State);
                if (l.TransitionLength <= 0f) { l.Current = l.Next; l.Next = null; l.Transition = null; }
                return;
            }
            l.Current.Fresh = false;
            if (l.Next != null) l.Next.Fresh = false;
            l.Current.Time += dt * StateSpeed(li, l.Current.State);
            if (l.Next != null)
            {
                l.Next.Time += dt * StateSpeed(li, l.Next.State);
                l.TransitionTime += Math.Abs(dt);
                if (l.TransitionTime >= l.TransitionLength) { l.Retired.Add(l.Current); l.Current = l.Next; l.Next = null; l.Transition = null; }
                return;   // no interruptions (Cuphead's transitions use none)
            }
            var m = Data.Machines[Data.Layers[li].Machine];
            var cur = StateAt(li, l.Current.State);
            if (cur == null) return;
            float n0 = l.Current.Prev / StateLength(li, l.Current.State), n1 = Normalized(li, l.Current);
            if (StateSpeed(li, l.Current.State) < 0f)
            {
                // Played backwards (a negative speed): its exit time is how far it has played, from where it began. Grim
                // Matchstick's tongue folds back in Intro_Reverse (speed -1, entered at 0, exit at 1): its time went
                // below 0 and never reached the exit, the coroutine that starts his third phase waited on its end, and
                // the three-headed dragon came only with his knockout (the forty-fifth run).
                float len = StateLength(li, l.Current.State);
                n0 = (l.Current.Start - l.Current.Prev) / len;
                n1 = (l.Current.Start - l.Current.Time) / len;
            }
            ControllerData.Transition fire = null;
            // One list for every layer of every animator (nothing here calls game code): a new one per layer
            // per update was an allocation for each animator every frame.
            var triggers = triggerScratch;
            foreach (var tr in m.AnyState)
            {
                triggers.Clear();
                if (tr.Destination == l.Current.State && !tr.CanToSelf) continue;
                if (Passes(tr, n0, n1, cur.Loop, triggers)) { fire = tr; break; }
            }
            if (fire == null)
                foreach (var tr in cur.Transitions)
                {
                    triggers.Clear();
                    if (Passes(tr, n0, n1, cur.Loop, triggers)) { fire = tr; break; }
                }
            if (fire == null) return;
            // A trigger is consumed by the transition it fires, once every layer has had this update: the
            // other layers listening for it take it too (Beppi's helium clown: "Continue" moves layers 1 and 3).
            consumedTriggers.AddRange(triggers);
            int dest = fire.Destination;
            if (dest >= 30000)
            {
                int si = dest - 30000;
                dest = si >= 0 && si < m.Selectors.Length ? Resolve(m, m.Selectors[si]) : -1;
                if (dest < 0) dest = Entry(m);
            }
            float over = 0f, exitAt = float.NaN;
            if (fire.HasExitTime)
            {
                // Time past the exit point carries into the destination.
                float exitN = fire.ExitTime <= 1f ? (float)Math.Floor(n1 - fire.ExitTime) + fire.ExitTime : fire.ExitTime;
                over = Math.Max(0f, (n1 - exitN) * StateLength(li, l.Current.State));
                exitAt = exitN * StateLength(li, l.Current.State);
            }
            float length = fire.FixedDuration ? fire.Duration : fire.Duration * StateLength(li, l.Current.State);
            float start = fire.Offset * StateLength(li, dest);
            if (length <= 0f)
            {
                // A state left at its exit point fires its events up to there, not the next loop's: the
                // onion's cry break (looping, StopCrying at 0) left at its end stopped the tears it had
                // just started, so his long crying spell rained none.
                if (!float.IsNaN(exitAt) && exitAt > l.Current.Prev && exitAt < l.Current.Time) l.Current.Time = exitAt;
                l.Retired.Add(l.Current);
                l.Current = new StatePlay();
                Enter(l, l.Current, dest, start + over * StateSpeed(li, dest));
                l.Current.Prev = start;
            }
            else
            {
                l.Next = new StatePlay();
                Enter(l, l.Next, dest, start + over * StateSpeed(li, dest));
                l.Next.Prev = start;
                l.Transition = fire;
                l.TransitionTime = over;
                l.TransitionLength = length;
            }
        }

        bool Passes(ControllerData.Transition tr, float n0, float n1, bool loop, List<int> triggers)
        {
            bool exitReached = false;
            if (tr.HasExitTime)
            {
                float e = tr.ExitTime;
                if (e <= 1f)
                {
                    // Checked every loop at the exit fraction.
                    double k = Math.Ceiling(n0 - e);
                    if (k < 0) k = 0;
                    exitReached = n0 < k + e && k + e <= n1;
                    // A state that doesn't loop stays past its exit point once there. Exit time 0
                    // is first reached at the clip's end (its next loop), not on entry: the
                    // Ooze's Jump_Squish_End -> Up / Punch_Start (exit 0) left at once, before the
                    // punch's trigger, and the slime hung in Up; the game's many exit-0 hand-offs
                    // (intros, turns, squishes) played as one frame.
                    if (!loop && n1 >= (e > 0f ? e : 1f)) exitReached = true;
                }
                else exitReached = n0 < e && e <= n1 || (!loop && n1 >= e);
                if (!exitReached) return false;
            }
            else if (tr.Conditions.Length == 0) return false;   // no exit time and no conditions never fires
            bool held = ConditionsHold(tr.Conditions, triggers, n1, exitReached);
            if (TraceName != null && GameObject != null && GameObject.Name.Contains(TraceName) && Clock.FrameCount % 60 == 0 && tr.Conditions.Length > 0)
                Log.Line($"TRACE animator {GameObject.Name} transition ->{tr.Destination} conds={tr.Conditions.Length} c0=({tr.Conditions[0].Mode},{tr.Conditions[0].Param}) param={ParamIndex(tr.Conditions[0].Param)} bool={(ParamIndex(tr.Conditions[0].Param) >= 0 ? Bools[ParamIndex(tr.Conditions[0].Param)] : false)} held={held}");
            return held;
        }

        // ---------------------------------------------------------------- pose

        sealed class Target
        {
            public ClipData.Binding B;
            public NTransform Transform;
            public NComponent Component;    // SpriteRenderer, Behaviour, ...
            public FieldInfo Field;
            public float[] Default = new float[4];
            public UObject DefaultObj;
            public float[] Value = new float[4];
            public UObject Obj;
            public ClipData Clip;   // the clip the object came from (a sprite's: the render list reads its pages ahead)
            public bool Written;
            public string Unbound;
            // Generic property access (script fields, RectTransform, CanvasGroup, ...).
            public Action<float> Set;
            public Action<UObject> SetObj;
            public NBehaviour Notify;   // gets OnDidApplyAnimationProperties after a write
            /// <summary>A script field's value now (Same: an unchanged value is neither written nor told).</summary>
            public Func<float> Get;
            public Func<UObject> GetObj;
        }

        /// <summary>
        /// A script target that holds the animated value already. Unity writes and tells the script each frame; TextMesh
        /// Pro then makes its whole text mesh again (OnDidApplyAnimationProperties: the room's board, LED and alarm texts,
        /// 15 regenerations a frame, the biggest part of the canvas rebuilds' 12% of a slot frame, rp10). The same value
        /// makes the same mesh, so nothing is written or told.
        /// </summary>
        static bool Same(Target tg)
        {
            if (tg.Notify == null) return false;
            if (tg.SetObj != null) return tg.GetObj != null && ReferenceEquals(tg.GetObj(), tg.Obj);
            if (tg.Get == null) return false;
            float now = tg.Get(), v = tg.Value[0];
            if (tg.Field != null)
            {
                var ft = tg.Field.FieldType;
                return ft == typeof(float) ? now == v : ft == typeof(int) ? (int)now == (int)Math.Round(v) : (now > 0.5f) == (v > 0.5f);
            }
            return now == v;
        }

        static readonly string[] subNames = { "x", "y", "z", "w" }, colorNames = { "r", "g", "b", "a" };

        /// <summary>Script field bindings: plain values, object references, and struct members ("m_Color.a").</summary>
        bool BindScriptField(Target tg, NComponent comp)
        {
            var obj = comp.Managed;
            foreach (var f in Serialization.Fields(obj.GetType()))
            {
                var ft = f.FieldType;
                if (Icalls.Crc32(f.Name) == tg.B.Attribute)
                {
                    if (tg.B.IsPPtr && typeof(UObject).IsAssignableFrom(ft))
                    {
                        tg.DefaultObj = f.GetValue(obj) as UObject;
                        tg.SetObj = o => { if (o == null || ft.IsInstanceOfType(o)) f.SetValue(obj, o); };
                        tg.GetObj = () => f.GetValue(obj) as UObject;
                        return true;
                    }
                    if (ft == typeof(float) || ft == typeof(int) || ft == typeof(bool))
                    {
                        tg.Field = f;
                        tg.Default[0] = Convert.ToSingle(f.GetValue(obj));
                        tg.Get = () => Convert.ToSingle(f.GetValue(obj));
                        return true;
                    }
                }
                string[] parts = ft == typeof(Color) ? colorNames : ft == typeof(Vector2) ? new[] { "x", "y" } : ft == typeof(Vector3) ? new[] { "x", "y", "z" } : ft == typeof(Vector4) ? subNames : null;
                if (parts == null) continue;
                for (int k = 0; k < parts.Length; k++)
                {
                    if (Icalls.Crc32(f.Name + "." + parts[k]) != tg.B.Attribute) continue;
                    int idx = k;
                    tg.Default[0] = Component(f.GetValue(obj), idx);
                    tg.Set = v => f.SetValue(obj, WithComponent(f.GetValue(obj), idx, v));
                    tg.Get = () => Component(f.GetValue(obj), idx);
                    return true;
                }
            }
            return false;
        }

        static float Component(object o, int i) => o switch
        {
            Color c => c[i], Vector2 v2 => v2[i], Vector3 v3 => v3[i], Vector4 v4 => v4[i], _ => 0f,
        };

        static object WithComponent(object o, int i, float v)
        {
            switch (o)
            {
                case Color c: c[i] = v; return c;
                case Vector2 v2: v2[i] = v; return v2;
                case Vector3 v3: v3[i] = v; return v3;
                case Vector4 v4: v4[i] = v; return v4;
                default: return o;
            }
        }

        static readonly Dictionary<uint, (string field, int k)> rectProps = BuildRectProps();
        static Dictionary<uint, (string, int)> BuildRectProps()
        {
            var d = new Dictionary<uint, (string, int)>();
            foreach (var f in new[] { "m_AnchoredPosition", "m_SizeDelta", "m_AnchorMin", "m_AnchorMax", "m_Pivot" })
                for (int k = 0; k < 2; k++) d[Icalls.Crc32(f + "." + subNames[k])] = (f, k);
            foreach (var f in new[] { "m_LocalPosition", "m_LocalScale" })
                for (int k = 0; k < 3; k++) d[Icalls.Crc32(f + "." + subNames[k])] = (f, k);
            return d;
        }

        bool BindRect(Target tg, NRectTransform rt)
        {
            if (!rectProps.TryGetValue(tg.B.Attribute, out var p)) return false;
            int k = p.k;
            Vector2 Get2() => p.field == "m_AnchoredPosition" ? rt.AnchoredPosition : p.field == "m_SizeDelta" ? rt.SizeDelta : p.field == "m_AnchorMin" ? rt.AnchorMin : p.field == "m_AnchorMax" ? rt.AnchorMax : rt.Pivot;
            if (p.field == "m_LocalPosition" || p.field == "m_LocalScale")
            {
                tg.Default[0] = p.field == "m_LocalPosition" ? rt.LocalPosition[k] : rt.LocalScale[k];
                tg.Set = v =>
                {
                    if (p.field == "m_LocalPosition") { var lp = rt.LocalPosition; lp[k] = v; rt.LocalPosition = lp; }
                    else { var ls = rt.LocalScale; ls[k] = v; rt.LocalScale = ls; }
                    rt.Invalidate();
                };
                return true;
            }
            tg.Default[0] = Get2()[k];
            tg.Set = v =>
            {
                var cur = Get2(); cur[k] = v;
                switch (p.field)
                {
                    case "m_AnchoredPosition": rt.AnchoredPosition = cur; break;
                    case "m_SizeDelta": rt.Change(() => rt.SizeDelta = cur); break;
                    case "m_AnchorMin": rt.Change(() => rt.AnchorMin = cur); break;
                    case "m_AnchorMax": rt.Change(() => rt.AnchorMax = cur); break;
                    default: rt.Change(() => rt.Pivot = cur); break;
                }
            };
            return true;
        }

        static readonly uint IsActiveHash = Icalls.Crc32("m_IsActive");
        static readonly uint EnabledHash = Icalls.Crc32("m_Enabled");
        static readonly uint AlphaHash = Icalls.Crc32("m_Alpha");
        static readonly Dictionary<uint, string> spriteRendererProps = new Dictionary<uint, string>
        {
            [Icalls.Crc32("m_Color.r")] = "r", [Icalls.Crc32("m_Color.g")] = "g", [Icalls.Crc32("m_Color.b")] = "b", [Icalls.Crc32("m_Color.a")] = "a",
            [Icalls.Crc32("m_FlipX")] = "flipX", [Icalls.Crc32("m_FlipY")] = "flipY",
            [Icalls.Crc32("m_Size.x")] = "sizeX", [Icalls.Crc32("m_Size.y")] = "sizeY",
            [Icalls.Crc32("m_SortingOrder")] = "order",
        };
        static readonly HashSet<string> unboundLogged = new HashSet<string>();

        /// <summary>
        /// The first object below the animator, in the walk's order (each child, then the objects below it, then the
        /// next child), whose path from the animator hashes to path. Rebind walks once for all its bindings, going on
        /// from where the last lookup stopped; each binding walked from the top before, joining and hashing each path's
        /// string on the way (every reel symbol's activation at each spin: part of a 100-150 ms frame on the console, rp17).
        /// </summary>
        NTransform PathTarget(uint path)
        {
            var root = GameObject.Transform;
            if (path == 0) return root;
            if (!ReferenceEquals(pathWalkOwner, this)) return PathWalk(root, 0xFFFFFFFFu, true, path);
            if (pathSeen.TryGetValue(path, out var seen)) return seen;
            while (pathStack.Count > 0)
            {
                int top = pathStack.Count - 1;
                var (t, next, crc, empty) = pathStack[top];
                if (next >= t.Children.Count) { pathStack.RemoveAt(top); continue; }
                pathStack[top] = (t, next + 1, crc, empty);
                var c = t.Children[next];
                string name = c.GameObject.Name;
                // the path is the name alone under an empty path, else the parent's path, "/" and the name
                uint cc = empty ? Icalls.Crc32Update(0xFFFFFFFFu, name) : Icalls.Crc32Update(Icalls.Crc32Update(crc, '/'), name);
                bool ce = empty && name.Length == 0;
                pathSeen.TryAdd(~cc, c);
                pathStack.Add((c, 0, cc, ce));
                if (~cc == path) return c;
            }
            return null;
        }

        // The same walk for one lookup (a binding made after Rebind, when a clip first plays).
        static NTransform PathWalk(NTransform t, uint crc, bool empty, uint path)
        {
            for (int i = 0; i < t.Children.Count; i++)
            {
                var c = t.Children[i];
                string name = c.GameObject.Name;
                uint cc = empty ? Icalls.Crc32Update(0xFFFFFFFFu, name) : Icalls.Crc32Update(Icalls.Crc32Update(crc, '/'), name);
                if (~cc == path) return c;
                var f = PathWalk(c, cc, empty && name.Length == 0, path);
                if (f != null) return f;
            }
            return null;
        }

        // Rebind's walk below its animator (one Rebind at a time: the owner's lookups go on from where it stopped)
        static NAnimator pathWalkOwner;
        static readonly Dictionary<uint, NTransform> pathSeen = new Dictionary<uint, NTransform>();
        static readonly List<(NTransform t, int next, uint crc, bool empty)> pathStack = new List<(NTransform, int, uint, bool)>();

        // Each clip's bindings' targets in the clip's order, kept until Rebind (as targets is): Accumulate looked each
        // up by its five-part key every frame (3% of host_native's room frame, the hash of a Type included).
        readonly Dictionary<ClipData, Target[]> clipTargets = new Dictionary<ClipData, Target[]>(ReferenceEqualityComparer.Instance as IEqualityComparer<ClipData>);

        Target[] TargetsOf(ClipData clip)
        {
            if (clipTargets.TryGetValue(clip, out var a)) return a;
            a = new Target[clip.Bindings.Length];
            for (int i = 0; i < a.Length; i++) a[i] = Bind(clip.Bindings[i]);
            clipTargets[clip] = a;
            return a;
        }

        Target Bind(ClipData.Binding b)
        {
            var key = (b.Path, b.Attribute, b.TypeId, b.CustomType, b.Script);
            return targets.TryGetValue(key, out var tg) ? tg : BindNew(b, key);
        }

        // The first binding of a curve (kept apart: its lambdas allocate on every call of the method holding them).
        Target BindNew(ClipData.Binding b, (uint, uint, int, int, Type) key)
        {
            Target tg;
            if (spareTargets != null && spareTargets.Remove(key, out tg))
            {
                // made over as new
                tg.Transform = null; tg.Component = null; tg.Field = null; tg.DefaultObj = null; tg.Obj = null; tg.Clip = null;
                tg.Written = false; tg.Unbound = null; tg.Set = null; tg.SetObj = null; tg.Notify = null; tg.Get = null; tg.GetObj = null;
                Array.Clear(tg.Default); Array.Clear(tg.Value);
                tg.B = b;
            }
            else tg = new Target { B = b };
            targets[key] = tg;
            var tr = PathTarget(b.Path);
            if (tr == null) { tg.Unbound = "path " + b.Path; return tg; }
            tg.Transform = tr;
            var go = tr.GameObject;
            switch (b.TypeId)
            {
                case 4:
                    if (b.Attribute == 1) { var v = tr.LocalPosition; tg.Default[0] = v.x; tg.Default[1] = v.y; tg.Default[2] = v.z; }
                    else if (b.Attribute == 2) { var q = tr.LocalRotation; tg.Default[0] = q.x; tg.Default[1] = q.y; tg.Default[2] = q.z; tg.Default[3] = q.w; }
                    else if (b.Attribute == 3) { var v = tr.LocalScale; tg.Default[0] = v.x; tg.Default[1] = v.y; tg.Default[2] = v.z; }
                    else if (b.Attribute == 4) { var e = MathX.ToEulerRad(tr.LocalRotation) * Mathf.Rad2Deg; tg.Default[0] = e.x; tg.Default[1] = e.y; tg.Default[2] = e.z; }
                    else tg.Unbound = "transform attribute " + b.Attribute;
                    break;
                case 1:
                    if (b.Attribute == IsActiveHash) tg.Default[0] = go.ActiveSelf ? 1 : 0;
                    else tg.Unbound = "GameObject attribute " + b.Attribute;
                    break;
                case 212:
                    {
                        var sr = go.Components.Find(c => c is NSpriteRenderer) as NSpriteRenderer;
                        tg.Component = sr;
                        if (sr == null) { tg.Unbound = "no SpriteRenderer"; break; }
                        if (b.IsPPtr) tg.DefaultObj = sr.Sprite;
                        else if (b.Attribute == EnabledHash) tg.Default[0] = sr.Enabled ? 1 : 0;
                        else if (spriteRendererProps.TryGetValue(b.Attribute, out var prop))
                            tg.Default[0] = prop == "r" ? sr.Color.r : prop == "g" ? sr.Color.g : prop == "b" ? sr.Color.b : prop == "a" ? sr.Color.a : prop == "flipX" ? (sr.FlipX ? 1 : 0)
                                : prop == "sizeX" ? sr.Size.x : prop == "sizeY" ? sr.Size.y : prop == "order" ? sr.SortingOrder : (sr.FlipY ? 1 : 0);
                        else tg.Unbound = "SpriteRenderer attribute " + b.Attribute;
                        break;
                    }
                case 331:
                    {
                        // SpriteMask: its sprite (the DLC's animated masks: Glumstone's ruffles) and enabled.
                        var sm = go.Components.Find(c => c is NSpriteMask) as NSpriteMask;
                        tg.Component = sm;
                        if (sm == null) { tg.Unbound = "no SpriteMask"; break; }
                        if (b.IsPPtr) tg.DefaultObj = sm.Sprite;
                        else if (b.Attribute == EnabledHash) tg.Default[0] = sm.Enabled ? 1 : 0;
                        else tg.Unbound = "SpriteMask attribute " + b.Attribute;
                        break;
                    }
                case 114:
                    {
                        var comp = b.Script == null ? null : go.Components.Find(c => c is NBehaviour nb && b.Script.IsInstanceOfType(nb.Managed));
                        tg.Component = comp;
                        if (comp == null) { tg.Unbound = "no script " + b.Script; break; }
                        if (b.Attribute == EnabledHash) { tg.Default[0] = comp.Enabled ? 1 : 0; break; }
                        if (!BindScriptField(tg, comp)) { tg.Unbound = "script field " + b.Attribute + " on " + b.Script; break; }
                        tg.Notify = comp as NBehaviour;
                        break;
                    }
                case 224:
                    if (tr is NRectTransform rt && BindRect(tg, rt)) break;
                    tg.Unbound = "RectTransform attribute " + b.Attribute;
                    break;
                case 61:
                case 58:
                case 60:
                case 68:
                case 70:
                    {
                        var col = go.Components.Find(c => c is NCollider2D nc && Icalls.ClassId(nc.Managed.GetType()) == b.TypeId) as NCollider2D;
                        tg.Component = col;
                        if (col == null) { tg.Unbound = "no collider " + b.TypeId; break; }
                        if (b.Attribute == EnabledHash) { tg.Default[0] = col.Enabled ? 1 : 0; break; }
                        if (b.Attribute == Icalls.Crc32("m_IsTrigger")) { tg.Default[0] = col.IsTrigger ? 1 : 0; tg.Set = v => col.IsTrigger = v > 0.5f; break; }
                        if (b.Attribute == Icalls.Crc32("m_UsedByEffector")) { tg.Default[0] = col.UsedByEffector ? 1 : 0; tg.Set = v => { col.UsedByEffector = v > 0.5f; col.Version++; }; break; }
                        if (b.Attribute == Icalls.Crc32("m_Radius")) { tg.Default[0] = col.Radius; tg.Set = v => { col.Radius = v; col.Version++; }; break; }
                        bool bound = false;
                        foreach (var (fname, k) in new[] { ("m_Size", 0), ("m_Size", 1), ("m_Offset", 0), ("m_Offset", 1) })
                            if (b.Attribute == Icalls.Crc32(fname + "." + subNames[k]))
                            {
                                int kk = k; bool size = fname == "m_Size";
                                tg.Default[0] = size ? col.Size[k] : col.Offset[k];
                                tg.Set = v => { if (size) { var s2 = col.Size; s2[kk] = v; col.Size = s2; } else { var o2 = col.Offset; o2[kk] = v; col.Offset = o2; } col.Version++; };
                                bound = true;
                                break;
                            }
                        if (!bound) tg.Unbound = "collider attribute " + b.Attribute;
                        break;
                    }
                case 225:
                    {
                        var cg = go.Components.Find(c => c is NCanvasGroup) as NCanvasGroup;
                        tg.Component = cg;
                        if (cg == null) { tg.Unbound = "no CanvasGroup"; break; }
                        if (b.Attribute == AlphaHash) { tg.Default[0] = cg.Alpha; tg.Set = v => cg.Alpha = v; }
                        else if (b.Attribute == EnabledHash) tg.Default[0] = cg.Enabled ? 1 : 0;
                        else tg.Unbound = "CanvasGroup attribute " + b.Attribute;
                        break;
                    }
                default:
                    {
                        var comp = go.Components.Find(c => c.Managed != null && Icalls.ClassId(c.Managed.GetType()) == b.TypeId);
                        tg.Component = comp;
                        if (comp != null && b.Attribute == EnabledHash) tg.Default[0] = comp.Enabled ? 1 : 0;
                        else tg.Unbound = "class " + b.TypeId + " attribute " + b.Attribute;
                        break;
                    }
            }
            if (tg.Unbound != null)
            {
                string what = "animation binding unbound: " + tg.Unbound + " (" + (Objects.Of(Controller)?.Name ?? "") + ")";
                if (unboundLogged.Add(what)) AssetDb.Problem(what);
            }
            else controlled.Add(tg);
            return tg;
        }

        void Accumulate(int li, StatePlay p, float weight)
        {
            if (p == null || weight <= 0f) return;
            var st = StateAt(li, p.State);
            var clip = ClipAt(li, st);
            if (clip == null) return;   // nothing in this layer's motion set: the layers below show
            float len = clip.Length;
            float t = p.Time * ClipScale(li, p.State, clip);
            if (len > 0f)
            {
                if (clip.Loop || st.Loop) { t %= len; if (t < 0) t += len; }
                else if (t < 0f) t = Math.Max(0f, len + t);   // played backwards from its start: from the clip's end
                else t = Math.Min(len, t);
            }
            var tgs = TargetsOf(clip);
            for (int bi = 0; bi < tgs.Length; bi++)
            {
                var b = clip.Bindings[bi];
                var tg = tgs[bi];
                if (tg.Unbound != null) continue;
                if (b.IsPPtr)
                {
                    int idx = (int)Math.Floor(clip.Sample(b.FirstCurve, t) + 0.0001f);
                    if (!tg.Written || weight >= 0.5f) { tg.Obj = idx >= 0 && idx < clip.PPtrs.Length ? clip.PPtrs[idx] : null; tg.Clip = clip; }
                }
                else
                {
                    for (int k = 0; k < b.CurveCount; k++)
                    {
                        float v = clip.Sample(b.FirstCurve + k, t);
                        Animators.Sampled++;
                        tg.Value[k] = tg.Written ? tg.Value[k] + (v - tg.Value[k]) * weight : v;
                    }
                }
                tg.Written = true;
            }
        }

        void Apply()
        {
            // indexed loops over the targets: the translated List enumerators cost a call a step (0.8% of a jackpot frame
            // on host_native_lhs, rp18); nothing adds to this list during Apply (an enumerator would have thrown)
            for (int ci = 0; ci < controlled.Count; ci++) controlled[ci].Written = false;
            if (appliedClips.Length != Layers.Length) appliedClips = new ClipData[Layers.Length];
            for (int li = 0; li < Layers.Length; li++)
            {
                var l = Layers[li];
                var cst = l.Current != null ? StateAt(li, l.Current.State) : null;
                appliedClips[li] = cst != null ? ClipAt(li, cst) : null;
                if (li > 0 && l.Weight <= 0f) continue;
                float w = l.Next != null && l.TransitionLength > 0f ? Math.Min(1f, l.TransitionTime / l.TransitionLength) : 0f;
                Accumulate(li, l.Current, 1f);
                if (l.Next != null) Accumulate(li, l.Next, w);
            }
            // A state without a motion writes nothing, defaults neither: the game ends effects and deaths
            // in empty "Off" states (213 of its controllers' states) after clips whose last key clears
            // the sprite, and Hilda Berg's blimp enemies showed their idle sprite again for the frame
            // between the explosion's end and their Destroy.
            bool writeDefaults = true;
            if (Layers.Length > 0) { var s = StateAt(0, Layers[0].Current.State); if (s != null) writeDefaults = s.WriteDefaults && HasMotion(s); }
            // The scripts to tell, in a list kept from call to call (a new set per animated UGUI image,
            // every frame); a write that applies another animator nests and makes its own.
            var notify = applyDepth == 0 ? notifyScratch : new List<NBehaviour>();
            notify.Clear();
            for (int pass = 0; pass < 2; pass++)
                for (int ci = 0; ci < controlled.Count; ci++)
                {
                    var tg = controlled[ci];
                    if (Toggles(tg) != (pass == 1)) continue;
                    if (!tg.Written)
                    {
                        if (!writeDefaults) continue;
                        Array.Copy(tg.Default, tg.Value, 4);
                        tg.Obj = tg.DefaultObj;
                    }
                    if (Same(tg)) continue;
                    applyDepth++;
                    Animators.Written++;
                    try { Write(tg); } finally { applyDepth--; }
                    if (tg.Notify != null && !notify.Contains(tg.Notify)) notify.Add(tg.Notify);
                }
            // Unity tells scripts whose serialized fields the animation wrote (UGUI marks itself dirty).
            if (notify.Count == 0) return;
            applyDepth++;
            try
            {
                foreach (var nb in notify)
                {
                    var m = MessageSet.Find(nb.Managed.GetType(), "OnDidApplyAnimationProperties");
                    if (m != null && !nb.Destroyed) Behaviours.Send(nb, m);
                }
            }
            finally { applyDepth--; notify.Clear(); }
        }
        static readonly List<NBehaviour> notifyScratch = new List<NBehaviour>();
        static int applyDepth;

        static bool HasMotion(ControllerData.State s)
        {
            foreach (var m in s.Sets) if (m != null) return true;
            return false;
        }

        /// <summary>
        /// A write that turns an object or a behaviour on or off: written after the frame's values, so
        /// OnEnable and OnDisable see them. The map's event notification's out clips end with its camera
        /// properties back on the player and their behaviour disabled, whose OnDisable hands them to
        /// the map camera: written before them, the camera kept the shown values (it stopped following
        /// the player after Mac's coins, whose dialogue then never let the player go, and after the
        /// equip menu's tooltip: the eighteenth run).
        /// </summary>
        static bool Toggles(Target tg) => tg.B.TypeId == 1 || (tg.B.Attribute == EnabledHash && tg.Component is NBehaviour);

        void Write(Target tg)
        {
            var b = tg.B; var v = tg.Value;
            if (tg.SetObj != null) { tg.SetObj(tg.Obj); if (tg.Obj is Sprite sp) Atlases.Touch(sp); return; }
            if (tg.Set != null) { tg.Set(v[0]); return; }
            switch (b.TypeId)
            {
                case 4:
                    {
                        // the same value as the transform holds: nothing written, nothing invalidated (an idle state's
                        // constant pose invalidated every animated transform and all below it each frame: the world matrices,
                        // the culling and the canvases' screen vertices were all made again, rp09)
                        var tr = tg.Transform;
                        if (b.Attribute == 1)
                        {
                            var nv = new Vector3(v[0], v[1], v[2]);
                            if (nv.x == tr.LocalPosition.x && nv.y == tr.LocalPosition.y && nv.z == tr.LocalPosition.z) break;
                            tr.LocalPosition = nv;
                        }
                        else if (b.Attribute == 2 || b.Attribute == 4)
                        {
                            var q = b.Attribute == 2 ? MathX.Normalize(new Quaternion(v[0], v[1], v[2], v[3])) : MathX.FromEulerRad(new Vector3(v[0], v[1], v[2]) * Mathf.Deg2Rad);
                            var o = tr.LocalRotation;
                            if (q.x == o.x && q.y == o.y && q.z == o.z && q.w == o.w) break;
                            tr.LocalRotation = q;
                        }
                        else if (b.Attribute == 3)
                        {
                            var nv = new Vector3(v[0], v[1], v[2]);
                            if (nv.x == tr.LocalScale.x && nv.y == tr.LocalScale.y && nv.z == tr.LocalScale.z) break;
                            tr.LocalScale = nv;
                        }
                        tr.Invalidate();
                        break;
                    }
                case 1:
                    Lifecycle.SetActive(tg.Transform.GameObject, v[0] > 0.5f);
                    break;
                case 212:
                    {
                        var sr = (NSpriteRenderer)tg.Component;
                        if (b.IsPPtr) { if (tg.Obj is Sprite s || tg.Obj == null) { sr.Sprite = tg.Obj as Sprite; sr.Clip = tg.Clip; if (sr.Sprite != null) Atlases.Touch(sr.Sprite); } }
                        else if (b.Attribute == EnabledHash) sr.Enabled = v[0] > 0.5f;
                        else
                        {
                            var prop = spriteRendererProps[b.Attribute];
                            var c = sr.Color;
                            if (prop == "r") c.r = v[0]; else if (prop == "g") c.g = v[0]; else if (prop == "b") c.b = v[0]; else if (prop == "a") c.a = v[0];
                            else if (prop == "flipX") sr.FlipX = v[0] > 0.5f;
                            else if (prop == "sizeX") sr.Size = new Vector2(v[0], sr.Size.y);
                            else if (prop == "sizeY") sr.Size = new Vector2(sr.Size.x, v[0]);
                            else if (prop == "order") sr.SortingOrder = (int)Math.Round(v[0]);
                            else sr.FlipY = v[0] > 0.5f;
                            sr.Color = c;
                        }
                        break;
                    }
                case 331:
                    {
                        var sm = (NSpriteMask)tg.Component;
                        if (b.IsPPtr) { if (tg.Obj is Sprite s || tg.Obj == null) { sm.Sprite = tg.Obj as Sprite; if (sm.Sprite != null) Atlases.Touch(sm.Sprite); } }
                        else if (b.Attribute == EnabledHash) sm.Enabled = v[0] > 0.5f;
                        break;
                    }
                default:
                    if (tg.Field != null)
                    {
                        var ft = tg.Field.FieldType;
                        object val = ft == typeof(float) ? v[0] : ft == typeof(int) ? (object)(int)Math.Round(v[0]) : v[0] > 0.5f;
                        tg.Field.SetValue(tg.Component.Managed, val);
                    }
                    else if (tg.Component != null && b.Attribute == EnabledHash)
                    {
                        bool on = v[0] > 0.5f;
                        if (tg.Component.Enabled != on)
                        {
                            if (tg.Component is NBehaviour nb) Icalls.SetEnabled(nb, on);
                            else tg.Component.Enabled = on;
                        }
                    }
                    break;
            }
        }

        // A disabled animator keeps what it last wrote, as Unity's does: the parry's hit pause disables the
        // player's animator and swaps its current sprite for the pink one (LevelPlayerParryAnimator); the
        // bound defaults written back there showed Cuphead's standing pose (the nineteenth run).

        // ---------------------------------------------------------------- events

        void FireEvents(int li)
        {
            var lr = Layers[li];
            // A synced layer's clips fire while it has weight (its source fires the states it left).
            if (li < Data.Layers.Length && Data.Layers[li].Source >= 0 && lr.Weight <= 0f) return;
            if (lr.Retired.Count > 0)
            {
                // A state left this update fires its events up to the point it was left. Taken off the
                // list first: an event that updates the animator again must not fire them again.
                var retired = lr.Retired.ToArray();
                lr.Retired.Clear();
                foreach (var old in retired) { old.Fresh = false; FireEvents(li, old, 1f); }
            }
            var l = Layers[li];
            float w = l.Next != null && l.TransitionLength > 0f ? Math.Min(1f, l.TransitionTime / l.TransitionLength) : 0f;
            FireEvents(li, l.Current, 1f - w);
            if (l.Next != null) FireEvents(li, l.Next, w);
        }

        void FireEvents(int li, StatePlay p, float weight)
        {
            var st = StateAt(li, p.State);
            var clip = ClipAt(li, st);
            if (clip == null || clip.Events.Length == 0) return;
            float len = clip.Length;
            float scale = ClipScale(li, p.State, clip);
            float a = p.Prev * scale, b = p.Time * scale;
            if (b < a || (b == a && !p.Fresh)) return;
            bool loop = clip.Loop || st.Loop;
            if (!loop || len <= 0f)
            {
                foreach (var e in clip.Events)
                    if ((e.Time >= a && e.Time < b) || (p.Fresh && e.Time == a) || (!loop && b >= len && e.Time >= len && a < len)) Dispatch(e, li, p, clip, weight);
                return;
            }
            // Looping: walk the cycles covered by [a, b).
            double cycle = Math.Floor(a / len);
            float start = a;
            for (int guard = 0; guard < 64 && start <= b; guard++)
            {
                float cs = (float)(cycle * len);
                float lo = start - cs, hi = Math.Min(b - cs, len);
                foreach (var e in clip.Events)
                    if ((e.Time >= lo && e.Time < hi) || (p.Fresh && guard == 0 && e.Time == lo) || (hi >= len && e.Time >= len && lo < len)) Dispatch(e, li, p, clip, weight);
                if (b - cs <= len) break;
                cycle++;
                start = (float)(cycle * len);
            }
        }

        void Dispatch(ClipData.Event e, int li, StatePlay p, ClipData clip, float weight)
        {
            var go = GameObject;
            if (go == null || Destroyed || !Enabled || !go.ActiveInHierarchy) return;
            var ev = new AnimationEvent();
            ev.m_Time = e.Time; ev.m_FunctionName = e.Function; ev.m_StringParameter = e.Str; ev.m_FloatParameter = e.Float;
            ev.m_IntParameter = e.Int; ev.m_ObjectReferenceParameter = e.Obj; ev.m_MessageOptions = e.Options;
            ev.m_Source = (AnimationEventSource)2;   // Animator
            ev.m_AnimatorStateInfo = Icalls.StateInfo(this, li, p);
            ev.m_AnimatorClipInfo = new AnimatorClipInfo { m_ClipInstanceID = Objects.Of(clip.Clip)?.InstanceId ?? 0, m_Weight = weight };
            bool received = false;
            foreach (var c in go.Components.ToArray())
            {
                if (!(c is NBehaviour b) || b.Destroyed) continue;
                var t = b.Managed.GetType();
                MethodInfo m = null;
                object arg = null;
                foreach (var cand in new[] { 1, 0 })
                {
                    m = MessageSet.Find(t, e.Function, cand);
                    if (m == null) continue;
                    if (cand == 0) break;
                    var pt = m.GetParameters()[0].ParameterType;
                    if (pt == typeof(AnimationEvent)) arg = ev;
                    else if (pt == typeof(float)) arg = e.Float;
                    else if (pt == typeof(int)) arg = e.Int;
                    else if (pt == typeof(string)) arg = e.Str;
                    else if (typeof(UObject).IsAssignableFrom(pt)) arg = e.Obj;
                    else if (pt.IsEnum) arg = Enum.ToObject(pt, e.Int);
                    else { m = null; continue; }
                    break;
                }
                if (m == null) continue;
                received = true;
                var r = Behaviours.Send(b, m, m.GetParameters().Length == 1 ? arg : null);
                if (r is IEnumerator en) Coroutines.Start(b, en);
            }
            if (!received && e.Options == 0)
                Log.Line("UNITY Error: AnimationEvent '" + e.Function + "' on animation '" + clip.Name + "' has no receiver! Are you missing a component?");
        }
    }

    /// <summary>The animator pass of the player loop (after Update and coroutines, before LateUpdate).</summary>
    public static class Animators
    {
        static readonly List<NAnimator> all = new List<NAnimator>();
        static readonly HashSet<NAnimator> set = new HashSet<NAnimator>();

        public static void Register(NAnimator a) { if (set.Add(a)) all.Add(a); }

        /// <summary>AssetUnload: the animation caches keep what live animators use.</summary>
        public static void RetainLiveData()
        {
            var ctls = new HashSet<ControllerData>();
            var clips = new HashSet<ClipData>();
            foreach (var a in all)
            {
                if (a.Destroyed || a.Data == null) continue;
                ctls.Add(a.Data);
                foreach (var c in a.Data.Clips) if (c != null) clips.Add(c);
            }
            foreach (var d in ControllerData.WarmedKeep)
            {
                ctls.Add(d);
                foreach (var c in d.Clips) if (c != null) clips.Add(c);
            }
            ControllerData.Retain(ctls);
            ClipData.Retain(clips);
        }

        /// <summary>Animators culled (not updated or not written) since the hosts last read it.</summary>
        public static int CulledLast;
        /// <summary>Counted since the last reset (the console's CONSOLE line): animators updated, curves sampled, targets written.</summary>
        public static int Updated, Sampled, Written;

        static readonly bool traceCensus = Environment.GetEnvironmentVariable("U360_TRACE_ANIM") == "2";

        /// <summary>
        /// An AlwaysAnimate animator whose renderers are all skinned meshes, none drawn last frame, moves its states on but
        /// samples and writes nothing (as CullUpdateTransforms does); if a view draws one of them this frame, its pose is
        /// written right after the views are built (PoseNewlySeen), before the host poses the meshes from the bones. The
        /// slot's 216 reel symbols (20 on screen) sampled 12,900 curves and wrote 3,870 bones a frame: 7 ms of the console's
        /// slot frame (rp10). U360_ANIM_OFFSCREEN=0: every animator written, as before.
        /// </summary>
        public static bool OffScreenSkinned = Environment.GetEnvironmentVariable("U360_ANIM_OFFSCREEN") != "0";
        static readonly List<NAnimator> skippedPoses = new List<NAnimator>();

        /// <summary>After Scene3D.Build: the skipped animators a view drew after all, posed now.</summary>
        public static void PoseNewlySeen()
        {
            for (int i = 0; i < skippedPoses.Count; i++)
            {
                var a = skippedPoses[i];
                if (!a.Destroyed && a.GameObject != null && a.GameObject.ActiveInHierarchy && a.SeenThisFrame())
                {
                    a.PoseNow(); PosedLate++;
                    // skinned meshes are posed from their bones when drawn; other renderers' draws were made with the old
                    // world matrices: brought up to the pose now
                    if (!a.OnlySkinned() && a.CullRenderers != null) foreach (var r in a.CullRenderers) reposed.Add(r);
                }
            }
            skippedPoses.Clear();
            if (reposed.Count > 0) { Scene3D.RefreshWorlds(reposed); reposed.Clear(); }
        }
        static readonly HashSet<NRenderer> reposed = new HashSet<NRenderer>();
        public static int PosedLate;
        static Dictionary<string, int> census;

        public static void Step()
        {
            census = traceCensus && Clock.FrameCount % 600 == 300 ? new Dictionary<string, int>() : null;
            skippedPoses.Clear();
            try { StepAll(); }
            finally
            {
                if (census != null)
                {
                    var keys = new List<KeyValuePair<string, int>>(census);
                    keys.Sort((x, y) => y.Value.CompareTo(x.Value));
                    foreach (var kv in keys) Log.Line($"ANIMCENSUS f{Clock.FrameCount} x{kv.Value}: {kv.Key}");
                    census = null;
                }
            }
        }

        static void StepAll()
        {
            all.RemoveAll(a => { if (a.Destroyed) { set.Remove(a); return true; } return false; });
            int count = all.Count;
            var batch = System.Buffers.ArrayPool<NAnimator>.Shared.Rent(count);
            all.CopyTo(batch);
            for (int i = 0; i < count; i++)
            {
                var a = batch[i];
                if (a.Destroyed || !a.Enabled || a.GameObject == null || !a.GameObject.ActiveInHierarchy) continue;
                if (a.UpdateMode == AnimatorUpdateMode.Fixed) continue;
                float dt = a.UpdateMode == AnimatorUpdateMode.UnscaledTime ? Clock.UnscaledDeltaTime : Clock.DeltaTime;
                // Unity's culling mode: with none of its renderers drawn last frame, CullCompletely doesn't update it,
                // CullUpdateTransforms updates its states but writes nothing (an animator without renderers always runs)
                a.SkipWrite = false; a.SkipIfSteady = false;
                if (a.CullingMode != AnimatorCullingMode.AlwaysAnimate && Scene3D.EveryFrame && !a.SeenLastFrame())
                {
                    if (a.CullingMode == AnimatorCullingMode.CullCompletely) { CulledLast++; continue; }
                    a.SkipWrite = true;
                    CulledLast++;
                }
                else if (OffScreenSkinned && Scene3D.EveryFrame && ((Clock.FrameCount + a.Stagger) & 15) != 0 && !a.SeenLastFrame()
                    && (a.OnlySkinned() || a.TransformsOnly()))
                {
                    // nothing of it drawn last frame: its states move on, its pose is written only if a view draws it this
                    // frame (PoseNewlySeen), or if it moves anywhere new (not Steady: a clip playing once, a transition),
                    // or on one frame in 16 (a loop that would bring it into view). The room's charms' idle animations
                    // (AlwaysAnimate) were most of the animators updated in slot play, none of them on screen (rp14).
                    a.SkipWrite = true; a.SkipIfSteady = true;
                }
                a.Update(dt);
                if (a.SkipIfSteady) { if (a.SkipWrite) { skippedPoses.Add(a); CulledLast++; } a.SkipIfSteady = false; }
                Updated++;
                if (census != null) { string k = a.CensusKey(); census[k] = census.TryGetValue(k, out int cn) ? cn + 1 : 1; }
                if (!a.Destroyed) a.ReadAheadNext();
            }
            System.Buffers.ArrayPool<NAnimator>.Shared.Return(batch, true);
        }

        public static void FixedStep()
        {
            int count = all.Count;
            var batch = System.Buffers.ArrayPool<NAnimator>.Shared.Rent(count);
            all.CopyTo(batch);
            for (int i = 0; i < count; i++)
            {
                var a = batch[i];
                if (!a.Destroyed && a.Enabled && a.GameObject != null && a.GameObject.ActiveInHierarchy && a.UpdateMode == AnimatorUpdateMode.Fixed)
                {
                    a.Update(Clock.FixedDeltaTime);
                    if (!a.Destroyed) a.ReadAheadNext();
                }
            }
            System.Buffers.ArrayPool<NAnimator>.Shared.Return(batch, true);
        }
    }

    public static partial class Icalls
    {
        /// <summary>AnimatorClipInfo.clip: the clip of an instance id (the charm trigger animation copies a charm's animator
        /// state by its clip's name: without it, a null clip stopped the animation, rp08).</summary>
        public static IntPtr UnityEngine_AnimatorClipInfo__InstanceIDToAnimationClipPPtr_Injected(ref EntityId instanceID)
            => Objects.Ret(Objects.ByInstanceId((int)instanceID)?.Managed as AnimationClip);

        static readonly Dictionary<Type, int> classIds = new Dictionary<Type, int>
        {
            [typeof(GameObject)] = 1, [typeof(Transform)] = 4, [typeof(Camera)] = 20, [typeof(Animator)] = 95, [typeof(AudioSource)] = 82,
            [typeof(SpriteRenderer)] = 212, [typeof(MonoBehaviour)] = 114, [typeof(BoxCollider2D)] = 61, [typeof(CircleCollider2D)] = 58,
            [typeof(PolygonCollider2D)] = 60, [typeof(Rigidbody2D)] = 50, [typeof(MeshRenderer)] = 23, [typeof(ParticleSystem)] = 198,
            [typeof(EdgeCollider2D)] = 68, [typeof(CapsuleCollider2D)] = 70, [typeof(RectTransform)] = 224, [typeof(CanvasGroup)] = 225,
            [typeof(SpriteMask)] = 331, [typeof(MeshFilter)] = 33,
        };

        public static int ClassId(Type t)
        {
            for (var c = t; c != null; c = c.BaseType) if (classIds.TryGetValue(c, out int id)) return id;
            return 0;
        }

        static NAnimator Anim(Animator a) => Objects.Of(a) as NAnimator;

        static NAnimator Ready(Animator a)
        {
            var n = Anim(a);
            if (n != null && !n.Initialized) n.Rebind(false);
            return n;
        }


        public static AnimatorStateInfo StateInfo(NAnimator a, int layer, NAnimator.StatePlay p)
        {
            var info = new AnimatorStateInfo();
            var s = p == null ? null : a.StateAt(layer, p.State);
            if (s == null) return info;
            info.m_Name = (int)s.NameId; info.m_Path = (int)s.PathId; info.m_FullPath = (int)s.FullPathId;
            float len = a.StateLength(layer, p.State);
            float speed = s.Speed;
            info.m_NormalizedTime = p.Time / len;
            info.m_Length = len;
            info.m_Speed = speed;
            info.m_SpeedMultiplier = 1f;
            if (s.SpeedParam != 0) { int pi = a.ParamIndex(s.SpeedParam); if (pi >= 0) info.m_SpeedMultiplier = a.Floats[pi]; }
            info.m_Tag = (int)s.TagId;
            int ci = a.ClipIndex(layer, s);
            var c = ci >= 0 && ci < a.Data.Clips.Length ? a.Data.Clips[ci] : null;
            info.m_Loop = (s.Loop || (c?.Loop ?? false)) ? 1 : 0;
            return info;
        }


        /// <summary>Unity's warning, once per controller, state and layer, naming them (as names when the controller knows them).</summary>
        static void NoState(NAnimator a, int hash, int layer)
        {
            if (!warnedParams.Add((a.Data, hash ^ (layer << 24)))) return;
            string n = a.Data.NameOf((uint)hash);
            Log.Line($"UNITY Warning: Animator.GotoState: State could not be found ({a.GameObject?.Name}, {(string.IsNullOrEmpty(n) ? "hash " + hash : n)}, layer {layer})");
        }

        static void PlayRequest(Animator self, int hash, int layer, float normalizedTime, float? cross, float offset, bool fixedTime)
        {
            var a = Ready(self);
            if (a?.Data == null) return;
            int st;
            if (hash == 0)
            {
                // Unity: a state hash of 0 is the layer's current state (Esther Winchester's projectiles start
                // their loop at a random point with Play(0, 0, t)).
                if (layer < 0) layer = 0;
                if (layer >= a.Layers.Length) return;
                var cur = a.Layers[layer];
                st = cur.PendingPlay is (int ps, float _) ? ps : cur.Current.State;
            }
            else
            {
                if (layer < 0)
                {
                    for (int i = 0; i < a.Layers.Length; i++) if (a.FindState(i, (uint)hash) >= 0) { layer = i; break; }
                    if (layer < 0) { NoState(a, hash, layer); return; }
                }
                if (layer >= a.Layers.Length) return;
                st = a.FindState(layer, (uint)hash);
                if (st < 0) { NoState(a, hash, layer); return; }
            }
            // A synced layer's state is its source's (the same machine): played there.
            if (layer < a.Data.Layers.Length && a.Data.Layers[layer].Source >= 0) layer = a.Data.Layers[layer].Source;
            var l = a.Layers[layer];
            if (NAnimator.WindowOnPlay != null && NAnimator.WindowsLeft > 0 && a.GameObject?.Name == NAnimator.WindowName && NAnimator.WindowOnPlay.Contains(hash))
            {
                NAnimator.WindowsLeft--;
                NAnimator.WindowUntil = Clock.FrameCount + NAnimator.WindowFrames;
                Log.Line($"TRACE anim frame {Clock.FrameCount} {a.GameObject.Name}: window opened by its play of {hash:X8} on layer {layer}");
            }
            if (a.TraceNow) Log.Line($"TRACE anim frame {Clock.FrameCount} {a.GameObject.Name} play layer {layer} state {hash:X8} (#{st}) at {normalizedTime} cross {cross}");
            if (cross.HasValue) { l.PendingCross = (st, cross.Value, offset, fixedTime); l.PendingPlay = null; }
            else
            {
                float n = fixedTime && !float.IsNegativeInfinity(normalizedTime) ? normalizedTime / a.StateLength(layer, st) : normalizedTime;
                l.PendingPlay = (st, n); l.PendingCross = null;
            }
        }



        // Playback mode replays what StartRecording recorded; nothing records here, so there is nothing to play
        // back and the animator keeps running as before (Saltbaker stops playback on its animators).

        static int Param(NAnimator a, int id, AnimatorControllerParameterType? want, string what)
        {
            int i = a?.ParamIndex((uint)id) ?? -1;
            if (i < 0)
            {
                // Once per controller and parameter: projectiles set "Parry" on animators without one
                // hundreds of times a fight, and each log line costs on the console.
                if (a?.Data != null && warnedParams.Add((a.Data, id)))
                    Log.Line("UNITY Warning: Parameter '" + (a.Data.NameOf((uint)id) is string n && n.Length > 0 ? n : "Hash " + id) + "' does not exist.");
                return -1;
            }
            return i;
        }
        static readonly HashSet<(object, int)> warnedParams = new HashSet<(object, int)>();

        static List<AnimatorClipInfo> ClipInfos(Animator self, int layerIndex, bool current)
        {
            var list = new List<AnimatorClipInfo>();
            var a = Ready(self);
            if (a == null || layerIndex < 0 || layerIndex >= a.Layers.Length) return list;
            var l = a.Layers[layerIndex];
            var p = current ? l.Current : l.Next;
            var s = p == null ? null : a.StateAt(layerIndex, p.State);
            int ci = a.ClipIndex(layerIndex, s);
            if (ci < 0 || ci >= a.Data.ClipObjects.Length || a.Data.ClipObjects[ci] == null) return list;
            float w = l.Next != null && l.TransitionLength > 0 ? Math.Min(1f, l.TransitionTime / l.TransitionLength) : 0f;
            list.Add(new AnimatorClipInfo { m_ClipInstanceID = Objects.Of(a.Data.ClipObjects[ci])?.InstanceId ?? 0, m_Weight = current ? 1f - w : w });
            return list;
        }

        // ------------------------------------------------------------ clips and controllers


    }
}
