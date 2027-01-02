using System.Collections.Generic;
using RatLab.API;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.Advanced;

// 袋子是餐厅原有的摆设。重排会连货架一起搬，按原物名字分配位号，交互和报警都读现场位置。
internal static class FlourTask
{
    private const GameGoal Goal = ServiceTask.Flour;
    private const int BagCount = 4;
    private static Collider[] _sacks;
    private static int _found;
    private static Collider[] Sacks => _sacks ??= FindSacks();
    private static RaycastHit[] _hits = new RaycastHit[16];

    internal static int Status { get; private set; }
    internal static PlayerController Last { get; private set; }
    internal static int Required => TaskAmounts.Sacks(GameDifficultySettings.Current.ToiletClogAmount, Found);
    // 找袋子时数一次。两端的餐厅一样，数出来也一样。
    private static int Found
    {
        get
        {
            _ = Sacks;
            return _found;
        }
    }
    internal static bool Done => Count(Status) >= Required;

    internal static int Count(int mask)
    {
        int count = 0;
        for (int i = 0; i < BagCount; i++)
            count += (mask >> i) & 1;
        return count;
    }

    private static bool Usable(Collider sack) => sack && sack.enabled && sack.gameObject.activeInHierarchy &&
        !sack.isTrigger && !sack.CompareTag("ChefBlocker") &&
        (Physics.DefaultRaycastLayers & (1 << sack.gameObject.layer)) != 0;

    internal static Collider Sack(int index) =>
        (uint)index < BagCount && Usable(Sacks[index]) ? Sacks[index] : null;

    // 房主抽签时先找，客机有任务提示或割袋效果时才找，不在静态物件上添加交互组件。
    private static Collider[] FindSacks()
    {
        var targets = new Collider[BagCount];
        for (int i = 0; i < targets.Length; i++)
        {
            var bag = GameObject.Find(i == 0 ? "flour_sack" : $"flour_sack ({i})");
            targets[i] = bag ? bag.GetComponent<Collider>() : null;
            if (Usable(targets[i]))
                _found++;
        }
        return targets;
    }

    private static bool Knife(PickUpInteractable item) =>
        item && item.IsSpawned && item.isActiveAndEnabled && item.HoldableByRat &&
        item.ItemId == "knife" && item.NetworkManager == NetworkManager.Singleton;

    internal static bool TryPrepare(GameManager game)
    {
        if (!Round.Active || game != GameManager.instance || game.InTestModeVar.Value ||
            game.CurrentLevel.Id != LevelId.Restaurant)
            return false;
        if (Found == 0)
            return false;
        foreach (var item in Object.FindObjectsByType<PickUpInteractable>(FindObjectsSortMode.None))
            if (Knife(item))
                return true;
        return false;
    }

    private static int Cuts => Round.Active ? Status : ServiceTask.Status(Goal);
    private static bool Open(int mask) => (Plugin.Active || LocalView.InMatch) && ServiceTask.Revealed(Goal) &&
        Count(mask) < Required;

    private static Collider Uncut(int index, int mask) => (mask & (1 << index)) == 0 ? Sack(index) : null;

    internal static void CollectTargets(List<Component> output)
    {
        int mask = Cuts;
        if (!Open(mask))
            return;
        for (int i = 0; i < BagCount; i++)
            if (Uncut(i, mask) is { } sack)
                output.Add(sack);
    }

    internal static Component Nearest(Vector3 origin)
    {
        int mask = Cuts;
        if (!Open(mask))
            return null;
        Collider nearest = null;
        float best = float.PositiveInfinity;
        for (int i = 0; i < BagCount; i++)
        {
            if (Uncut(i, mask) is not { } sack)
                continue;
            float distance = (sack.bounds.center - origin).sqrMagnitude;
            if (distance < best)
                (nearest, best) = (sack, distance);
        }
        return nearest;
    }

    internal static bool CanCut(RatController rat, int index)
    {
        int mask = Cuts;
        if (!Open(mask) || Sack(index) is not { } sack || (mask & (1 << index)) != 0 ||
            !rat || !rat.CharacterController || !rat.CharacterController.enabled || Puppet.IsPropActor(rat))
            return false;
        var held = rat.HeldObject;
        return Knife(held) && PropPickup.Held(rat, held) &&
            ServiceGoals.InReach(rat, sack.bounds.ClosestPoint(rat.CharacterController.transform.position));
    }

    // 和原版一样从鼠眼做球形扫掠。命中袋口的子网格也算，隔墙或隔着另一只袋子不算。
    internal static int Aimed(RatController rat)
    {
        if (!rat || !rat.FirstPersonCameraPosition)
            return -1;
        var held = rat.HeldObject;
        if (!Knife(held) || !Open(Cuts))
            return -1;
        var eye = rat.FirstPersonCameraPosition;
        int count = HitQuery.Cast(eye.position, eye.forward, ref _hits, rat.MaxInteractDistance,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore, rat.InteractRadius);
        float best = float.PositiveInfinity;
        Transform first = null;
        for (int i = 0; i < count; i++)
        {
            var hit = _hits[i];
            if (hit.distance >= best || hit.collider.CompareTag("ChefBlocker") ||
                hit.collider.GetComponentInParent<PlayerController>() ||
                hit.collider.GetComponentInParent<PickUpInteractable>() == held)
                continue;
            first = hit.collider.transform;
            best = hit.distance;
        }
        for (var part = first; part; part = part.parent)
            for (int index = 0; index < BagCount; index++)
                if (Sacks[index] && part == Sacks[index].transform)
                    return index;
        return -1;
    }

    internal static void Receive(ulong sender, ulong actor, int index, ulong held)
    {
        if (!Plugin.Active || GoalLock.Until > 0 || Round.ControlledPlayer(sender) is not RatController rat ||
            rat.NetworkObjectId != actor || !CanCut(rat, index) || rat.HeldObject.NetworkObjectId != held ||
            Aimed(rat) != index)
            return;

        Status |= 1 << index;
        bool done = Done;
        if (done)
            Last = rat;
        ServiceAlerts.Report(Goal, ServiceAlerts.Flour, Sacks[index].bounds.center, done);
        FlourDust.Receive(Status);
    }

    internal static void Reset()
    {
        Status = 0;
        Last = null;
        _sacks = null;
        _found = 0;
        FlourDust.Reset();
    }
}
