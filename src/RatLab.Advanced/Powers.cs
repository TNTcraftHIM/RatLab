using System.Collections.Generic;
using HarmonyLib;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.Advanced;

[HarmonyPatch]
internal static class Powers
{
    private static readonly List<NetworkBehaviour> TaskSources = new();
    public static double StormUntil { get; private set; }

    public static void Reset()
    {
        StormUntil = 0;
        TaskSources.Clear();
    }

    public static bool TryThunder(RatController rat)
    {
        if (!Plugin.Active || !rat || !rat.IsServer || !rat.IsSpawned)
            return false;
        var game = GameManager.instance;
        double now = game.NetworkManager.ServerTime.Time;
        if (PowerRules.InStorm(now, StormUntil))
            return false;

        // 无标识的任务警报使用机关自身的位置。只记录这六种来源，保留陷阱和假警报。
        TaskSources.Clear();
        foreach (var source in Object.FindObjectsByType<NetworkBehaviour>(FindObjectsSortMode.None))
        {
            if (source is Computer or CutCableInteractable or NewAlarmInteractable or
                OpenFaucetInteractable or PhoneInteractable or SafeInteractable)
                TaskSources.Add(source);
        }
        StormUntil = now + PowerRules.StormSeconds;
        game.ThunderClientRpc(); // 各玩家自己的雷电设置决定是否播放。
        return true;
    }

    private static bool StormActive(GameManager game) =>
        Plugin.Active && game.IsServer && PowerRules.InStorm(game.NetworkManager.ServerTime.Time, StormUntil);

    [HarmonyPrefix, HarmonyPatch(typeof(GameManager), nameof(GameManager.ShowAlertClientRpc))]
    private static bool AllowAlert(GameManager __instance, Vector3 worldPos) =>
        !StormActive(__instance) || !TaskSources.Exists(source => source && source.transform.position == worldPos);

    [HarmonyPrefix, HarmonyPatch(typeof(GameManager), nameof(GameManager.ShowAlertWithIdClientRpc))]
    private static bool AllowNamedAlert(GameManager __instance, FixedString64Bytes id) =>
        !StormActive(__instance) || !PowerRules.TaskAlarm(id.ToString());
}
