using System;

namespace Unity360.Engine
{
    // A stand-in Steam for Facepunch.Steamworks: SteamAPI init succeeds, every interface accessor
    // returns a pointer that is not null, and every other flat call keeps the generated default
    // (0 / false / null): no user, no achievements, no overlay, not a Steam Deck. The game's
    // Steam paths then run their offline branches instead of failing on a null interface.
    // Generated from the engine method list (tools: work/gen_steam.py logic, inline).
    public static unsafe partial class Icalls
    {
        public static readonly IntPtr SteamInterface = (IntPtr)0x5EA0;
        public static global::Steamworks.Data.HSteamPipe Steamworks_SteamAPI_Native__SteamAPI_GetHSteamPipe() => new global::Steamworks.Data.HSteamPipe { Value = 1 };
        public static global::Steamworks.Data.HSteamPipe Steamworks_SteamGameServer_Native__SteamGameServer_GetHSteamPipe() => new global::Steamworks.Data.HSteamPipe { Value = 1 };
        public static global::System.IntPtr Steamworks_ISteamAppList__SteamAPI_SteamAppList_v001() => SteamInterface;
        public static global::System.IntPtr Steamworks_ISteamApps__SteamAPI_SteamApps_v008() => SteamInterface;
        public static global::System.IntPtr Steamworks_ISteamController__SteamAPI_SteamController_v008() => SteamInterface;
        public static global::System.IntPtr Steamworks_ISteamFriends__SteamAPI_SteamFriends_v017() => SteamInterface;
        public static global::System.IntPtr Steamworks_ISteamGameSearch__SteamAPI_SteamGameSearch_v001() => SteamInterface;
        public static global::System.IntPtr Steamworks_ISteamGameServer__SteamAPI_SteamGameServer_v015() => SteamInterface;
        public static global::System.IntPtr Steamworks_ISteamGameServerStats__SteamAPI_SteamGameServerStats_v001() => SteamInterface;
        public static global::System.IntPtr Steamworks_ISteamHTMLSurface__SteamAPI_SteamHTMLSurface_v005() => SteamInterface;
        public static global::System.IntPtr Steamworks_ISteamHTTP__SteamAPI_SteamHTTP_v003() => SteamInterface;
        public static global::System.IntPtr Steamworks_ISteamHTTP__SteamAPI_SteamGameServerHTTP_v003() => SteamInterface;
        public static global::System.IntPtr Steamworks_ISteamInput__SteamAPI_SteamInput_v006() => SteamInterface;
        public static global::System.IntPtr Steamworks_ISteamInventory__SteamAPI_SteamInventory_v003() => SteamInterface;
        public static global::System.IntPtr Steamworks_ISteamInventory__SteamAPI_SteamGameServerInventory_v003() => SteamInterface;
        public static global::System.IntPtr Steamworks_ISteamMatchmaking__SteamAPI_SteamMatchmaking_v009() => SteamInterface;
        public static global::System.IntPtr Steamworks_ISteamMatchmakingServers__SteamAPI_SteamMatchmakingServers_v002() => SteamInterface;
        public static global::System.IntPtr Steamworks_ISteamMusic__SteamAPI_SteamMusic_v001() => SteamInterface;
        public static global::System.IntPtr Steamworks_ISteamMusicRemote__SteamAPI_SteamMusicRemote_v001() => SteamInterface;
        public static global::System.IntPtr Steamworks_ISteamNetworking__SteamAPI_SteamNetworking_v006() => SteamInterface;
        public static global::System.IntPtr Steamworks_ISteamNetworking__SteamAPI_SteamGameServerNetworking_v006() => SteamInterface;
        public static global::System.IntPtr Steamworks_ISteamNetworkingMessages__SteamAPI_SteamNetworkingMessages_SteamAPI_v002() => SteamInterface;
        public static global::System.IntPtr Steamworks_ISteamNetworkingMessages__SteamAPI_SteamGameServerNetworkingMessages_SteamAPI_v002() => SteamInterface;
        public static global::System.IntPtr Steamworks_ISteamNetworkingSockets__SteamAPI_SteamNetworkingSockets_SteamAPI_v012() => SteamInterface;
        public static global::System.IntPtr Steamworks_ISteamNetworkingSockets__SteamAPI_SteamGameServerNetworkingSockets_SteamAPI_v012() => SteamInterface;
        public static global::System.IntPtr Steamworks_ISteamNetworkingUtils__SteamAPI_SteamNetworkingUtils_SteamAPI_v004() => SteamInterface;
        public static global::System.IntPtr Steamworks_ISteamParentalSettings__SteamAPI_SteamParentalSettings_v001() => SteamInterface;
        public static global::System.IntPtr Steamworks_ISteamParties__SteamAPI_SteamParties_v002() => SteamInterface;
        public static global::System.IntPtr Steamworks_ISteamRemotePlay__SteamAPI_SteamRemotePlay_v002() => SteamInterface;
        public static global::System.IntPtr Steamworks_ISteamRemoteStorage__SteamAPI_SteamRemoteStorage_v016() => SteamInterface;
        public static global::System.IntPtr Steamworks_ISteamScreenshots__SteamAPI_SteamScreenshots_v003() => SteamInterface;
        public static global::System.IntPtr Steamworks_ISteamTimeline__SteamAPI_SteamTimeline_v004() => SteamInterface;
        public static global::System.IntPtr Steamworks_ISteamUGC__SteamAPI_SteamUGC_v020() => SteamInterface;
        public static global::System.IntPtr Steamworks_ISteamUGC__SteamAPI_SteamGameServerUGC_v020() => SteamInterface;
        public static global::System.IntPtr Steamworks_ISteamUser__SteamAPI_SteamUser_v023() => SteamInterface;
        public static global::System.IntPtr Steamworks_ISteamUserStats__SteamAPI_SteamUserStats_v013() => SteamInterface;
        public static global::System.IntPtr Steamworks_ISteamUtils__SteamAPI_SteamUtils_v010() => SteamInterface;
        public static global::System.IntPtr Steamworks_ISteamUtils__SteamAPI_SteamGameServerUtils_v010() => SteamInterface;
        public static global::System.IntPtr Steamworks_ISteamVideo__SteamAPI_SteamVideo_v007() => SteamInterface;
    }
}
