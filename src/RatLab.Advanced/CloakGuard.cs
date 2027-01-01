using HarmonyLib;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.Advanced;

/// <summary>隐身期间保留走动与视角，清空本机候选，让原版正常结束尚在进行的交互。</summary>
[HarmonyPatch]
internal static class CloakGuard
{
    [HarmonyPrefix, HarmonyPatch(typeof(PlayerController), "PerformInteractions")]
    private static void PrepareInteractions(PlayerController __instance)
    {
        if (Gamble.Contains(__instance))
        {
            // 只从原版射线已选中的候选里筛选。放碗后须再次按下交互键才能抓鼠。
            var actions = __instance.PossibleInteractables;
            if (__instance is not ChefController cook || !cook.IsControlled || cook.IsHoldingItem)
            {
                actions.Clear();
                return;
            }
            for (int i = actions.Count - 1; i >= 0; i--)
            {
                var action = actions[i];
                if (action && action.InteractionKey == InteractionKey.Use &&
                    ((action is PickUpInteractable item && Gamble.CanLift(cook, item)) ||
                     (action is RatPickupInteractable grip && Gamble.CanCatch(cook, grip.Rat))))
                    continue;
                actions.RemoveAt(i);
            }
            return;
        }
        if (PropInteraction.Blocked(__instance))
        {
            __instance.PossibleInteractables.Clear();
            return;
        }
        if (Duel.Contains(__instance))
        {
            // 不跳过原版收尾。只有胜负未定时才保留厨师手上这把枪的开火键。
            var actions = __instance.PossibleInteractables;
            var duel = Duel.State;
            for (int i = actions.Count - 1; i >= 0; i--)
                if (duel.Phase != DuelPhase.Active || __instance is not ChefController ||
                    actions[i] is not GunInteractable gun || !gun.IsSpawned || gun.NetworkObjectId != duel.Gun)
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
    private static bool Grab(RatPickupInteractable __instance, NetworkBehaviourReference rat, NetworkBehaviourReference chef)
    {
        var target = __instance.Rat;
        if (Duel.Contains(target))
            return false;
        if (chef.TryGet(out ChefController cook) && Gamble.Contains(cook))
        {
            if (!target || !rat.TryGet(out RatController body) || body != target || !__instance.IsSpawned ||
                !__instance.isActiveAndEnabled || !Gamble.CanCatch(cook, target) || !__instance.CanBeInteractedBy(cook))
                return false;
            if (!__instance.IsServer)
                return true;
            var bounds = target.CharacterController.bounds;
            return InReach(cook, bounds.center, bounds.extents.magnitude);
        }
        // 清场通知和两个拥有端的回场位置会先后到达。仍在备餐间的身体不能按餐厅规则抓取。
        if (__instance.IsServer && (InKitchen(cook) || InKitchen(target)))
            return false;
        if (__instance.IsServer && Sentry.Held(target) && !Sentry.CanTake(__instance, rat, cook))
            return false;
        return !Gamble.Contains(target) && Allowed(chef, grab: true);

        static bool InKitchen(PlayerController actor) =>
            actor && actor.CharacterController && BowlStage.InBounds(actor.CharacterController.transform.position);
    }

    // 原版拾取 RPC 不含射线。房主用同步眼位复核距离、朝向和遮挡，给移动和插值留出 20 厘米。
    internal static bool InReach(ChefController chef, Vector3 point, float radius)
    {
        var eye = chef.CameraPositionTransform;
        var body = chef.CharacterController;
        if (!eye || !body || !body.enabled)
            return false;
        var delta = point - eye.position;
        const float tolerance = .20f;
        return delta.magnitude <= chef.MaxGrabDistance + radius + tolerance &&
            DuelAim.ValidView(body, eye, eye.position, delta.normalized, tolerance) &&
            !Physics.Linecast(eye.position, point, FieldEffects.Walls, QueryTriggerInteraction.Ignore);
    }

    [HarmonyPrefix, HarmonyPatch(typeof(PickUpInteractable), nameof(PickUpInteractable.PickupServerRpc))]
    private static bool PickUp(PickUpInteractable __instance, NetworkBehaviourReference player) =>
        BowlProps.Contains(__instance) || Allowed(player, pickUp: true);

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
                !((grab || pickUp) && chef.IsServer && Plugin.Active && ChefSkills.HasGunslinger && DuelGun.Held(chef)),
            // 物品交接另由 PropPickup 核对双方。这里拒绝已发出的读条与点按。
            RatController rat when !pickUp && PropInteraction.Blocked(rat) => false,
            RatController rat => !Duel.Contains(rat) && !Puppet.IsShell(rat) && !RatStatus.Restrained(rat),
            _ => true
        };
}
