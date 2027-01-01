using System.IO;
using System.Linq;
using BepInEx;
using HarmonyLib;
using Netcode.Transports.Facepunch;
using RatLab.Rooms;
using UnityEngine;

namespace RatLab.Practice;

// These patches are installed only by the explicitly launched practice copy.
[HarmonyPatch]
internal static class Isolation
{
    private static string Scratch => Path.Combine(Paths.GameRootPath, ".qa-empty-profile");
    private static int _paths, _disabled;
    internal static bool LocalProfile => _paths == 3 && !Directory.Exists(Scratch) && !GameManager.instance.UseSteamNetwork;

    internal static bool Installed(string owner)
    {
        // 使用本地传输时原版可以完全跳过 Awake。检查补丁本身即可。
        var patch = Harmony.GetPatchInfo(AccessTools.Method(typeof(FacepunchTransport), "Awake"));
        bool installed = patch != null && patch.Owners.Contains(owner);
        Debug.Log($"[QA] practice isolation installed FacepunchGuard={installed}");
        return installed && !Directory.Exists(Scratch);
    }

    internal static void Report()
    {
        FMODUnity.RuntimeManager.CoreSystem.getOutput(out var output);
        Debug.Log($"[QA] paths={_paths} empty={!Directory.Exists(Scratch)} Steam={GameManager.instance.UseSteamNetwork} output={output} paused={AudioListener.pause} intercepted={_disabled}");
    }

    // 跟双端探针一样，启动和退出时都不接触 Steam。练习房不需要原版测试服便签。
    [HarmonyPrefix, HarmonyPatch(typeof(FacepunchTransport), "Awake")]
    private static bool NoPlatformInit(FacepunchTransport __instance)
    {
        __instance.enabled = false;
        _disabled++;
        return false;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(FacepunchTransport), "OnDestroy")]
    private static bool NoPlatformShutdown() => false;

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

    // 路径指向练习副本内的空目录，沿用原版的无存档默认值。
    [HarmonyPrefix, HarmonyPatch(typeof(SettingsScreen), "settingsPath", MethodType.Getter)]
    private static bool SettingsPath(ref string __result)
    {
        _paths |= 1;
        __result = Path.Combine(Scratch, "settings.json");
        return false;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(SettingsScreen), "sharedSettingsPath", MethodType.Getter)]
    private static bool SharedPath(ref string __result)
    {
        _paths |= 2;
        __result = Path.Combine(Scratch, "main.sav");
        return false;
    }

    // Only the practice process is muted. Never change Windows audio or a saved profile.
    [HarmonyPrefix, HarmonyPatch(typeof(FMOD.System), nameof(FMOD.System.setOutput))]
    private static void TestAudio(ref FMOD.OUTPUTTYPE output)
    {
        if (Room.Silent)
            output = FMOD.OUTPUTTYPE.NOSOUND;
    }

    // 静音时原版仍会为鼠脚步查询声音网格，练习场地可能超出网格范围。沉船餐厅在网格内，水花又跟着脚步出，照常放行。
    [HarmonyPrefix, HarmonyPatch(typeof(RatController), nameof(RatController.PlayFootstepSound))]
    private static bool PlayRatFootstep() => !Room.Silent || NativeReorder.WithFloodedBistro;

    [HarmonyPrefix, HarmonyPatch(typeof(SettingsScreen), nameof(SettingsScreen.SaveSettings))]
    private static bool SkipSaving() => false;

    [HarmonyPrefix, HarmonyPatch(typeof(GameManager), nameof(GameManager.UnlockHat))]
    private static bool SkipHats() => false;

    [HarmonyPrefix, HarmonyPatch(typeof(GameManager), nameof(GameManager.UnlockSteamAchievement))]
    private static bool SkipAchievements() => false;

    [HarmonyPrefix, HarmonyPatch(typeof(GameManager), "CheckWinConditions")]
    private static bool KeepPracticing() =>
#if RATLAB_TEST_ROOM
        TestTasks.Active ||
#else
        ReorderLab.Scoring || RingRun.Scoring || RoomChecks.TestingGoalLock || RoomChecks.TestingBonusScore ||
#endif
        Exercises.CanScoreTarot || !API.Round.Active;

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
