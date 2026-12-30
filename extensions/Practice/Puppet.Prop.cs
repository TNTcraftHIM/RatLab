using RatLab.API;
using UnityEngine;

namespace RatLab.Advanced;

internal static partial class Puppet
{
    internal static RatController PropActor { get; private set; }
    internal static PickUpInteractable Prop { get; private set; }

    // 即使原物已被销毁，也把原来的穿戴者交给 Tick 清理外观和输入。
    static partial void ReadProp(ref RatController actor, ref bool held)
    {
        actor = PropActor;
        held = PropPickup.Held(actor, Prop);
    }

    internal static bool HasPropTarget(RatController rat) => PreviewTarget(rat, out bool prop) && prop;

    // 原版只在控制端生成准星下的拾取候选。保留原版选中的那一件，不另找附近物品。
    static partial void FindProp(RatController rat, bool preview, ref PickUpInteractable item, ref bool aimed)
    {
        if (!Plugin.Active || !rat.IsServer || !rat.IsControlled || !GameManager.instance.InTestModeVar.Value)
            return;
        foreach (var action in rat.PossibleInteractables)
        {
            if (action is not PickUpInteractable candidate)
                continue;
            if (candidate && !PropPickup.CanWear(candidate))
                continue;
            aimed = true;
            if (PropPickup.Eligible(rat, candidate) && Available(rat, false) &&
                (preview || StillInReach(rat, candidate)) &&
                !RatStatus.Interacting(rat, preview ? InteractionTimer.Active : null))
                item = candidate;
            return;
        }
    }

    // 原版在刷新候选前先处理 F。只在按下时复核旧目标是否仍被当前视线命中。
    private static bool StillInReach(RatController rat, PickUpInteractable item)
    {
        if (!rat.InFirstPersonVar.Value)
        {
            var bounds = rat.CharacterController.bounds;
            foreach (var part in Physics.OverlapBox(bounds.center, bounds.extents * 2f))
                if (part.GetComponentInParent<PickUpInteractable>() == item)
                    return true;
            return false;
        }
        var eye = rat.FirstPersonCameraPosition;
        float target = float.PositiveInfinity, wall = float.PositiveInfinity;
        foreach (var hit in Physics.SphereCastAll(eye.position, rat.InteractRadius, eye.forward, rat.MaxInteractDistance))
        {
            var part = hit.collider;
            if (part.GetComponentInParent<PickUpInteractable>() == item)
                target = Mathf.Min(target, hit.distance);
            else if (!part.isTrigger && !part.CompareTag("ChefBlocker") &&
                !part.GetComponentInParent<Interactable>() && !part.GetComponentInParent<PlayerController>())
                wall = Mathf.Min(wall, hit.distance);
        }
        return target < wall;
    }

    static partial void WearProp(RatController rat, PickUpInteractable item, ref bool success)
    {
        int round = Round.Id;
        if (!PropPickup.TryEquip(rat, item))
            return;
        if (round != Round.Id || !Plugin.Active || !Available(rat, false) ||
            Jobs.Assigned(rat.OwnerClientId) != Job.Puppeteer || !CanPay(rat.HungerAmountVar.Value))
        {
            PropPickup.Drop(rat, item);
            return;
        }
        PropActor = rat;
        Prop = item;
        PropInteraction.Changed(rat);
        PropLook.Tick();
        success = true;
    }

    static partial void RemoveProp(ChefController chef)
    {
        var actor = PropActor;
        var item = Prop;
        int round = Round.Id;
        if (chef && !CanEscape(actor))
            return;

        // 先恢复碰撞和刚体，再交给原版放下或换手。拿取失败且原物还在，就继续伪装。
        PropLook.Reset();
        bool taken = chef && PropPickup.TryTransfer(actor, item, chef);
        if (!chef)
            PropPickup.Drop(actor, item);
        if (!ReferenceEquals(actor, PropActor) || !ReferenceEquals(item, Prop))
            return;
        if (chef && !taken && PropPickup.Held(actor, item))
        {
            PropLook.Tick();
            return;
        }
        PropActor = null;
        Prop = null;
        PropInteraction.Changed(actor);
        if (taken && round == Round.Id)
            EscapeWithItem(actor);
    }

    private static bool CanEscape(RatController rat) =>
        Plugin.Active && rat && rat.IsSpawned && rat.IsServer && rat.IsControlled &&
        Jobs.Assigned(rat.OwnerClientId) == Job.Puppeteer && Available(rat, false, paired: true) &&
        !rat.EnteredObject && rat.HungerAmountVar.Value > 0f;

    private static void EscapeWithItem(RatController actor)
    {
        if (!CanEscape(actor))
            return;
        GrantEscape(actor);
        // 原物已经交接完毕，下一次 Tick 没有待拆的配对来触发刷新。
        Session.Send(actor.OwnerClientId, Jobs.State(actor));
    }

    // 拿走普通碗只触发脱身，不拆掉碗下仍在跟随的队友或鼠尸。
    internal static void BowlLifted(RatController actor) => EscapeWithItem(actor);
}
