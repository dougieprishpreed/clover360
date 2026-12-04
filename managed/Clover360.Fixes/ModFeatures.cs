using System;
using System.Collections.Generic;
using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using Panik;

namespace Clover360.Fixes
{
    /// <summary>
    /// Cloverclocked's features (pharmacomaniac's BepInEx mod for the PC game), done as the port's own: the same game
    /// methods hooked at the same places with the same rules, each behind its ModSettings switch (Settings > Gameplay; its
    /// defaults are the mod's). Harmony's prefixes and postfixes are [Replaces(KeepOriginal)] hooks calling the game's
    /// body; its transpilers of the slot machine's spin coroutine are [IlEdit]s at the same instructions. Per-object
    /// Update postfixes (the red button, the memory pack deal, the ATM's deposit button) run once a frame instead, after
    /// the frame's Updates (PerFrame, from the player).
    /// </summary>
    public static class ModFeatures
    {
        /// <summary>Once a frame after the player loop (the player's CloverFixes.PerFrame).</summary>
        public static void PerFrame()
        {
            if (!transitionChecked && Data.settings != null)
            {
                transitionChecked = true;
                ClampTransitionSpeed();
            }
            try
            {
                RedButtonPress();
                MemoryPacks();
                SafeDepositPress();
            }
            catch (Exception e) { Console.WriteLine("MODS frame: " + e.GetType().Name + ": " + e.Message); }
        }

        // ---- AutoCollectInterest: the interest goes to the coins as soon as it is earned or restored ----

        [UnsafeAccessor(UnsafeAccessorKind.StaticMethod, Name = "InterestEarnedGrow_Manual__u360_original")]
        static extern void InterestEarnedGrowOriginal(GameplayData _, BigInteger value);
        [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "_Coins_RestoreFromSerialization__u360_original")]
        static extern void CoinsRestoreOriginal(GameplayData self);

        /// <summary>GameplayData.InterestEarnedGrow_Manual (InterestEarnedGrow's too: it calls this), then the pick-up.</summary>
        [Replaces("GameplayData", "InterestEarnedGrow_Manual", KeepOriginal = true)]
        public static void InterestEarnedGrow_Manual(BigInteger value)
        {
            InterestEarnedGrowOriginal(null, value);
            CollectInterest();
        }

        /// <summary>GameplayData._Coins_RestoreFromSerialization (a save loaded), then the pick-up.</summary>
        [Replaces("GameplayData", "_Coins_RestoreFromSerialization", KeepOriginal = true)]
        public static void Coins_RestoreFromSerialization(GameplayData self)
        {
            CoinsRestoreOriginal(self);
            CollectInterest();
        }

        static void CollectInterest()
        {
            if (ModSettings.AutoInterest && GameplayData.InterestEarnedGet() > 0) GameplayData.InterestPickUp();
        }

        // ---- AutoFlipCards: a memory pack's cards flip themselves; its prompts are answered ----

        [UnsafeAccessor(UnsafeAccessorKind.StaticField, Name = "cardsEnabled")]
        static extern ref List<CardScript> CardsEnabled(CardScript _);
        static bool inspectorAllSet;
        static readonly List<CardScript> dealCards = new List<CardScript>();

        /// <summary>
        /// The mod's CardScript.Update prefix (a face-down card asked to flip while the deal runs and the inspector shows)
        /// and its MemoryPackDealUI.Update postfix (once every dealt card is face up and none is foiling, the inspector's
        /// "all inspected" prompt, once).
        /// </summary>
        static void MemoryPacks()
        {
            if (!ModSettings.AutoMemoryPacks) return;
            if (!MemoryPackDealUI.IsDealRunnning())
            {
                inspectorAllSet = false;
                return;
            }
            if (!CardsInspectorScript.IsEnabled()) return;
            var cards = CardsEnabled(null);
            if (cards == null) return;
            for (int i = 0; i < cards.Count; i++)
                if (cards[i] != null && cards[i].IsFaceDown()) cards[i].FlipRequest();
            var deal = MemoryPackDealUI.instance;
            var holder = deal != null ? deal.cardsHolder : null;
            if (holder == null) return;
            dealCards.Clear();
            for (int i = 0; i < cards.Count; i++)
            {
                var c = cards[i];
                if (c != null && c.rectTransform != null && c.gameObject.activeInHierarchy && c.transform.IsChildOf(holder)) dealCards.Add(c);
            }
            if (dealCards.Count == 0)
            {
                inspectorAllSet = false;
                return;
            }
            bool allUp = true;
            for (int i = 0; i < dealCards.Count && allUp; i++) allUp = !dealCards[i].IsFaceDown();
            if (!allUp) inspectorAllSet = false;
            else if (!CardScript.IsAnyCardFoiling() && !inspectorAllSet)
            {
                CardsInspectorScript.Close();
                CardsInspectorScript.Open("CARDS_INSPECTOR_TITLE__PACK_OPENED_ALL_INSPECTED", "CARDS_INSPECTOR_DESCRIPTION__PACK_OPENED_ALL_INSPECTED", (CardsInspectorScript.PromptKind)0);
                inspectorAllSet = true;
            }
        }

        [UnsafeAccessor(UnsafeAccessorKind.StaticMethod, Name = "ActionButton_PressedGet__u360_original")]
        static extern bool PressedOriginal(Controls _, int playerIndex, Controls.InputAction action, bool ignoreIfNotPlaying);
        [UnsafeAccessor(UnsafeAccessorKind.StaticMethod, Name = "ActionButton_PressedGet__u360_original")]
        static extern bool PressedOriginal(Controls _, Controls.PlayerExt player, Controls.InputAction action, bool ignoreIfNotPlaying);

        /// <summary>Controls.ActionButton_PressedGet(int, ...): select and back pressed while a memory pack is dealt
        /// (AutoFlipCards' auto-confirm).</summary>
        [Replaces("Panik.Controls", "ActionButton_PressedGet", KeepOriginal = true)]
        public static bool ActionButton_PressedGet(int playerIndex, Controls.InputAction action, bool ignoreIfNotPlaying)
        {
            bool pressed = PressedOriginal(null, playerIndex, action, ignoreIfNotPlaying);
            if (!pressed && ModSettings.AutoMemoryPacks && (action == Controls.InputAction.menuSelect || action == Controls.InputAction.menuBack)
                && MemoryPackDealUI.IsDealRunnning())
                pressed = true;
            return pressed;
        }

        /// <summary>Controls.ActionButton_PressedGet(PlayerExt, ...) (the int one calls it): select pressed through the
        /// debt clear scene (SkipDebtClear).</summary>
        [Replaces("Panik.Controls", "ActionButton_PressedGet", KeepOriginal = true)]
        public static bool ActionButton_PressedGet(Controls.PlayerExt player, Controls.InputAction action, bool ignoreIfNotPlaying)
        {
            bool pressed = PressedOriginal(null, player, action, ignoreIfNotPlaying);
            if (!pressed && action == Controls.InputAction.menuSelect && DebtClearSkip) pressed = true;
            return pressed;
        }

        // ---- AutoRedButton (and AutoSpin's red button choice: ModSettings.RedButton) ----

        /// <summary>The red button pressed while it flashes, in the gambling phase with the reels still.</summary>
        static void RedButtonPress()
        {
            if (ModSettings.RedButton != ModSettings.RedButtonMode.Press) return;
            var button = RedButtonScript.instance;
            if (button != null && PlatformMaster.IsInitialized() && GameplayMaster.GetGamePhase() == GameplayMaster.GamePhase.gambling
                && !SlotMachineScript.IsSpinning() && RedButtonScript.ButtonIsFlashing())
                button.Press();
        }

        // ---- RightClickDeposit: the ATM's deposit button with Y (or the right mouse button) deposits the safe amount ----

        static bool safeDeposit;
        static DiegeticMenuElement depositButton;
        static int depositSearchFrame = -1000;

        [UnsafeAccessor(UnsafeAccessorKind.StaticMethod, Name = "NextDepositAmmountGet__u360_original")]
        static extern BigInteger NextDepositOriginal(GameplayData _, bool forceDefault);

        /// <summary>GameplayData.NextDepositAmmountGet: the safe amount while the safe deposit runs, the game's otherwise.</summary>
        [Replaces("GameplayData", "NextDepositAmmountGet", KeepOriginal = true)]
        public static BigInteger NextDepositAmmountGet(bool forceDefault)
        {
            if (!safeDeposit || forceDefault) return NextDepositOriginal(null, forceDefault);
            try { return SafeDepositAmount(); }
            catch (Exception e)
            {
                Console.WriteLine("MODS safe deposit: " + e.Message);
                return 0;
            }
        }

        /// <summary>What can go in and still leave a full bet (the most a round's spins cost); on deadline day what pays the
        /// debt; never more than the debt left.</summary>
        static BigInteger SafeDepositAmount()
        {
            BigInteger coins = GameplayData.CoinsGet(), missing = GameplayData.DebtMissingGet();
            if (missing <= 0 || coins <= 0) return 0;
            if (GameplayData.RoundsLeftToDeadline() <= 0) return coins > missing ? missing : coins;
            BigInteger bet = GameplayData.SpinCostMax_Get();
            if (coins <= bet) return 0;
            BigInteger amount = coins - bet;
            if (amount > missing) amount = missing;
            if (amount < 0) amount = 0;
            return amount;
        }

        /// <summary>The ATM's deposit button: the diegetic element whose select calls GameplayMaster.FCall_DepositTry.</summary>
        static DiegeticMenuElement FindDepositButton()
        {
            foreach (var e in UnityEngine.Object.FindObjectsOfType<DiegeticMenuElement>())
            {
                var ev = e.onSelectCallback;
                if (ev == null) continue;
                int n = ev.GetPersistentEventCount();
                for (int i = 0; i < n; i++)
                    if (ev.GetPersistentTarget(i) is GameplayMaster && ev.GetPersistentMethodName(i) == "FCall_DepositTry") return e;
            }
            return null;
        }

        static void SafeDepositPress()
        {
            if (!ModSettings.SafeDeposit || GameplayMaster.instance == null) return;
            if (depositButton == null)
            {
                int frame = UnityEngine.Time.frameCount;
                if (frame - depositSearchFrame < 120) return;
                depositSearchFrame = frame;
                depositButton = FindDepositButton();
                if (depositButton == null) return;
            }
            bool pad = depositButton.IsHovered() && Controls.JoystickButton_PressedGet(0, Controls.JoystickElement.ButtonUp);
            bool mouse = depositButton.IsMouseOnMe() && Controls.MouseButton_PressedGet(0, Controls.MouseElement.RightButton);
            if (!pad && !mouse) return;
            safeDeposit = true;
            try { GameplayMaster.instance.FCall_DepositTry(); }
            finally { safeDeposit = false; }
        }

        // ---- SkipDebtClear: the ATM's debt clear scene with its dialogues, waits and rings left out ----

        /// <summary>The scene runs (ATMScript's flag: set as it starts, cleared as its coroutine ends) and is skipped.</summary>
        static bool DebtClearSkip => ModSettings.SkipDebtClear && ATMScript.DebtClearCutsceneIsPlaying();

        [UnsafeAccessor(UnsafeAccessorKind.StaticMethod, Name = "SetDialogue__u360_original")]
        static extern void SetDialogueOriginal(DialogueScript _, List<string> keys, bool concatenate);
        [UnsafeAccessor(UnsafeAccessorKind.StaticMethod, Name = "SetDialogue__u360_original")]
        static extern void SetDialogueOriginal(DialogueScript _, bool concatenate, string[] keys);
        [UnsafeAccessor(UnsafeAccessorKind.StaticMethod, Name = "SetDialogueInputDelay__u360_original")]
        static extern void SetDialogueInputDelayOriginal(DialogueScript _, float value);
        [UnsafeAccessor(UnsafeAccessorKind.StaticMethod, Name = "IsEnabled__u360_original")]
        static extern bool DialogueIsEnabledOriginal(DialogueScript _);
        [UnsafeAccessor(UnsafeAccessorKind.StaticMethod, Name = "IsOpening__u360_original")]
        static extern bool IsOpeningOriginal(RewardBoxScript _);
        [UnsafeAccessor(UnsafeAccessorKind.StaticMethod, Name = "IsRinging__u360_original")]
        static extern bool IsRingingOriginal(AlarmRewardBox _);
        [UnsafeAccessor(UnsafeAccessorKind.StaticMethod, Name = "AlarmRing__u360_original")]
        static extern void AlarmRingOriginal(AlarmRewardBox _);
        [UnsafeAccessor(UnsafeAccessorKind.StaticMethod, Name = "HasAnimations__u360_original")]
        static extern bool HasAnimationsOriginal(PowerupTriggerAnimController _);
        [UnsafeAccessor(UnsafeAccessorKind.StaticMethod, Name = "PhoneRing__u360_original")]
        static extern void PhoneRingOriginal(PhoneScript _);

        [Replaces("DialogueScript", "SetDialogue", KeepOriginal = true)]
        public static void SetDialogue(List<string> keys, bool concatenate)
        {
            if (!DebtClearSkip) SetDialogueOriginal(null, keys, concatenate);
        }

        [Replaces("DialogueScript", "SetDialogue", KeepOriginal = true)]
        public static void SetDialogue(bool concatenate, string[] keys)
        {
            if (!DebtClearSkip) SetDialogueOriginal(null, concatenate, keys);
        }

        [Replaces("DialogueScript", "SetDialogueInputDelay", KeepOriginal = true)]
        public static void SetDialogueInputDelay(float value)
        {
            if (!DebtClearSkip) SetDialogueInputDelayOriginal(null, value);
        }

        [Replaces("DialogueScript", "IsEnabled", KeepOriginal = true)]
        public static bool DialogueScript_IsEnabled() => DialogueIsEnabledOriginal(null) && !DebtClearSkip;

        [Replaces("RewardBoxScript", "IsOpening", KeepOriginal = true)]
        public static bool RewardBoxScript_IsOpening() => IsOpeningOriginal(null) && !DebtClearSkip;

        [Replaces("AlarmRewardBox", "IsRinging", KeepOriginal = true)]
        public static bool AlarmRewardBox_IsRinging() => IsRingingOriginal(null) && !DebtClearSkip;

        [Replaces("AlarmRewardBox", "AlarmRing", KeepOriginal = true)]
        public static void AlarmRewardBox_AlarmRing()
        {
            if (!DebtClearSkip) AlarmRingOriginal(null);
        }

        [Replaces("PowerupTriggerAnimController", "HasAnimations", KeepOriginal = true)]
        public static bool PowerupTriggerAnimController_HasAnimations() => HasAnimationsOriginal(null) && !DebtClearSkip;

        [Replaces("PhoneScript", "PhoneRing", KeepOriginal = true)]
        public static void PhoneScript_PhoneRing()
        {
            if (!DebtClearSkip) PhoneRingOriginal(null);
        }

        // ---- SkipInterestsAndTickets: the end of a round's interest and tickets scene hurried through ----

        /// <summary>From a round's end (FCall_StopPlaying) to the next preparation phase.</summary>
        static bool roundEnded;

        /// <summary>The round has ended, the cutscene phase runs and the debt clear scene doesn't.</summary>
        static bool TicketsSkip => ModSettings.SkipInterestsAndTickets && roundEnded
                                   && GameplayMaster.GetGamePhase() == GameplayMaster.GamePhase.cutscene && !ATMScript.DebtClearCutsceneIsPlaying();

        [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "FCall_StopPlaying__u360_original")]
        static extern void StopPlayingOriginal(GameplayMaster self);
        [UnsafeAccessor(UnsafeAccessorKind.StaticMethod, Name = "SetGamePhase__u360_original")]
        static extern void SetGamePhaseOriginal(GameplayMaster _, GameplayMaster.GamePhase phase, bool forceSame, string extraInfos);
        [UnsafeAccessor(UnsafeAccessorKind.StaticMethod, Name = "SetPosition__u360_original")]
        static extern void SetPositionOriginal(CameraController _, CameraController.PositionKind kind, bool instant, float lerpSpeedMultiplier);
        [UnsafeAccessor(UnsafeAccessorKind.StaticMethod, Name = "IsCameraNearPositionAndAngle__u360_original")]
        static extern bool IsCameraNearOriginal(CameraController _, float magnitude);
        [UnsafeAccessor(UnsafeAccessorKind.StaticMethod, Name = "IsTicketMachineRunning__u360_original")]
        static extern bool IsTicketMachineRunningOriginal(TicketMachineScript _);
        [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "CutscenePhaseBehaviour__u360_original")]
        static extern void CutscenePhaseBehaviourOriginal(GameplayMaster self);
        [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "interestsAndTicketsTimer")]
        static extern ref float InterestsAndTicketsTimer(GameplayMaster self);
        [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "delay")]
        static extern ref float Delay(GameplayMaster self);
        static FieldInfo ticketsPhase;

        [Replaces("GameplayMaster", "FCall_StopPlaying", KeepOriginal = true)]
        public static void FCall_StopPlaying(GameplayMaster self)
        {
            StopPlayingOriginal(self);
            if (ModSettings.SkipInterestsAndTickets) roundEnded = true;
        }

        [Replaces("GameplayMaster", "SetGamePhase", KeepOriginal = true)]
        public static void SetGamePhase(GameplayMaster.GamePhase phase, bool forceSame, string extraInfos)
        {
            SetGamePhaseOriginal(null, phase, forceSame, extraInfos);
            if (phase == GameplayMaster.GamePhase.preparation) roundEnded = false;
        }

        /// <summary>CameraController.SetPosition: at once while the scene is hurried.</summary>
        [Replaces("CameraController", "SetPosition", KeepOriginal = true)]
        public static void CameraController_SetPosition(CameraController.PositionKind kind, bool instant, float lerpSpeedMultiplier)
        {
            if (TicketsSkip)
            {
                instant = true;
                lerpSpeedMultiplier = 0f;
            }
            SetPositionOriginal(null, kind, instant, lerpSpeedMultiplier);
        }

        [Replaces("CameraController", "IsCameraNearPositionAndAngle", KeepOriginal = true)]
        public static bool CameraController_IsCameraNearPositionAndAngle(float magnitude) => TicketsSkip || IsCameraNearOriginal(null, magnitude);

        [Replaces("TicketMachineScript", "IsTicketMachineRunning", KeepOriginal = true)]
        public static bool TicketMachineScript_IsTicketMachineRunning() => !TicketsSkip && IsTicketMachineRunningOriginal(null);

        /// <summary>GameplayMaster.CutscenePhaseBehaviour with the scene's timer run out before and after (and its memo and
        /// dialogue closed before; the step delay 0 once the scene is done and no charm animates).</summary>
        [Replaces("GameplayMaster", "CutscenePhaseBehaviour", KeepOriginal = true)]
        public static void CutscenePhaseBehaviour(GameplayMaster self)
        {
            if (!ATMScript.DebtClearCutsceneIsPlaying() && TicketsSkip && self != null)
            {
                try { if (MemoScript.IsEnabled()) MemoScript.Close(false); } catch (Exception) { }
                try { if (DialogueScript.IsEnabled() && !ATMScript.DebtClearCutsceneIsPlaying()) DialogueScript.Close(); } catch (Exception) { }
                InterestsAndTicketsTimer(self) = -1f;
                ZeroDelayWhenDone(self);
            }
            CutscenePhaseBehaviourOriginal(self);
            if (!ATMScript.DebtClearCutsceneIsPlaying() && TicketsSkip && self != null)
            {
                InterestsAndTicketsTimer(self) = -1f;
                ZeroDelayWhenDone(self);
            }
        }

        static void ZeroDelayWhenDone(GameplayMaster gm)
        {
            try
            {
                ticketsPhase ??= typeof(GameplayMaster).GetField("interestsAndTicketsPhase", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                object phase = ticketsPhase?.GetValue(gm);
                if (phase != null && Enum.GetName(phase.GetType(), phase) == "done" && !PowerupTriggerAnimController.HasAnimations()) Delay(gm) = 0f;
            }
            catch (Exception) { }
        }

        // ---- SkipNoMoreSpins: the round ends at once when the spins run out ----

        [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "Set_NoMoreSpins__u360_original")]
        static extern void SetNoMoreSpinsOriginal(SlotMachineScript self);
        [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "noMoreCoinsCoroutine")]
        static extern ref UnityEngine.Coroutine NoMoreCoinsCoroutine(SlotMachineScript self);
        [UnsafeAccessor(UnsafeAccessorKind.StaticMethod, Name = "SetMessage__u360_original")]
        static extern void SetMessageOriginal(MemoScript _, MemoScript.Message message, float time);

        [Replaces("SlotMachineScript", "Set_NoMoreSpins", KeepOriginal = true)]
        public static void Set_NoMoreSpins(SlotMachineScript self)
        {
            if (!ModSettings.SkipNoMoreSpins)
            {
                SetNoMoreSpinsOriginal(self);
                return;
            }
            SlotMachineScript.StateSet(SlotMachineScript.State.noMoreCoins);
            self.OnRoundEnd?.Invoke();
            self.TurnOff(false);
            NoMoreCoinsCoroutine(self) = null;
        }

        /// <summary>MemoScript.SetMessage without the rounds-left memo (SkipNoMoreSpins).</summary>
        [Replaces("MemoScript", "SetMessage", KeepOriginal = true)]
        public static void MemoScript_SetMessage(MemoScript.Message message, float time)
        {
            if (ModSettings.SkipNoMoreSpins && message == MemoScript.Message.roundsLeft) return;
            SetMessageOriginal(null, message, time);
        }

        // ---- UnlockTransitionSpeedExperimental: transition speeds 1, 2, 3, 4, 8, 16 used as they are ----

        static bool transitionChecked;
        static readonly int[] transitionSpeeds = { 1, 2, 3, 4, 8, 16 };

        [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "MFunc_TransitionSpeed__u360_original")]
        static extern void TransitionSpeedOriginal(MainMenuScript self, int direction, bool saveSettingsWhenClosing);
        [UnsafeAccessor(UnsafeAccessorKind.StaticMethod, Name = "TransitionSpeedMapped_Get__u360_original")]
        static extern float TransitionSpeedMappedOriginal(Data.SettingsData _, float from, float fromMin, float fromMax, float toMin, float toMax);

        [Replaces("MainMenuScript", "MFunc_TransitionSpeed", KeepOriginal = true)]
        public static void MFunc_TransitionSpeed(MainMenuScript self, int direction, bool saveSettingsWhenClosing)
        {
            if (!ModSettings.FastTransitions)
            {
                TransitionSpeedOriginal(self, direction, saveSettingsWhenClosing);
                return;
            }
            Sound.Play("SoundMenuSelect");
            var s = Data.settings;
            s.transitionSpeed = CycleTransitionSpeed(s.transitionSpeed, direction);
            MenuFixes.SaveSettingsOnClose(self) = saveSettingsWhenClosing;
        }

        static int CycleTransitionSpeed(int current, int direction)
        {
            if (direction == 0) return current;
            int at = Array.IndexOf(transitionSpeeds, current);
            if (at < 0)
            {
                int best = int.MaxValue;
                for (int i = 0; i < transitionSpeeds.Length; i++)
                {
                    int d = Math.Abs(transitionSpeeds[i] - current);
                    if (d < best) { best = d; at = i; }
                }
            }
            int n = transitionSpeeds.Length, next = (at + direction) % n;
            if (next < 0) next += n;
            return transitionSpeeds[next];
        }

        /// <summary>Data.SettingsData.TransitionSpeedMapped_Get: the speed itself with the fast transitions on (the game maps
        /// its 1-4 onto narrower ranges).</summary>
        [Replaces("Panik.Data/SettingsData", "TransitionSpeedMapped_Get", KeepOriginal = true)]
        public static float TransitionSpeedMapped_Get(float from, float fromMin, float fromMax, float toMin, float toMax) =>
            ModSettings.FastTransitions ? from : TransitionSpeedMappedOriginal(null, from, fromMin, fromMax, toMin, toMax);

        /// <summary>With the fast transitions off, a speed above the game's X4 back to X4 (the mod's safety clamp).</summary>
        public static void ClampTransitionSpeed()
        {
            var s = Data.settings;
            if (ModSettings.FastTransitions || s == null || s.transitionSpeed <= 4) return;
            Console.WriteLine($"MODS transition speed X{s.transitionSpeed} back to X4 (the fast transitions are off)");
            s.transitionSpeed = Math.Clamp(s.transitionSpeed, 1, 4);
            if (MainMenuScript.instance != null) MenuFixes.SaveSettingsOnClose(MainMenuScript.instance) = true;
        }

        // ---- the slot machine's spin coroutine (SlotMachineScript._SpinCoroutine's MoveNext) ----

        /// <summary>Patterns shown so far this spin (ExponentialPatternSpeed).</summary>
        static int patternIndex;

        [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "Spin__u360_original")]
        static extern void SpinOriginal(SlotMachineScript self);

        /// <summary>SlotMachineScript.Spin: a new spin's pattern count from 0.</summary>
        [Replaces("SlotMachineScript", "Spin", KeepOriginal = true)]
        public static void Spin(SlotMachineScript self)
        {
            patternIndex = 0;
            SpinOriginal(self);
        }

        /// <summary>DoubleSpinSpeed: the reels' base speed (the game's 0.5 a second) doubled.</summary>
        [IlEdit("SlotMachineScript", "_SpinCoroutine", "call *Panik.Tick::get_Time(); ldloc*; mul; ldc.r4 0.5", At = 3)]
        public static float ReelBaseSpeed() => ModSettings.DoubleSpin ? 1f : 0.5f;

        /// <summary>NoSlow666: the reels' speed factor Mathf.Min(overTheGameSpeedMult, the 66/666 clamp) becomes
        /// overTheGameSpeedMult held at 1.5-1.75.</summary>
        [IlEdit("SlotMachineScript", "_SpinCoroutine",
            "ldarg.0; ldfld *<overTheGameSpeedMult>*; ldarg.0; ldfld *<_666SpinAnimSpeedMult_CLAMPER>*; call *UnityEngine.Mathf::Min(System.Single,System.Single)", At = 4)]
        public static float ReelSpeedFactor(float overTheGameSpeedMult, float clamp666)
        {
            if (!ModSettings.No666Slowdown) return UnityEngine.Mathf.Min(overTheGameSpeedMult, clamp666);
            if (overTheGameSpeedMult < 1.5f) overTheGameSpeedMult = 1.5f;
            if (overTheGameSpeedMult > 1.75f) overTheGameSpeedMult = 1.75f;
            return overTheGameSpeedMult;
        }

        /// <summary>ExponentialPatternSpeed: one more pattern shown (after each GetPatternSensationalLevel).</summary>
        [IlEdit("SlotMachineScript", "_SpinCoroutine", "call *SlotMachineScript::GetPatternSensationalLevel(*", Kind = "InsertAfter", All = true)]
        public static void PatternShown() => patternIndex++;

        /// <summary>ExponentialPatternSpeed: a pattern's animation speed (the first animationMultiplier stored) x1.6 for
        /// each pattern past the fifth, up to x50.</summary>
        [IlEdit("SlotMachineScript", "_SpinCoroutine", "stfld *::<animationMultiplier>*", Kind = "InsertBefore")]
        public static float PatternSpeed(float animationMultiplier)
        {
            if (!ModSettings.RisingPatternSpeed || animationMultiplier <= 0f || patternIndex <= 5) return animationMultiplier;
            double f = Math.Pow(1.6f, patternIndex - 5);
            if (f > 50.0) f = 50.0;
            return animationMultiplier * (float)f;
        }

        /// <summary>
        /// SkipBigPatternAndJackpotWaits: the timer loops after the long-streak anticipation sound and the jackpot applause
        /// sound left at once. In this game the anticipation sound plays inside each pattern's own hold, so every pattern's
        /// hold goes, as with the mod on the PC game. The mod turns their "timer > 0" branch into "timer &lt;= 0", the same
        /// for a timer above 0, but the applause wait's timer is (1 - 1) / 2 = 0 in this build: that would wait for ever
        /// after a jackpot of more than 15 patterns. Here a skipped wait never loops.
        /// </summary>
        [IlEdit("SlotMachineScript", "_SpinCoroutine", "ldarg.0; ldfld *<timer>*; ldc.r4 0; bgt*", At = 3, After = "ldstr SoundSlotMachineLongStreakEndAnticipation")]
        [IlEdit("SlotMachineScript", "_SpinCoroutine", "ldarg.0; ldfld *<timer>*; ldc.r4 0; bgt*", At = 3, After = "ldstr SoundSlotMachineApplause")]
        public static bool PauseGoesOn(float timer, float zero) => !ModSettings.SkipPatternPauses && timer > zero;

        /// <summary>SkipCoinPlate: the end of a round's coin plate scene (taken when no spins are left) passed by.</summary>
        [IlEdit("SlotMachineScript", "_SpinCoroutine", "call *GameplayData::SpinsLeftGet(); ldc.i4.0; ble*; br*")]
        public static int SpinsLeftAtCoinPlate() => ModSettings.SkipCoinPlate ? 1 : GameplayData.SpinsLeftGet();
    }
}
