using System;
using Panik;
using Unity360.Engine;

namespace Clover360.Player
{
    /// <summary>
    /// CloverPit-specific changes the port makes to the game while it runs (the Unity360 engine stays game-neutral).
    /// Called once a frame after the player loop, on the PC players and the console.
    /// </summary>
    public static class CloverFixes
    {
        /// <summary>U360_CAMERA_LAYERS=0: leave the room cameras' culling masks as serialized (a PC check).</summary>
        static readonly bool cameraLayers = Environment.GetEnvironmentVariable("U360_CAMERA_LAYERS") != "0";

        public static void PerFrame()
        {
            if (cameraLayers) CameraLayers();
            if (!modsLoaded)
            {
                modsLoaded = true;
                if (!string.IsNullOrEmpty(Platform.SaveRoot)) Clover360.Fixes.ModSettings.Load(System.IO.Path.Combine(Platform.SaveRoot, "clover360_mods.ini"));
            }
            AutoMode();
            Clover360.Fixes.ModFeatures.PerFrame();
            HeapTrim();
            PromptHold();
            if (ConsoleHost.Diag) PromptTrace();   // (not in a quiet run or a release build)
        }

        /// <summary>
        /// The prompt guide's "Start round!" (slot_Play) only while the main menu runs: its show test asks only that the
        /// menu's hovered element is the slot machine, which it still is from the round's start through the end of a round's
        /// cutscenes. The game set the type once on the console as the slot menu closed (its hover refresh) and kept the
        /// box up over the tickets, the interest and the "1 round left" memo (rp08/rp09 logs: running False, phase cutscene);
        /// never shown so on the PC game. After the game's update, before the frame is drawn.
        /// </summary>
        static void PromptHold()
        {
            try
            {
                if (!PromptGuideScript.IsEnabled() || PromptGuideScript.GetGuideType() != PromptGuideScript.GuideType.slot_Play) return;
                var menu = DiegeticMenuController.ActiveMenu;
                if (menu == null || !menu.IsRunning()) PromptGuideScript.ForceClose(false);
            }
            catch (Exception) { }
        }

        static GameplayMaster.GamePhase phaseWas = GameplayMaster.GamePhase.Undefined;
        static long heapAfterFull = -1;
        static int fullsSeen = -1;

        /// <summary>
        /// A full, compacting collection when a round's gambling ends (the camera leaves the slot machine) once the heap
        /// has grown 24 MB past what the last full collection left. The console's GC (1 MB gen0) ran a full collection
        /// about every 30,000 frames: the heap reached 143 MB of mostly dead objects, the player's memory 158 -> 207 MB, and
        /// textures could no longer load ("no memory, drawn without it": things vanished after long play, rp09).
        /// </summary>
        /// <summary>
        /// The trim sweeps (the collector may still compact) unless the last full collection left over 20 MB of free gaps,
        /// then it compacts, the large object heap too (12 MB compacted the first trim after each load: the loads' own
        /// compacting collections leave ~15 MB, rp21 console log). host_native, a jackpot run trimmed every 1,500 frames: sweeps 49-63
        /// ms against 98-106 compacted, the committed heap 118 MB against 113 and level, gaps 7-10 MB (rp21); a console
        /// trim compacted was 1.37-1.44 s. U360_TRIM_COMPACT=1 always compacts, 0 never asks to. U360_DEBUG_TRIM_AT=f,f:
        /// a trim at those frames too.
        /// </summary>
        static readonly string trimMode = Environment.GetEnvironmentVariable("U360_TRIM_COMPACT");
        static readonly int[] trimAt = Environment.GetEnvironmentVariable("U360_DEBUG_TRIM_AT")?.Split(',') is string[] ta ? Array.ConvertAll(ta, int.Parse) : null;

        static void HeapTrim()
        {
            int fulls = GC.CollectionCount(2);
            if (fulls != fullsSeen) { fullsSeen = fulls; heapAfterFull = GC.GetTotalMemory(false); }
            GameplayMaster.GamePhase phase;
            try { phase = GameplayMaster.GetGamePhase(); } catch { return; }
            bool leftGambling = phaseWas == GameplayMaster.GamePhase.gambling && phase != GameplayMaster.GamePhase.gambling;
            phaseWas = phase;
            bool debugAt = trimAt != null && Array.IndexOf(trimAt, UnityEngine.Time.frameCount) >= 0;
            if (!leftGambling && !debugAt) return;
            long heap = GC.GetTotalMemory(false);
            if (!debugAt && (heapAfterFull < 0 || heap - heapAfterFull < 24L << 20)) return;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            bool trimCompact = trimMode == "1" || (trimMode != "0" && GC.GetGCMemoryInfo(GCKind.FullBlocking).FragmentedBytes > 20L << 20);
            if (trimCompact)
            {
                System.Runtime.GCSettings.LargeObjectHeapCompactionMode = System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce;
                GC.Collect(2, GCCollectionMode.Forced, true, true);
            }
            else GC.Collect(2, GCCollectionMode.Forced, true, false);
            fullsSeen = GC.CollectionCount(2);
            heapAfterFull = GC.GetTotalMemory(false);
            if (ConsoleHost.Diag) Console.WriteLine($"HEAP trimmed at a round's end ({(trimCompact ? "compacted" : "swept")}): {heap >> 20} -> {heapAfterFull >> 20} MB in {sw.ElapsedMilliseconds} ms");
        }

        static bool promptWas;

        /// <summary>
        /// A log line each time the prompt guide (the bottom "Start round!" box) comes up or goes, with what decides it: the
        /// guide's type, the game phase, the active menu and its hovered element, the memo and the dialogue. rp07: "Start round"
        /// stayed up through the end of a round on the console (the memo "1 round left" showing), not seen on the PC.
        /// </summary>
        static void PromptTrace()
        {
            bool on;
            try { on = PromptGuideScript.IsEnabled(); } catch { return; }
            if (on == promptWas) return;
            promptWas = on;
            try
            {
                var menu = DiegeticMenuController.ActiveMenu;
                Console.WriteLine($"PROMPT {(on ? "on" : "off")}: {PromptGuideScript.GetGuideType()} phase {GameplayMaster.GetGamePhase()} menu {(menu != null ? menu.name : "-")} "
                    + $"hovered {(menu != null && menu.HoveredElement != null ? menu.HoveredElement.name : "-")} running {(menu != null && menu.IsRunning())} "
                    + $"memo {MemoScript.IsEnabled()} dialogue {DialogueScript.IsEnabled()} aim {AimCrossScript.IsEnabled()} camera {CameraController.GetPositionKind()}");
            }
            catch (Exception e) { Console.WriteLine("PROMPT " + (on ? "on" : "off") + ": " + e.GetType().Name); }
        }

        static bool modsLoaded, autoWanted, redWasFlashing;

        /// <summary>
        /// The slot machine's own auto mode (SlotMachineScript.AutoSpinToggle: in the game, its sounds and its "Auto Mode"
        /// screen text, but nothing calls it; the PC's AutoSpin mod binds it). The View button (the game's social action,
        /// only its Twitch polls use it) toggles it at the machine; with the setting Kept it comes back on each round, which
        /// the game starts in manual mode. As the AutoSpin mod does by default, the red button lighting up turns it off (the
        /// charm trigger is the player's call; Settings > Gameplay's Red Button: Pause Auto); turned on again while it is
        /// lit, it keeps going. Keep Spinning leaves it on; Auto Press presses the button (ModFeatures). Settings > Others
        /// (Clover360.Fixes.ModSettings).
        /// </summary>
        static void AutoMode()
        {
            var mode = Clover360.Fixes.ModSettings.Auto;
            var sm = SlotMachineScript.instance;
            if (mode == Clover360.Fixes.ModSettings.AutoMode.Off || sm == null || !SlotMachineScript.IsTurnedOn()) return;
            var st = SlotMachineScript.StateGet();
            bool ready = (st == SlotMachineScript.State.idle || st == SlotMachineScript.State.spinning) && !MainMenuScript.IsEnabled() && !DialogueScript.IsEnabled();
            if (ready && Controls.ActionButton_PressedGet(0, Controls.InputAction.menuSocialButton))
            {
                sm.AutoSpinToggle();
                autoWanted = sm.IsAutoSpinning();
                Console.WriteLine($"AUTO mode {(autoWanted ? "on" : "off")} (frame {UnityEngine.Time.frameCount})");
            }
            bool red = RedButtonScript.ButtonIsFlashing();
            if (red && !redWasFlashing && Clover360.Fixes.ModSettings.RedButton == Clover360.Fixes.ModSettings.RedButtonMode.Pause
                && sm.IsAutoSpinning() && (st == SlotMachineScript.State.idle || st == SlotMachineScript.State.spinning))
            {
                sm.AutoSpinToggle();
                autoWanted = false;
                Console.WriteLine($"AUTO mode off: the red button lit (frame {UnityEngine.Time.frameCount})");
            }
            redWasFlashing = red;
            if (mode == Clover360.Fixes.ModSettings.AutoMode.Kept && autoWanted && ready && st == SlotMachineScript.State.idle
                && !sm.IsAutoSpinning() && GameplayData.SpinsLeftGet() > 0)
                sm.AutoSpinToggle();
        }

        /// <summary>
        /// The room cameras leave out the UI cameras' layers 10-14, as CameraGame.CullingMaskUpdate does with its
        /// cullOutUICameras (on in every CameraGame) though nothing in this version of the game calls it. Those layers
        /// hold what the UI cameras draw into textures away from the room: the slot screen's 150 pooled reel symbols
        /// (x ~ 48, behind the room's walls), which the room camera drew too, 280 draws a frame in slot play (Unity's
        /// GPU drops them by depth; here each draw is CPU work). The same pixels: PC previews compared.
        /// </summary>
        static void CameraLayers()
        {
            var list = CameraGame.list;
            if (list == null) return;
            for (int i = 0; i < list.Count; i++)
            {
                var cg = list[i];
                if (cg == null || !cg.cullOutUICameras || cg.myCamera == null) continue;
                int mask = cg.myCamera.cullingMask;
                if ((mask & 0x7C00) != 0) cg.myCamera.cullingMask = mask & ~0x7C00;
            }
            RoomLines();
        }

        // weakly: a set of the lines held every destroyed line, and through it its whole scene, each run (rp18)
        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<NLineRenderer, object> placedLines =
            new System.Runtime.CompilerServices.ConditionalWeakTable<NLineRenderer, object>();
        static readonly object placed = new object();

        /// <summary>
        /// The one room object on those layers: the slot screen's orange frame, a LineRenderer ("Square", layer 11) on
        /// the machine's world-space screen canvas. Lines on layers 10-14 outside the UI cameras' screen-space canvases
        /// (the slot canvas's cyan scoring squares stay) move to the room's layer 0, so the room camera draws them as
        /// Unity's did with its full mask. No game code reads those lines' layers.
        /// </summary>
        static void RoomLines()
        {
            var lines = Scene3D.lines;
            for (int i = 0; i < lines.Count; i++)
            {
                var l = lines[i];
                if (l.Destroyed || l.GameObject == null || l.GameObject.IsAsset || placedLines.TryGetValue(l, out _)) continue;
                placedLines.Add(l, placed);
                int layer = l.GameObject.Layer;
                if (layer < 10 || layer > 14) continue;
                bool uiWorld = false;
                for (var t = l.GameObject.Transform; t != null && !uiWorld; t = t.Parent)
                    foreach (var c in t.GameObject.Components)
                        if (c is NCanvas cv && cv.Mode == UnityEngine.RenderMode.ScreenSpaceCamera) { uiWorld = true; break; }
                if (!uiWorld) l.GameObject.Layer = 0;
            }
        }
    }
}
