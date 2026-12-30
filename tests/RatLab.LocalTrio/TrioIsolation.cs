// Share the LocalPair Steam, FMOD, user settings, platform rewards and physical input guards.
global using PairProbe = RatLab.LocalTrio.TrioProbe;
using System.IO;
using BepInEx;
using HarmonyLib;
using UnityEngine;

namespace RatLab.LocalTrio;

[HarmonyPatch]
internal static class TrioIsolation
{
    internal static int BlockedSaves, SettingsLookups, SaveLookups;
    internal static string Scratch(string file) => Path.Combine(Paths.GameRootPath, ".trio-no-profile", file);

    // The directory must stay absent. Load original in-memory defaults in every copy.
    [HarmonyPrefix, HarmonyPatch(typeof(SettingsScreen), "settingsPath", MethodType.Getter)]
    private static bool SettingsPath(ref string __result)
    {
        SettingsLookups++;
        __result = Scratch("settings.json");
        return false;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(SettingsScreen), "sharedSettingsPath", MethodType.Getter)]
    private static bool SharedPath(ref string __result)
    {
        SaveLookups++;
        __result = Scratch("main.sav");
        return false;
    }

    [HarmonyPrefix, HarmonyPriority(Priority.First), HarmonyPatch(typeof(SettingsScreen), nameof(SettingsScreen.SaveSettings))]
    private static void CountSaves() => BlockedSaves++;

    [HarmonyPostfix, HarmonyPriority(Priority.Last), HarmonyPatch(typeof(SettingsScreen), "LoadSettings")]
    private static void LowerGpuLoad()
    {
        var settings = GameSettings.Current;
        if (settings == null)
            return;
        settings.FramerateLimit = 24;
        settings.VideoQuality = VideoQuality.Low;
        settings.Vsync = false;
        settings.VoiceChatVolume = 0;
    }

#if !TRIO_LAST_DRAW
    [HarmonyPostfix, HarmonyPatch(typeof(InputController), nameof(InputController.GetTauntTriggered))]
    private static void Taunt(ref bool __result) => __result = TrioProbe.PressF;
#endif

    [HarmonyPostfix, HarmonyPatch(typeof(InputController), nameof(InputController.GetMove))]
    private static void Move(ref Vector2 __result)
    {
#if TRIO_CARDS
        if (TrioProbe.PhysicalMouseInput)
            return;
#endif
        __result = TrioProbe.Move;
    }

    [HarmonyPostfix, HarmonyPatch(typeof(InputController), nameof(InputController.GetLook))]
    private static void Look(ref Vector2 __result) => __result = TrioProbe.Look;

    [HarmonyPrefix, HarmonyPriority(Priority.First), HarmonyPatch(typeof(RatController), nameof(RatController.TauntServerRpc))]
    private static void SawTaunt(RatController __instance) => TrioProbe.ObserveTaunt(__instance);
}
