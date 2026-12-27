using HarmonyLib;

namespace RatLab.Practice;

// These patches are installed only by the explicitly launched practice copy.
[HarmonyPatch]
internal static class Isolation
{
    [HarmonyPrefix, HarmonyPatch(typeof(SettingsScreen), nameof(SettingsScreen.SaveSettings))]
    private static bool SkipSaving() => false;

    [HarmonyPrefix, HarmonyPatch(typeof(GameManager), nameof(GameManager.UnlockHat))]
    private static bool SkipHats() => false;

    [HarmonyPrefix, HarmonyPatch(typeof(GameManager), nameof(GameManager.UnlockSteamAchievement))]
    private static bool SkipAchievements() => false;

    [HarmonyPrefix, HarmonyPatch(typeof(GameManager), "CheckWinConditions")]
    private static bool KeepPracticing() => !API.Round.Active;

    [HarmonyPrefix, HarmonyPatch(typeof(SteamNetworkManager), nameof(SteamNetworkManager.StartHost))]
    private static bool NoLobby() => false;

    [HarmonyPrefix, HarmonyPatch(typeof(SteamNetworkManager), nameof(SteamNetworkManager.StartClient))]
    private static bool NoClient() => false;

    [HarmonyPrefix, HarmonyPatch(typeof(SteamNetworkManager), nameof(SteamNetworkManager.JoinLobby))]
    private static bool NoJoin() => false;

    [HarmonyPrefix, HarmonyPatch(typeof(SteamNetworkManager), "OnGameLobbyJoinRequested")]
    private static bool NoInvite() => false;

    [HarmonyPrefix, HarmonyPatch(typeof(GameManager), nameof(GameManager.GetMyName))]
    private static bool DisplayName(ref string __result)
    {
        __result = "练习玩家";
        return false;
    }

    [HarmonyPostfix, HarmonyPatch(typeof(SettingsScreen), "LoadSettings")]
    private static void TemporarySettings()
    {
        var settings = GameSettings.Current;
        if (settings == null)
            return;
        settings.SkipIntro = true;
        settings.Fullscreen = false;
        settings.ResolutionWidth = 1600;
        settings.ResolutionHeight = 900;
        settings.FramerateLimit = 60;
        settings.VoiceActivationMode = VoiceActivationMode.Disabled;
    }
}
