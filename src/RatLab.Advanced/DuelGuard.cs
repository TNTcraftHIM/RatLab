using HarmonyLib;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.Advanced;

[HarmonyPatch]
internal static class DuelGuard
{
    // 射线已核对两人的控制权。只在房主准备开场时查读条，不把能放下的物品当成阻碍。
    internal static bool CanEnter(ChefController chef, RatController rat) =>
        Duel.CanChallenge(chef) && CanLeave(chef, rat);

    internal static bool CanLeave(ChefController chef, RatController rat, bool tube = false)
    {
        if (Duel.Stunned(chef) || !RatStatus.CanLocate(rat, tube) ||
            Puppet.IsActor(rat) || rat == Projection.Body || rat.GetCurrentDeathZone() || !RatStatus.CanDropForMove(rat))
            return false;
        var actions = Object.FindObjectsByType<Interactable>(FindObjectsSortMode.None);
        return !RatStatus.Interacting(chef, actions) && !RatStatus.Interacting(rat, actions);
    }

    internal static bool Release(RatController rat) => RatStatus.DropForMove(rat);

    // 物权和 HeldBy 到达客机前，持物的物理步仍可能把整件东西拉到新地点。
    [HarmonyPrefix, HarmonyPatch(typeof(PickUpInteractable), nameof(PickUpInteractable.FixedUpdate))]
    private static bool Follow(PickUpInteractable __instance)
    {
        // 每件物品每个物理步都会来。裁决和本机画面都没有挑战时，省去两次主客机判断。
        bool guessing = !Gamble.Idle;
        if (Duel.Idle && Exile.Idle && !guessing)
            return true;
        if (guessing && __instance.IsOwner && __instance.HeldBy is RatController holder && Gamble.Contains(holder))
            return false;
        var state = Duel.State;
        if (state.Phase == DuelPhase.Lost && state.Gun == __instance.NetworkObjectId &&
            __instance.HeldBy is ChefController chef)
            return !Duel.Stunned(chef);
        return (state.Phase != DuelPhase.Active && Exile.State.Kind == ExileKind.None) || !__instance.IsOwner ||
            __instance.HeldBy is not RatController rat || !Duel.Contains(rat);
    }

    // 钻容器是独立的瞬时请求，可能在鼠本人收到入场通知前已经发出。
    [HarmonyPrefix, HarmonyPatch(typeof(RatEnterable), nameof(RatEnterable.LetRatEnterServerRpc))]
    private static bool Enter(RatEnterable __instance, NetworkBehaviourReference ratReference)
    {
        if (BowlProps.Contains(__instance))
            return ratReference.TryGet(out RatController player) && BowlProps.Entering(__instance, player);
        return !ratReference.TryGet(out RatController rat) ||
            (!Duel.Contains(rat) && !Gamble.Contains(rat) && !RatStatus.Restrained(rat) &&
            (!__instance.IsServer || Puppet.CanEnter(rat, __instance)));
    }

    // 只拦参与者本机的闪光和震屏，其余人的天气和落雷照常。
    [HarmonyPrefix, HarmonyPatch(typeof(GameCamera), nameof(GameCamera.DoThunder))]
    private static bool Thunder() => (Duel.State.Phase != DuelPhase.Active && Exile.State.Kind == ExileKind.None) ||
        !GameManager.instance || !Duel.Contains(GameManager.instance.GetControlledPlayerController());
}
