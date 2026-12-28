using HarmonyLib;
using Unity.Netcode;

namespace RatLab.Advanced;

/// <summary>隐身期间保留走动与视角，清空本机候选，让原版正常结束尚在进行的交互。</summary>
[HarmonyPatch]
internal static class CloakGuard
{
    [HarmonyPrefix, HarmonyPatch(typeof(PlayerController), "PerformInteractions")]
    private static void PrepareInteractions(PlayerController __instance)
    {
        if (__instance is not ChefController chef || !chef.IsControlled)
            return;
        if (LocalView.Cloaked(chef))
            chef.PossibleInteractables.Clear();
        else
            CageMove.OfferBody(chef);
    }

    // 客机可能在收到隐身帧之前就按下交互。真正的抓取与物权变化仍由房主拒绝。
    [HarmonyPrefix, HarmonyPatch(typeof(RatPickupInteractable), nameof(RatPickupInteractable.PickUpRatServerRpc))]
    private static bool Grab(RatPickupInteractable __instance, NetworkBehaviourReference chef) =>
        !StrongMeal.Consumed(__instance.Rat) && Allowed(chef, grab: true);

    [HarmonyPrefix, HarmonyPatch(typeof(PickUpInteractable), nameof(PickUpInteractable.PickupServerRpc))]
    private static bool PickUp(NetworkBehaviourReference player) => Allowed(player);

    [HarmonyPrefix, HarmonyPatch(typeof(Interactable), "StartTimedInteractionServerRpc")]
    private static bool StartTimer(NetworkBehaviourReference playerReference) => Allowed(playerReference);

    [HarmonyPrefix, HarmonyPatch(typeof(Interactable), "PerformTapServerRpc")]
    private static bool Tap(NetworkBehaviourReference playerReference) => Allowed(playerReference);

    private static bool Allowed(NetworkBehaviourReference actor, bool grab = false) =>
        !actor.TryGet(out PlayerController player) || player switch
        {
            // 折返可能提前取消，也可能到时还没落地。只在本次折返仍待裁决时挡住抓鼠。
            ChefController chef => !Cloak.IsActive(chef) && (!grab || !Recall.Pending(chef.NetworkObjectId)),
            RatController rat => !Puppet.IsShell(rat),
            _ => true
        };
}
