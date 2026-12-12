using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using Unity360.Engine;

namespace Clover360.Player
{
    internal static class Program
    {
        static int Main(string[] args)
        {
            string cmd = args.Length > 0 ? args[0] : "smoke";
            switch (cmd)
            {
                case "census": return Census(args.Skip(1).ToArray());
                case "smoke": return Smoke();
                case "selftest": return SelfTest.Run();
                case "run":
                    {
                        // Native input threads (Rewired) would keep the process alive.
                        int rc;
                        try { rc = Run(args.Skip(1).ToArray()); }
                        catch (Exception e)
                        {
                            // The console's log otherwise ends at a bare "Unhandled exception."
                            Test64.Line("CRASH " + Describe(e));
                            string where = null;
                            try { where = e.StackTrace; } catch { }
                            if (where != null) Test64.Line(where);
                            rc = 1001;
                        }
                        Console.Out.Flush();
                        Environment.Exit(rc);
                        return rc;
                    }
                case "play":
                    {
                        // The playable Windows build: Run's boot with a window, XInput and the keyboard.
                        int rc = Run(args.Skip(1).Concat(new[] { "--live", "1" }).ToArray());
                        Console.Out.Flush();
                        Environment.Exit(rc);
                        return rc;
                    }
                case "fields": return Fields(args.Skip(1).ToArray());
                case "resource": return Resource(args.Skip(1).ToArray());
            }
            Console.Error.WriteLine("usage: Clover360.Player census [assembly...] | smoke");
            return 2;
        }

        /// <summary>An exception's type and message, and its inner ones', each part guarded (formatting can
        /// itself fail when memory or the code that formats is what broke).</summary>
        internal static string Describe(Exception e)
        {
            var sb = new System.Text.StringBuilder();
            for (int depth = 0; e != null && depth < 4; e = e.InnerException, depth++)
            {
                if (depth > 0) sb.Append(" <- ");
                try { sb.Append(e.GetType().FullName); } catch { sb.Append("(type unknown)"); }
                try { sb.Append(": ").Append(e.Message); } catch { sb.Append(": (no message)"); }
            }
            return sb.ToString();
        }

        // Every type loads and every method body compiles against this
        // runtime: the game's 2017 references (mscorlib 2.0, System.Core 3.5)
        // bound to .NET's facades, and Unity's engine methods to the engine.
        static int Census(string[] names)
        {
            if (names.Length == 0)
                names = new[] { "Assembly-CSharp", "Assembly-CSharp-firstpass", "UnityEngine.CoreModule", "UnityEngine.UI",
                                "UnityEngine.AnimationModule", "UnityEngine.AudioModule", "UnityEngine.TextRenderingModule",
                                "UnityEngine.IMGUIModule", "UnityEngine.UIModule", "UnityEngine.JSONSerializeModule",
                                "UnityEngine.PhysicsModule", "UnityEngine.ParticleSystemModule", "Unity.TextMeshPro",
                                "Unity.Postprocessing.Runtime", "UniTask", "Rewired_Core", "Rewired_Windows",
                                "Facepunch.Steamworks.Win64", "TwitchSDK" };
            int typeFail = 0, methodFail = 0, methods = 0, types = 0;
            var reasons = new Dictionary<string, int>();
            foreach (var n in names)
            {
                Assembly asm = Assembly.Load(n);
                Type[] ts;
                try { ts = asm.GetTypes(); }
                catch (ReflectionTypeLoadException e)
                {
                    ts = e.Types.Where(t => t != null).ToArray();
                    foreach (var le in e.LoaderExceptions.Where(x => x != null))
                    {
                        typeFail++;
                        Count(reasons, "type: " + le.Message);
                        Console.WriteLine("  FAIL type " + le.Message + " " + (le as TypeLoadException)?.TypeName);
                    }
                }
                int asmFail = 0;
                foreach (var t in ts)
                {
                    types++;
                    if (t.IsGenericTypeDefinition) continue;
                    const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
                    MethodBase[] ms;
                    try { ms = t.GetMethods(all).Cast<MethodBase>().Concat(t.GetConstructors(all)).ToArray(); }
                    catch (Exception e) { typeFail++; Count(reasons, "members: " + e.GetType().Name + ": " + e.Message); continue; }
                    foreach (var m in ms)
                    {
                        try { if (m.IsAbstract || m.ContainsGenericParameters || m.GetMethodBody() == null) continue; }
                        catch (Exception e) { methodFail++; asmFail++; Count(reasons, "body: " + e.GetType().Name + ": " + e.Message); Console.WriteLine($"  FAIL body {t.FullName}::{m.Name}"); continue; }
                        methods++;
                        try { RuntimeHelpers.PrepareMethod(m.MethodHandle); }
                        catch (Exception e)
                        {
                            methodFail++; asmFail++;
                            Count(reasons, e.GetType().Name + ": " + e.Message);
                            Console.WriteLine($"  FAIL {t.FullName}::{m.Name}: {e.GetType().Name}");
                        }
                    }
                }
                Console.WriteLine($"CENSUS {n}: {ts.Length} types, method failures {asmFail}");
            }
            foreach (var kv in reasons.OrderByDescending(k => k.Value).Take(60))
                Console.WriteLine($"  {kv.Value,5}  {kv.Key}");
            Console.WriteLine($"CENSUS total: {types} types ({typeFail} failed), {methods} methods compiled ({methodFail} failed)");
            return typeFail + methodFail == 0 ? 0 : 1;
        }

        static void Count(Dictionary<string, int> d, string k) { d.TryGetValue(k, out int n); d[k] = n + 1; }

        /// <summary>
        /// Boot the original game from converted data: build scene 0, then the
        /// player loop for --frames frames at 60 Hz. Saves and settings go to
        /// --save (port-local; the installed game's saves are never touched).
        /// </summary>
        static int Run(string[] a)
        {
            string data = "work/GameData", save = "work/managed/save";
            // U360_TRACE_FIELDS=1: every decoded script field (a check that a decoder change reads the same values)
            if (Environment.GetEnvironmentVariable("U360_TRACE_FIELDS") == "1") FieldDecoder.Trace = Console.WriteLine;
            // TextAnimators whose text changed after their Update ran: the new text on this frame's mesh (Clover360.Fixes)
            PlayerLoop.AfterUpdate = Clover360.Fixes.GameFixes.TextAnimatorLatePass;
            Unity360.Engine.Behaviours.BecameLive = Clover360.Fixes.GameFixes.TextAnimatorEnabled;
            // U360_DEBUG_INSPECT: its charm shown inside the frame's Update phase, as the store's inspector does (after the
            // TextAnimators' own Updates), so the late pass is what puts the new text on the mesh
            if (Environment.GetEnvironmentVariable("U360_DEBUG_INSPECT") != null)
                PlayerLoop.AfterUpdate = () => { DebugInspect(Unity360.Engine.Clock.FrameCount); Clover360.Fixes.GameFixes.TextAnimatorLatePass(); };
            int frames = 600, report = 60, seed = 360;
            bool live = false, console = false, test64 = false;
            for (int i = 0; i + 1 < a.Length; i += 2)
                switch (a[i])
                {
                    case "--data": data = a[i + 1]; break;
                    case "--save": save = a[i + 1]; break;
                    case "--frames": frames = int.Parse(a[i + 1]); break;
                    case "--report": report = int.Parse(a[i + 1]); break;
                    case "--seed": seed = int.Parse(a[i + 1]); break;
                    case "--capture":
                        foreach (var f in a[i + 1].Split(',')) Capture.Frames.Add(int.Parse(f));
                        break;
                    case "--capture-every": Capture.Every = int.Parse(a[i + 1]); break;
                    case "--capture-out": Capture.Path = System.IO.Path.GetFullPath(a[i + 1]); break;
                    case "--gaps":   // --gaps N: build the render list every N frames and log what can't be drawn yet (GAP lines)
                        Gaps.Every = int.Parse(a[i + 1]);
                        Gaps.ConvertedDir = System.IO.Path.GetFullPath("work/GameData/ctex");
                        break;
                    case "--preview": foreach (var f in a[i + 1].Split(',')) Preview3D.Frames.Add(int.Parse(f)); break;
                    case "--preview-dir": Preview3D.Dir = System.IO.Path.GetFullPath(a[i + 1]); break;
                    case "--live": live = true; break;
                    case "--console": console = a[i + 1] != "0"; break;
                    case "--test64": test64 = a[i + 1] != "0"; break;   // the console's test build: Test64
                    case "--shot": foreach (var f in a[i + 1].Split(',')) LiveHost.Shots.Add(int.Parse(f)); break;
                    case "--shot-dir": LiveHost.ShotDir = a[i + 1]; break;
                    case "--max-frames": LiveHost.MaxFrames = int.Parse(a[i + 1]); break;
                    case "--unlocked": LiveHost.Unlocked = a[i + 1] != "0"; break;
                    case "--hidden": LiveHost.Hidden = a[i + 1] != "0"; break;
                    case "--audio-out": audioOut = a[i + 1]; break;
                    case "--mute": LiveHost.Muted = a[i + 1] != "0"; break;
                    case "--inspect": inspect = a[i + 1]; break;
                    case "--dump-at":
                        foreach (var f in a[i + 1].Split(',')) dumpAt.Add(int.Parse(f));
                        break;
                    case "--input":
                        {
                            var script = InputScript.Load(a[i + 1]);
                            Inputs.Source = script.At;
                            break;
                        }
                }
            if ((Capture.Frames.Count > 0 || Capture.Every > 0) && Capture.Path == null) Capture.Path = System.IO.Path.GetFullPath("work/preview/capture.jsonl");
            // U360_HOST_TRANSFORMS=1: sprites listed as the console lists them (their own vertices and a map,
            // large meshes in strips), for captures of the console's path
            if (Environment.GetEnvironmentVariable("U360_HOST_TRANSFORMS") == "1") RenderList.HostTransforms = true;
            if (Capture.Path != null)
            {
                System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Capture.Path));
                System.IO.File.WriteAllText(Capture.Path, "");
            }
            // The boot's steps timed for the BOOT line (the console's boot took ~14 s to the first frame).
            var boot = System.Diagnostics.Stopwatch.StartNew();
            var bootSteps = new System.Text.StringBuilder();
            void BootStep(string name) { bootSteps.Append(bootSteps.Length > 0 ? ", " : "").Append(name).Append(' ').Append(boot.ElapsedMilliseconds); boot.Restart(); }
            // Unity seeds Random from the clock; runs here are reproducible.
            Icalls.SeedRandom(seed);
            Platform.SaveRoot = System.IO.Path.GetFullPath(save);
            Platform.Guard(Platform.SaveRoot);
            Platform.AssemblyDumpDir = System.IO.Path.GetFullPath("work/managed/dumped");
            // CloverPit draws its own post effects on the host: cameras render straight into their targets.
            Effects.Bypass = true;
            RenderList.WorldCanvasesIn3D = true;
            RenderList.RenderersIn3D = true;
            if (console)
            {
                // The 64-bit check: failures only in play builds; the test build logs every result and stops
                // before the saves (Test64).
                Test64.HostLog = true;
                Test64.Run(test64);
                if (test64) Test64.Probes(data);
                Test64.Step("fonts");
            }
            // Unity's dynamic fonts fall back to an OS font for characters no game font has.
            // (the console has no OS fonts: the staging step copies the PC's Arial into GameData/fonts)
            try
            {
                foreach (var arial in new[] { System.IO.Path.Combine(data, "fonts", "arial.ttf"),
                                              System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "arial.ttf") })
                    if (System.IO.File.Exists(arial)) { FontState.OsFallback = new TrueType(System.IO.File.ReadAllBytes(arial)); break; }
            }
            catch (Exception e) when (test64)
            {
                Test64.Line("T64 fonts threw " + Describe(e));   // the test build goes on to its next steps
            }
            Test64.Step("ConsoleHost.SelfCheck");
            BootStep("set-up and fonts");
            if (console) ConsoleHost.SelfCheck();
            BootStep("self-check");
            Test64.Step("AssetDb.Init");
            AssetDb.Init(System.IO.Path.GetFullPath(data));
            BootStep("asset index");
            if (test64)
            {
                Test64.Line("T64 done: the test build stops here, before the game reads the saves");
                return 0;
            }
            if (audioOut != null) Audio.StartCapture(audioOut);
            if (Environment.GetEnvironmentVariable("U360_PROBE_MESH") == "1")
            {
                var mesh = new UnityEngine.Mesh();
                mesh.SetVertices(new List<UnityEngine.Vector3> { new(0, 0, 0), new(1, 0, 0), new(0, 1, 0) });
                mesh.SetUVs(0, new List<UnityEngine.Vector4> { new(0.1f, 0.2f, 0, 0), new(0.3f, 0.4f, 0, 0), new(0.5f, 0.6f, 0, 0) });
                mesh.SetTriangles(new List<int> { 0, 1, 2 }, 0);
                var md = MeshData.Of(mesh);
                Console.WriteLine($"PROBE mesh verts {md.Vertices.Length} uv0 {(md.Uv[0] == null ? "null" : md.Uv[0].Length + " " + md.Uv[0][1])} tris {md.SubMeshes[0].Length}");
                var uvs = new List<UnityEngine.Vector2>(); mesh.GetUVs(0, uvs);
                Console.WriteLine($"PROBE GetUVs {uvs.Count} {(uvs.Count > 1 ? uvs[1].ToString() : "")}");
            }
            PlayerLoop.InstallSyncContext();
            CustomLoop.RuntimeInit(4, 2, 3, 1);
            BootStep("runtime inits");
            if (console) Icalls.MousePresent = false;   // no mouse on the console (UGUI's mouse events off)
            if (console) ConsoleHost.InputBeforeBoot();
            BootStep("pads");
            Unity360.Engine.SceneLoader.Load(0, false);
            BootStep("first scene");
            // the game's first prompts follow the input kind Controls picked as it woke (a pad seen: the pad)
            try
            {
                var player = Panik.Controls.GetPlayersCount() > 0 ? Panik.Controls.GetPlayerByIndex(0) : null;
                Console.WriteLine($"INPUT at boot: joysticks {(Rewired.ReInput.isReady ? Rewired.ReInput.controllers.joystickCount : -1)}, "
                    + $"the game starts on {(player != null ? player.lastInputKindUsed.ToString() : "no player")}");
            }
            catch (Exception e) { Console.WriteLine("INPUT at boot: " + e.GetType().Name + ": " + e.Message); }
            CustomLoop.RuntimeInit(0);
            BootStep("after-scene inits");
            Console.WriteLine($"BOOT ms: {bootSteps} (the process's {Environment.TickCount64} ms clock at the first frame)");
            var sw = System.Diagnostics.Stopwatch.StartNew();
            if (console)
            {
                int rc = ConsoleHost.Play(f =>
                {
                    PlayerLoop.Frame(ConsoleHost.Delta);
                    CloverFixes.PerFrame();
                    ++consoleFrame;
                    DebugEquip(consoleFrame);
                    if (tracePhase) TracePhase(consoleFrame);
                    if (gambleAt > 0) DebugGamble(consoleFrame);
                    return !Icalls.QuitRequested;
                });
                Audio.EndCapture();
                return rc;
            }
            if (live)
            {
                int rc = LiveHost.Play(f =>
                {
                    PlayerLoop.Frame(1f / 60f);
                    CloverFixes.PerFrame();
                    return !Icalls.QuitRequested;
                }, System.IO.Path.GetFullPath(data));
                Audio.EndCapture();
                return rc;
            }
            // U360_STEP=<seconds>[@frame]: a fixed frame step other than 1/60, from that frame on
            // (the console's frames run 1/60 to 1/30).
            var stepArg = (Environment.GetEnvironmentVariable("U360_STEP") ?? "").Split('@');
            float step = float.TryParse(stepArg[0], System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var st) && st > 0 ? st : 1f / 60f;
            int stepFrom = stepArg.Length > 1 && int.TryParse(stepArg[1], out int sf) ? sf : 0;
            // U360_HEAP_CENSUS_AT=<frame>: what the heap holds then (HeapCensus).
            int censusAt = int.TryParse(Environment.GetEnvironmentVariable("U360_HEAP_CENSUS_AT"), out int ca) ? ca : -1;
            for (int f = 1; f <= frames && !Icalls.QuitRequested; f++)
            {
                if (tmpWatch != null && PlayerLoop.AnimationStep == null) PlayerLoop.AnimationStep = () => TmpWatch("after Update");
                PlayerLoop.Frame(f >= stepFrom ? step : 1f / 60f);
                // U360_TRACE_BUILD=1 (PC): the 3D views built every frame as the console host does, for Scene3D's BUILD3D lines
                if (traceBuild) { Scene3D.EveryFrame = true; RenderList.Build(); Scene3D.Build(); int stale = Scene3D.StaleWorlds(); if (stale > 0) Console.WriteLine($"STALE frame {f}: {stale} mesh draws"); }
                if (tmpWatch != null) TmpWatch("after frame");
                if (f.ToString() == Environment.GetEnvironmentVariable("U360_DEBUG_TACENSUS"))
                    foreach (var g in Typed.GameObjects)
                    {
                        if (g.IsAsset || !g.ActiveInHierarchy || !(g.Managed is UnityEngine.GameObject go)) continue;
                        var ta = go.GetComponent<Febucci.UI.TextAnimator>();
                        if (ta == null || !ta.enabled) continue;
                        string path = g.Name; for (var t = g.Transform.Parent; t != null; t = t.Parent) path = t.GameObject.Name + "/" + path;
                        var tmp = go.GetComponent<TMPro.TMP_Text>();
                        var cv = go.GetComponentInParent<UnityEngine.Canvas>();
                        Console.WriteLine($"TACENSUS {path}: text '{tmp?.text?.Replace((char)10, ' ')}' canvas {cv?.renderMode} cam {cv?.worldCamera?.name} layer {g.Layer} pos {g.Transform.Position}");
                    }
                CloverFixes.PerFrame();
                if (debugLook != null) DebugLook(f);
                // U360_DEBUG_DEPOSIT=frame: from then on, 10 coins deposited every 60 frames (the ATM's counter, rp06)
                if (int.TryParse(Environment.GetEnvironmentVariable("U360_DEBUG_DEPOSIT"), out int depAt) && f >= depAt && (f - depAt) % 60 == 0)
                {
                    GameplayData.DepositAdd(new System.Numerics.BigInteger(10));
                    Console.WriteLine($"DEPOSIT frame {f}: {GameplayData.DepositGet()}");
                }
                if (f == censusAt) HeapCensus.Run(f);
                if (Preview3D.Frames.Contains(f)) { Preview3D.Dir ??= System.IO.Path.GetFullPath("work/preview3d"); Preview3D.Write(f); }
                if (dumpAt.Contains(f)) DumpState(f);
                if (tracePhase) TracePhase(f);
                if (gambleAt > 0) DebugGamble(f);
                // U360_TRACE_PROMPT=1: the prompt guide's and the dialogue's states as they change
                if (tracePrompt)
                {
                    string pst = $"guide {PromptGuideScript.IsEnabled()} {PromptGuideScript.GetGuideType()} dialogue {DialogueScript.IsEnabled()} phase {GameplayMaster.GetGamePhase()} menu {DiegeticMenuController.ActiveMenu?.name} hovered {DiegeticMenuController.ActiveMenu?.HoveredElement?.name}";
                    if (pst != lastPrompt) { Console.WriteLine($"PROMPT frame {f}: {pst}"); lastPrompt = pst; }
                }
                // U360_DEBUG_TRIGGER=frame:Identifier: that charm's trigger animation (PowerupScript.PlayTriggeredAnimation)
                if (Environment.GetEnvironmentVariable("U360_DEBUG_TRIGGER") is string trg && trg.Split(':') is var tp && tp.Length == 2
                    && int.TryParse(tp[0], out int trgAt) && f == trgAt && Enum.TryParse<PowerupScript.Identifier>(tp[1], out var trgId))
                {
                    Console.WriteLine($"TRIGGER frame {f}: {trgId} powerup {PowerupScript.GetPowerup_Quick(trgId)?.name ?? "null"}");
                    PowerupScript.PlayTriggeredAnimation(trgId);
                }
                DebugEquip(f);
                // U360_DEBUG_STATS=frame: the end-of-run results screen opened then (StatsScript.Open(endDeath), as losing a
                // run does), with each charm's cached box size listed after 200 frames
                if (int.TryParse(Environment.GetEnvironmentVariable("U360_DEBUG_STATS"), out int statsAt))
                {
                    if (f == statsAt) { StatsScript.Open(StatsScript.ShowKind.endDeath); Console.WriteLine($"STATS frame {f}: opened"); }
                    if (f == statsAt + 200)
                    {
                        const BindingFlags anyI = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
                        object Fld(object o, string n) => o?.GetType().GetField(n, anyI)?.GetValue(o);
                        foreach (var g in Typed.GameObjects)
                            if (!g.IsAsset && g.Managed is UnityEngine.GameObject sgo && sgo.GetComponent<CharmUiRenderer>() is CharmUiRenderer cur && sgo.activeInHierarchy)
                            {
                                var id = (PowerupScript.Identifier)Fld(cur, "powerupIdentifier");
                                var pw = PowerupScript.GetPowerup_Quick(id);
                                var mr = (Fld(cur, "myMeshRenderer") ?? Fld(cur, "mySkinnedMeshRenderer")) as UnityEngine.Component;
                                Console.WriteLine($"STATS charm {id}: cached box {Fld(pw, "_boundsSize")} now {pw?.GetBoundingBoxSize()} renderer {mr?.name} local {mr?.transform.localScale} lossy {mr?.transform.lossyScale} pos {sgo.transform.localPosition}");
                                for (var t = mr?.transform; t != null && t != sgo.transform.parent; t = t.parent)
                                    Console.WriteLine($"STATS     {t.name}: local pos {t.localPosition} rot {t.localEulerAngles} scale {t.localScale}");
                                foreach (var ch in sgo.GetComponentsInChildren<UnityEngine.Transform>(true))
                                    Console.WriteLine($"STATS     child {ch.name} active={ch.gameObject.activeSelf} scale {ch.localScale} parent {ch.parent?.name} [{string.Join(",", System.Linq.Enumerable.Select(ch.GetComponents<UnityEngine.Component>(), c => c?.GetType().Name))}]");
                            }
                    }
                }
                // U360_DEBUG_OFF=name[;name...]: those GameObjects (GameObject.Find paths or names) switched off each frame
                if (Environment.GetEnvironmentVariable("U360_DEBUG_OFF") is string offs)
                    foreach (var nm in offs.Split(';'))
                        foreach (var g in Typed.GameObjects)
                            if (!g.IsAsset && g.ActiveSelf && (g.Name == nm || PathHas(g, nm)) && g.Managed is UnityEngine.GameObject ug) ug.SetActive(false);
                // U360_DEBUG_SAVE=frame: the save's steps timed (JSON, cipher, the whole Data.SaveGame)
                if (int.TryParse(Environment.GetEnvironmentVariable("U360_DEBUG_SAVE"), out int saveAt) && f == saveAt && Panik.Data.GameData.inst != null)
                {
                    var ssw = System.Diagnostics.Stopwatch.StartNew();
                    string js = Panik.PlatformDataMaster.ToJson(Panik.Data.GameData.inst);
                    long tJson = ssw.ElapsedMilliseconds; ssw.Restart();
                    string enc = Panik.PlatformDataMaster.EncryptCustom(js, "password1");
                    long tEnc = ssw.ElapsedMilliseconds; ssw.Restart();
                    string dec = Panik.PlatformDataMaster.DecryptCustom(enc, "password1");
                    long tDec = ssw.ElapsedMilliseconds; ssw.Restart();
                    Panik.Data.SaveGame(Panik.Data.GameSavingReason.endOfRound_AfterInterestsAndTicketsCutscene);
                    Console.WriteLine($"SAVE json {js.Length} chars {tJson} ms, cipher {tEnc} ms, decipher {tDec} ms (round trip {(dec == js ? "same" : "DIFFERENT")}), SaveGame call {ssw.ElapsedMilliseconds} ms");
                }
                // U360_DEBUG_PHONE=frame: the phone picked up at that frame (PhoneScript.StateSet(onIntro): the call's screen)
                if (int.TryParse(Environment.GetEnvironmentVariable("U360_DEBUG_PHONE"), out int phoneAt) && f == phoneAt)
                {
                    PhoneScript.StateSet(PhoneScript.State.onIntro);
                    Console.WriteLine($"PHONE frame {f}: {PhoneScript.StateGet()}");
                }
                // U360_DEBUG_PHONE_UI=frame: the phone UI's holders shown from then on (its look without a call's flow)
                if (int.TryParse(Environment.GetEnvironmentVariable("U360_DEBUG_PHONE_UI"), out int phoneUiAt) && f >= phoneUiAt
                    && UnityEngine.GameObject.Find("Phone UI") is UnityEngine.GameObject pui)
                {
                    var h = pui.transform.Find("Holder");
                    if (h != null && !h.gameObject.activeSelf) h.gameObject.SetActive(true);
                    var u = h?.Find("Ui Holder");
                    if (u != null && !u.gameObject.activeSelf) u.gameObject.SetActive(true);
                }
                // U360_HITCH_TOP=ms (PC checks): every frame whose scripts took over ms, with its costliest script types
                if (pcHitchTop > 0 && PlayerLoop.Profile)
                {
                    pcFrameTicks.Clear();
                    PlayerLoop.DrainScriptTicks(pcFrameTicks);
                    string top = PlayerLoop.TopOf(pcFrameTicks, 1, 8, out double scriptMs);
                    if (scriptMs > pcHitchTop) Console.WriteLine($"HITCHTOP frame {f}: scripts {scriptMs:0.0} ms:{top}");
                }
                if (PlayerLoop.Profile && f % 600 == 0)
                {
                    Console.WriteLine($"frame {f} " + PlayerLoop.ProfileReport(600));
                    var ticks = new Dictionary<Type, long>();
                    var bytes = new Dictionary<Type, long>();
                    PlayerLoop.DrainScriptTicks(ticks, null, bytes);
                    Console.WriteLine($"TOP {f - 599}-{f} ms/frame:{PlayerLoop.TopOf(ticks, 600, 12, out _)}");
                    Console.WriteLine($"ALLOC {f - 599}-{f} KB/frame:{PlayerLoop.TopBytesOf(bytes, 600, 12)}");
                }
                if (report > 0 && f % report == 0)
                    Console.WriteLine($"FRAME {f} t={UnityEngine.Time.time:0.00} scene={Unity360.Engine.Scenes.Active?.Name} objects={Objects.LiveCount} exceptions={Exceptions.Count} missing={Icall.MissingCount} meshes made {MeshData.Made}");
                    if (f % 300 == 0 && Environment.GetEnvironmentVariable("U360_TRACE_ANIM") == "1")
                    {
                        Console.WriteLine($"ANIM f{f}: animators updated {Animators.Updated / 300.0:0.#}, curves {Animators.Sampled / 300.0:0}, writes {Animators.Written / 300.0:0} a frame");
                        Animators.Updated = Animators.Sampled = Animators.Written = 0;
                    }
                    if (Environment.GetEnvironmentVariable("U360_OBJECTS_AT") == f.ToString())
                        foreach (var o in Objects.Live()) Console.WriteLine($"OBJ {o.GetType().Name} {o.Name}");
                    // U360_OBJECT_PATHS=frame:name|name: the live game objects of those names counted by their parents' path
                    if (Environment.GetEnvironmentVariable("U360_OBJECT_PATHS") is string op && op.Split(':') is var opa && Array.IndexOf(opa[0].Split(','), f.ToString()) >= 0)
                    {
                        var names = new HashSet<string>(opa[1].Split('|'));
                        var byPath = new Dictionary<string, int>();
                        foreach (var g in Typed.GameObjects)
                        {
                            if (g.Destroyed || !names.Contains(g.Name)) continue;
                            string path = g.Name + (g.IsAsset ? " (asset)" : "") + (g.ActiveInHierarchy ? "" : " (inactive)");
                            for (var tq = g.Transform.Parent; tq != null; tq = tq.Parent) path = tq.GameObject.Name + "/" + path;
                            byPath[path] = byPath.TryGetValue(path, out int pc) ? pc + 1 : 1;
                        }
                        foreach (var kv in byPath.OrderByDescending(k => k.Value).Take(40)) Console.WriteLine($"OBJPATH f{f} {kv.Value} {kv.Key}");
                    }
            }
            Audio.EndCapture();
            if (ChobObject.ParseStats != null)
                foreach (var kv in ChobObject.ParseStats.OrderByDescending(k => k.Value.bytes).Take(15))
                    Console.WriteLine($"PARSED {kv.Key}: {kv.Value.n} trees, {kv.Value.bytes >> 10} KB raw");
            Console.WriteLine($"RUN done: {frames} frames in {sw.Elapsed.TotalSeconds:0.0} s; scene loads {Unity360.Engine.SceneLoader.Loads}; active scene {Unity360.Engine.Scenes.Active?.Name}; "
                + $"exceptions {Exceptions.Count}; fields decoded {FieldDecoder.Decoded}, mismatched {FieldDecoder.Mismatched}; data problems {AssetDb.Problems.Count}; missing engine methods {Icall.MissingCount}");
            long peak = 0;
            try { peak = System.Diagnostics.Process.GetCurrentProcess().PeakWorkingSet64 >> 20; } catch (Exception) { }
            Console.WriteLine($"MEMORY managed heap {GC.GetTotalMemory(false) >> 20} MB (after GC {GC.GetTotalMemory(true) >> 20} MB), process peak {peak} MB; audio voices {Audio.VoiceCount}; converted files read {ChobFile.LoadedFiles} ({ChobFile.LoadedBytes >> 20} MB)");
            try
            {
                Console.WriteLine($"INPUT Rewired ready={Rewired.ReInput.isReady}" + (Rewired.ReInput.isReady
                    ? $" joysticks={Rewired.ReInput.controllers.joystickCount} keyboard={Rewired.ReInput.controllers.Keyboard != null} players={Rewired.ReInput.players.playerCount}" : ""));
            }
            catch (Exception e) { Console.WriteLine("INPUT Rewired state: " + e.GetType().Name + ": " + e.Message); }
            foreach (var kv in Icall.Report()) Console.WriteLine("  missing " + kv.Key + " x" + kv.Value);
            Console.WriteLine($"PROPS: {Props.Count} property accessors served from the property bag (state only)");
            foreach (var kv in Props.Report()) Console.WriteLine("  props " + kv.Key + " (" + kv.Value + ")");
            foreach (var p in AssetDb.Problems) Console.WriteLine("  data " + p);
            return 0;
        }

        static readonly HashSet<int> dumpAt = new HashSet<int>();
        static string inspect;
        static readonly bool tracePrompt = Environment.GetEnvironmentVariable("U360_TRACE_PROMPT") == "1";
        static string lastPrompt;

        // U360_TRACE_PHASE=1: the game's phase (GameplayMaster) as it changes, and the player's position each second.
        static readonly bool tracePhase = Environment.GetEnvironmentVariable("U360_TRACE_PHASE") == "1";
        static GameplayMaster.GamePhase lastPhase = GameplayMaster.GamePhase.Undefined;
        static SlotMachineScript.State lastSlotState = (SlotMachineScript.State)(-1);
        // U360_DEBUG_GAMBLE=N (PC checks of the slot screen): at frame N the game's own _GotoGambling_Free (the
        // "How many spins?" menu's choice), then SlotMachineScript.Spin every 600 frames while it is idle.
        static readonly int gambleAt = int.TryParse(Environment.GetEnvironmentVariable("U360_DEBUG_GAMBLE"), out int ga) ? ga : 0;
        static int consoleFrame;
        static readonly double pcHitchTop = double.TryParse(Environment.GetEnvironmentVariable("U360_HITCH_TOP"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double pht) ? pht : 0;
        static readonly Dictionary<Type, long> pcFrameTicks = new Dictionary<Type, long>();

        // U360_DEBUG_LOOK=name@dist[@frame][@dy] (PC previews): from that frame on (default 900), the room camera looks at the
        // first live GameObject of that name from dist units away, on the side toward the room's middle, dy above it.
        static readonly string debugLook = Environment.GetEnvironmentVariable("U360_DEBUG_LOOK");
        static bool PathHas(NGameObject g, string name) { for (var t = g.Transform; t != null; t = t.Parent) if (t.GameObject.Name == name) return true; return false; }
        static void DebugLook(int f)
        {
            var parts = debugLook.Split('@');
            int from = parts.Length > 2 && int.TryParse(parts[2], out int fr) ? fr : 900;
            if (f < from || Panik.CameraGame.firstInstance == null) return;
            float dist = float.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture);
            float dy = parts.Length > 3 ? float.Parse(parts[3], System.Globalization.CultureInfo.InvariantCulture) : 0f;
            // several names split by '|': each looked at in turn for U360_DEBUG_LOOK_EVERY frames (default 40), as moving
            // between the store's boxes does
            var names = parts[0].Split('|');
            int every = int.TryParse(Environment.GetEnvironmentVariable("U360_DEBUG_LOOK_EVERY"), out int le) && le > 0 ? le : 40;
            int turn = (f - from) / every;
            string name = names[turn % names.Length];
            bool first = f == from || (names.Length > 1 && (f - from) % every == 0);
            NGameObject target = null;
            foreach (var g in Typed.GameObjects) if (!g.IsAsset && g.ActiveInHierarchy && g.Name == name) { target = g; break; }
            if (target == null) { if (first) Console.WriteLine("LOOK no live " + name); return; }
            var r = target.Managed is UnityEngine.GameObject tg ? tg.GetComponent<UnityEngine.Renderer>() : null;
            var at = r != null ? r.bounds.center : target.Transform.Position;
            var middle = new UnityEngine.Vector3(0f, at.y, 0f);
            var dir = (middle - at); dir.y = 0f;
            dir = dir.sqrMagnitude > 1e-6f ? dir.normalized : UnityEngine.Vector3.back;
            var eye = at + dir * dist + new UnityEngine.Vector3(0f, dy, 0f);
            var ct = Panik.CameraGame.firstInstance.myCamera.transform;
            ct.position = eye;
            ct.rotation = UnityEngine.Quaternion.LookRotation(at - eye, UnityEngine.Vector3.up);
            if (first) Console.WriteLine($"LOOK frame {f} {name} at {at} from {eye}");
            // U360_DEBUG_OUTLINE=1: the looked-at object's Quick Outline switched on, as hovering it does
            if (Environment.GetEnvironmentVariable("U360_DEBUG_OUTLINE") == "1" && target.Managed is UnityEngine.GameObject og)
            {
                var ol = og.GetComponentInParent<Outline>() ?? og.GetComponentInChildren<Outline>(true);
                if (ol != null && !ol.enabled) { ol.enabled = true; Console.WriteLine($"LOOK outline on {ol.gameObject.name} mode {ol.OutlineMode} width {ol.OutlineWidth} color {ol.OutlineColor}"); }
            }
            if (f == from)
                foreach (var g in Typed.GameObjects)
                    if (!g.IsAsset && g.ActiveInHierarchy && g.Transform.Parent != null && PathHas(g, parts[0]))
                        foreach (var c in g.Components)
                            if (c is NSkinnedMeshRenderer sk)
                            {
                                var rb = sk.RootBone != null ? Objects.Of(sk.RootBone) as NTransform : null;
                                Console.WriteLine($"LOOK skinned {g.Name}: bounds {sk.LocalBounds.center} ext {sk.LocalBounds.extents}; renderer pos {g.Transform.Position} scale {g.Transform.LossyScale}; root {(rb == null ? "none" : rb.GameObject.Name + " pos " + rb.Position + " rot " + rb.Rotation.eulerAngles + " lossy " + rb.LossyScale)}");
                            }
        }

        // U360_DEBUG_TMPWATCH=name (PC): that TextMesh Pro object's dirty flags and inputs after Update and after the frame,
        // logged when one changes (what makes it regenerate every frame)
        static readonly string tmpWatch = Environment.GetEnvironmentVariable("U360_DEBUG_TMPWATCH");
        static readonly Dictionary<string, string> tmpWatchLast = new Dictionary<string, string>();
        static void TmpWatch(string when)
        {
            if (Unity360.Engine.Clock.FrameCount < 1200 || Unity360.Engine.Clock.FrameCount > 1210) return;
            foreach (var g in Typed.GameObjects)
            {
                if (g.IsAsset || !g.ActiveInHierarchy || g.Name != tmpWatch || !(g.Managed is UnityEngine.GameObject go)) continue;
                var t = go.GetComponent<TMPro.TextMeshProUGUI>();
                if (t == null) continue;
                var bf = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.FlattenHierarchy;
                object F(string n) { for (var ty = t.GetType(); ty != null; ty = ty.BaseType) { var fi = ty.GetField(n, bf | System.Reflection.BindingFlags.DeclaredOnly); if (fi != null) return fi.GetValue(t); } return "?"; }
                var comps = string.Join(",", System.Linq.Enumerable.Select(go.GetComponents<UnityEngine.Component>(), c => c.GetType().Name));
                Console.WriteLine($"TMPWATCH f{Unity360.Engine.Clock.FrameCount} {when}: props={F("m_havePropertiesChanged")} layout={F("m_isLayoutDirty")} verts={F("m_VertsDirty")} mat={F("m_isMaterialDirty")} color={F("m_fontColor")} size={F("m_fontSize")} text='{F("m_text")}' rect={t.rectTransform.rect} lossy={t.rectTransform.lossyScale} prevLossy={F("m_previousLossyScaleY")} anim={F("m_isUsingLegacyAnimationComponent")} cr={t.canvasRenderer.GetAlpha()} v0={(t.mesh != null && t.mesh.colors32.Length > 0 ? t.mesh.colors32[0].ToString() + " " + t.mesh.colors32[t.mesh.colors32.Length - 1] : "-")} comps={comps}");
            }
        }

        static readonly bool traceBuild = Environment.GetEnvironmentVariable("U360_TRACE_BUILD") == "1";
        static List<string> inspectIds;

        // U360_DEBUG_EQUIP=frame:Id,Id,...[:drawer Id,Id]: those charms equipped (and put in drawers) then, as buying them
        // does (PowerupScript.Equip / PutInDrawer); "all" equips every charm the game has (a late run's room)
        static readonly string debugEquip = Environment.GetEnvironmentVariable("U360_DEBUG_EQUIP");
        // U360_DEBUG_DIE=frame: the run lost then (GameplayMaster.DieTry, the trapdoor's fall): its results screen, then
        // after it closes, the game's restart of the room (a PC/host_native check of the restart's wait)
        // U360_DEBUG_DIE=frame[:step]: the death's first step (GameplayMaster.DeathStep; startFalling by default, the quick
        // fall; lookAtTrapdoor or lookAtAtm as a lost run's)
        static readonly int debugDieAt = int.TryParse((Environment.GetEnvironmentVariable("U360_DEBUG_DIE") ?? "").Split(':')[0], out int dd) ? dd : 0;
        static readonly GameplayMaster.DeathStep debugDieStep = (Environment.GetEnvironmentVariable("U360_DEBUG_DIE") ?? "").Split(':') is var dds && dds.Length > 1
            && Enum.TryParse<GameplayMaster.DeathStep>(dds[1], out var dst) ? dst : GameplayMaster.DeathStep.startFalling;
        // U360_DEBUG_DIE_EVERY=frames: lost again that many frames after each death (tried each frame until the new run
        // takes it): several restarts of the room in one run (rp18's memory over runs)
        static readonly int debugDieEvery = int.TryParse(Environment.GetEnvironmentVariable("U360_DEBUG_DIE_EVERY"), out int de) ? de : 0;
        static int debugDieNext = -1;
        static readonly List<int> debugDieMade = new List<int>();
        // U360_DEBUG_PAUSE_AT=frame,frame,...: held U360_DEBUG_DIE_PAUSE seconds (30 by default) at those frames, after a
        // full collection, a PAUSE line naming the process: heap dumps within one run (rp19's growth over a run)
        static readonly int[] debugPauseAt = Array.ConvertAll((Environment.GetEnvironmentVariable("U360_DEBUG_PAUSE_AT") ?? "")
            .Split(',', StringSplitOptions.RemoveEmptyEntries), int.Parse);
        // U360_DEBUG_SAVE_EVERY=frames: the game saved (Data.SaveGame, as its round ends and slot starts do) that often from
        // frame 1500: the console's 143 saves of a session, each ~1 MB of large strings (rp19's memory between full GCs)
        static readonly int debugSaveEvery = int.TryParse(Environment.GetEnvironmentVariable("U360_DEBUG_SAVE_EVERY"), out int dse) ? dse : 0;
        // U360_DEBUG_RESTOCK=f,f: the store restocked at those frames as a reroll does (and saved after it)
        static readonly int[] debugRestockAt = Array.ConvertAll((Environment.GetEnvironmentVariable("U360_DEBUG_RESTOCK") ?? "")
            .Split(',', StringSplitOptions.RemoveEmptyEntries), int.Parse);
        // U360_DEBUG_PHONE_SKIP=f,f: at those frames a red call picked up and left without an ability, then the deadline's
        // end (PhoneScript.ResetForDeadline, as the game runs it): the chastity belt's count and text after it (rp22)
        static readonly int[] debugPhoneSkipAt = Array.ConvertAll((Environment.GetEnvironmentVariable("U360_DEBUG_PHONE_SKIP") ?? "")
            .Split(',', StringSplitOptions.RemoveEmptyEntries), int.Parse);
        static string DescribeInspected(PowerupScript p) { Strings.SetTemporaryInspectedPowerup(p); return p.DescriptionGet(false, false, false, 0f); }
        static void DebugEquip(int f)
        {
            if (Array.IndexOf(debugPhoneSkipAt, f) >= 0 && GameplayData.Instance != null)
            {
                try
                {
                    var gd = GameplayData.Instance;
                    gd._phone_lastAbilityCategory = AbilityScript.Category.evil;
                    gd._phone_abilityAlreadyPickedUp = false;
                    PhoneScript.ResetForDeadline();
                    var belt = PowerupScript.GetPowerup_Quick(PowerupScript.Identifier.ChastityBelt);
                    Console.WriteLine($"PHONESKIP frame {f}: evil skips {gd.phoneEasyCounter_SkippedCalls_Evil}, belt bonus {PowerupScript.ChastityBelt_MultiplierBonusGet(false)} "
                        + $"(equipped {PowerupScript.ChastityBelt_MultiplierBonusGet(true)}); text: {(belt == null ? "-" : DescribeInspected(belt))}");
                }
                catch (Exception e) { Console.WriteLine($"PHONESKIP frame {f}: {e.GetType().Name}: {e.Message}"); }
            }
            if (Array.IndexOf(debugRestockAt, f) >= 0 && GameplayMaster.instance != null)
            {
                try
                {
                    StoreCapsuleScript.Restock(false, true, null, false, true);
                    Console.WriteLine($"RESTOCK frame {f}: " + string.Join(", ", System.Linq.Enumerable.Select(StoreCapsuleScript.storePowerups, p => p == null ? "-" : p.identifier.ToString())));
                }
                catch (Exception e) { Console.WriteLine($"RESTOCK frame {f}: {e.GetType().Name}: {e.Message}"); }
            }
            if (debugSaveEvery > 0 && f >= 1500 && f % debugSaveEvery == 0 && GameplayMaster.instance != null)
                _ = Panik.Data.SaveGame(Panik.Data.GameSavingReason.debug);
            if (Array.IndexOf(debugPauseAt, f) >= 0)
            {
                GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
                int secs = int.TryParse(Environment.GetEnvironmentVariable("U360_DEBUG_DIE_PAUSE"), out int ps) && ps > 0 ? ps : 30;
                Console.WriteLine($"PAUSE {Environment.ProcessId} frame {f} heap {GC.GetTotalMemory(false) >> 20} MB");
                Console.Out.Flush();
                System.Threading.Thread.Sleep(secs * 1000);
            }
            if (debugDieNext < 0) debugDieNext = debugDieAt;
            if (debugDieAt > 0 && (f == debugDieNext || (debugDieEvery > 0 && f > debugDieNext)) && GameplayMaster.instance != null)
            {
                bool died = GameplayMaster.instance.DieTry(debugDieStep, false);
                if (f == debugDieNext || died) Console.WriteLine($"DIE frame {f}: {died}; meshes made {MeshData.Made}, alive {MeshData.TracedAlive()}, run-time textures {RuntimePixels.Made}, heap {GC.GetTotalMemory(false) >> 20} MB");
                if (died && debugDieEvery > 0) debugDieNext = f + debugDieEvery;
                if (died)
                {
                    // U360_TRACE_MESHDATA=2: the mesh data made in the run before last still alive, by where they were made
                    debugDieMade.Add(MeshData.Made);
                    // U360_DEBUG_DIE_PAUSE=seconds: held after each death's count (a heap dump taken meanwhile)
                    if (int.TryParse(Environment.GetEnvironmentVariable("U360_DEBUG_DIE_PAUSE"), out int pause) && pause > 0)
                    {
                        Console.WriteLine($"PAUSE {Environment.ProcessId} death {debugDieMade.Count}");
                        Console.Out.Flush();
                        System.Threading.Thread.Sleep(pause * 1000);
                    }
                    int k = debugDieMade.Count;
                    if (k >= 3 && MeshData.TracedWhere != null)
                        Console.WriteLine($"SURVIVORS of the run before last (ids {debugDieMade[k - 3]}-{debugDieMade[k - 2]}):\n{MeshData.TracedSurvivors(debugDieMade[k - 3], debugDieMade[k - 2])}");
                }
            }
            // U360_DEBUG_NEAR=x,y,z,r@frame: the live renderers whose world bounds come within r of that point then (name, path,
            // bounds, materials and their shaders, main textures, queues): what lies on the desk polaroid (rp15)
            var near = Environment.GetEnvironmentVariable("U360_DEBUG_NEAR");
            if (near != null && near.Split('@') is var np && np.Length == 2 && int.TryParse(np[1], out int nearAt) && f == nearAt)
            {
                var c = np[0].Split(',');
                var inv = System.Globalization.CultureInfo.InvariantCulture;
                var pt = new UnityEngine.Vector3(float.Parse(c[0], inv), float.Parse(c[1], inv), float.Parse(c[2], inv));
                float rad = float.Parse(c[3], inv);
                foreach (var g in Typed.GameObjects)
                {
                    if (g.IsAsset || !g.ActiveInHierarchy || !(g.Managed is UnityEngine.GameObject go)) continue;
                    foreach (var rr in go.GetComponents<UnityEngine.Renderer>())
                    {
                        var b = rr.bounds;
                        if (b.SqrDistance(pt) > rad * rad) continue;
                        string path = g.Name;
                        for (var t = g.Transform.Parent; t != null; t = t.Parent) path = t.GameObject.Name + "/" + path;
                        var mats = string.Join("; ", System.Linq.Enumerable.Select(rr.sharedMaterials, m => m == null ? "null" : $"{m.name} [{m.shader?.name}] q{m.renderQueue} tex {(m.HasProperty("_MainTex") ? m.mainTexture?.name : "-")}"));
                        Console.WriteLine($"NEAR {rr.GetType().Name} {path} enabled={rr.enabled} layer={go.layer} bounds {b.min.x:0.000},{b.min.y:0.0000},{b.min.z:0.000} .. {b.max.x:0.000},{b.max.y:0.0000},{b.max.z:0.000}: {mats}");
                        var nmf = go.GetComponent<UnityEngine.MeshFilter>();
                        var nmd = nmf != null && nmf.sharedMesh != null ? Unity360.Engine.MeshData.Of(nmf.sharedMesh) : null;
                        if (nmd != null && nmd.Uv[0] != null && nmd.Uv[0].Length > 0)
                        {
                            float u0 = float.MaxValue, u1 = float.MinValue, v0 = float.MaxValue, v1 = float.MinValue;
                            foreach (var uv in nmd.Uv[0]) { u0 = Math.Min(u0, uv.x); u1 = Math.Max(u1, uv.x); v0 = Math.Min(v0, uv.y); v1 = Math.Max(v1, uv.y); }
                            var m0 = rr.sharedMaterial;
                            Console.WriteLine($"NEAR   mesh {nmf.sharedMesh.name}: {nmd.Vertices.Length} vertices, uv {u0:0.###}..{u1:0.###} x {v0:0.###}..{v1:0.###}; tiling {m0?.mainTextureScale} offset {m0?.mainTextureOffset}; texture wrap {m0?.mainTexture?.wrapMode} filter {m0?.mainTexture?.filterMode}");
                        }
                    }
                }
            }
            // U360_DEBUG_FIELDS=TypeName@frame: every live script of that class, its fields' values then
            var dfields = Environment.GetEnvironmentVariable("U360_DEBUG_FIELDS");
            if (dfields != null && dfields.Split('@') is var dfp && dfp.Length == 2 && int.TryParse(dfp[1], out int dfAt) && f == dfAt)
                foreach (var g in Typed.GameObjects)
                {
                    if (g.IsAsset || !(g.Managed is UnityEngine.GameObject go)) continue;
                    foreach (var mb in go.GetComponents<UnityEngine.MonoBehaviour>())
                    {
                        if (mb == null || mb.GetType().Name != dfp[0]) continue;
                        var sbf = new System.Text.StringBuilder($"FIELDS {g.Name} {dfp[0]} enabled={mb.enabled}:");
                        foreach (var fi in mb.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                            if (fi.FieldType.IsPrimitive || fi.FieldType.IsEnum) sbf.Append(' ').Append(fi.Name).Append('=').Append(fi.GetValue(mb));
                        Console.WriteLine(sbf.ToString());
                    }
                }
            // U360_DEBUG_FACING=frame: every live mesh renderer drawn with a built-in shader (not PSXEffects, sprites, UI,
            // text): its first triangle's world normal (cross of its edges as wound), to tell faces Unity's Cull Back hides
            if (int.TryParse(Environment.GetEnvironmentVariable("U360_DEBUG_FACING"), out int facingAt) && f == facingAt)
            {
                foreach (var g in Typed.GameObjects)
                {
                    if (g.IsAsset || !g.ActiveInHierarchy || !(g.Managed is UnityEngine.GameObject go)) continue;
                    var mr = go.GetComponent<UnityEngine.MeshRenderer>();
                    var mf = go.GetComponent<UnityEngine.MeshFilter>();
                    if (mr == null || mf == null || mf.sharedMesh == null) continue;
                    var sh = mr.sharedMaterial != null && mr.sharedMaterial.shader != null ? mr.sharedMaterial.shader.name : "";
                    if (sh.StartsWith("PSXEffects") || sh.StartsWith("Sprites") || sh.StartsWith("UI/") || sh.StartsWith("TextMeshPro")) continue;
                    var md = Unity360.Engine.MeshData.Of(mf.sharedMesh);
                    if (md == null || md.SubMeshes.Count == 0 || md.SubMeshes[0].Length < 3) continue;
                    var tri = md.SubMeshes[0];
                    var w = go.transform.localToWorldMatrix;
                    var p0 = w.MultiplyPoint3x4(md.Vertices[tri[0]]); var p1 = w.MultiplyPoint3x4(md.Vertices[tri[1]]); var p2 = w.MultiplyPoint3x4(md.Vertices[tri[2]]);
                    var n = UnityEngine.Vector3.Cross(p1 - p0, p2 - p0).normalized;
                    string path = g.Name;
                    for (var t = g.Transform.Parent; t != null; t = t.Parent) path = t.GameObject.Name + "/" + path;
                    Console.WriteLine($"FACING {path} [{sh}] {mr.sharedMaterial?.name} enabled={mr.enabled} first triangle's normal {n.x:0.00},{n.y:0.00},{n.z:0.00} at {p0.x:0.00},{p0.y:0.000},{p0.z:0.00}");
                }
            }
            // U360_DEBUG_TRIGGER=frame:Id[,Id...]: those charms' trigger animations then (PowerupTriggerAnimController, as a
            // charm that triggers in slot play: it slides in from the right): rp15's check of the off-screen animator skip
            var trig = Environment.GetEnvironmentVariable("U360_DEBUG_TRIGGER");
            if (trig != null && trig.Split(':') is var tp && tp.Length == 2 && int.TryParse(tp[0], out int trAt) && f == trAt && PowerupTriggerAnimController.instance != null)
                foreach (var nm in tp[1].Split(','))
                    if (Enum.TryParse<PowerupScript.Identifier>(nm, out var tid) && PowerupScript.GetPowerup_Quick(tid) is PowerupScript pw)
                    {
                        PowerupTriggerAnimController.AddAnimation(pw, RunModifierScript.Identifier.defaultModifier, PowerupTriggerAnimController.AnimationCapsule.AnimationKind.normalTrigger);
                        Console.WriteLine($"TRIGGER frame {f}: {tid}");
                    }
            if (debugEquip == null || !(debugEquip.Split(':') is var eqp) || eqp.Length < 2 || !int.TryParse(eqp[0], out int eqAt) || f != eqAt) return;
            var ids = new List<PowerupScript.Identifier>();
            if (eqp[1] == "all")
                foreach (PowerupScript.Identifier id in Enum.GetValues(typeof(PowerupScript.Identifier))) { if (id != PowerupScript.Identifier.undefined) ids.Add(id); }
            else
                foreach (var nm in eqp[1].Split(',')) if (Enum.TryParse<PowerupScript.Identifier>(nm, out var id)) ids.Add(id);
            int ok = 0;
            foreach (var id in ids)
            {
                PowerupScript.EquipFlag_IgnoreSpaceCondition();
                bool r = false;
                try { r = PowerupScript.Equip(id, false, false); } catch (Exception e) { Console.WriteLine($"EQUIP {id}: {e.GetType().Name}"); }
                if (r) ok++;
                if (eqp[1] != "all") Console.WriteLine($"EQUIP {id}: {r}");
            }
            Console.WriteLine($"EQUIP frame {f}: {ok} of {ids.Count} equipped");
            if (eqp.Length > 2)
                foreach (var nm in eqp[2].Split(','))
                    if (Enum.TryParse<PowerupScript.Identifier>(nm, out var did)) Console.WriteLine($"DRAWER {did}: {PowerupScript.PutInDrawer(did, false)}");
        }

        static void DebugInspect(int f)
        {
            // U360_DEBUG_INSPECT=frame[:Id,Id,...]: from that frame, every 12 frames the inspector shows the next charm's name and
            // description as hovering a store box does (InspectorScript.Open_AsPowerup), timed: the store's browsing (rp15)
            var dinsp = Environment.GetEnvironmentVariable("U360_DEBUG_INSPECT");
            if (dinsp != null && InspectorScript.instance != null)
            {
                var dp = dinsp.Split(':');
                // U360_DEBUG_INSPECT_GAP=n: closed at each step and opened n frames later, as moving between the store's
                // boxes does (StoreAutoEnableCheck closes on the frame the hovered box changes, opens on a later one)
                int gap = int.TryParse(Environment.GetEnvironmentVariable("U360_DEBUG_INSPECT_GAP"), out int dg) ? dg : 0;
                // U360_DEBUG_INSPECT_LIST=1: the charms whose descriptions hold pattern icons, listed at the first step
                if (Environment.GetEnvironmentVariable("U360_DEBUG_INSPECT_LIST") == "1" && int.TryParse(dp[0], out int dl) && f == dl)
                    foreach (PowerupScript.Identifier pid in Enum.GetValues(typeof(PowerupScript.Identifier)))
                        if (PowerupScript.GetPowerup_Quick(pid) is PowerupScript pp && pp.DescriptionGet(true, false, true, 5f) is string pd && pd.Contains("sprite name=\"Pt", StringComparison.Ordinal))
                            Console.WriteLine($"INSPECT pattern icons: {pid}");
                if (Environment.GetEnvironmentVariable("U360_DEBUG_INSPECT_LIST") == "1" && int.TryParse(dp[0], out int dl2) && f == dl2)
                {
                    RenderList.SpriteAssetKept = ConsoleHost.GameIconSprites;
                    Console.WriteLine($"INSPECT sprite sheets: {RenderList.DebugSpriteSheets()}");
                }
                if (Environment.GetEnvironmentVariable("U360_DEBUG_INSPECT_SUBS") == "1") InspectSubsTrace(f, "before");
                if (gap > 0 && int.TryParse(dp[0], out int diAt0) && f >= diAt0 && (f - diAt0) % 12 == 0)
                {
                    InspectorScript.Close();
                    Console.WriteLine($"INSPECT frame {f}: closed");
                    if (Environment.GetEnvironmentVariable("U360_DEBUG_INSPECT_SUBS") == "1") InspectSubsTrace(f, "after close");
                    return;
                }
                if (int.TryParse(dp[0], out int diAt) && f >= diAt + gap && (f - diAt - gap) % 12 == 0)
                {
                    inspectIds ??= dp.Length > 1 ? new List<string>(dp[1].Split(',')) : new List<string> { "LuckyCat", "Ankh", "HorseShoe", "FortuneCookie", "Stonks", "Calendar", "Wallet" };
                    var nm = inspectIds[((f - diAt) / 12) % inspectIds.Count];
                    if (Enum.TryParse<PowerupScript.Identifier>(nm, out var iid) && PowerupScript.GetPowerup_Quick(iid) is PowerupScript ip)
                    {
                        long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
                        string desc = ip.DescriptionGet(true, false, true, 5f);
                        long t1 = System.Diagnostics.Stopwatch.GetTimestamp();
                        InspectorScript.Close();
                        InspectorScript.Open_AsPowerup(ip);
                        // U360_DEBUG_INSPECT_REPEAT=n: closed and opened n more times (a profile of the open alone)
                        if (int.TryParse(Environment.GetEnvironmentVariable("U360_DEBUG_INSPECT_REPEAT"), out int rep))
                            for (int r = 0; r < rep; r++) { InspectorScript.Close(); InspectorScript.Open_AsPowerup(ip); }
                        if (Environment.GetEnvironmentVariable("U360_DEBUG_INSPECT_SUBS") == "1") InspectSubsTrace(f, "after open");
                        long t2 = System.Diagnostics.Stopwatch.GetTimestamp();
                        double k = 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                        Console.WriteLine($"INSPECT frame {f} {nm}: description {desc?.Length ?? 0} characters in {(t1 - t0) * k:0.00} ms, open {(t2 - t1) * k:0.00} ms");
                    }
                }
            }
        }

        // U360_DEBUG_INSPECT_SUBS=1: the inspector texts' canvas renderers (the text's and its sprite sub-meshes') each frame
        static void InspectSubsTrace(int f, string when)
        {
            var ins = InspectorScript.instance;
            if (ins == null) return;
            var sb = new System.Text.StringBuilder($"SUBS f{f} {when} open={InspectorScript.IsEnabled()}:");
            foreach (var t in new TMPro.TextMeshProUGUI[] { ins.titleText, ins.descriptionText })
            {
                if (t == null) continue;
                foreach (var cr in t.GetComponentsInChildren<UnityEngine.CanvasRenderer>(true))
                {
                    var n = Unity360.Engine.Objects.Of(cr) as Unity360.Engine.NCanvasRenderer;
                    sb.Append($" [{cr.gameObject.name} act={cr.gameObject.activeInHierarchy} verts={n?.Mesh?.Vertices.Length ?? -1} mats={n?.Materials.Length ?? -1}");
                    foreach (var mb in cr.GetComponents<UnityEngine.MonoBehaviour>())
                        if (Unity360.Engine.Objects.Of(mb) is Unity360.Engine.NBehaviour nb)
                            sb.Append($" {mb.GetType().Name}:aw={nb.Awoken},en={nb.Enabled},dis={(nb.Messages?.OnDisable != null ? nb.Messages.OnDisable.DeclaringType.Name : "none")}");
                    sb.Append("]");
                }
            }
            Console.WriteLine(sb.ToString());
        }

        static void DebugGamble(int f)
        {
            if (f == gambleAt && GameplayMaster.instance != null && Environment.GetEnvironmentVariable("U360_DEBUG_GAMBLE_MENU") == "1")
            {
                GameplayMaster.instance.FCall_SlotMachineTurnOnTry();   // the "How many spins?" menu, as the slot's button opens it
                Console.WriteLine($"GAMBLE frame {f}: bet menu");
                return;
            }
            if (f == gambleAt && GameplayMaster.instance != null)
            {
                typeof(GameplayMaster).GetMethod("_GotoGambling_Free", BindingFlags.Instance | BindingFlags.NonPublic)?.Invoke(GameplayMaster.instance, null);
                Console.WriteLine($"GAMBLE frame {f}: phase {GameplayMaster.GetGamePhase()}");
            }
            // U360_DEBUG_GAMBLE_EVERY=n: a spin every n frames (600 by default); 0: as soon as the machine stands idle (as the
            // auto mode plays). U360_DEBUG_LUCK=n: the game's own ForceNextLuck_Set(n) before each such spin, n of the 15
            // places given one symbol (15: a jackpot each spin; the PC check of pattern-heavy spins with many charms)
            bool spinNow = f > gambleAt && SlotMachineScript.instance != null && (gambleEvery > 0
                ? (f - gambleAt) % gambleEvery == 120 % gambleEvery
                : f - gambleAt >= 120 && SlotMachineScript.StateGet() == SlotMachineScript.State.idle && !SlotMachineScript.IsSpinning());
            if (spinNow)
            {
                if (debugLuck > 0) SlotMachineScript.instance.ForceNextLuck_Set(debugLuck);
                // after the bet menu, the lever's own path (it uses up a spin, so the round ends as in play)
                if (Environment.GetEnvironmentVariable("U360_DEBUG_GAMBLE_MENU") == "1") GameplayMaster.instance?.FCall_SlotSpinTry(false);
                else SlotMachineScript.instance.Spin();
                Console.WriteLine($"GAMBLE frame {f}: spin{(debugLuck > 0 ? " luck " + debugLuck : "")}");
            }
            // U360_DEBUG_TOTAL=n: the TOTAL screen n frames after the gamble starts (shown by the game for multi-pattern wins)
            if (int.TryParse(Environment.GetEnvironmentVariable("U360_DEBUG_TOTAL"), out int totalAt) && f == gambleAt + totalAt && SlotMachineScript.instance != null)
                typeof(SlotMachineScript).GetMethod("SpinWinSetText", BindingFlags.Instance | BindingFlags.NonPublic)?.Invoke(SlotMachineScript.instance, new object[] { new System.Numerics.BigInteger(6) });
            bool total = SlotMachineScript.instance != null && SlotMachineScript.instance.IsSpinWinTextPlaying();
            if (total != gambleTotal) Console.WriteLine($"GAMBLE frame {f}: TOTAL screen {(total ? "on" : "off")}");
            gambleTotal = total;
        }
        static bool gambleTotal;
        static readonly int gambleEvery = int.TryParse(Environment.GetEnvironmentVariable("U360_DEBUG_GAMBLE_EVERY"), out int ge) && ge >= 0 ? ge : 600;
        static readonly int debugLuck = int.TryParse(Environment.GetEnvironmentVariable("U360_DEBUG_LUCK"), out int dl) ? dl : 0;
        static FieldInfo ticketsPhaseField;
        static string lastTicketsPhase;
        static void TracePhase(int f)
        {
            var ph = GameplayMaster.GetGamePhase();
            if (ph != lastPhase) { Console.WriteLine($"PHASE frame {f}: {ph}; coins {GameplayData.CoinsGet()} deposit {GameplayData.DepositGet()} interest {GameplayData.InterestEarnedGet()} tickets {GameplayData.CloverTicketsGet()} debt missing {GameplayData.DebtMissingGet()}"); lastPhase = ph; }
            // the slot's state as it changes, with the run's numbers (PC checks of the gameplay options' effects)
            if (SlotMachineScript.instance != null)
            {
                var st = SlotMachineScript.StateGet();
                if (st != lastSlotState)
                {
                    Console.WriteLine($"SLOT frame {f}: {st}; coins {GameplayData.CoinsGet()} spins left {GameplayData.SpinsLeftGet()} interest {GameplayData.InterestEarnedGet()} deposit {GameplayData.DepositGet()} debt missing {GameplayData.DebtMissingGet()}; menu {DiegeticMenuController.ActiveMenu?.name} of {(typeof(DiegeticMenuController).GetField("stack", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)?.GetValue(null) as System.Collections.ICollection)?.Count}");
                    lastSlotState = st;
                }
            }
            // the round end's interest and tickets scene, step by step
            if (GameplayMaster.instance != null)
            {
                ticketsPhaseField ??= typeof(GameplayMaster).GetField("interestsAndTicketsPhase", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                string tp = ticketsPhaseField?.GetValue(GameplayMaster.instance)?.ToString();
                if (tp != lastTicketsPhase)
                {
                    Console.WriteLine($"TICKETS frame {f}: {tp}; camera {CameraController.GetPositionKind()} coins {GameplayData.CoinsGet()} interest {GameplayData.InterestEarnedGet()} tickets {GameplayData.CloverTicketsGet()}");
                    lastTicketsPhase = tp;
                }
            }
            if (f % 60 == 0 && PlayerScript.instanceP1 != null)
                Console.WriteLine($"PLAYER frame {f}: pos={PlayerScript.instanceP1.transform.position} phase={ph} rays={Physics3D.Rays} cached={Physics3D.RaysCached}");
        }
        static string audioOut;

        /// <summary>Debug report: time scale and every live Animator's state.</summary>
        static void DumpState(int frame)
        {
            Console.WriteLine($"DUMP frame {frame} scene={Unity360.Engine.Scenes.Active?.Name} timeScale={UnityEngine.Time.timeScale} dt={UnityEngine.Time.deltaTime}");
            // Every live coroutine: owner, iterator, its state number and what it waits on.
            foreach (var c in Coroutines.Live)
            {
                if (c.Done) continue;
                var it = c.Routine;
                var st = it.GetType().GetField("<>1__state", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
                Console.WriteLine($"  COROUTINE {c.Owner?.Name} {it.GetType().FullName} state={st?.GetValue(it)} waiting={c.Waiting?.GetType().Name ?? "null"}");
            }
            if (inspect != null && inspect.StartsWith("ui:"))
            {
                string want = inspect.Substring(3);
                foreach (var g in Typed.GameObjects)
                {
                    if (g.IsAsset || g.Name != want) continue;
                    var go = (UnityEngine.GameObject)g.Managed;
                    var img = go.GetComponent<UnityEngine.UI.Image>();
                    var raw = go.GetComponent<UnityEngine.UI.RawImage>();
                    if (img != null)
                        Console.WriteLine($"  UI {want}: Image sprite={(img.sprite == null ? "null" : img.sprite.name)} type={img.type} outer={(img.sprite != null ? UnityEngine.Sprites.DataUtility.GetOuterUV(img.sprite).ToString() : "-")} rect={(img.sprite != null ? img.sprite.rect.ToString() : "-")} texRect={(img.sprite != null ? img.sprite.textureRect.ToString() : "-")} tex={img.mainTexture?.name} {img.mainTexture?.width}x{img.mainTexture?.height} texel={img.mainTexture?.texelSize}");
                    if (raw != null)
                        Console.WriteLine($"  UI {want}: RawImage tex={raw.texture?.name} uvRect={raw.uvRect} texel={raw.texture?.texelSize} size={raw.texture?.width}x{raw.texture?.height}");
                }
            }
            if (inspect == "ppv2")
            {
                // Every post-process volume's profile: its effects, whether they're on, and their parameters' values.
                const BindingFlags all = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                foreach (var g in Typed.GameObjects)
                {
                    if (g.IsAsset) continue;
                    foreach (var c in g.Components)
                    {
                        if (!(c is NBehaviour nb && nb.Managed is UnityEngine.Rendering.PostProcessing.PostProcessVolume vol)) continue;
                        var prof = vol.sharedProfile;
                        Console.WriteLine($"  VOLUME {g.Name} active={g.ActiveInHierarchy} enabled={nb.Enabled} global={vol.isGlobal} weight={vol.weight} profile={prof?.name}");
                        if (prof == null) continue;
                        foreach (var st in prof.settings)
                        {
                            var sb = new System.Text.StringBuilder();
                            foreach (var fi in st.GetType().GetFields(all))
                            {
                                var v = fi.GetValue(st);
                                if (v is UnityEngine.Rendering.PostProcessing.ParameterOverride po)
                                {
                                    var val = po.GetType().GetField("value", all)?.GetValue(po);
                                    sb.Append($" {fi.Name}={(po.overrideState ? "" : "(default)")}{val}");
                                }
                            }
                            Console.WriteLine($"    {st.GetType().Name} active={st.active}:{sb}");
                        }
                    }
                }
                return;
            }
            if (inspect != null && inspect.StartsWith("tmp:"))
            {
                // Every live TextMesh Pro text holding the given words: its path, text and sprite asset, and the
                // canvas renderers under it (the sprite sub-meshes): mesh, material, texture, alpha.
                string want = inspect.Substring(4);
                string PathOf(NGameObject g) { string p = g.Name; for (var t = g.Transform.Parent; t != null; t = t.Parent) p = t.GameObject.Name + "/" + p; return p; }
                foreach (var g in Typed.GameObjects)
                {
                    if (g.IsAsset) continue;
                    foreach (var c in g.Components)
                    {
                        if (!(c is NBehaviour nb && nb.Managed is TMPro.TMP_Text tx) || tx.text == null || !tx.text.Contains(want)) continue;
                        Console.WriteLine($"  TMP {PathOf(g)} {tx.GetType().Name} active={g.ActiveInHierarchy} text=\"{tx.text}\" font={tx.font?.name} spriteAsset={tx.spriteAsset?.name} size={tx.fontSize} color={tx.color}");
                        void Walk(NTransform t, string ind)
                        {
                            foreach (var cc in t.GameObject.Components)
                                if (cc is NCanvasRenderer cr)
                                    Console.WriteLine($"{ind}{t.GameObject.Name} active={t.GameObject.ActiveInHierarchy} CR mesh={(cr.Mesh == null ? "none" : cr.Mesh.Vertices.Length + " verts")} materials={cr.Materials.Length} mat0={(cr.Materials.Length > 0 ? cr.Materials[0]?.name : "-")} tex={cr.Texture?.name} alpha={cr.InheritedAlpha} color={cr.Color} pos={t.Position} local={t.LocalPosition} scale={t.LocalScale}"
                                        + (t is NRectTransform rt2 ? $" aMin={rt2.AnchorMin} aMax={rt2.AnchorMax} pivot={rt2.Pivot} size={rt2.SizeDelta} anch={rt2.AnchoredPosition} rect={rt2.Rect}" : " (Transform)"));
                                else if (cc is NBehaviour b2 && b2.Managed != null && !(b2.Managed is TMPro.TMP_Text))
                                    Console.WriteLine($"{ind}{t.GameObject.Name} {b2.Managed.GetType().Name}{(b2.Enabled ? "" : " (off)")}");
                            foreach (var ch in t.Children) Walk(ch, ind + "  ");
                        }
                        Walk(g.Transform, "    ");
                    }
                }
                return;
            }
            if (inspect != null && inspect.StartsWith("tree:"))
            {
                // tree:NAME: the first live GameObject of that name and everything under it: active, layer, position and
                // what draws (images, raw images, texts, sprite renderers, canvases)
                string want = inspect.Substring(5);
                NGameObject root = null;
                foreach (var g in Typed.GameObjects) if (!g.IsAsset && g.Name == want) { root = g; if (g.ActiveInHierarchy) break; }
                if (want == "@slot" && SlotMachineScript.instance?.slotMachineCanvas != null)   // the slot screen's canvas
                    root = Objects.Of(SlotMachineScript.instance.slotMachineCanvas.gameObject) as NGameObject;
                if (want == "@slotroot" && SlotMachineScript.instance != null) root = Objects.Of(SlotMachineScript.instance.gameObject) as NGameObject;
                void Node(NTransform t, string ind)
                {
                    var g = t.GameObject;
                    var sb = new System.Text.StringBuilder($"{ind}{g.Name} {(g.ActiveSelf ? "" : "(off) ")}layer={g.Layer} pos={t.Position} scale={t.LocalScale}");
                    foreach (var c in g.Components)
                    {
                        if (c.Managed is UnityEngine.UI.Image im) sb.Append($" [Image {(im.enabled ? "" : "off ")}sprite={(im.sprite == null ? "(null)" : "'" + im.sprite.name + "'")} type={im.type} color={im.color} mat={im.material?.name}]");
                        else if (c.Managed is UnityEngine.UI.RawImage ri) sb.Append($" [RawImage {(ri.enabled ? "" : "off ")}tex={ri.texture?.name} uv={ri.uvRect} color={ri.color}]");
                        else if (c.Managed is TMPro.TMP_Text tx) sb.Append($" [{tx.GetType().Name} {(tx.enabled ? "" : "off ")}\"{(tx.text ?? "").Replace('\n', ' ')}\" mat={tx.fontSharedMaterial?.name}]");
                        else if (c.Managed is UnityEngine.SpriteRenderer sr) sb.Append($" [SpriteRenderer {(sr.enabled ? "" : "off ")}sprite={(sr.sprite == null ? "(null)" : "'" + sr.sprite.name + "' " + (Objects.Of(sr.sprite) as NAsset)?.Source?.PathId)} color={sr.color} order={sr.sortingOrder} mat={sr.sharedMaterial?.name}]");
                        else if (c.Managed is UnityEngine.Canvas cv) sb.Append($" [Canvas {cv.renderMode} order={cv.sortingOrder} override={cv.overrideSorting}]");
                        else if (c.Managed is UnityEngine.UI.Mask mk) sb.Append($" [Mask show={mk.showMaskGraphic}]");
                        else if (c.Managed is UnityEngine.MeshRenderer mr) sb.Append($" [MeshRenderer {(mr.enabled ? "" : "off ")}mats={string.Join(",", System.Linq.Enumerable.Select(mr.sharedMaterials, m => m?.name + "/" + m?.renderQueue))}]");
                        else if (c.Managed is UnityEngine.MeshFilter mf) sb.Append($" [MeshFilter {mf.sharedMesh?.name} subs={mf.sharedMesh?.subMeshCount} verts={mf.sharedMesh?.vertexCount}]");
                        else if (c.Managed is UnityEngine.SkinnedMeshRenderer smr) sb.Append($" [Skinned {(smr.enabled ? "" : "off ")}mat={smr.sharedMaterial?.name}]");
                        else if (c.Managed is UnityEngine.Renderer orr) sb.Append($" [{orr.GetType().Name} {(orr.enabled ? "" : "off ")}mat={orr.sharedMaterial?.name}]");
                        else if (c.Managed != null && !(c.Managed is UnityEngine.Transform) && !(c.Managed is UnityEngine.CanvasRenderer)) sb.Append($" [{c.Managed.GetType().Name}]");
                    }
                    Console.WriteLine(sb.ToString());
                    foreach (var ch in t.Children) Node(ch, ind + "  ");
                }
                if (root == null) Console.WriteLine("  TREE no " + want); else Node(root.Transform, "  ");
                return;
            }
            if (inspect != null && inspect.StartsWith("comp:"))
            {
                // comp:TypeName: every live component of that script type and its fields (public and private)
                string want = inspect.Substring(5);
                const System.Reflection.BindingFlags anyf = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
                foreach (var g in Typed.GameObjects)
                {
                    if (g.IsAsset) continue;
                    foreach (var c in g.Components)
                    {
                        if (c.Managed == null || c.Managed.GetType().Name != want) continue;
                        var sb = new System.Text.StringBuilder($"  COMP {g.Name} active={g.ActiveInHierarchy}:");
                        foreach (var fi in c.Managed.GetType().GetFields(anyf))
                        {
                            object v; try { v = fi.GetValue(c.Managed); } catch { v = "?"; }
                            string vs = v is System.Collections.IList l && !(v is string) ? $"[{l.Count}]" : v?.ToString() ?? "null";
                            if (vs.Length > 80) vs = vs.Substring(0, 80);
                            sb.Append(' ').Append(fi.Name).Append('=').Append(vs);
                        }
                        Console.WriteLine(sb.ToString());
                    }
                }
                return;
            }
            if (inspect == "slottext" && SlotMachineScript.instance != null)
            {
                // the slot machine's texts (the LED top line, the spin total, the score pop-ups): font, material and its SDF settings
                var sm = SlotMachineScript.instance;
                var list = new List<(string, TMPro.TextMeshProUGUI)> { ("ledTextTop", sm.ledTextTop), ("textSpinWin", sm.textSpinWin), ("templateSlotScoreText", sm.templateSlotScoreText) };
                foreach (var st in sm.scoreTextsActive) list.Add(("scoreTextActive", st));
                foreach (var (label, tx) in list)
                {
                    if (tx == null) { Console.WriteLine($"  SLOTTEXT {label}: null"); continue; }
                    var m = tx.fontSharedMaterial;
                    var ms = m != null ? MaterialState.Of(m) : null;
                    var sb = new System.Text.StringBuilder($"  SLOTTEXT {label} go={tx.gameObject.name} active={tx.gameObject.activeInHierarchy} text=\"{tx.text}\" font={tx.font?.name} size={tx.fontSize} color={tx.color} material={m?.name} shader={m?.shader?.name}");
                    if (ms != null)
                    {
                        sb.Append(" keywords=[" + string.Join(" ", ms.Keywords) + "]");
                        foreach (var kv in ms.Vectors) sb.Append($" {ShaderProps.Name(kv.Key)}={kv.Value}");
                        foreach (var kv in ms.Floats) sb.Append($" {ShaderProps.Name(kv.Key)}={kv.Value}");
                        foreach (var kv in ms.Textures) sb.Append($" {ShaderProps.Name(kv.Key)}={kv.Value?.name}");
                    }
                    Console.WriteLine(sb.ToString());
                    var tiStr = new System.Text.StringBuilder("    chars:");
                    var ti = tx.textInfo;
                    for (int i = 0; ti != null && i < ti.characterCount && i < 24; i++)
                    {
                        var ci = ti.characterInfo[i];
                        tiStr.Append($" '{ci.character}'({(int)ci.character}) font={ci.fontAsset?.name} mat={ci.materialReferenceIndex} vis={ci.isVisible}");
                    }
                    Console.WriteLine(tiStr.ToString());
                }
                return;
            }
            if (inspect != null && inspect.StartsWith("mat:"))
            {
                // mat:WORD: every live renderer whose GameObject path contains WORD: its materials' shader, queue, keywords,
                // textures, colours and floats (why an object draws dark, flat or white on the console).
                string want = inspect.Substring(4);
                string PathOf(NGameObject g) { string p = g.Name; for (var t = g.Transform.Parent; t != null; t = t.Parent) p = t.GameObject.Name + "/" + p; return p; }
                foreach (var g in Typed.GameObjects)
                {
                    if (g.IsAsset) continue;
                    string path = PathOf(g);
                    if (path.IndexOf(want, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    foreach (var c in g.Components)
                    {
                        if (!(c.Managed is UnityEngine.Renderer r)) continue;
                        Console.WriteLine($"  RENDERER {path} {r.GetType().Name} active={g.ActiveInHierarchy} enabled={c.Enabled} layer={g.Layer} materials={r.sharedMaterials.Length}");
                        foreach (var m in r.sharedMaterials)
                        {
                            if (m == null) { Console.WriteLine("    (null material)"); continue; }
                            var ms = MaterialState.Of(m);
                            var sb = new System.Text.StringBuilder($"    MATERIAL {m.name} shader={m.shader?.name} queue={m.renderQueue} keywords=[{string.Join(" ", ms.Keywords)}]");
                            foreach (var kv in ms.Textures) sb.Append($" {ShaderProps.Name(kv.Key)}={kv.Value?.name}");
                            foreach (var kv in ms.Vectors) sb.Append($" {ShaderProps.Name(kv.Key)}={kv.Value}");
                            foreach (var kv in ms.Floats) sb.Append($" {ShaderProps.Name(kv.Key)}={kv.Value}");
                            foreach (var kv in ms.TexST) if (kv.Value != new UnityEngine.Vector4(1, 1, 0, 0)) sb.Append($" ST{ShaderProps.Name(kv.Key)}={kv.Value}");
                            Console.WriteLine(sb.ToString());
                        }
                    }
                }
                return;
            }
            if (inspect != null && inspect.StartsWith("tex:"))
            {
                // Every live UI graphic and renderer that draws the named texture: its path, colour and material.
                string want = inspect.Substring(4);
                string PathOf(NGameObject g) { string p = g.Name; for (var t = g.Transform.Parent; t != null; t = t.Parent) p = t.GameObject.Name + "/" + p; return p; }
                foreach (var g in Typed.GameObjects)
                {
                    if (g.IsAsset) continue;
                    foreach (var c in g.Components)
                    {
                        if (c is NBehaviour nb && nb.Managed is UnityEngine.UI.Graphic gr && gr.mainTexture != null && gr.mainTexture.name == want)
                            Console.WriteLine($"  GRAPHIC {PathOf(g)} {gr.GetType().Name} active={g.ActiveInHierarchy} enabled={nb.Enabled} color={gr.color} material={gr.material?.name} shader={gr.material?.shader?.name} canvas={gr.canvas?.renderMode} raycast={gr.raycastTarget}" + (gr is UnityEngine.UI.RawImage ri ? $" uv={ri.uvRect}" : ""));
                        if (c.Managed is UnityEngine.Renderer r)
                            foreach (var m in r.sharedMaterials)
                                if (m != null && m.mainTexture != null && m.mainTexture.name == want)
                                    Console.WriteLine($"  RENDERER {PathOf(g)} {r.GetType().Name} active={g.ActiveInHierarchy} material={m.name} shader={m.shader?.name} color={(m.HasProperty("_Color") ? m.color.ToString() : "-")} keywords={string.Join(" ", m.shaderKeywords)}");
                    }
                }
                return;
            }
            if (inspect == "canvases")
            {
                // Every root canvas: its path, mode, camera, and the objects (active, with CanvasRenderers) below it
                string PathOf(NGameObject g) { string p = g.Name; for (var t = g.Transform.Parent; t != null; t = t.Parent) p = t.GameObject.Name + "/" + p; return p; }
                foreach (var cv in Typed.Canvases)
                {
                    if (cv.GameObject == null || cv.GameObject.IsAsset || !cv.IsRoot) continue;
                    int all = 0, active = 0, crs = 0, crActive = 0;
                    void Count(NTransform t, bool act)
                    {
                        all++; act &= t.GameObject.ActiveSelf; if (act) active++;
                        foreach (var c in t.GameObject.Components) if (c is NCanvasRenderer) { crs++; if (act) crActive++; }
                        foreach (var ch in t.Children) Count(ch, act);
                    }
                    Count(cv.GameObject.Transform, true);
                    Console.WriteLine($"  CANVAS {PathOf(cv.GameObject)} mode={cv.Mode} active={cv.GameObject.ActiveInHierarchy} enabled={cv.Enabled} cam={(cv.WorldCamera == null ? "-" : cv.WorldCamera.name)} objects {all} ({active} active), canvas renderers {crs} ({crActive} active)");
                }
                return;
            }
            if (inspect == "cameras" || inspect == "lights")
            {
                // Every live camera (depth order) and light: what Scene3D and RenderList see.
                string PathOf(NGameObject g) { string p = g.Name; for (var t = g.Transform.Parent; t != null; t = t.Parent) p = t.GameObject.Name + "/" + p; return p; }
                var cams = new List<NCamera>();
                foreach (var o in Objects.Live()) if (o is NCamera c && c.GameObject != null && !c.GameObject.IsAsset) cams.Add(c);
                cams.Sort((x, y) => x.Depth.CompareTo(y.Depth));
                foreach (var c in cams)
                {
                    var rt = c.Target;
                    Console.WriteLine($"  CAMERA {PathOf(c.GameObject)} active={c.GameObject.ActiveInHierarchy} enabled={c.Enabled} depth={c.Depth} clear={c.ClearFlags} bg={c.Background} rect={c.Rect} ortho={c.Ortho} size={c.OrthoSize} fov={c.Fov} near={c.Near} far={c.Far} mask=0x{c.CullingMask:x} aspect={c.AspectOverride} target={(rt == null ? "screen" : rt.name + " " + rt.width + "x" + rt.height)} pos={c.GameObject.Transform.Position} rot={c.GameObject.Transform.Rotation.eulerAngles}");
                }
                foreach (var o in Objects.Live())
                {
                    if (!(o is NLight l) || l.GameObject == null || l.GameObject.IsAsset) continue;
                    var scripts = new List<string>();
                    foreach (var c in l.GameObject.Components) if (c is NBehaviour nb && nb.Managed != null) scripts.Add(nb.Managed.GetType().Name);
                    Console.WriteLine($"  LIGHT {PathOf(l.GameObject)} active={l.GameObject.ActiveInHierarchy} enabled={l.Enabled} type={l.Type} color={l.Color} intensity={l.Intensity} range={l.Range} spot={l.SpotAngle} mask=0x{l.CullingMask:x} pos={l.GameObject.Transform.Position} [{string.Join(",", scripts)}]");
                }
                Console.WriteLine($"  AMBIENT {Scene3D.Ambient} fog={Scene3D.FogOn} {Scene3D.FogMode} {Scene3D.FogStart}-{Scene3D.FogEnd} density={Scene3D.FogDensity} color={Scene3D.FogColor}");
                return;
            }
            if (inspect == "HitFlash")
            {
                // Every HitFlash on a log stack (Treetop's): the renderers its flash tints, and their colors now.
                const System.Reflection.BindingFlags any = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
                foreach (var g in Typed.GameObjects)
                {
                    if (g.IsAsset || !g.Name.Contains("Log")) continue;
                    foreach (var c in g.Components)
                    {
                        if (c.Managed == null || c.Managed.GetType().Name != "HitFlash") continue;
                        var t = c.Managed.GetType();
                        var list = t.GetField("renderers", any)?.GetValue(c.Managed) as System.Collections.IList;
                        var other = t.GetField("otherRenderers", any)?.GetValue(c.Managed) as Array;
                        var self = t.GetField("self", any)?.GetValue(c.Managed);
                        object flashing = t.GetProperty("flashing", any)?.GetValue(c.Managed);
                        var sb = new System.Text.StringBuilder();
                        if (list != null)
                            foreach (var rp in list)
                            {
                                var r = rp?.GetType().GetField("renderer", any)?.GetValue(rp) as UnityEngine.SpriteRenderer;
                                sb.Append(' ').Append(r == null ? "null" : r.gameObject.name + "=" + r.color);
                            }
                        string recv = "";
                        foreach (var c2 in g.Components)
                            if (c2 is NBehaviour nb && nb.Managed != null && nb.Managed.GetType().Name == "DamageReceiver") recv = " recv=" + (nb.Enabled ? "on" : "off");
                        Console.WriteLine($"  HITFLASH {g.Name}#{g.GetHashCode() % 1000} y={g.Transform.Position.y:0} active={g.ActiveInHierarchy}{recv} self={(self != null)} renderers={list?.Count} other={other?.Length} flashing={flashing}:{sb}");
                    }
                }
                return;
            }
            if (inspect != null)
            {
                foreach (var g in Typed.GameObjects)
                {
                    if (g.Name != inspect) continue;
                    Console.WriteLine($"  active={g.ActiveInHierarchy}");
                    string path = g.Name;
                    for (var t = g.Transform.Parent; t != null; t = t.Parent) path = t.GameObject.Name + "/" + path;
                    var rt = g.Transform as NRectTransform;
                    Console.WriteLine($"  object {path} pos={g.Transform.Position} local={g.Transform.LocalPosition}" + (rt != null ? $" anchorMin={rt.AnchorMin} anchorMax={rt.AnchorMax} pivot={rt.Pivot} sizeDelta={rt.SizeDelta} rect={rt.Rect}" : ""));
                    void Tree(NTransform t, string ind)
                    {
                        foreach (var ch in t.Children)
                        {
                            var cg = ch.GameObject; var crt = ch as NRectTransform;
                            var names = new List<string>();
                            foreach (var c in cg.Components) names.Add(c.Managed?.GetType().Name + (c is NBehaviour nb && !nb.Enabled ? "(off)" : ""));
                            Console.WriteLine($"{ind}{cg.Name}{(cg.ActiveSelf ? "" : " [inactive]")} pos={ch.Position} scale={ch.LocalScale}" + (crt != null ? $" aMin={crt.AnchorMin} aMax={crt.AnchorMax} pivot={crt.Pivot} size={crt.SizeDelta} anch={crt.AnchoredPosition}" : "") + " {" + string.Join(",", names) + "}");
                            foreach (var c in cg.Components)
                                if (c is NBehaviour nb2 && (nb2.Managed is UnityEngine.UI.Text || nb2.Managed is UnityEngine.UI.LayoutElement || nb2.Managed is UnityEngine.UI.Image))
                                    foreach (var fi in Serialization.Fields(nb2.Managed.GetType()))
                                    {
                                        object v = fi.GetValue(nb2.Managed);
                                        if (v is UnityEngine.UI.FontData fd) v = $"font={fd.font} size={fd.fontSize} style={fd.fontStyle} bestFit={fd.bestFit} min={fd.minSize} max={fd.maxSize} align={fd.alignment} alignByGeom={fd.alignByGeometry} rich={fd.richText} hOverflow={fd.horizontalOverflow} vOverflow={fd.verticalOverflow} lineSpacing={fd.lineSpacing}";
                                        string vs = v?.ToString() ?? "null";
                                        if (vs.Length > 200) vs = vs.Substring(0, 200);
                                        Console.WriteLine($"{ind}    .{fi.Name} = {vs}");
                                    }
                            Tree(ch, ind + "  ");
                        }
                    }
                    for (var at = g.Transform.Parent; at != null; at = at.Parent)
                        Console.WriteLine($"    ^ {at.GameObject.Name} local={at.LocalPosition} scale={at.LocalScale}" + (at is NRectTransform art ? $" aMin={art.AnchorMin} aMax={art.AnchorMax} pivot={art.Pivot} size={art.SizeDelta} anch={art.AnchoredPosition} rect={art.Rect}" : " (Transform)"));
                    Tree(g.Transform, "    | ");
                    foreach (var c in g.Components)
                    {
                        if (c is NSpriteRenderer dsr) { Console.WriteLine($"    SpriteRenderer enabled={dsr.Enabled} sprite={(dsr.Sprite != null ? dsr.Sprite.name : "null")} visible={RenderList.IsVisible(dsr)}"); continue; }
                        if (c is NRigidbody2D drb) { Console.WriteLine($"    Rigidbody2D {drb.BodyType} simulated={drb.Simulated} gravity={drb.GravityScale} constraints={drb.Constraints} velocity={drb.Velocity}"); continue; }
                        if (c is NCollider2D dc) { Console.WriteLine($"    {dc.Kind} collider enabled={dc.Enabled} trigger={dc.IsTrigger} live={dc.Live}"); continue; }
                        if (!(c is NBehaviour b)) { Console.WriteLine("    " + c.Managed.GetType().Name); continue; }
                        Console.WriteLine("    " + b.Managed.GetType().FullName + (b.Enabled ? "" : " (disabled)"));
                        foreach (var fi in Serialization.Fields(b.Managed.GetType()))
                        {
                            object v = fi.GetValue(b.Managed);
                            string vs = v is UnityEngine.RectOffset ro ? $"RectOffset(l={ro.left} r={ro.right} t={ro.top} b={ro.bottom})" : v?.ToString() ?? "null";
                            if (vs.Length > 120) vs = vs.Substring(0, 120);
                            Console.WriteLine($"      {fi.Name} = {vs}");
                        }
                    }
                }
                return;
            }
            foreach (var o in Objects.Live())
            {
                if (!(o is NAnimator an) || an.GameObject == null) continue;
                string path = an.GameObject.Name;
                for (var t = an.GameObject.Transform.Parent; t != null; t = t.Parent) path = t.GameObject.Name + "/" + path;
                string st = "-";
                if (an.Data != null && an.Layers.Length > 0)
                {
                    var l = an.Layers[0];
                    var s0 = an.StateAt(0, l.Current.State);
                    st = (s0 == null ? "?" : an.Data.NameOf(s0.PathId)) + $" t={l.Current.Time:0.00} n={an.Normalized(0, l.Current):0.00}" + (l.Next != null ? " ->" + an.Data.NameOf(an.StateAt(0, l.Next.State)?.PathId ?? 0) : "");
                }
                Console.WriteLine($"  animator {path} active={an.GameObject.ActiveInHierarchy} enabled={an.Enabled} mode={an.UpdateMode} speed={an.Speed} init={an.Initialized} state={st}");
            }
        }

        /// <summary>Trace the field decode of one converted object: fields FILE PATHID [--data DIR].</summary>
        static int Fields(string[] a)
        {
            string data = a.Length > 3 && a[2] == "--data" ? a[3] : "work/GameData";
            Platform.SaveRoot = System.IO.Path.GetFullPath("work/managed/save");
            AssetDb.Init(System.IO.Path.GetFullPath(data));
            var f = AssetDb.File(a[0]);
            var co = f.Objects[long.Parse(a[1])];
            var raw = Tree.Get(co.Tree, "_raw") as byte[];
            Console.WriteLine($"{co.Type} {Tree.Str(co.Tree, "m_Name")} raw={raw?.Length} script={AssetDb.ScriptType(co)}");
            FieldDecoder.Trace = Console.WriteLine;
            var t = AssetDb.ScriptType(co);
            var inst = typeof(UnityEngine.ScriptableObject).IsAssignableFrom(t) || typeof(UnityEngine.MonoBehaviour).IsAssignableFrom(t)
                ? System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(t) : null;
            FieldDecoder.Apply(inst, co, null);
            Console.WriteLine($"decoded {FieldDecoder.Decoded} mismatched {FieldDecoder.Mismatched}");
            return 0;
        }

        /// <summary>resource PATH [TYPE]: what Resources.Load answers, outside a run.</summary>
        static int Resource(string[] a)
        {
            Platform.SaveRoot = System.IO.Path.GetFullPath("work/managed/save");
            AssetDb.Init(System.IO.Path.GetFullPath("work/GameData"));
            var t = a.Length > 1 ? Find.TypeByName(a[1]) : typeof(UnityEngine.Object);
            var o = UnityEngine.Resources.Load(a[0], t);
            Console.WriteLine($"Resources.Load(\"{a[0]}\", {t}) = {(o == null ? "null" : o.GetType().FullName + " '" + o.name + "'")}");
            foreach (var kv in Icall.Report()) Console.WriteLine("  missing " + kv.Key + " x" + kv.Value);
            foreach (var p in AssetDb.Problems) Console.WriteLine("  data " + p);
            return 0;
        }

        static int Smoke()
        {
            // Unity's own managed math, unchanged.
            var v = new UnityEngine.Vector3(3, 0, 4);
            Console.WriteLine("Vector3(3,0,4).magnitude = " + v.magnitude + ", normalized = " + v.normalized);
            Console.WriteLine("Mathf.Round(2.5f) = " + UnityEngine.Mathf.Round(2.5f) + ", Mathf.Round(3.5f) = " + UnityEngine.Mathf.Round(3.5f));
            Console.WriteLine("Engine methods reached but missing: " + Icall.MissingCount);
            return 0;
        }
    }
}
