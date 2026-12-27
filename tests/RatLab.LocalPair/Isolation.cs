using HarmonyLib;
using Netcode.Transports.Facepunch;

namespace RatLab.LocalPair;

// Only applied after validating the command line, role file and batch-only environment.
// Leave the game's result, spawn, role, network and victory checks intact.
[HarmonyPatch]
internal static class Isolation
{
    // Unity does not guarantee the order of GameManager.Awake and the transport's Awake.
    // Prevent both SteamClient.Init and its matching Shutdown in this isolated process.
    [HarmonyPrefix, HarmonyPatch(typeof(FacepunchTransport), "Awake")]
    private static bool NoPlatformInit(FacepunchTransport __instance)
    {
        __instance.enabled = false;
        return false;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(FacepunchTransport), "OnDestroy")]
    private static bool NoPlatformShutdown() => false;

    // The local-only harness has no Steam client or beta branch. Keep the optional
    // test-mode lobby note disabled; exercise normal Versus with the real four plugins.
    [HarmonyPrefix, HarmonyPatch(typeof(TestModeEnabler), "TestModePossible")]
    private static bool NoBetaPostit(ref bool __result)
    {
        __result = false;
        return false;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(GameManager), nameof(GameManager.UseSteamNetwork), MethodType.Getter)]
    private static bool LocalTransport(ref bool __result)
    {
        __result = false;
        return false;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(SteamNetworkManager), nameof(SteamNetworkManager.StartHost))]
    private static bool NoHost() => false;

    [HarmonyPrefix, HarmonyPatch(typeof(SteamNetworkManager), nameof(SteamNetworkManager.StartClient))]
    private static bool NoClient() => false;

    [HarmonyPrefix, HarmonyPatch(typeof(SteamNetworkManager), nameof(SteamNetworkManager.JoinLobby))]
    private static bool NoJoin() => false;

    [HarmonyPrefix, HarmonyPatch(typeof(SteamNetworkManager), "OnGameLobbyJoinRequested")]
    private static bool NoInvite() => false;

    [HarmonyPrefix, HarmonyPatch(typeof(FMOD.System), nameof(FMOD.System.setOutput))]
    private static void Silent(ref FMOD.OUTPUTTYPE output) => output = FMOD.OUTPUTTYPE.NOSOUND;

    [HarmonyPrefix, HarmonyPatch(typeof(GameManager), nameof(GameManager.GetMyName))]
    private static bool Anonymous(ref string __result)
    {
        __result = PairProbe.Role;
        return false;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(SettingsScreen), nameof(SettingsScreen.SaveSettings))]
    private static bool NoSave() => false;

    [HarmonyPrefix, HarmonyPatch(typeof(GameManager), nameof(GameManager.UnlockHat))]
    private static bool NoHats() => false;

    [HarmonyPrefix, HarmonyPatch(typeof(GameManager), nameof(GameManager.UnlockSteamAchievement))]
    private static bool NoAchievements() => false;

    [HarmonyPostfix, HarmonyPatch(typeof(SettingsScreen), "LoadSettings")]
    private static void TemporarySettings()
    {
        var settings = GameSettings.Current;
        if (settings == null)
            return;
        settings.SkipIntro = true;
        settings.Fullscreen = false;
        settings.ResolutionWidth = 640;
        settings.ResolutionHeight = 360;
        settings.FramerateLimit = 30;
        settings.MasterVolume = 0f;
        settings.VoiceActivationMode = VoiceActivationMode.Disabled;
    }

    // Only the physical input edge is supplied. Plugin.Update polls the real input path.
    [HarmonyPostfix, HarmonyPatch(typeof(InputController), nameof(InputController.GetSprintStarted))]
    private static void Sprint(ref bool __result) => __result |= PairProbe.Pressed(false);

    [HarmonyPostfix, HarmonyPatch(typeof(InputController), nameof(InputController.GetInteractionStartTriggered))]
    private static void Use(InteractionKey key, ref bool __result)
    {
        if (key == InteractionKey.Use)
            __result |= PairProbe.Pressed(true);
    }
}
