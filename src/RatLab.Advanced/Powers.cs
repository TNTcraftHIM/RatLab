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
        foreach (var chef in game.ChefControllers)
        {
            if (!chef || !chef.IsSpawned || !DropHeld(chef))
                continue;
            var notice = new Cast { Kind = EffectKind.ThunderDrop, Actor = chef.NetworkObjectId };
            Session.Emit(notice, chef.OwnerClientId);
            if (chef.OwnerClientId != rat.OwnerClientId)
                Session.Emit(notice, rat.OwnerClientId);
        }
        return true;
    }

    // 只在施放成功的这一刻松手。雷幕期间重抓、捡回和原版天气均不再触发。
    private static bool DropHeld(ChefController chef)
    {
        if (chef.HeldRat is RatController held && held)
        {
            held.GetComponentInChildren<RatPickupInteractable>().DropRatServerRpc(new(held), new(chef));
            return !chef.HeldRat && !held.IsHeldByChef;
        }
        var item = chef.HeldObject;
        if (!item || !item.IsSpawned || item.HeldBy != chef)
            return false;
        item.Drop(chef);
        return !chef.HeldObject && !item.HeldBy;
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
