using HarmonyLib;
using RatLab.API;
using Unity.Netcode;

namespace RatLab.QoL;

[HarmonyPatch(typeof(PickUpInteractable))]
internal static class ReservedSignGuard
{
    private static bool IsSign(PickUpInteractable item) =>
        item is StealInteractable { GameGoal: GameGoal.StealReservedSign };

    // 原版由房主先写持有关系、再转交物品所有权。同一张牌只接受第一个有效请求。
    [HarmonyPrefix, HarmonyPatch(nameof(PickUpInteractable.PickupServerRpc))]
    private static bool PickUp(PickUpInteractable __instance, NetworkBehaviourReference player, ulong clientId)
    {
        if (!__instance.IsServer || !IsSign(__instance))
            return true;

        // 请求在路上时，老鼠可能已被抓住或交出了身体的控制权。
        return !__instance.HeldBy && player.TryGet(out RatController rat) && rat && Round.ControlledPlayer(clientId) == rat
            && !rat.IsHeldByChef && !rat.IsStunnedOrDead() && !rat.EnteredObject && !rat.HeldObject;
    }

    // 其他人按交互键也会请求放牌。迟到或不匹配的放下不能拆散当前持有关系。
    [HarmonyPrefix, HarmonyPatch(nameof(PickUpInteractable.DropServerRpc))]
    private static bool Drop(PickUpInteractable __instance, NetworkBehaviourReference player)
    {
        if (!__instance.IsServer || !IsSign(__instance))
            return true;

        return player.TryGet(out PlayerController actor) && actor
            && __instance.HeldBy == actor && actor.HeldObject == __instance;
    }

    // 传送先禁用角色控制器。两端引用尚未同步时仅跳过本次持物对齐，确保原版能继续启用控制器。
    [HarmonyPrefix, HarmonyPatch(nameof(PickUpInteractable.HardSetPosition))]
    private static bool Align(PickUpInteractable __instance)
    {
        if (!IsSign(__instance))
            return true;

        var holder = __instance.HeldBy;
        return holder && holder.HeldObject == __instance;
    }
}
