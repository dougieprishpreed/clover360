using System;
using System.IO;
using System.Reflection;
using Panik;

namespace Clover360.Fixes
{
    /// <summary>
    /// The port's optional features (mods the CloverPit community made for the PC, done here as the port's own), kept in
    /// clover360_mods.ini beside the saves (key=value lines; unknown keys left alone). Set from the game's own settings
    /// menu where a slot is free: Settings > Others' keyboard layout line (a console has no keyboard) is the auto mode.
    /// </summary>
    public static class ModSettings
    {
        /// <summary>The slot machine's own auto mode (SlotMachineScript.AutoSpinToggle, which nothing in the game calls):
        /// Off, On (the View button toggles it at the machine; the game turns it off each round), Kept (on again each round).</summary>
        public enum AutoMode { Off, On, Kept }

        public static AutoMode Auto = AutoMode.On;

        static string path;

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
                }
            }
            catch (Exception e) { Console.WriteLine("MODS settings not read: " + e.Message); }
        }

        public static void Save()
        {
            if (path == null) return;
            try
            {
                File.WriteAllText(path,
                    "# Clover360's optional features (also in Settings > Others)\n" +
                    "# auto_mode: off | on (the View button toggles the slot machine's auto mode) | kept (it stays on between rounds)\n" +
                    "auto_mode=" + Auto.ToString().ToLowerInvariant() + "\n");
            }
            catch (Exception e) { Console.WriteLine("MODS settings not written: " + e.Message); }
        }

        /// <summary>The settings line: the game's own "Auto Mode" (localized) and the value.</summary>
        public static string AutoLabel()
        {
            string name = Translation.Get("SLOT_TOP_SCREEN_AUTO_MODE");
            return name + ": " + (Auto == AutoMode.Off ? "Off" : Auto == AutoMode.Kept ? "Kept" : "On");
        }
    }

    /// <summary>The settings menu's hooks (GameFixes' pattern): the keyboard layout line becomes the auto mode.</summary>
    public static class MenuFixes
    {
        static MethodInfo optionsText;
        static FieldInfo menuIndex;

        /// <summary>MainMenuScript.OptionsUpdate: the game's texts, then the auto mode on the Others page's sixth line.</summary>
        [Replaces("MainMenuScript", "OptionsUpdate")]
        public static void OptionsUpdate(MainMenuScript self)
        {
            const BindingFlags any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            optionsText ??= typeof(MainMenuScript).GetMethod("OptionsUpdateText_Desktop", any);
            menuIndex ??= typeof(MainMenuScript).GetField("menuIndex", any);
            optionsText.Invoke(self, null);
            if (menuIndex != null && (MainMenuScript.MenuIndex)menuIndex.GetValue(self) == MainMenuScript.MenuIndex.settingsOthers
                && self.optionTexts != null && self.optionTexts.Length > 5)
                self.optionTexts[5].text = ModSettings.AutoLabel();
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
