using HarmonyLib;
using Unity.Netcode;

namespace RatLab.Advanced;

/// <summary>隐身期间保留走动与视角，清空本机候选，让原版正常结束尚在进行的交互。</summary>
[HarmonyPatch]
internal static partial class CloakGuard
{
#if RATLAB_PRACTICE
    // 飞行烟测也启用练习规则，但不加载单人房的实物交互。
    static partial void CheckProp(PlayerController player, ref bool blocked);

    private static bool PropBlocked(PlayerController player)
    {
        bool blocked = false;
        CheckProp(player, ref blocked);
        return blocked;
    }
#endif

    [HarmonyPrefix, HarmonyPatch(typeof(PlayerController), "PerformInteractions")]
    private static void PrepareInteractions(PlayerController __instance)
    {
#if RATLAB_PRACTICE
        if (PropBlocked(__instance))
        {
            __instance.PossibleInteractables.Clear();
            return;
        }
#endif
        if (Gamble.Contains(__instance))
        {
            __instance.PossibleInteractables.Clear();
            return;
        }
        if (Duel.Contains(__instance))
        {
            // 不跳过原版收尾。厨师只保留这把枪的开火键，不能放下、补弹或另捡物品。
            var actions = __instance.PossibleInteractables;
            for (int i = actions.Count - 1; i >= 0; i--)
                if (__instance is not ChefController || actions[i] is not GunInteractable gun ||
                    !gun.IsSpawned || gun.NetworkObjectId != Duel.State.Gun)
                    actions.RemoveAt(i);
            return;
        }
        if (__instance is not ChefController chef || !chef.IsControlled)
            return;
        if (Duel.Stunned(chef) || LocalView.Cloaked(chef))
            chef.PossibleInteractables.Clear();
        else
        {
            ExileGuard.HidePickup(chef);
            CageMove.OfferBody(chef);
            TrapSnare.OfferCarryReset(chef);
            Hunt.Interact(chef);
        }
    }

    // 客机可能在收到隐身帧之前就按下交互。真正的抓取与物权变化仍由房主拒绝。
    [HarmonyPrefix, HarmonyPatch(typeof(RatPickupInteractable), nameof(RatPickupInteractable.PickUpRatServerRpc))]
    private static bool Grab(RatPickupInteractable __instance, NetworkBehaviourReference chef) =>
        !Duel.Contains(__instance.Rat) && !Gamble.Contains(__instance.Rat) && Allowed(chef, grab: true);

    [HarmonyPrefix, HarmonyPatch(typeof(PickUpInteractable), nameof(PickUpInteractable.PickupServerRpc))]
    private static bool PickUp(NetworkBehaviourReference player) => Allowed(player, pickUp: true);

    // 原版收到读条请求时不重查候选，先套走队友就不能再开始扶起。
    [HarmonyPrefix, HarmonyPatch(typeof(Interactable), "StartTimedInteractionServerRpc")]
    private static bool StartTimer(Interactable __instance, NetworkBehaviourReference playerReference)
    {
        if (!Allowed(playerReference))
            return false;
        if (__instance is CageDoorInteractable && playerReference.TryGet(out ChefController chef) && chef.IsControlled)
            CageHint.BeginHold(chef);
        return __instance is not RatReviveInteractable rescue || !Puppet.IsShell(rescue.GetComponentInParent<RatController>());
    }

    [HarmonyPrefix, HarmonyPatch(typeof(Interactable), "PerformTapServerRpc")]
    private static bool Tap(NetworkBehaviourReference playerReference) => Allowed(playerReference);

    private static bool Allowed(NetworkBehaviourReference actor, bool grab = false, bool pickUp = false) =>
        !actor.TryGet(out PlayerController player) || player switch
        {
            _ when Gamble.Contains(player) => false,
            // 折返可能提前取消，也可能到时还没落地。只在本次折返仍待裁决时挡住抓鼠。
            ChefController chef => !Duel.Contains(chef) && !Duel.Stunned(chef) &&
                !Cloak.IsActive(chef) && (!grab || !Recall.Pending(chef.NetworkObjectId)) &&
                // 召回先到房主时，旧拾取和抱鼠请求仍以为空手。装弹等持枪交互照常。
                !((grab || pickUp) && chef.IsServer && Plugin.Active && ChefSkills.Gunslinger && DuelGun.Held(chef)),
#if RATLAB_PRACTICE
            // 物品交接另由 PropPickup 核对双方。这里拒绝已发出的读条与点按。
            RatController rat when !pickUp && PropBlocked(rat) => false,
#endif
            RatController rat => !Duel.Contains(rat) && !Puppet.IsShell(rat),
            _ => true
        };
}
