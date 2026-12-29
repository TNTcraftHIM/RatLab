using HarmonyLib;

namespace RatLab.Practice;

// These patches are installed only by the explicitly launched practice copy.
[HarmonyPatch]
internal static class Isolation
{
    // Only the practice process is muted. Never change Windows audio or a saved profile.
    [HarmonyPrefix, HarmonyPatch(typeof(FMOD.System), nameof(FMOD.System.setOutput))]
    private static void TestAudio(ref FMOD.OUTPUTTYPE output)
    {
        if (Room.Silent)
            output = FMOD.OUTPUTTYPE.NOSOUND;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(SettingsScreen), nameof(SettingsScreen.SaveSettings))]
    private static bool SkipSaving() => false;

    [HarmonyPrefix, HarmonyPatch(typeof(GameManager), nameof(GameManager.UnlockHat))]
    private static bool SkipHats() => false;

    [HarmonyPrefix, HarmonyPatch(typeof(GameManager), nameof(GameManager.UnlockSteamAchievement))]
    private static bool SkipAchievements() => false;

    [HarmonyPrefix, HarmonyPatch(typeof(GameManager), "CheckWinConditions")]
    private static bool KeepPracticing() =>
        RoomChecks.TestingGoalLock || RoomChecks.TestingBonusScore || !API.Round.Active;

    // 1200 是原版无人的练习鼠。它死亡后不能给本机玩家再生成一只幽灵。
    [HarmonyPrefix, HarmonyPatch(typeof(GameManager), nameof(GameManager.CreateGhostRatServerRpc))]
    private static bool SkipPracticeGhost(ulong controllingClientId) =>
        controllingClientId != Exercises.VesselSeat || !API.Round.Active;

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
        __result = Room.Lessons["actor.player"];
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
        if (Room.Silent)
            settings.MasterVolume = 0f;
        settings.VoiceActivationMode = VoiceActivationMode.Disabled;
    }
}
