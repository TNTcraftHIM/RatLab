using HarmonyLib;
using RatLab.API;
using Unity.Netcode;

namespace RatLab.Advanced;

[HarmonyPatch]
internal static class PoisonGuard
{
    internal const float Seconds = .8f;

    private static bool Available(Poisonable target, out PickUpInteractable item)
    {
        item = null;
        if (!target.TryGetComponent<RatEatable>(out var food) || !food.IsSpawned ||
            food.IsTimingVar.Value || food.IsPoisonedVar.Value)
            return false;
        item = food.PickupInteractable;
        return item && item.IsSpawned && !item.HeldBy;
    }

    // 原版没有左键候选时仍会给持瓶厨师补一条下药提示。空瓶只跳过这条提示。
    [HarmonyPrefix, HarmonyPatch(typeof(RatPoison), nameof(RatPoison.GetInteractElement))]
    private static bool EmptyBottle(RatPoison __instance, ref DefaultInteractElement __result)
    {
        if (!Plugin.FastPoison || __instance.UsesLeftVar.Value > 0)
            return true;
        __result = null;
        return false;
    }

    // 原版已检查厨师手里有药。客机可能先收到手中引用，不能等瓶子的反向引用和物权才接受按键。
    [HarmonyPostfix, HarmonyPatch(typeof(Poisonable), nameof(Poisonable.CanBeInteractedBy))]
    private static void Offer(Poisonable __instance, ref bool __result)
    {
        if (__result && Plugin.FastPoison)
            __result = Available(__instance, out _);
    }

    [HarmonyPostfix, HarmonyPatch(typeof(Poisonable), nameof(Poisonable.InteractionTime), MethodType.Getter)]
    private static void Duration(ref float __result)
    {
        if (Plugin.FastPoison)
            __result = Seconds;
    }

    // 原版在房主读满后先请求下药，再清空计时。这里只复核，扣药、贴花和食物毒性均由原版写一次。
    [HarmonyPrefix, HarmonyPatch(typeof(Poisonable), nameof(Poisonable.PoisonFoodServerRpc))]
    private static bool Dose(Poisonable __instance, NetworkBehaviourReference poisonReference) =>
        !__instance.IsServer || !Plugin.FastPoison ||
        (__instance.IsSpawned && __instance.isActiveAndEnabled && __instance.IsTimingVar.Value &&
            __instance.FillAmountVar.Value >= 1f && __instance.InteractingPlayer is ChefController chef &&
            chef && !chef.IsBotVar.Value && !chef.HeldRat && Round.ControlledPlayer(Plugin.Seat(chef)) == chef &&
            poisonReference.TryGet(out RatPoison bottle) && PropPickup.Held(chef, bottle) &&
            bottle.UsesLeftVar.Value > 0 && Available(__instance, out var item) &&
            item.OwnerClientId == NetworkManager.ServerClientId);
}
