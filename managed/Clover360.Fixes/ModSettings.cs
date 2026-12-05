using System;
using System.IO;
using System.Runtime.CompilerServices;
using Panik;

namespace Clover360.Fixes
{
    /// <summary>
    /// The port's optional features (mods the CloverPit community made for the PC: AutoSpin and Cloverclocked, done here
    /// as the port's own, ModFeatures), kept in clover360_mods.ini beside the saves (key=value lines; unknown keys left
    /// alone). Set from the game's own settings menu: Settings > Gameplay (a page the port adds), Settings > Others'
    /// keyboard layout line (a console has no keyboard) for the auto mode, Settings > Video and Audio's fullscreen line
    /// for the brightness.
    /// </summary>
    public static class ModSettings
    {
        /// <summary>The slot machine's own auto mode (SlotMachineScript.AutoSpinToggle, which nothing in the game calls):
        /// Off, On (the View button toggles it at the machine; the game turns it off each round), Kept (on again each round).</summary>
        public enum AutoMode { Off, On, Kept }

        public static AutoMode Auto = AutoMode.On;

        /// <summary>When the red button lights up: Pause (the auto mode turns off; AutoSpin's default), Keep (it keeps
        /// spinning), Press (pressed by itself while the reels stand still, auto mode or not; Cloverclocked's AutoRedButton).</summary>
        public enum RedButtonMode { Pause, Keep, Press }

        public static RedButtonMode RedButton = RedButtonMode.Pause;

        // Cloverclocked's switches: all off until the player turns them on in Settings > Gameplay (the game as it comes;
        // of the optional features only the auto mode is on, user 2026-12-04)
        public static bool AutoInterest;                  // AutoCollectInterest
        public static bool AutoMemoryPacks;                // AutoFlipCards
        public static bool SafeDeposit;                    // RightClickDeposit (Y on the ATM's deposit button)
        public static bool DoubleSpin;                     // DoubleSpinSpeed
        public static bool RisingPatternSpeed;             // ExponentialPatternSpeed
        public static bool No666Slowdown;                  // NoSlow666
        public static bool SkipPatternPauses;              // SkipBigPatternAndJackpotWaits
        public static bool SkipCoinPlate;                  // SkipCoinPlate
        public static bool SkipNoMoreSpins;                // SkipNoMoreSpins
        public static bool SkipDebtClear;                  // SkipDebtClear
        public static bool SkipInterestsAndTickets;        // SkipInterestsAndTickets
        public static bool FastTransitions;                // UnlockTransitionSpeedExperimental

        /// <summary>
        /// Brightness steps 0-5 for a TV (the console's picture on a TV looked far darker than the PC game on a monitor:
        /// CloverPit's dark room near black): the game's final image drawn to the screen through a gamma of 1 - step / 10.
        /// Settings > Video and Audio's fullscreen line (a console has no window).
        /// </summary>
        public static int Brightness = 2;
        public static float Gamma => 1f - Math.Clamp(Brightness, 0, 5) * 0.1f;

        static string path;

        // the on/off switches: ini key, what it is
        static readonly (string Key, string Note)[] switches =
        {
            ("auto_interest", "the interest is collected as soon as it is earned"),
            ("auto_memory_packs", "memory pack cards flip themselves and their prompts are answered"),
            ("safe_deposit", "Y on the ATM's deposit button deposits what leaves a full bet (the whole debt on deadline day)"),
            ("double_spin", "the reels spin twice as fast"),
            ("rising_pattern_speed", "each pattern after the fifth is shown faster (x1.6 a pattern, up to x50)"),
            ("no_666_slowdown", "no slower reels at a 66/666 (the reels' speed held at 1.5-1.75)"),
            ("skip_pattern_pauses", "no pause on each pattern shown and no jackpot applause pause"),
            ("skip_coin_plate", "no coin plate scene at the end of a round"),
            ("skip_no_more_spins", "no \"no more spins\" screen; the round ends at once"),
            ("skip_debt_clear", "no debt clear scene at the ATM"),
            ("skip_interests_and_tickets", "no interest and tickets scene after a round"),
            ("fast_transitions", "transition speeds X8 and X16 (Settings > Others)"),
        };

        static ref bool Switch(int i)
        {
            switch (i)
            {
                case 0: return ref AutoInterest;
                case 1: return ref AutoMemoryPacks;
                case 2: return ref SafeDeposit;
                case 3: return ref DoubleSpin;
                case 4: return ref RisingPatternSpeed;
                case 5: return ref No666Slowdown;
                case 6: return ref SkipPatternPauses;
                case 7: return ref SkipCoinPlate;
                case 8: return ref SkipNoMoreSpins;
                case 9: return ref SkipDebtClear;
                case 10: return ref SkipInterestsAndTickets;
                default: return ref FastTransitions;
            }
        }

        public static void Load(string file)
        {
            path = file;
            try
            {
                if (!File.Exists(file)) return;
                foreach (var raw in File.ReadAllLines(file))
                {
                    var line = raw.Trim();
                    int eq = line.IndexOf('=');
                    if (line.Length == 0 || line[0] == '#' || line[0] == ';' || eq <= 0) continue;
                    string key = line.Substring(0, eq).Trim().ToLowerInvariant(), value = line.Substring(eq + 1).Trim().ToLowerInvariant();
                    if (key == "auto_mode") Auto = value == "off" ? AutoMode.Off : value == "kept" ? AutoMode.Kept : AutoMode.On;
                    else if (key == "red_button") RedButton = value == "keep" ? RedButtonMode.Keep : value == "press" ? RedButtonMode.Press : RedButtonMode.Pause;
                    else if (key == "brightness" && int.TryParse(value, out int b)) Brightness = Math.Clamp(b, 0, 5);
                    else
                        for (int i = 0; i < switches.Length; i++)
                            if (key == switches[i].Key) Switch(i) = value == "on" || value == "1" || value == "true";
                }
            }
            catch (Exception e) { Console.WriteLine("MODS settings not read: " + e.Message); }
        }

        public static void Save()
        {
            if (path == null) return;
            try
            {
                var sb = new System.Text.StringBuilder();
                sb.Append("# Clover360's optional features (also in Settings > Gameplay)\n");
                sb.Append("# auto_mode: off | on (the View button toggles the slot machine's auto mode) | kept (it stays on between rounds)\n");
                sb.Append("auto_mode=").Append(Auto.ToString().ToLowerInvariant()).Append('\n');
                sb.Append("# red_button: pause (the auto mode stops when it lights up) | keep (it keeps spinning) | press (pressed by itself)\n");
                sb.Append("red_button=").Append(RedButton.ToString().ToLowerInvariant()).Append('\n');
                for (int i = 0; i < switches.Length; i++)
                    sb.Append("# ").Append(switches[i].Note).Append('\n').Append(switches[i].Key).Append('=').Append(Switch(i) ? "on" : "off").Append('\n');
                sb.Append("# brightness: 0 (the game's own) to 5 (Settings > Video and Audio)\n");
                sb.Append("brightness=").Append(Brightness).Append('\n');
                File.WriteAllText(path, sb.ToString());
            }
            catch (Exception e) { Console.WriteLine("MODS settings not written: " + e.Message); }
        }

        public static string BrightnessLabel() => "Brightness: " + Math.Clamp(Brightness, 0, 5);

        /// <summary>The settings line: the game's own "Auto Mode" (localized) and the value.</summary>
        public static string AutoLabel()
        {
            string name = Translation.Get("SLOT_TOP_SCREEN_AUTO_MODE");
            return name + ": " + (Auto == AutoMode.Off ? "Off" : Auto == AutoMode.Kept ? "Kept" : "On");
        }

        // ---- Settings > Gameplay: the page's lines ----

        internal sealed class Option
        {
            public readonly Func<string> Label;
            public readonly Action<int> Change;
            public Option(Func<string> label, Action<int> change) { Label = label; Change = change; }
        }

        static Option Flag(int i, string name, string on, string off) =>
            new Option(() => name + ": " + (Switch(i) ? on : off), _ => Switch(i) = !Switch(i));

        internal static readonly Option[] Options =
        {
            new Option(() => "Red Button: " + (RedButton == RedButtonMode.Keep ? "Keep Spinning" : RedButton == RedButtonMode.Press ? "Auto Press" : "Pause Auto"),
                d => RedButton = (RedButtonMode)(((int)RedButton + (d < 0 ? 2 : 1)) % 3)),
            Flag(0, "Interest", "Auto Collect", "Manual"),
            Flag(1, "Memory Packs", "Auto Flip", "Manual"),
            Flag(2, "Safe Deposit (Y)", "On", "Off"),
            Flag(3, "Spin Speed", "X2", "X1"),
            Flag(4, "Pattern Speed", "Rising", "Normal"),
            Flag(5, "666 Slowdown", "Off", "On"),
            Flag(6, "Pattern Pauses", "Off", "On"),
            Flag(7, "Coin Plate", "Skip", "Show"),
            Flag(8, "No More Spins", "Skip", "Show"),
            Flag(9, "Debt Clear Scene", "Skip", "Show"),
            Flag(10, "Interests & Tickets", "Skip", "Show"),
            new Option(() => "Transition Speeds: Up To " + (FastTransitions ? "X16" : "X4"), _ =>
            {
                FastTransitions = !FastTransitions;
                ModFeatures.ClampTransitionSpeed();
            }),
        };
    }

    /// <summary>
    /// The settings menu's hooks (GameFixes' pattern): Settings gets a Gameplay line (before Delete Data) opening the
    /// Gameplay page (MenuIndex 5, one the game doesn't have: its lines are the ModSettings options, a More line paging
    /// through them, Back); the keyboard layout line becomes the auto mode, the fullscreen line the brightness.
    /// </summary>
    public static class MenuFixes
    {
        const MainMenuScript.MenuIndex Gameplay = (MainMenuScript.MenuIndex)5;
        const int GameplayLine = 3;   // on the Settings page, after Others
        static int page;

        [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "OptionsUpdateText_Desktop")]
        static extern void OptionsUpdateText(MainMenuScript self);
        [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "Select_Desktop__u360_original")]
        static extern void SelectOriginal(MainMenuScript self, MainMenuScript.MenuIndex menuIndex, int selectionIndex);
        [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "menuIndex")]
        static extern ref MainMenuScript.MenuIndex MenuIndexOf(MainMenuScript self);
        [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "desiredNavigationIndex")]
        static extern ref int DesiredNavigationIndex(MainMenuScript self);
        [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "rightNavigationPress")]
        static extern ref bool RightNavigationPress(MainMenuScript self);
        [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "leftNavigationPress")]
        static extern ref bool LeftNavigationPress(MainMenuScript self);
        [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "saveSettingsOnClose")]
        internal static extern ref bool SaveSettingsOnClose(MainMenuScript self);

        static int Lines(MainMenuScript self) =>
            self.menuElements == null || self.optionTexts == null ? 0 : Math.Min(self.menuElements.Length, self.optionTexts.Length);

        /// <summary>The Settings page's last line (Back) as the game lays it out.</summary>
        static int SettingsLast() => TwitchMaster.IsTwitchSupported() ? 5 : 4;

        static bool GameplayFits(MainMenuScript self) => SettingsLast() + 2 <= Lines(self);

        /// <summary>The Gameplay page's layout: options per page, pages.</summary>
        static void Layout(MainMenuScript self, out int perPage, out int pages)
        {
            int n = ModSettings.Options.Length, lines = Lines(self);
            perPage = n <= lines - 1 ? n : Math.Max(1, lines - 2);
            pages = (n + perPage - 1) / perPage;
        }

        /// <summary>MainMenuScript.OptionsUpdate: the game's texts, the Gameplay line and page, the auto mode and brightness lines.</summary>
        [Replaces("MainMenuScript", "OptionsUpdate")]
        public static void OptionsUpdate(MainMenuScript self)
        {
            var at = MenuIndexOf(self);
            if (at == Gameplay) { GameplayPage(self); return; }
            OptionsUpdateText(self);
            var t = self.optionTexts;
            if (t == null) return;
            if (at == MainMenuScript.MenuIndex.settings && GameplayFits(self))
            {
                int last = SettingsLast();
                for (int i = last; i >= GameplayLine; i--) t[i + 1].text = t[i].text;
                t[GameplayLine].text = "Gameplay";
                ShowLines(self, last + 1);
            }
            if (at == MainMenuScript.MenuIndex.settingsOthers && t.Length > 5) t[5].text = ModSettings.AutoLabel();
            if (at == MainMenuScript.MenuIndex.settingsVideoAndAudio && t.Length > 0) t[0].text = ModSettings.BrightnessLabel();
        }

        /// <summary>The game's line loop (OptionsUpdateText_Desktop's): lines 0-last in the menu, the rest hidden; the line
        /// to go to hovered when no cursor shows.</summary>
        static void ShowLines(MainMenuScript self, int last)
        {
            ref int desired = ref DesiredNavigationIndex(self);
            var controller = self.menuController;
            for (int i = 0; i < self.menuElements.Length; i++)
            {
                var e = self.menuElements[i];
                if (i > last)
                {
                    controller.elements.Remove(e);
                    e.transform.parent.gameObject.SetActive(false);
                    continue;
                }
                if (!controller.elements.Contains(e))
                {
                    e.transform.parent.gameObject.SetActive(true);
                    controller.elements.Add(e);
                    e.SetMyController(controller);
                }
                if (!VirtualCursors.IsCursorVisible(0) && desired == i)
                {
                    controller.HoveredElement = e;
                    desired = -1;
                }
            }
        }

        static void GameplayPage(MainMenuScript self)
        {
            Layout(self, out int perPage, out int pages);
            if (page >= pages) page = 0;
            int first = page * perPage, count = Math.Min(perPage, ModSettings.Options.Length - first);
            int back = count + (pages > 1 ? 1 : 0);
            ShowLines(self, back);
            self.titleText.text = pages > 1 ? "Gameplay " + (page + 1) + "/" + pages : "Gameplay";
            for (int i = 0; i < count; i++) self.optionTexts[i].text = ModSettings.Options[first + i].Label();
            if (pages > 1) self.optionTexts[count].text = "More";
            self.optionTexts[back].text = Translation.Get("MENU_OPTION_BACK");
            if (self.twitchText != null) self.twitchText.text = TwitchMaster.GetTwitchMenuString();
        }

        /// <summary>
        /// MainMenuScript.Select_Desktop: the Settings page's Gameplay line (the game's lines after it one further down) and
        /// the Gameplay page; the game's own otherwise. As the game's: a line's value changes on select, left or right
        /// (left and the right mouse button step back); the page lines only on select.
        /// </summary>
        [Replaces("MainMenuScript", "Select_Desktop", KeepOriginal = true)]
        public static void Select_Desktop(MainMenuScript self, MainMenuScript.MenuIndex menuIndex, int selectionIndex)
        {
            bool settings = menuIndex == MainMenuScript.MenuIndex.settings && GameplayFits(self);
            if (menuIndex != Gameplay && !(settings && selectionIndex >= GameplayLine))
            {
                SelectOriginal(self, menuIndex, selectionIndex);
                return;
            }
            if (settings && selectionIndex > GameplayLine)
            {
                SelectOriginal(self, menuIndex, selectionIndex - 1);
                return;
            }
            if (!self.CanMenuPerform(includeDelay: true)) return;
            bool mouseRight = Controls.MouseButton_PressedGet(0, Controls.MouseElement.RightButton);
            bool right = RightNavigationPress(self), left = LeftNavigationPress(self);
            bool sideways = mouseRight | right | left;
            int direction = mouseRight | left ? -1 : 1;
            ref int desired = ref DesiredNavigationIndex(self);
            desired = -1;
            if (settings)
            {
                if (!sideways)
                {
                    Sound.Play("SoundMenuSelect");
                    MenuIndexOf(self) = Gameplay;
                    page = 0;
                    desired = 0;
                }
                self.OptionsUpdate();
                return;
            }
            Layout(self, out int perPage, out int pages);
            if (page >= pages) page = 0;
            int first = page * perPage, count = Math.Min(perPage, ModSettings.Options.Length - first);
            if (selectionIndex < count)
            {
                Sound.Play("SoundMenuSelect");
                ModSettings.Options[first + selectionIndex].Change(direction);
                ModSettings.Save();
            }
            else if (pages > 1 && selectionIndex == count)
            {
                if (!sideways)
                {
                    Sound.Play("SoundMenuSelect");
                    page = (page + 1) % pages;
                    desired = Math.Min(perPage, ModSettings.Options.Length - page * perPage);   // the More line again
                }
            }
            else if (!sideways)
            {
                Sound.Play("SoundMenuBack");
                MenuIndexOf(self) = MainMenuScript.MenuIndex.settings;
                desired = GameplayLine;
            }
            self.OptionsUpdate();
        }

        /// <summary>MainMenuScript.MFunc_FullscreenToggle (Settings > Video and Audio, first line): the brightness, 0-5 round.</summary>
        [Replaces("MainMenuScript", "MFunc_FullscreenToggle")]
        public static void MFunc_FullscreenToggle(MainMenuScript self, bool saveSettingsWhenClosing)
        {
            Sound.Play("SoundMenuSelect");
            ModSettings.Brightness = (ModSettings.Brightness + 1) % 6;
            ModSettings.Save();
        }

        /// <summary>MainMenuScript.MFunc_KeyboardLayout (Settings > Others, sixth line): the auto mode, Off - On - Kept.</summary>
        [Replaces("MainMenuScript", "MFunc_KeyboardLayout")]
        public static void MFunc_KeyboardLayout(MainMenuScript self, int direction, bool saveSettingsWhenClosing)
        {
            Sound.Play("SoundMenuSelect");
            int n = Enum.GetValues(typeof(ModSettings.AutoMode)).Length;
            ModSettings.Auto = (ModSettings.AutoMode)(((int)ModSettings.Auto + (direction < 0 ? n - 1 : 1)) % n);
            ModSettings.Save();
        }
    }
}
