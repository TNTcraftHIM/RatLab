using System.Collections.Generic;
using HarmonyLib;
using RatLab.API;
using UnityEngine;

namespace RatLab.Advanced;

[HarmonyPatch]
internal static partial class PoisonAlarm
{
    static partial void MarkSource(GameScreen screen, Vector3 point);

    private static readonly HashSet<RatEatable> Triggered = new();
    private static bool _enabled;

    internal static void Reset(bool enabled = false)
    {
        Triggered.Clear();
        _enabled = enabled;
    }

    // 原版在房主确认拾取后已写入双方持物关系和所有权。重复 RPC、转手或再次下药都不重置这份食物。
    [HarmonyPostfix, HarmonyPatch(typeof(PickUpInteractable), nameof(PickUpInteractable.PickupServerRpc))]
    private static void PickedUp(PickUpInteractable __instance, ulong clientId)
    {
        if (!_enabled || !Plugin.Active || !__instance.IsServer || !__instance.IsSpawned ||
            !__instance.TryGetComponent<RatEatable>(out var food) || !food.IsSpawned ||
            food.PickupInteractable != __instance || !food.IsPoisonedVar.Value ||
            __instance.HeldBy is not RatController rat || !RatStatus.CurrentBody(rat) ||
            rat.HeldObject != __instance || rat.OwnerClientId != clientId || __instance.OwnerClientId != clientId ||
            !RatStatus.CanLocate(rat) || !Triggered.Add(food))
            return;

        var point = __instance.transform.position;
        foreach (var chef in GameManager.instance.ChefControllers)
        {
            if (!chef || !chef.IsSpawned || chef.IsBotVar.Value || Round.ControlledPlayer(chef.OwnerClientId) != chef)
                continue;
            Session.Emit(new Cast
            {
                Kind = EffectKind.PoisonAlarm,
                Actor = chef.NetworkObjectId,
                Start = chef.NetworkManager.ServerTime.Time,
                X = point.x,
                Y = point.y,
                Z = point.z
            }, chef.OwnerClientId);
        }
    }

    internal static void Show(Cast cast)
    {
        // 原版警报 RPC 会把位置广播到全场。只在收到私信的厨师端调用原版界面，保留方向和提示音。
        if (!LocalView.HasRoles || GameManager.instance.GetControlledPlayerController() is not ChefController chef ||
            !chef.IsOwner || chef.NetworkObjectId != cast.Actor || !LocalView.TryGetState(chef, out _) ||
            !GameCanvas.instance || GameCanvas.instance.ShowLoadingScreen)
            return;
        double age = chef.NetworkManager.ServerTime.Time - cast.Start;
        var screen = GameCanvas.instance.GetScreen<GameScreen>();
        if (!screen || age is < -.5 or >= 3)
            return;
        var point = new Vector3(cast.X, cast.Y, cast.Z);
        screen.ShowAlertMessage(point);
        MarkSource(screen, point);
        Panel.Notify(Words.Events["poison.alarm"]);
    }
}
