using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using UObject = UnityEngine.Object;

namespace Unity360.Engine
{
    // Application, Debug logging, PlayerPrefs (port-local file, never the PC
    // registry), Screen and SystemInfo. The port presents itself as the GOG
    // Windows player, so the game takes its Windows paths.
    public static partial class Icalls
    {
        public static int TargetFrameRate = -1;
        public static bool QuitRequested;

        public static bool UnityEngine_Application__get_isPlaying() => true;
        public static bool UnityEngine_Application__get_isFocused() => true;
        public static bool UnityEngine_Application__get_isLoadingLevel() => false;
        public static bool UnityEngine_Application__get_runInBackground() => true;
        public static void UnityEngine_Application__set_runInBackground(bool value) { }
        public static RuntimePlatform UnityEngine_Application__get_platform() => RuntimePlatform.WindowsPlayer;
        public static bool UnityEngine_Application__get_genuine() => true;
        public static bool UnityEngine_Application__get_genuineCheckAvailable() => false;
        public static SystemLanguage UnityEngine_Application__get_systemLanguage() => SystemLanguage.English;
        public static NetworkReachability UnityEngine_Application__get_internetReachability() => NetworkReachability.NotReachable;
        public static int UnityEngine_Application__get_targetFrameRate() => TargetFrameRate;
        public static void UnityEngine_Application__set_targetFrameRate(int value) => TargetFrameRate = value;
        public static void UnityEngine_Application__Quit(int exitCode) { QuitRequested = true; Log.Line("Application.Quit"); }
        public static void UnityEngine_Application__CancelQuit() => QuitRequested = false;
        public static bool UnityEngine_Application__HasProLicense() => true;
        public static void UnityEngine_Application__SetLogCallbackDefined(bool defined) { }
        public static StackTraceLogType UnityEngine_Application__get_stackTraceLogType() => StackTraceLogType.None;
        public static void UnityEngine_Application__set_stackTraceLogType(StackTraceLogType value) { }
        public static StackTraceLogType UnityEngine_Application__GetStackTraceLogType(LogType logType) => StackTraceLogType.None;
        public static void UnityEngine_Application__SetStackTraceLogType(LogType logType, StackTraceLogType stackTraceType) { }
        public static ThreadPriority UnityEngine_Application__get_backgroundLoadingPriority() => ThreadPriority.Normal;
        public static void UnityEngine_Application__set_backgroundLoadingPriority(ThreadPriority value) { }
        public static bool UnityEngine_Application__get_submitAnalytics() => false;

        public static bool UnityEngine_Debug__get_isDebugBuild() => false;
        public static void UnityEngine_Debug__Break() { }
        public static void UnityEngine_Debug__ClearDeveloperConsole() { }
        public static bool UnityEngine_Debug__get_developerConsoleVisible() => false;
        public static void UnityEngine_Debug__set_developerConsoleVisible(bool value) { }
        public static int GameLogLines;
        // U360_LOG_STACK=<text> (a PC check): the first 8 game log messages holding the text, with the stack that logged them
        static readonly string logStack = Environment.GetEnvironmentVariable("U360_LOG_STACK");
        static int logStacks;

        // PlayerPrefs: a port-local file under the save root.
        static Dictionary<string, object> prefs;
        static string PrefsPath => Path.Combine(Platform.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "playerprefs.txt");
        static Dictionary<string, object> Prefs()
        {
            if (prefs != null) return prefs;
            prefs = new Dictionary<string, object>(StringComparer.Ordinal);
            if (File.Exists(PrefsPath))
                foreach (var line in File.ReadAllLines(PrefsPath, Encoding.UTF8))
                {
                    var parts = line.Split('\t');
                    if (parts.Length != 3) continue;
                    string key = Unescape(parts[1]), val = Unescape(parts[2]);
                    prefs[key] = parts[0] == "i" ? (object)int.Parse(val, CultureInfo.InvariantCulture)
                               : parts[0] == "f" ? float.Parse(val, CultureInfo.InvariantCulture) : val;
                }
            return prefs;
        }
        static string Escape(string s) => s.Replace("\\", "\\\\").Replace("\t", "\\t").Replace("\n", "\\n").Replace("\r", "\\r");
        static string Unescape(string s)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] != '\\' || i + 1 >= s.Length) { sb.Append(s[i]); continue; }
                char c = s[++i];
                sb.Append(c == 't' ? '\t' : c == 'n' ? '\n' : c == 'r' ? '\r' : c);
            }
            return sb.ToString();
        }
        public static void UnityEngine_PlayerPrefs__DeleteAll() => Prefs().Clear();
        public static void UnityEngine_PlayerPrefs__Save()
        {
            var sb = new StringBuilder();
            foreach (var kv in Prefs())
            {
                string t = kv.Value is int ? "i" : kv.Value is float ? "f" : "s";
                string v = kv.Value is float f ? f.ToString("R", CultureInfo.InvariantCulture) : Convert.ToString(kv.Value, CultureInfo.InvariantCulture);
                sb.Append(t).Append('\t').Append(Escape(kv.Key)).Append('\t').Append(Escape(v)).Append('\n');
            }
            string tmp = PrefsPath + ".tmp";
            File.WriteAllText(tmp, sb.ToString(), new UTF8Encoding(false));
            File.Move(tmp, PrefsPath, true);
        }

        // The console's output: 1280x720.
        public static int ScreenWidth = 1280, ScreenHeight = 720;
        public static int UnityEngine_Screen__get_width() => ScreenWidth;
        public static int UnityEngine_Screen__get_height() => ScreenHeight;
        public static float UnityEngine_Screen__get_dpi() => 96f;
        public static bool UnityEngine_Screen__get_fullScreen() => true;
        public static void UnityEngine_Screen__set_fullScreen(bool value) { }
        static Resolution CurrentResolution() { var r = new Resolution(); r.width = ScreenWidth; r.height = ScreenHeight; r.refreshRate = 60; return r; }
        public static void UnityEngine_Screen__get_safeArea_Injected(out Rect ret) => ret = new Rect(0, 0, ScreenWidth, ScreenHeight);
        public static int UnityEngine_Screen__get_sleepTimeout() => -1;
        public static void UnityEngine_Screen__set_sleepTimeout(int value) { }
        public static bool UnityEngine_Cursor__get_visible() => false;
        public static void UnityEngine_Cursor__set_visible(bool value) { }
        public static CursorLockMode UnityEngine_Cursor__get_lockState() => CursorLockMode.None;
        public static void UnityEngine_Cursor__set_lockState(CursorLockMode value) { }

    }
}
