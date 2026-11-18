using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using UObject = UnityEngine.Object;

#pragma warning disable CS0162, CS0168, CS0219, CS8321
namespace Unity360.Engine
{
    public static unsafe partial class Icalls
    {
        public static string L_UnityEngine_Application__get_persistentDataPath() => Platform.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

        public static string L_UnityEngine_Application__get_temporaryCachePath() => Platform.GetFolderPath(Environment.SpecialFolder.InternetCache);

        public static string L_UnityEngine_Application__get_dataPath() => AssetDb.Root;

        public static string L_UnityEngine_Application__get_streamingAssetsPath() => Path.Combine(AssetDb.Root ?? "", "StreamingAssets");

        public static bool L_UnityEngine_Application__get_isEditor() => false;

        public static bool L_UnityEngine_Application__get_isBatchmode() => false;

        public static bool L_UnityEngine_Application__get_isWebPlayer() => false;

        public static string L_UnityEngine_Application__get_unityVersion() => "2017.4.9f1";

        public static string L_UnityEngine_Application__get_version() => Tree.Str(AssetDb.PlayerSettings, "bundleVersion");

        public static string L_UnityEngine_Application__get_productName() => Tree.Str(AssetDb.PlayerSettings, "productName");

        public static string L_UnityEngine_Application__get_companyName() => Tree.Str(AssetDb.PlayerSettings, "companyName");

        public static string L_UnityEngine_Application__get_identifier() => "";

        public static string L_UnityEngine_Application__get_cloudProjectId() => "";

        public static string L_UnityEngine_Application__get_buildGUID() => "";

        public static void L_UnityEngine_Application__OpenURL(string url) => Log.Line("Application.OpenURL ignored: " + url);

        public static bool L_UnityEngine_Application__CanStreamedLevelBeLoaded(int levelIndex) => levelIndex >= 0 && levelIndex < AssetDb.BuildScenes.Length;

        public static bool L_UnityEngine_Application__CanStreamedLevelBeLoadedByName(string levelName) => SceneLoader.IndexOf(levelName) >= 0;

        public static float L_UnityEngine_Application__GetStreamProgressForLevel(int levelIndex) => 1f;

        public static float L_UnityEngine_Application__GetStreamProgressForLevelByName(string levelName) => 1f;

        public static void L_UnityEngine_Application__DontDestroyOnLoad(UObject mono) => L_UnityEngine_Object__DontDestroyOnLoad(mono);

        public static void L_UnityEngine_Debug__INTERNAL_CALL_DrawLine(ref Vector3 start, ref Vector3 end, ref Color color, float duration, bool depthTest) { }

        public static void L_UnityEngine_DebugLogHandler__Internal_Log(LogType level, string msg, UObject obj)
        {
            GameLogLines++;
            Log.Line("UNITY " + level + ": " + msg);
            if (logStack != null && logStacks < 8 && msg != null && msg.Contains(logStack))
            {
                logStacks++;
                Log.Line("UNITY STACK: " + Environment.StackTrace.Replace("\n", " | "));
            }
        }

        public static void L_UnityEngine_DebugLogHandler__Internal_LogException(Exception exception, UObject obj)
        {
            Exceptions.Report(exception, Objects.Of(obj), "Debug.LogException");
        }

        public static bool L_UnityEngine_PlayerPrefs__TrySetInt(string key, int value) { Prefs()[key] = value; return true; }

        public static bool L_UnityEngine_PlayerPrefs__TrySetFloat(string key, float value) { Prefs()[key] = value; return true; }

        public static bool L_UnityEngine_PlayerPrefs__TrySetSetString(string key, string value) { Prefs()[key] = value ?? ""; return true; }

        public static int L_UnityEngine_PlayerPrefs__GetInt(string key, int defaultValue) => Prefs().TryGetValue(key, out var v) && v is int i ? i : defaultValue;

        public static float L_UnityEngine_PlayerPrefs__GetFloat(string key, float defaultValue) => Prefs().TryGetValue(key, out var v) && v is float f ? f : defaultValue;

        public static string L_UnityEngine_PlayerPrefs__GetString(string key, string defaultValue) => Prefs().TryGetValue(key, out var v) && v is string s ? s : defaultValue;

        public static bool L_UnityEngine_PlayerPrefs__HasKey(string key) => Prefs().ContainsKey(key);

        public static void L_UnityEngine_PlayerPrefs__DeleteKey(string key) => Prefs().Remove(key);

        public static void L_UnityEngine_Screen__SetResolution(int width, int height, bool fullscreen, int preferredRefreshRate) { }

        public static Resolution[] L_UnityEngine_Screen__get_resolutions() => new[] { CurrentResolution() };

        public static void L_UnityEngine_Screen__INTERNAL_get_currentResolution(out Resolution value) => value = CurrentResolution();

        public static string L_UnityEngine_SystemInfo__get_operatingSystem() => "Windows 10  (10.0.0) 64bit";

        public static OperatingSystemFamily L_UnityEngine_SystemInfo__get_operatingSystemFamily() => OperatingSystemFamily.Windows;

        public static int L_UnityEngine_SystemInfo__get_systemMemorySize() => 512;

        public static int L_UnityEngine_SystemInfo__get_graphicsMemorySize() => 256;

        public static int L_UnityEngine_SystemInfo__get_processorCount() => 3;

        public static string L_UnityEngine_SystemInfo__get_deviceUniqueIdentifier() => "cuphead360";

        public static string L_UnityEngine_SystemInfo__get_deviceName() => "Xbox 360";

        public static string L_UnityEngine_SystemInfo__get_deviceModel() => "Xbox 360";

        public static DeviceType L_UnityEngine_SystemInfo__get_deviceType() => DeviceType.Desktop;

        public static int L_UnityEngine_SystemInfo__get_maxTextureSize() => 8192;

        public static bool L_UnityEngine_SystemInfo__get_supportsImageEffects() => true;

        public static bool L_UnityEngine_SystemInfo__get_supportsRenderTextures() => true;

        public static bool L_UnityEngine_SystemInfo__SupportsRenderTextureFormat(RenderTextureFormat format) => true;

        public static bool L_UnityEngine_SystemInfo__SupportsTextureFormat(TextureFormat format) => true;

        public static int L_UnityEngine_SystemInfo__get_graphicsShaderLevel() => 30;

        public static string L_UnityEngine_SystemInfo__get_graphicsDeviceName() => "Xenos";

    }
}
