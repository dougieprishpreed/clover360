using System;
using System.Collections.Generic;
using System.Numerics;

namespace Clover360.Fixes
{
    /// <summary>The game method this static method replaces (the patcher's fixes pass): its type's full name, its name.</summary>
    [AttributeUsage(AttributeTargets.Method)]
    public sealed class ReplacesAttribute : Attribute
    {
        public ReplacesAttribute(string type, string method) { Type = type; Method = method; }
        public string Type { get; }
        public string Method { get; }
        /// <summary>The game's body stays as Method + "__u360_original" (public, found by reflection) for the fix to call.</summary>
        public bool KeepOriginal { get; set; }
    }

    /// <summary>
    /// A small edit inside a game method's IL (the patcher's fixes pass; for a coroutine, its MoveNext): at the instruction
    /// At of the first instruction run matching Pattern (after the run matching After, if given), a call of this static
    /// method. Kind: "Replace" (an ldc or a call: this method gives the same values; a conditional branch: this method
    /// takes its two values and says whether to branch), "InsertBefore" or "InsertAfter" (this method takes nothing, or
    /// takes the stack's top value and gives it back). The build fails if the pattern is not found.
    /// </summary>
    [AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
    public sealed class IlEditAttribute : Attribute
    {
        public IlEditAttribute(string type, string method, string pattern) { Type = type; Method = method; Pattern = pattern; }
        public string Type { get; }
        public string Method { get; }
        public string Pattern { get; }
        public int At { get; set; }
        public string Kind { get; set; }
        public string After { get; set; }
        public bool All { get; set; }
    }

    /// <summary>
    /// CloverPit's own methods, as the port runs them: the same rules and results, cheaper or without an overflow
    /// (CloverPlusPlus's fixes that the port needed, written for the port). Only the game's public API is used:
    /// Assembly-CSharp keeps its visibility.
    /// </summary>
    public static class GameFixes
    {
        // ---- clover tickets: saturating (CloverPlusPlus) ----

        /// <summary>
        /// GameplayData.CloverTicketsAdd: a sum past long.MaxValue stays at long.MaxValue. The game's wraps negative,
        /// and its setter then makes it 0: a late run's tickets were wiped by one more payout.
        /// </summary>
        [Replaces("GameplayData", "CloverTicketsAdd")]
        public static void CloverTicketsAdd(long value, bool addToStats)
        {
            if (GameplayData.Instance == null) return;
            long had = GameplayData.CloverTicketsGet();
            long sum = unchecked(had + value);
            if (value > 0 && sum < had) sum = long.MaxValue;
            else if (value < 0 && sum > had) sum = long.MinValue;   // the setter makes it 0, as the game's would
            GameplayData.CloverTicketsSet(sum);
            if (addToStats && value > 0) GameplayData.Stats_TicketsEarned_Add(value);
        }

        // ---- the per-frame value and chance orders (GameplayMaster.Update, every frame) ----
        // The game's selection sorts work out an item's value again at every comparison: n^2 calls a frame of getters
        // that walk the equipped charms (patterns: ~400 a frame, 37% of GameplayMaster.Update on the PC, BigInteger
        // maths for the symbols late in a run). Each value once, then the same sort over the same values: the same
        // orders, ties and the game's quirks kept (its most-valuable lists hold the first item twice; its least-
        // probable list takes from the value order).

        static readonly List<BigInteger> symbolValues = new List<BigInteger>();
        static readonly List<float> symbolChances = new List<float>();
        static readonly List<double> patternValues = new List<double>();

        [Replaces("GameplayData", "SymbolsValueList_Order")]
        public static void SymbolsValueList_Order()
        {
            var order = GameplayData.SymbolsValueList_Get();
            var most = GameplayData.MostValuableSymbols_GetList();
            var least = GameplayData.LeastValuableSymbols_GetList();
            order.Clear();
            var all = GameplayData.SymbolsAvailable_GetAll(sanityCheck: false);
            for (int i = 0; i < all.Count; i++) order.Add(all[i]);
            symbolValues.Clear();
            for (int i = 0; i < order.Count; i++) symbolValues.Add(GameplayData.Symbol_CoinsOverallValue_Get(order[i]));
            for (int j = 0; j < order.Count; j++)
            {
                var kind = order[j];
                var value = symbolValues[j];
                for (int k = j + 1; k < order.Count; k++)
                {
                    var value2 = symbolValues[k];
                    if (value < value2)
                    {
                        order[j] = order[k]; order[k] = kind; symbolValues[j] = value2; symbolValues[k] = value;
                        kind = order[j]; value = value2;
                    }
                }
            }
            most.Clear();
            most.Add(order[0]);
            var top = symbolValues[0];
            for (int l = 0; l < order.Count && !(symbolValues[l] < top); l++) most.Add(order[l]);
            least.Clear();
            int last = order.Count - 1;
            least.Add(order[last]);
            var bottom = symbolValues[last];
            for (int i = order.Count - 2; i >= 0 && !(symbolValues[i] > bottom); i--) least.Add(order[i]);
        }

        [Replaces("GameplayData", "SymbolsChanceList_Order")]
        public static void SymbolsChanceList_Order()
        {
            var order = GameplayData.SymbolsChanceList_Get();
            var most = GameplayData.MostProbableSymbols_GetList();
            var least = GameplayData.LeastProbableSymbols_GetList();
            var byValue = GameplayData.SymbolsValueList_Get();
            order.Clear();
            var all = GameplayData.SymbolsAvailable_GetAll(sanityCheck: false);
            for (int i = 0; i < all.Count; i++) order.Add(all[i]);
            symbolChances.Clear();
            for (int i = 0; i < order.Count; i++) symbolChances.Add(GameplayData.Symbol_Chance_Get(order[i], considerPowerups: true, considerScratchAndWin: false));
            for (int j = 0; j < order.Count; j++)
            {
                var kind = order[j];
                float chance = symbolChances[j];
                for (int k = j + 1; k < order.Count; k++)
                {
                    float chance2 = symbolChances[k];
                    if (chance < chance2)
                    {
                        order[j] = order[k]; order[k] = kind; symbolChances[j] = chance2; symbolChances[k] = chance;
                        kind = order[j]; chance = chance2;
                    }
                }
            }
            most.Clear();
            most.Add(order[0]);
            float top = symbolChances[0];
            for (int l = 1; l < order.Count && !(symbolChances[l] < top); l++) most.Add(order[l]);
            least.Clear();
            int last = order.Count - 1;
            least.Add(order[last]);
            float bottom = symbolChances[last];
            // the game's: compared by chance, taken from the value order
            for (int i = order.Count - 2; i >= 0 && !(symbolChances[i] > bottom); i--) least.Add(byValue[i]);
        }

        [Replaces("GameplayData", "PatternsValueList_Order")]
        public static void PatternsValueList_Order()
        {
            var order = GameplayData.PatternsValueList_Get();
            var most = GameplayData.MostValuablePatterns_GetList();
            var least = GameplayData.LeastValuablePatterns_GetList();
            order.Clear();
            var all = GameplayData.PatternsAvailable_GetAll();
            for (int i = 0; i < all.Count; i++) order.Add(all[i]);
            patternValues.Clear();
            for (int i = 0; i < order.Count; i++) patternValues.Add(GameplayData.Pattern_ValueOverall_Get(order[i], includePowerups: true));
            for (int j = 0; j < order.Count; j++)
            {
                var kind = order[j];
                double value = patternValues[j];
                for (int k = j + 1; k < order.Count; k++)
                {
                    double value2 = patternValues[k];
                    if (value < value2)
                    {
                        order[j] = order[k]; order[k] = kind; patternValues[j] = value2; patternValues[k] = value;
                        kind = order[j]; value = value2;
                    }
                }
            }
            most.Clear();
            most.Add(order[0]);
            double top = patternValues[0];
            for (int l = 0; l < order.Count && !(patternValues[l] < top); l++) most.Add(order[l]);
            least.Clear();
            int last = order.Count - 1;
            least.Add(order[last]);
            double bottom = patternValues[last];
            for (int i = order.Count - 2; i >= 0 && !(patternValues[i] > bottom); i--) least.Add(order[i]);
        }

        // ---- the capsule shop's restock (CloverPlusPlus) ----

        static Func<PowerupScript.Identifier, bool, bool, bool> forbiddenOriginal;
        static int forbiddenRun, forbiddenFrame = -1;

        /// <summary>
        /// StoreCapsuleScript.PowerupIsForbiddenToRestock, the game's own answer, bounded where the restock asks it in a
        /// loop: its draw (deadline condition on, equip condition off) takes random charms until one is allowed, endless
        /// once every charm left is forbidden (a long run's freeze). After 1,000 refusals in a frame only the never-restock
        /// list and the basic conditions forbid; after 2,000 the next charm is taken. The game's answers otherwise.
        /// </summary>
        [Replaces("StoreCapsuleScript", "PowerupIsForbiddenToRestock", KeepOriginal = true)]
        public static bool PowerupIsForbiddenToRestock(PowerupScript.Identifier identifier, bool considerDeadlineNumberCondition, bool considerEquipOrDrawerCondition)
        {
            forbiddenOriginal ??= (Func<PowerupScript.Identifier, bool, bool, bool>)Delegate.CreateDelegate(typeof(Func<PowerupScript.Identifier, bool, bool, bool>),
                typeof(StoreCapsuleScript).GetMethod("PowerupIsForbiddenToRestock__u360_original",
                    System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic));
            bool forbidden = forbiddenOriginal(identifier, considerDeadlineNumberCondition, considerEquipOrDrawerCondition);
            if (!considerDeadlineNumberCondition || considerEquipOrDrawerCondition) return forbidden;
            int frame = UnityEngine.Time.frameCount;
            if (frame != forbiddenFrame) { forbiddenFrame = frame; forbiddenRun = 0; }
            if (!forbidden) { forbiddenRun = 0; return false; }
            forbiddenRun++;
            if (forbiddenRun > 2000) { forbiddenRun = 0; return false; }
            if (forbiddenRun > 1000) return forbiddenOriginal(identifier, false, false);
            return true;
        }

        // ---- the bet costs' maths (CloverPlusPlus) ----

        static bool spinsCached;
        static BigInteger spinsCoins, spinsCost;
        static int spinsMax, spinsResult;

        /// <summary>
        /// GameplayData.GetHypotehticalMaxSpinsBuyable: coins / one spin's cost, capped at the most spins; kept while the
        /// coins, the cost and the cap stay the same (late in a run a division of numbers of thousands of digits, asked
        /// by the bet prompts and the ATM every frame).
        /// </summary>
        [Replaces("GameplayData", "GetHypotehticalMaxSpinsBuyable")]
        public static int GetHypotehticalMaxSpinsBuyable()
        {
            if (GameplayData.Instance == null) return 0;
            BigInteger coins = GameplayData.CoinsGet(), cost = GameplayData.SpinCostGet_Single();
            int max = GameplayData.MaxSpins_Get();
            if (spinsCached && max == spinsMax && coins.Equals(spinsCoins) && cost.Equals(spinsCost)) return spinsResult;
            BigInteger q = coins / cost;
            if (q > max) q = max;
            int r = q.CastToInt();
            spinsCoins = coins; spinsCost = cost; spinsMax = max; spinsResult = r; spinsCached = true;
            return r;
        }

        // ---- the save's cipher: one pass ----

        /// <summary>
        /// PlatformAPI.Initialize with the game's own storeless platform, PlatformAPI_Noone, in place of Steam's: the
        /// console has no Steam. Since build 22785177 the game reads its Steam leaderboards (Steam's answer awaited with
        /// .Result after its own 10 s timeout): through the port's Steam stubs the answer never came and the first spin
        /// froze the game. PlatformAPI_Noone is the game's answer for a build without a store: no leaderboards, no online
        /// achievements, the Unholy Fusion DLC owned. Its two initialization steps answer true; the rest is the game's.
        /// </summary>
        [Replaces("Panik.PlatformAPI", "Initialize")]
        public static async void PlatformAPI_Initialize()
        {
            // PlatformAPI's state is protected (Assembly-CSharp isn't publicized): by name, once at start
            const System.Reflection.BindingFlags F = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Instance
                | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
            var t = typeof(Panik.PlatformAPI);
            var initialized = t.GetField("_initialized", F);
            if ((bool)initialized.GetValue(null))
            {
                UnityEngine.Debug.LogError("PlatformAPI already initialized!! Why are you calling it again?");
                return;
            }
            await Cysharp.Threading.Tasks.UniTask.Delay(1);
            UnityEngine.Debug.Log("Initializing PlatformAPI");
            var api = new PlatformAPI_Noone();
            Panik.PlatformAPI.instance = api;
            foreach (var name in new[] { "leaderboard_TopData", "leaderboard_TopDataHARD", "leaderboard_TopData_DLC1", "leaderboard_TopDataHARD_DLC1" })
            {
                var arr = (Array)t.GetField(name, F).GetValue(api);
                var et = arr.GetType().GetElementType();
                for (int i = 0; i < arr.Length; i++) arr.SetValue(Activator.CreateInstance(et, true), i);
            }
            t.GetMethod("_AchievementsUpdate", F).Invoke(api, null);
            initialized.SetValue(null, true);
            UnityEngine.Debug.Log("PlatformAPI Initialized");
        }

        /// <summary>
        /// GameplayData._EnsurePowerupDataArray, the game's own pass run only when the array may have changed: it checks
        /// all 205 charm entries by name (and repairs their order after a save from another version), and every charm's
        /// MaterialRefresh and MaterialColorReset call it each frame: with many charms, a fifth of a slot frame (rp13).
        /// Once a pass leaves the array in order, another pass over the same array changes nothing: an entry's name is set
        /// only when it is made, and the array's entries are written only by this pass (its one other reader,
        /// PowerupDataGetCapsules, only reads them). Skipped then, on the array alone: comparing its 205 entries at each
        /// of the two calls per charm per frame was most of what was left of it (rp17). A save load or a new run brings a
        /// new array.
        /// </summary>
        [Replaces("GameplayData", "_EnsurePowerupDataArray", KeepOriginal = true)]
        public static void GameplayData_EnsurePowerupDataArray(GameplayData inst)
        {
            var a = inst != null ? PowerupsDataOf(inst) : null;
            if (a != null && ReferenceEquals(a, ensuredArray) && a.Length == ensuredLength) return;
            ensureOriginal ??= (Action<GameplayData>)Delegate.CreateDelegate(typeof(Action<GameplayData>),
                typeof(GameplayData).GetMethod("_EnsurePowerupDataArray__u360_original",
                    System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic));
            ensureOriginal(inst);
            a = inst != null ? PowerupsDataOf(inst) : null;
            ensuredArray = a;
            ensuredLength = a?.Length ?? -1;
        }
        static Action<GameplayData> ensureOriginal;
        static GameplayData.PowerupData[] ensuredArray;
        static int ensuredLength = -1;
        [System.Runtime.CompilerServices.UnsafeAccessor(System.Runtime.CompilerServices.UnsafeAccessorKind.Field, Name = "powerupsData")]
        static extern ref GameplayData.PowerupData[] PowerupsDataField(GameplayData g);
        static GameplayData.PowerupData[] PowerupsDataOf(GameplayData g) => PowerupsDataField(g);

        /// <summary>
        /// Febucci's TextAnimator.Update with a text change written to the mesh in the same frame. The animator keeps TMP
        /// from drawing the text (DontRender) and writes the letters itself in Update; when the text has changed, that
        /// Update only parses the new text's tags, and the letters reach the mesh at the next one. Unity's frame rates hide
        /// the frame between; at the console's (the store's charm descriptions, a slow frame each), the inspector showed an
        /// empty box until the next frame (rp15). The second call is the next frame's work done now.
        /// </summary>
        [Replaces("Febucci.UI.TextAnimator", "Update", KeepOriginal = true)]
        public static void TextAnimator_Update(Febucci.UI.TextAnimator self)
        {
            textAnimatorUpdate ??= (Action<Febucci.UI.TextAnimator>)Delegate.CreateDelegate(typeof(Action<Febucci.UI.TextAnimator>),
                typeof(Febucci.UI.TextAnimator).GetMethod("Update__u360_original",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic));
            var tmp = self.tmproText;
            bool changed = tmp != null && !string.Equals(tmp.text, self.text, StringComparison.Ordinal);
            textAnimatorUpdate(self);
            if (changed && sameFrameText && string.Equals(tmp.text, self.text, StringComparison.Ordinal)) textAnimatorUpdate(self);
            if (!inLatePass) ranThisFrame.Add(self);
        }

        /// <summary>
        /// After the frame's Updates (the engine's PlayerLoop.AfterUpdate, set by the player): the TextAnimators whose Update
        /// ran before something changed their text this frame (the store's inspector sets its texts in its own Update,
        /// after theirs): updated again now, so the new text is on the mesh this frame, not the next. The store's charm
        /// description box came a frame before its text, on two slow frames (rp16). Animators the engine left out this frame
        /// (a world text off the view) are not on the list.
        /// </summary>
        public static void TextAnimatorLatePass()
        {
            if (!sameFrameText || (ranThisFrame.Count == 0 && enabledThisFrame.Count == 0)) { ranThisFrame.Clear(); enabledThisFrame.Clear(); return; }
            inLatePass = true;
            try
            {
                LatePass(ranThisFrame);
                LatePass(enabledThisFrame);
            }
            finally { inLatePass = false; ranThisFrame.Clear(); enabledThisFrame.Clear(); }
        }

        static void LatePass(List<Febucci.UI.TextAnimator> list)
        {
            for (int i = 0; i < list.Count; i++)
            {
                var a = list[i];
                if (a == null || !a.isActiveAndEnabled) continue;
                var tmp = a.tmproText;
                if (tmp != null && !string.Equals(tmp.text, a.text, StringComparison.Ordinal))
                {
                    if (traceLate) Console.WriteLine($"LATEPASS f{UnityEngine.Time.frameCount} {(ReferenceEquals(list, enabledThisFrame) ? "enabled" : "ran")} {a.gameObject.name}");
                    TextAnimator_Update(a);
                }
            }
        }
        static readonly bool enabledPass = Environment.GetEnvironmentVariable("U360_TEXT_ENABLEDPASS") != "0";
        static readonly bool traceLate = Environment.GetEnvironmentVariable("U360_TRACE_LIVE") == "1";

        /// <summary>
        /// The engine's Behaviours.BecameLive (set by the player): TextAnimators enabled this frame, for the late pass too.
        /// Moving between the store's boxes closes the inspector on one frame and opens it on a later one: its texts' animators
        /// were off during that frame's Updates, so the new name and description reached the mesh a frame after the box (rp17).
        /// </summary>
        public static void TextAnimatorEnabled(object managed)
        {
            if (managed is Febucci.UI.TextAnimator a && sameFrameText && enabledPass) enabledThisFrame.Add(a);
        }
        static readonly List<Febucci.UI.TextAnimator> ranThisFrame = new List<Febucci.UI.TextAnimator>();
        static readonly List<Febucci.UI.TextAnimator> enabledThisFrame = new List<Febucci.UI.TextAnimator>();
        static bool inLatePass;
        static Action<Febucci.UI.TextAnimator> textAnimatorUpdate;
        static readonly bool sameFrameText = Environment.GetEnvironmentVariable("U360_TEXT_SAMEFRAME") != "0";

        // ---- a text's mesh made once, not again for the same text in the same frame ----

        /// <summary>
        /// TextMesh Pro objects whose mesh was made this frame by a ForceMeshUpdate (the frame's number in freshFrame), with
        /// the text it was made from. TextAnimator's _SyncText makes the mesh of a text just set twice more (its
        /// ForceMeshUpdate, then GetTextInfo, which leaves the text marked changed, so the animator's next Update makes it
        /// a fourth time), each a whole layout of the text: the store's inspector sets its description and makes its mesh
        /// (InspectorScript.Open), then the animator made it three more times. A charm description with pattern icons was
        /// a 12 ms frame on host_native_lhs, 55-130 ms on the console, at each move between the store's boxes (rp20).
        /// </summary>
        static readonly Dictionary<TMPro.TMP_Text, string> freshText = new Dictionary<TMPro.TMP_Text, string>(ReferenceEqualityComparer.Instance);
        static int freshFrame = -1;
        /// <summary>U360_TEXT_REUSE=0: every mesh made again, as the game does (to compare).</summary>
        static readonly bool textReuse = Environment.GetEnvironmentVariable("U360_TEXT_REUSE") != "0";

        [System.Runtime.CompilerServices.UnsafeAccessor(System.Runtime.CompilerServices.UnsafeAccessorKind.Field, Name = "m_havePropertiesChanged")]
        static extern ref bool TmpPropertiesChanged(TMPro.TMP_Text t);
        [System.Runtime.CompilerServices.UnsafeAccessor(System.Runtime.CompilerServices.UnsafeAccessorKind.Field, Name = "m_isLayoutDirty")]
        static extern ref bool TmpLayoutDirty(TMPro.TMP_Text t);

        /// <summary>
        /// The mesh and text info are the ones a layout of this text now would make: made this frame from the same text,
        /// nothing marked changed since (TMP marks every property and size change), and drawn by the animator (DontRender:
        /// TMP itself left the mesh alone). The animator moves the letters only in an Update that found its text
        /// unchanged, and _SyncText runs only for a changed one, so no animated letters sit between.
        /// </summary>
        static bool TextMeshFresh(TMPro.TMP_Text t, string text)
        {
            if (!textReuse || freshFrame != UnityEngine.Time.frameCount || t == null) return false;
            return freshText.TryGetValue(t, out var made) && string.Equals(made, text, StringComparison.Ordinal)
                && !TmpPropertiesChanged(t) && !TmpLayoutDirty(t) && t.renderMode == TMPro.TextRenderFlags.DontRender;
        }

        static void TextMeshMade(TMPro.TMP_Text t)
        {
            if (!textReuse || t == null) return;
            int f = UnityEngine.Time.frameCount;
            if (f != freshFrame) { freshText.Clear(); freshFrame = f; }
            // a ForceMeshUpdate of an inactive object makes nothing and leaves it marked changed
            if (TmpPropertiesChanged(t) || TmpLayoutDirty(t)) freshText.Remove(t);
            else freshText[t] = t.text;
        }

        /// <summary>InspectorScript.Open's two ForceMeshUpdates (the title's and the description's), noted.</summary>
        [IlEdit("InspectorScript", "Open", "callvirt *TMPro.TMP_Text::ForceMeshUpdate", All = true)]
        public static void InspectorForceMeshUpdate(TMPro.TMP_Text t, bool ignoreActiveState, bool forceTextReparsing)
        {
            t.ForceMeshUpdate(ignoreActiveState, forceTextReparsing);
            TextMeshMade(t);
        }

        /// <summary>_SyncText's ForceMeshUpdate: left out when the mesh was made this frame from the same text.</summary>
        [IlEdit("Febucci.UI.TextAnimator", "_SyncText", "callvirt *TMPro.TMP_Text::ForceMeshUpdate")]
        public static void SyncForceMeshUpdate(TMPro.TMP_Text t, bool ignoreActiveState, bool forceTextReparsing)
        {
            if (TextMeshFresh(t, t.text)) return;
            t.ForceMeshUpdate(ignoreActiveState, forceTextReparsing);
            TextMeshMade(t);
        }

        /// <summary>
        /// _SyncText's GetTextInfo, just after its ForceMeshUpdate: the text info that made. GetTextInfo would lay the text
        /// out again and leave it marked changed (and its render mode Render, which the animator sets back to DontRender
        /// at once), so the animator's next Update made it yet again.
        /// </summary>
        [IlEdit("Febucci.UI.TextAnimator", "_SyncText", "callvirt *TMPro.TMP_Text::GetTextInfo")]
        public static TMPro.TMP_TextInfo SyncGetTextInfo(TMPro.TMP_Text t, string text)
        {
            if (TextMeshFresh(t, text)) return t.textInfo;
            return t.GetTextInfo(text);
        }

        /// <summary>PlatformAPI.ApiKindGet: the platform above (the game's constant says Steam). Its one reader, TwitchMaster,
        /// asked Steam whether it runs on a Steam Deck for Steam builds: with no Steam client that threw every frame.</summary>
        [Replaces("Panik.PlatformAPI", "ApiKindGet")]
        public static Panik.PlatformAPI.ApiKind PlatformAPI_ApiKindGet() => Panik.PlatformAPI.ApiKind.Noone;

        /// <summary>
        /// TwitchMaster.IsTwitchSupported: no, the game's own answer for a platform without the Twitch SDK (it says so for
        /// Linux and the Steam Deck). The console has no Twitch SDK behind TwitchSDK's calls: the room's poll object asked
        /// for the login state every frame through it (a task, its callback and a caught exception each time; 3 MB a
        /// jackpot run's half minute, rp17), and the settings' Twitch Mode could never log in.
        /// </summary>
        [Replaces("TwitchMaster", "IsTwitchSupported")]
        public static bool TwitchMaster_IsTwitchSupported() => false;

        /// <summary>
        /// PlatformDataMaster.EncryptCustom / DecryptCustom: the same output in one pass. The game makes the key's mixed form
        /// (array2) from the password alone and XORs the whole text with it 8-16 times over, each pass reading the input
        /// text, not the last pass's result: every pass writes the same characters. On the console the passes through a
        /// StringBuilder's indexer over a 120 KB save were most of a 400 ms stall at every save (opening the pause menu,
        /// choosing the bet, rp09).
        /// </summary>
        [Replaces("Panik.PlatformDataMaster", "EncryptCustom")]
        public static string EncryptCustom(string data, string password) => XorCipher(data, password, "Encrypting");

        [Replaces("Panik.PlatformDataMaster", "DecryptCustom")]
        public static string DecryptCustom(string cryptedData, string password) => XorCipher(cryptedData, password, "Decrypting");

        static string XorCipher(string data, string password, string verb)
        {
            if (string.IsNullOrEmpty(data))
            {
                UnityEngine.Debug.LogWarning(verb + " empty data. Returning empty string.");
                return "";
            }
            if (string.IsNullOrEmpty(password))
            {
                UnityEngine.Debug.LogWarning(verb + " with empty password. Returning empty string.");
                return "";
            }
            char[] key = password.ToCharArray();
            int n = key.Length;
            var mixed = new char[n];
            for (int j = 0; j < n; j++)
            {
                int shift = UnityEngine.Mathf.Abs(key[j] % n);
                int at = UnityEngine.Mathf.FloorToInt(UnityEngine.Mathf.Repeat(j + shift, n));
                mixed[j] = (char)(key[at] ^ key[j]);
            }
            // straight into the new string: a 150 KB save's text and a copy of it were two large objects a save (the
            // large object heap's growth sets off full collections, 1.2 s each on the console: rp15)
            return string.Create(data.Length, (data, mixed), static (span, st) =>
            {
                var (d, m) = st;
                int len = m.Length, j = 0;
                for (int k = 0; k < span.Length; k++)
                {
                    span[k] = (char)(d[k] ^ m[j]);
                    if (++j == len) j = 0;
                }
            });
        }

        // ---- the slot machine's auto spin: one lever pull a spin ----

        /// <summary>
        /// GameplayMaster.FCall_SlotSpinTry: the game's rule, without its auto-spin branch's own lever pull and sound. The
        /// spin pulls the lever (SlotMachineScript's spin coroutine, after the charms' trigger animations); the auto-spin
        /// branch (unused by the game, the port's Auto Mode) pulled it first as well: twice whenever a charm triggered
        /// (the second pull then came after its animation; otherwise it fell inside the first and was not seen).
        /// </summary>
        [Replaces("GameplayMaster", "FCall_SlotSpinTry")]
        public static void FCall_SlotSpinTry(GameplayMaster self, bool calledByAutoSpin)
        {
            var slot = SlotMachineScript.instance;
            if (SlotMachineScript.StateGet() == SlotMachineScript.State.idle && !SlotMachineScript.IsSpinning() && (!slot.IsAutoSpinning() || calledByAutoSpin)
                && !DialogueScript.IsEnabled() && GameplayData.SpinsLeftGet() > 0)
            {
                GameplayData.SpinConsume();
                GeneralUiScript.CoinsTextForceUpdate();
                slot.Spin();
            }
            else
            {
                Panik.Sound.Play3D("SoundMenuError", slot.transform.position + new UnityEngine.Vector3(0f, 1f, 0f), 10f);
                Panik.CameraGame.Shake(1f);
            }
        }

        // ---- CrtTextEffect: the CRT flicker through the canvas renderers' alpha ----

        sealed class CrtState
        {
            public float Wave, Flicker;
            public UnityEngine.CanvasRenderer[] Subs = Array.Empty<UnityEngine.CanvasRenderer>();
            public int SubsChildren = -1;
        }
        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<CrtTextEffect, CrtState> crt =
            new System.Runtime.CompilerServices.ConditionalWeakTable<CrtTextEffect, CrtState>();

        static readonly bool crtTextAlpha = Environment.GetEnvironmentVariable("U360_CRT_ALPHA") == "1";

        /// <summary>CrtTextEffect.OnEnable: the game's two timers start from the clock it reads (kept here).</summary>
        [Replaces("CrtTextEffect", "OnEnable")]
        public static void CrtTextEffect_OnEnable(CrtTextEffect self)
        {
            var st = crt.GetValue(self, _ => new CrtState());
            st.Wave = st.Flicker = self.pausable ? Panik.Tick.PassedTimePausable : Panik.Tick.PassedTime;
        }

        /// <summary>
        /// CrtTextEffect.Update: the game's wave and flicker alpha (the same timers and formula), shown through the text's
        /// canvas renderer and its sprite sub-meshes' (the same factor on every vertex) with the text's own alpha held at 1.
        /// The game set TextMeshPro's alpha every frame, and a colour change makes TextMesh Pro build the text's whole mesh
        /// again: the room's board, LED and alarm texts were 7 full text builds a frame (rp10).
        /// </summary>
        [Replaces("CrtTextEffect", "Update")]
        public static void CrtTextEffect_Update(CrtTextEffect self)
        {
            if (!Panik.Tick.IsGameRunning && self.pausable) return;
            var st = crt.GetValue(self, _ => new CrtState());
            st.Wave += 360f * Panik.Tick.Time;
            st.Flicker += Panik.Tick.Time;
            // (the game's own test since build 22785177: a rarer blink, none with reduced flashing lights)
            bool off = Panik.Util.AngleSin(UnityEngine.Mathf.Repeat(st.Flicker * 180f, 360f)) > 0.985f
                       && !Panik.Data.settings.flashingLightsReducedEnabled;
            float alpha = 0.9f + Panik.Util.AngleSin(UnityEngine.Mathf.Repeat(st.Wave, 360f)) * 0.1f;
            if (off) alpha = 0f;
            var text = self.text;
            if (text == null) return;
            // the game's way for the slot's LED line, whose colour SlotMachineScript.TopTextUpdate sets again every frame
            // (after this, it overwrote the flicker's alpha: the line showed no flicker), and with U360_CRT_ALPHA=1
            if (crtTextAlpha || (SlotMachineScript.instance != null && ReferenceEquals(text, SlotMachineScript.instance.ledTextTop))) { text.alpha = alpha; return; }
            if (text.alpha != 1f) text.alpha = 1f;   // (once; again only after another script set its colour)
            text.canvasRenderer.SetAlpha(alpha);
            var tr = text.transform;
            if (st.SubsChildren != tr.childCount)
            {
                st.SubsChildren = tr.childCount;
                var subs = text.GetComponentsInChildren<TMPro.TMP_SubMeshUI>(true);
                st.Subs = new UnityEngine.CanvasRenderer[subs.Length];
                for (int i = 0; i < subs.Length; i++) st.Subs[i] = subs[i].canvasRenderer;
            }
            for (int i = 0; i < st.Subs.Length; i++) if (st.Subs[i] != null) st.Subs[i].SetAlpha(alpha);
        }
    }
}
