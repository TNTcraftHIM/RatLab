using RatLab.API;
using UnityEngine;

namespace RatLab.Advanced;

internal static partial class Puppet
{
    internal static RatController PropActor { get; private set; }
    internal static PickUpInteractable Prop { get; private set; }

    private static bool _refreshProp;
    private static RaycastHit[] _propHits = new RaycastHit[16];
    private static Collider[] _nearby = new Collider[16];

    // 客机可能先收到配对帧，再收到原版的双向持有。此时已须禁用交互。
    internal static bool IsPropActor(RatController rat) => rat && rat == PropActor && rat.IsSpawned &&
        Prop && Prop.IsSpawned && (rat.IsServer ? PropPickup.Held(rat, Prop) : LocalView.InMatch);

    internal static bool HasPropTarget(RatController rat) => PreviewTarget(rat, out bool prop) && prop;

    // 返回 true 表示这次按键已经选中了物品，即使同帧转身或实物被拿走，也不改套附近的鼠。
    private static bool FindProp(RatController rat, bool preview, out PickUpInteractable item)
    {
        item = null;
        foreach (var action in rat.PossibleInteractables)
        {
            if (action is not PickUpInteractable candidate)
                continue;
            if (candidate && !PropPickup.CanWear(candidate))
                continue;
            if (PropPickup.Eligible(rat, candidate) && Available(rat, false) && StillInReach(rat, candidate) &&
                !RatStatus.Interacting(rat, preview || !rat.IsServer ? InteractionTimer.Active : null))
                item = candidate;
            return true;
        }
        return false;
    }

    // 房主用按下时的鼠眼重查射线。原版同步的眼位和胶囊都须在附近，不越过两者之间的墙。
    internal static bool ResolveProp(RatController rat, PickUpInteractable item, Vector3 point, Vector3 direction)
    {
        var eye = rat.FirstPersonCameraPosition;
        if (!eye || !rat.CharacterController.enabled || !Available(rat, false) ||
            !DuelState.Finite(point.x, point.y, point.z) || !DuelState.Finite(direction.x, direction.y, direction.z) ||
            direction == Vector3.zero)
            return false;
        direction = direction.normalized;
        if (!DuelAim.ValidView(rat.CharacterController, eye, point, direction, rat.MaxInteractDistance))
            return false;
        var candidate = PickupInSight(rat, point, direction);
        return candidate == item && PropPickup.Eligible(rat, candidate) && !RatStatus.Interacting(rat);
    }

    // 原版先处理 F 再刷新候选。提示与起手都复核旧目标，客机做表情时仍按上报的鼠眼射线判断。
    private static bool StillInReach(RatController rat, PickUpInteractable item)
    {
        var eye = rat.FirstPersonCameraPosition;
        if (rat.InFirstPersonVar.Value || !rat.IsServer)
            return eye && PickupInSight(rat, eye.position, eye.forward) == item;
        // 房主本人在第三人称下沿用原版脚边检测，仍只接受当前候选。
        var bounds = rat.CharacterController.bounds;
        int count;
        while ((count = Physics.OverlapBoxNonAlloc(bounds.center, bounds.extents * 2f, _nearby,
            Quaternion.identity, ~0, QueryTriggerInteraction.Collide)) == _nearby.Length)
            _nearby = new Collider[count * 2];
        for (int i = 0; i < count; i++)
            if (_nearby[i].GetComponentInParent<PickUpInteractable>() == item)
                return true;
        return false;
    }

    private static PickUpInteractable PickupInSight(RatController rat, Vector3 origin, Vector3 direction)
    {
        int count = HitQuery.Cast(origin, direction, ref _propHits, rat.MaxInteractDistance,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide, rat.InteractRadius);
        float nearest = float.PositiveInfinity, wall = float.PositiveInfinity;
        PickUpInteractable selected = null;
        for (int i = 0; i < count; i++)
        {
            var hit = _propHits[i];
            var part = hit.collider;
            if (part.CompareTag("ChefBlocker") || part.GetComponentInParent<ChefController>())
                continue;
            var pickup = part.GetComponentInParent<PickUpInteractable>();
            if (pickup && pickup.isActiveAndEnabled && pickup.IsSpawned && pickup.CanBeInteractedBy(rat))
            {
                if (hit.distance < nearest)
                {
                    selected = pickup;
                    nearest = hit.distance;
                }
            }
            else if (!part.isTrigger && !part.GetComponentInParent<Interactable>() && !part.GetComponentInParent<RatController>())
                wall = Mathf.Min(wall, hit.distance);
        }
        return nearest < wall ? selected : null;
    }

    private static bool WearProp(RatController rat, PickUpInteractable item)
    {
        int round = Round.Id;
        if (!PropPickup.TryEquip(rat, item))
            return false;
        if (round != Round.Id || !Plugin.Active || !Available(rat, false) || !PropPickup.Held(rat, item) ||
            Jobs.Assigned(Plugin.Seat(rat)) != Job.Puppeteer || !CanPay(rat.HungerAmountVar.Value))
        {
            PropPickup.Drop(rat, item, force: true);
            return false;
        }
        ShowProp(rat, item);
        return true;
    }

    private static void ReceiveProp(RatController actor, ulong id)
    {
        var item = actor.HeldObject;
        if (!item || item.NetworkObjectId != id)
        {
            var spawns = actor.NetworkManager.SpawnManager;
            if (spawns == null || !spawns.SpawnedObjects.TryGetValue(id, out var obj) || !obj)
                return;
            item = obj.GetComponentInChildren<PickUpInteractable>();
        }
        if (item && item.IsSpawned && item.NetworkObjectId == id && PropPickup.CanWear(item))
            ShowProp(actor, item);
    }

    private static void ShowProp(RatController rat, PickUpInteractable item)
    {
        PropActor = rat;
        Prop = item;
        PropInteraction.Changed(rat);
        PropLook.Tick();
    }

    private static bool RemoveProp(ChefController chef, bool force = false)
    {
        var actor = PropActor;
        var item = Prop;
        int round = Round.Id;
        if (chef && !CanWearProp(actor))
            return false;

        // 先恢复碰撞和刚体，再交给原版放下或换手。拿取失败且原物还在，就继续伪装。
        PropLook.Reset();
        // 掉线后即使身体已销毁，房主仍须交还原物。客机清理只恢复本地画面。
        bool removed = chef ? PropPickup.TryTransfer(actor, item, chef) : PropPickup.Drop(actor, item, force);
        if (!ReferenceEquals(actor, PropActor) || !ReferenceEquals(item, Prop))
            return false;
        if (!removed && !force && PropPickup.Held(actor, item))
        {
            PropLook.Tick();
            return false;
        }
        PropActor = null;
        Prop = null;
        PropInteraction.Changed(actor);
        if (chef && round == Round.Id)
        {
            _refreshProp = true;
            if (removed && CanWearProp(actor))
                GrantEscape(actor);
        }
        return true;
    }

    private static bool CanWearProp(RatController rat) =>
        Plugin.Active && rat && rat.IsSpawned && rat.IsServer && RatStatus.CurrentBody(rat) &&
        Jobs.Assigned(Plugin.Seat(rat)) == Job.Puppeteer && Available(rat, false, paired: true) &&
        !rat.EnteredObject && rat.HungerAmountVar.Value > 0f;

    // 拿走普通碗只触发脱身，不拆掉碗下仍在跟随的队友或鼠尸。
    internal static void BowlLifted(RatController actor)
    {
        if (!CanWearProp(actor))
            return;
        GrantEscape(actor);
        // 原生拾取 RPC 返回后，再由下一次职业更新同步结果。
        _refreshProp = true;
    }
}
