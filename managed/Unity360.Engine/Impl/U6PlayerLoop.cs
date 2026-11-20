using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.LowLevel;
using PL = UnityEngine.PlayerLoop;

namespace Unity360.Engine
{
    /// <summary>
    /// Unity's PlayerLoop API: the engine reports a default loop (eight phases, one native system
    /// each), and runs what scripts inject into it (UniTask's runners, a game's own systems) around
    /// the engine's own work at that phase: systems listed before the phase's native one run before
    /// it, the rest after.
    /// </summary>
    public static class CustomLoop
    {
        public const int TimeUpdate = 0, Initialization = 1, EarlyUpdate = 2, FixedUpdate = 3, PreUpdate = 4, Update = 5, PreLateUpdate = 6, PostLateUpdate = 7;
        static readonly Type[] phases = { typeof(PL.TimeUpdate), typeof(PL.Initialization), typeof(PL.EarlyUpdate), typeof(PL.FixedUpdate),
                                          typeof(PL.PreUpdate), typeof(PL.Update), typeof(PL.PreLateUpdate), typeof(PL.PostLateUpdate) };
        static readonly Type[] natives = { typeof(PL.TimeUpdate.WaitForLastPresentationAndUpdateTime), typeof(PL.Initialization.UpdateCameraMotionVectors),
                                           typeof(PL.EarlyUpdate.PollPlayerConnection), typeof(PL.FixedUpdate.ClearLines), typeof(PL.PreUpdate.PhysicsUpdate),
                                           typeof(PL.Update.ScriptRunBehaviourUpdate), typeof(PL.PreLateUpdate.PhysicsLateUpdate),
                                           typeof(PL.PostLateUpdate.UpdateRectTransform) };
        static readonly List<PlayerLoopSystem.UpdateFunction>[] before = new List<PlayerLoopSystem.UpdateFunction>[8], after = new List<PlayerLoopSystem.UpdateFunction>[8];
        static PlayerLoopSystemInternal[] current;

        static CustomLoop()
        {
            for (int i = 0; i < 8; i++) { before[i] = new List<PlayerLoopSystem.UpdateFunction>(); after[i] = new List<PlayerLoopSystem.UpdateFunction>(); }
        }

        public static PlayerLoopSystemInternal[] Default()
        {
            var l = new List<PlayerLoopSystemInternal> { new PlayerLoopSystemInternal { type = null, numSubSystems = 16 } };
            for (int i = 0; i < 8; i++)
            {
                l.Add(new PlayerLoopSystemInternal { type = phases[i], numSubSystems = 1 });
                l.Add(new PlayerLoopSystemInternal { type = natives[i], updateFunction = (IntPtr)1 });
            }
            return l.ToArray();
        }

        public static PlayerLoopSystemInternal[] Current() => current ?? Default();

        public static void Set(PlayerLoopSystemInternal[] loop)
        {
            current = loop;
            for (int i = 0; i < 8; i++) { before[i].Clear(); after[i].Clear(); }
            if (loop == null || loop.Length == 0) return;
            int at = 1;
            while (at < loop.Length)
            {
                var top = loop[at];
                int phase = Array.IndexOf(phases, top.type);
                int end = at + top.numSubSystems;
                bool seenNative = false;
                for (int j = at + 1; j <= end && j < loop.Length; j++)
                {
                    var s = loop[j];
                    if (phase >= 0 && s.type == natives[phase]) seenNative = true;
                    if (s.updateDelegate == null) continue;
                    if (phase < 0) { after[PostLateUpdate].Add(s.updateDelegate); continue; }
                    (seenNative ? after : before)[phase].Add(s.updateDelegate);
                }
                if (top.updateDelegate != null && phase >= 0) before[phase].Add(top.updateDelegate);
                at = end + 1;
            }
            int n = 0;
            for (int i = 0; i < 8; i++) n += before[i].Count + after[i].Count;
            Log.Line($"PLAYERLOOP set: {loop.Length} systems, {n} script systems run by the engine");
        }

        public static void Run(int phase, bool afterNative)
        {
            var l = (afterNative ? after : before)[phase];
            for (int i = 0; i < l.Count; i++)
            {
                try { l[i](); }
                catch (Exception e) { Exceptions.Report(e, null, "PlayerLoop " + phases[phase].Name); }
            }
        }

        // ------------------------------------------------------------ RuntimeInitializeOnLoadMethod

        /// <summary>RuntimeInitializeOnLoads.json, as the build lists it (copied into the converted data).</summary>
        sealed class Entry { public string Assembly, Namespace, Class, Method; public int LoadType; }
        static List<Entry> inits;

        static List<Entry> Inits()
        {
            if (inits != null) return inits;
            inits = new List<Entry>();
            var path = System.IO.Path.Combine(AssetDb.Root ?? "", "RuntimeInitializeOnLoads.json");
            if (!System.IO.File.Exists(path)) { Log.Line("RUNTIMEINIT no RuntimeInitializeOnLoads.json in the converted data"); return inits; }
            using var doc = System.Text.Json.JsonDocument.Parse(System.IO.File.ReadAllText(path));
            foreach (var e in doc.RootElement.GetProperty("root").EnumerateArray())
                inits.Add(new Entry
                {
                    Assembly = e.GetProperty("assemblyName").GetString(),
                    Namespace = e.GetProperty("nameSpace").GetString(),
                    Class = e.GetProperty("className").GetString(),
                    Method = e.GetProperty("methodName").GetString(),
                    LoadType = e.GetProperty("loadTypes").GetInt32(),
                });
            return inits;
        }

        /// <summary>
        /// Calls the [RuntimeInitializeOnLoadMethod] methods of the given load types, in the order
        /// Unity does (SubsystemRegistration 4, AfterAssembliesLoaded 2, BeforeSplashScreen 3,
        /// BeforeSceneLoad 1 before the first scene; AfterSceneLoad 0 after it).
        /// </summary>
        static Type ByExactName(string full)
        {
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = null;
                try { t = asm.GetType(full, false); } catch (Exception) { }
                if (t != null) return t;
            }
            return null;
        }

        public static void RuntimeInit(params int[] loadTypes)
        {
            foreach (int lt in loadTypes)
                foreach (var e in Inits())
                {
                    if (e.LoadType != lt) continue;
                    string full = (string.IsNullOrEmpty(e.Namespace) ? "" : e.Namespace + ".") + e.Class;
                    Type t = null;
                    try { t = System.Reflection.Assembly.Load(e.Assembly)?.GetType(full); } catch (Exception) { }
                    // nested classes are listed with '/' or '+' in some versions; another assembly by exact name.
                    // Not Find.TypeByName: a name it misses (eight of the list: stripped job registrations,
                    // navigation) sent it through every type of every assembly, eight times at each boot.
                    t ??= ByExactName(full) ?? ByExactName(full.Replace('/', '+'));
                    var m = t?.GetMethod(e.Method, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic, null, Type.EmptyTypes, null);
                    if (m == null) { Log.Line($"RUNTIMEINIT not found: {e.Assembly} {full}.{e.Method}"); continue; }
                    try { m.Invoke(null, null); }
                    catch (TargetInvocationException x) { Exceptions.Report(x.InnerException, null, "RuntimeInitializeOnLoad " + full + "." + e.Method); }
                }
        }
    }

    public static partial class Icalls
    {
        public static PlayerLoopSystemInternal[] UnityEngine_LowLevel_PlayerLoop__GetDefaultPlayerLoopInternal() => CustomLoop.Default();
        public static PlayerLoopSystemInternal[] UnityEngine_LowLevel_PlayerLoop__GetCurrentPlayerLoopInternal() => CustomLoop.Current();
        public static void UnityEngine_LowLevel_PlayerLoop__SetPlayerLoopInternal(PlayerLoopSystemInternal[] loop) => CustomLoop.Set(loop);
    }
}
