using System;
using System.IO;
using UnityEngine;
using UnityEngine.Bindings;
using UObject = UnityEngine.Object;

namespace Unity360.Engine
{
    // Unity 6 engine methods of Application, Debug, PlayerPrefs, SystemInfo, Screen, Display and
    // the profiler (no-ops). Strings cross as ManagedSpanWrapper (Bind).
    public static unsafe partial class Icalls
    {
        /// <summary>Unity's version as the player reports it (the build's: Rewired and others read it).</summary>
        public static string UnityVersion = "6000.0.37f1";

        // ------------------------------------------------------------ Application

        public static bool UnityEngine_Application__get_isBatchMode() => false;
        public static void UnityEngine_Application__get_dataPath_Injected(out ManagedSpanWrapper ret) => Bind.OutStr(AssetDb.Root ?? "", out ret);
        public static void UnityEngine_Application__get_streamingAssetsPath_Injected(out ManagedSpanWrapper ret) => Bind.OutStr(Path.Combine(AssetDb.Root ?? "", "StreamingAssets"), out ret);
        public static void UnityEngine_Application__get_persistentDataPath_Injected(out ManagedSpanWrapper ret)
            => Bind.OutStr(Platform.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), out ret);
        public static void UnityEngine_Application__get_temporaryCachePath_Injected(out ManagedSpanWrapper ret)
            => Bind.OutStr(Path.Combine(Platform.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "cache"), out ret);
        public static void UnityEngine_Application__get_unityVersion_Injected(out ManagedSpanWrapper ret) => Bind.OutStr(UnityVersion, out ret);
        public static void UnityEngine_Application__get_version_Injected(out ManagedSpanWrapper ret) => Bind.OutStr(Tree.Str(AssetDb.PlayerSettings, "bundleVersion") ?? "1.0", out ret);
        public static void UnityEngine_Application__get_productName_Injected(out ManagedSpanWrapper ret) => Bind.OutStr(Tree.Str(AssetDb.PlayerSettings, "productName") ?? "CloverPit", out ret);
        public static void UnityEngine_Application__get_companyName_Injected(out ManagedSpanWrapper ret) => Bind.OutStr(Tree.Str(AssetDb.PlayerSettings, "companyName") ?? "", out ret);
        public static void UnityEngine_Application__get_identifier_Injected(out ManagedSpanWrapper ret) => Bind.OutStr("com.port.clover360", out ret);
        public static void UnityEngine_Application__get_installerName_Injected(out ManagedSpanWrapper ret) => Bind.OutStr("", out ret);
        public static void UnityEngine_Application__get_cloudProjectId_Injected(out ManagedSpanWrapper ret) => Bind.OutStr("", out ret);
        public static void UnityEngine_Application__get_absoluteURL_Injected(out ManagedSpanWrapper ret) => Bind.OutStr("", out ret);
        public static void UnityEngine_Application__get_consoleLogPath_Injected(out ManagedSpanWrapper ret) => Bind.OutStr("", out ret);
        public static void UnityEngine_Application__get_buildGUID_Injected(out ManagedSpanWrapper ret) => Bind.OutStr("f02b057f2ea548fd915e561e69150adc", out ret);
        public static void UnityEngine_Application__OpenURL_Injected(ref ManagedSpanWrapper url) => Log.Line("Application.OpenURL " + Bind.Str(ref url) + " (not opened)");

        // ------------------------------------------------------------ Debug

        public static void UnityEngine_DebugLogHandler__Internal_Log_Injected(LogType level, LogOption options, ref ManagedSpanWrapper msg, IntPtr obj)
            => GameLog(level, Bind.Str(ref msg));
        public static void UnityEngine_DebugLogHandler__Internal_LogException_Injected(Exception ex, IntPtr obj)
            => Exceptions.Report(ex, Objects.At(obj), "Debug.LogException");
        public static int UnityEngine_Debug__ExtractStackTraceNoAlloc_Injected(byte* buffer, int bufferMax, ref ManagedSpanWrapper projectFolder) => 0;
        // U360_LOG_STACK=<text> (a PC check): the first 8 game log messages holding the text, with the stack that logged them
        static readonly string logStack6 = Environment.GetEnvironmentVariable("U360_LOG_STACK");
        static int logStacks6;
        public static void GameLog(LogType level, string msg)
        {
            GameLogLines++;
            Log.Line("UNITY " + level + ": " + msg);
            if (logStack6 != null && logStacks6 < 8 && msg != null && msg.Contains(logStack6))
            {
                logStacks6++;
                Log.Line("UNITY STACK: " + Environment.StackTrace.Replace("\n", " | "));
            }
        }

        // ------------------------------------------------------------ PlayerPrefs (port-local file, AppIcalls.Prefs)

        public static bool UnityEngine_PlayerPrefs__TrySetInt_Injected(ref ManagedSpanWrapper key, int value) { Prefs()[Bind.Str(ref key)] = value; return true; }
        public static bool UnityEngine_PlayerPrefs__TrySetFloat_Injected(ref ManagedSpanWrapper key, float value) { Prefs()[Bind.Str(ref key)] = value; return true; }
        public static bool UnityEngine_PlayerPrefs__TrySetSetString_Injected(ref ManagedSpanWrapper key, ref ManagedSpanWrapper value) { Prefs()[Bind.Str(ref key)] = Bind.Str(ref value) ?? ""; return true; }
        public static int UnityEngine_PlayerPrefs__GetInt_Injected(ref ManagedSpanWrapper key, int defaultValue) => Prefs().TryGetValue(Bind.Str(ref key), out var v) && v is int i ? i : defaultValue;
        public static float UnityEngine_PlayerPrefs__GetFloat_Injected(ref ManagedSpanWrapper key, float defaultValue) => Prefs().TryGetValue(Bind.Str(ref key), out var v) && v is float f ? f : defaultValue;
        public static void UnityEngine_PlayerPrefs__GetString_Injected(ref ManagedSpanWrapper key, ref ManagedSpanWrapper defaultValue, out ManagedSpanWrapper ret)
            => Bind.OutStr(Prefs().TryGetValue(Bind.Str(ref key), out var v) && v is string s ? s : Bind.Str(ref defaultValue), out ret);
        public static bool UnityEngine_PlayerPrefs__HasKey_Injected(ref ManagedSpanWrapper key) => Prefs().ContainsKey(Bind.Str(ref key));
        public static void UnityEngine_PlayerPrefs__DeleteKey_Injected(ref ManagedSpanWrapper key) => Prefs().Remove(Bind.Str(ref key));

        // ------------------------------------------------------------ SystemInfo (what an Xbox 360 offers: no compute, no 3D textures)

        public static OperatingSystemFamily UnityEngine_SystemInfo__GetOperatingSystemFamily() => OperatingSystemFamily.Other;
        public static DeviceType UnityEngine_SystemInfo__GetDeviceType() => DeviceType.Console;
        public static UnityEngine.Rendering.GraphicsDeviceType UnityEngine_SystemInfo__GetGraphicsDeviceType() => UnityEngine.Rendering.GraphicsDeviceType.Direct3D11;
        public static bool UnityEngine_SystemInfo__GetGraphicsUVStartsAtTop() => true;
        public static int UnityEngine_SystemInfo__GetGraphicsShaderLevel() => 30;
        public static bool UnityEngine_SystemInfo__SupportsMotionVectors() => false;
        public static bool UnityEngine_SystemInfo__Supports3DRenderTextures() => false;
        public static bool UnityEngine_SystemInfo__Supports3DTextures() => false;
        public static bool UnityEngine_SystemInfo__Supports2DArrayTextures() => false;
        public static UnityEngine.Rendering.CopyTextureSupport UnityEngine_SystemInfo__GetCopyTextureSupport() => UnityEngine.Rendering.CopyTextureSupport.Basic;
        public static bool UnityEngine_SystemInfo__SupportsComputeShaders() => false;
        public static bool UnityEngine_SystemInfo__SupportsInstancing() => false;
        public static int UnityEngine_SystemInfo__SupportedRenderTargetCount() => 4;
        public static bool UnityEngine_SystemInfo__UsesReversedZBuffer() => false;
        public static bool UnityEngine_SystemInfo__HasRenderTextureNative(RenderTextureFormat format)
            => format is RenderTextureFormat.ARGB32 or RenderTextureFormat.Default or RenderTextureFormat.Depth or RenderTextureFormat.R8 or RenderTextureFormat.ARGBHalf;
        public static bool UnityEngine_SystemInfo__SupportsTextureFormatNative(TextureFormat format)
            => format is TextureFormat.RGBA32 or TextureFormat.ARGB32 or TextureFormat.RGB24 or TextureFormat.Alpha8 or TextureFormat.DXT1 or TextureFormat.DXT5 or TextureFormat.R8 or TextureFormat.BGRA32;
        public static long UnityEngine_SystemInfo__MaxGraphicsBufferSize() => 64L << 20;
        public static bool UnityEngine_SystemInfo__IsFormatSupported(UnityEngine.Experimental.Rendering.GraphicsFormat format, UnityEngine.Experimental.Rendering.GraphicsFormatUsage usage) => true;
        public static UnityEngine.Experimental.Rendering.GraphicsFormat UnityEngine_SystemInfo__GetCompatibleFormat(UnityEngine.Experimental.Rendering.GraphicsFormat format, UnityEngine.Experimental.Rendering.GraphicsFormatUsage usage) => format;
        public static UnityEngine.Experimental.Rendering.GraphicsFormat UnityEngine_SystemInfo__GetGraphicsFormat(UnityEngine.Experimental.Rendering.DefaultFormat format)
            => format == UnityEngine.Experimental.Rendering.DefaultFormat.HDR ? UnityEngine.Experimental.Rendering.GraphicsFormat.R16G16B16A16_SFloat
             : format == UnityEngine.Experimental.Rendering.DefaultFormat.DepthStencil ? UnityEngine.Experimental.Rendering.GraphicsFormat.D24_UNorm_S8_UInt
             : UnityEngine.Experimental.Rendering.GraphicsFormat.R8G8B8A8_SRGB;
        public static bool UnityEngine_SystemInfo__UsesLoadStoreActions() => false;
        public static void UnityEngine_SystemInfo__GetOperatingSystem_Injected(out ManagedSpanWrapper ret) => Bind.OutStr("Xbox 360", out ret);
        public static void UnityEngine_SystemInfo__GetDeviceName_Injected(out ManagedSpanWrapper ret) => Bind.OutStr("Xbox 360", out ret);
        public static void UnityEngine_SystemInfo__GetDeviceModel_Injected(out ManagedSpanWrapper ret) => Bind.OutStr("Xbox 360", out ret);
        public static void UnityEngine_SystemInfo__GetDeviceUniqueIdentifier_Injected(out ManagedSpanWrapper ret) => Bind.OutStr("clover360", out ret);
        public static void UnityEngine_SystemInfo__GetGraphicsDeviceName_Injected(out ManagedSpanWrapper ret) => Bind.OutStr("Xenos", out ret);
        public static void UnityEngine_SystemInfo__GetGraphicsDeviceVendor_Injected(out ManagedSpanWrapper ret) => Bind.OutStr("ATI", out ret);
        public static void UnityEngine_SystemInfo__GetGraphicsDeviceVersion_Injected(out ManagedSpanWrapper ret) => Bind.OutStr("Direct3D 9.0c (Xenos)", out ret);
        public static void UnityEngine_SystemInfo__GetProcessorType_Injected(out ManagedSpanWrapper ret) => Bind.OutStr("Xenon", out ret);
        public static int UnityEngine_SystemInfo__GetProcessorCount() => 6;
        public static int UnityEngine_SystemInfo__GetProcessorFrequencyMHz() => 3200;
        public static int UnityEngine_SystemInfo__GetPhysicalMemoryMB() => 512;
        public static int UnityEngine_SystemInfo__GetGraphicsMemorySize() => 256;
        public static int UnityEngine_SystemInfo__GetMaxTextureSize() => 4096;
        public static int UnityEngine_SystemInfo__GetMaxRenderTextureSize() => 4096;
        public static bool UnityEngine_SystemInfo__SupportsShadows() => false;

        // ------------------------------------------------------------ Screen / Display

        public static void UnityEngine_Screen__RequestOrientation(ScreenOrientation orient) { }
        public static ScreenOrientation UnityEngine_Screen__GetScreenOrientation() => ScreenOrientation.LandscapeLeft;
        public static FullScreenMode UnityEngine_Screen__get_fullScreenMode() => FullScreenMode.ExclusiveFullScreen;
        public static void UnityEngine_Screen__set_fullScreenMode(FullScreenMode value) { }
        public static void UnityEngine_Screen__SetResolution_Injected(int width, int height, FullScreenMode fullscreenMode, ref RefreshRate preferredRefreshRate)
            => Log.Line($"Screen.SetResolution({width}, {height}, {fullscreenMode}): kept at {ScreenWidth}x{ScreenHeight}");
        public static void UnityEngine_Screen__get_currentResolution_Injected(out Resolution ret)
        {
            ret = new Resolution { width = ScreenWidth, height = ScreenHeight };
            ret.refreshRateRatio = new RefreshRate { numerator = 60, denominator = 1 };
        }
        public static void UnityEngine_Display__GetSystemExtImpl(IntPtr nativeDisplay, out int w, out int h) { w = ScreenWidth; h = ScreenHeight; }
        public static void UnityEngine_Display__GetRenderingExtImpl(IntPtr nativeDisplay, out int w, out int h) { w = ScreenWidth; h = ScreenHeight; }
        public static void UnityEngine_Display__GetRenderingBuffersImpl(IntPtr nativeDisplay, out RenderBuffer color, out RenderBuffer depth) { color = default; depth = default; }
        public static int UnityEngine_Display__RelativeMouseAtImpl(int x, int y, out int rx, out int ry) { rx = x; ry = y; return 0; }
        public static void UnityEngine_QualitySettings__set_antiAliasing(int value) { }

        // ------------------------------------------------------------ profiler: nothing records

        public static IntPtr Unity_Profiling_LowLevel_Unsafe_ProfilerUnsafeUtility__CreateMarker_Injected(ref ManagedSpanWrapper name, ushort categoryId, Unity.Profiling.LowLevel.MarkerFlags flags, int metadataCount) => (IntPtr)1;
        public static IntPtr Unity_Profiling_LowLevel_Unsafe_ProfilerUnsafeUtility__CreateMarker_Unsafe(char* name, int nameLen, ushort categoryId, Unity.Profiling.LowLevel.MarkerFlags flags, int metadataCount) => (IntPtr)1;
        public static void Unity_Profiling_LowLevel_Unsafe_ProfilerUnsafeUtility__BeginSample(IntPtr markerPtr) { }
        public static void Unity_Profiling_LowLevel_Unsafe_ProfilerUnsafeUtility__BeginSampleWithMetadata(IntPtr markerPtr, int metadataCount, void* metadata) { }
        public static void Unity_Profiling_LowLevel_Unsafe_ProfilerUnsafeUtility__EndSample(IntPtr markerPtr) { }
        public static void Unity_Profiling_LowLevel_Unsafe_ProfilerUnsafeUtility__SingleSampleWithMetadata(IntPtr markerPtr, int metadataCount, void* metadata) { }
        public static void Unity_Profiling_LowLevel_Unsafe_ProfilerUnsafeUtility__SetMarkerMetadata_Unsafe(IntPtr markerPtr, int index, char* name, int nameLen, byte type, byte unit) { }
        public static ushort Unity_Profiling_LowLevel_Unsafe_ProfilerUnsafeUtility__CreateCategory_Unsafe(char* name, int nameLen, Unity.Profiling.ProfilerCategoryColor colorIndex) => 1;
        public static ushort Unity_Profiling_LowLevel_Unsafe_ProfilerUnsafeUtility__GetCategoryByName_Unsafe(char* name, int nameLen) => 1;
        public static long Unity_Profiling_LowLevel_Unsafe_ProfilerUnsafeUtility__get_Timestamp() => System.Diagnostics.Stopwatch.GetTimestamp();
        public static void* Unity_Profiling_LowLevel_Unsafe_ProfilerUnsafeUtility__CreateCounterValue_Unsafe(out IntPtr counterPtr, char* name, int nameLen, ushort categoryId, Unity.Profiling.LowLevel.MarkerFlags flags, byte dataType, byte dataUnit, int dataSize, Unity.Profiling.ProfilerCounterOptions counterOptions)
        {
            counterPtr = IntPtr.Zero;
            return System.Runtime.InteropServices.NativeMemory.AllocZeroed((nuint)Math.Max(dataSize, 8));
        }
        public static void Unity_Profiling_LowLevel_Unsafe_ProfilerUnsafeUtility__FlushCounterValue(void* counterValuePtr) { }
    }
}
