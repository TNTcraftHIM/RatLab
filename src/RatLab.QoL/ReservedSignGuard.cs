using HarmonyLib;
using RatLab.API;
using Unity.Netcode;

namespace RatLab.QoL;

[HarmonyPatch(typeof(PickUpInteractable))]
internal static class ReservedSignGuard
{
    private static bool IsSign(PickUpInteractable item) =>
        item is StealInteractable { GameGoal: GameGoal.StealReservedSign };

    // 另一件物品的拾取会覆盖请求者的手，放下则会清空它。只保护房主已确认的双向持牌关系。
    private static bool HoldingSign(NetworkBehaviourReference player)
    {
        if (!player.TryGet(out PlayerController actor) || actor is not RatController rat || !rat)
            return false;
        var item = rat.HeldObject;
        return item && IsSign(item) && item.HeldBy == rat;
    }

    // 原版由房主先写持有关系、再转交物品所有权。同一张牌只接受第一个有效请求。
    [HarmonyPrefix, HarmonyPatch(nameof(PickUpInteractable.PickupServerRpc))]
    private static bool PickUp(PickUpInteractable __instance, NetworkBehaviourReference player, ulong clientId)
    {
        if (!__instance.IsServer)
            return true;
        if (!IsSign(__instance))
            return !HoldingSign(player);

        // 请求在路上时，老鼠可能已被抓住或交出了身体的控制权。
        return !__instance.HeldBy && player.TryGet(out RatController rat) && rat && Round.ControlledPlayer(clientId) == rat
            && !rat.IsHeldByChef && !rat.IsStunnedOrDead() && !rat.EnteredObject && !rat.HeldObject;
    }

    // 其他人按交互键也会请求放牌。迟到或不匹配的放下不能拆散当前持有关系。
    [HarmonyPrefix, HarmonyPatch(nameof(PickUpInteractable.DropServerRpc))]
    private static bool Drop(PickUpInteractable __instance, NetworkBehaviourReference player)
    {
        if (!__instance.IsServer)
            return true;
        if (!IsSign(__instance))
            return !HoldingSign(player);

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
