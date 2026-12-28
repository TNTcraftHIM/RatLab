using System.Collections.Generic;
using HarmonyLib;
using RatLab.API;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.Advanced;

/// <summary>地上的机关始终由原版管理。每具中夹的身体只记录一段剩余路程。</summary>
[HarmonyPatch]
internal sealed class TrapSnare
{
    private static readonly TextTable Copy = new(typeof(TrapSnare), "traps");
    private static readonly List<TrapSnare> Attached = new();
    private static Collider[] Pressure = new Collider[32];
    private static readonly int Walls = LayerMask.GetMask("Default", "Cage", "DontPush");
    private readonly RatController _rat;
    private readonly Cast _notice;
    private readonly SnareRules _walk;
    private double _repeatAt;

    private TrapSnare(RatController rat, Cast notice)
    {
        _rat = rat;
        _notice = notice;
        _walk = new SnareRules(notice.Start);
        _repeatAt = notice.Start + 1;
    }

    private static bool Enabled => Plugin.Active && Plugin.TrapsEnabled;

    public static void Reset()
    {
        foreach (var snare in Attached)
            snare.CancelHelp();
        Attached.Clear();
    }

    private static TrapSnare Find(RatController rat)
    {
        foreach (var snare in Attached)
            if (ReferenceEquals(snare._rat, rat) && snare._notice.Actor == rat.NetworkObjectId)
                return snare;
        return null;
    }

    public static float Remaining(PlayerController player)
    {
        if (!Enabled)
            return -1;
        return player is RatController rat ? Find(rat)?._walk.Remaining ?? 0 : 0;
    }

    private static bool Target(RatController rat) => RatStatus.CurrentBody(rat) &&
        rat.RatStateVar.Value != RatController.RatState.Dead && !rat.IsHeldByChef &&
        !rat.EnteredObject && !Puppet.IsShell(rat);

    // 只替换强化局房主的夹口查询。原版 Update 仍负责触发、警报、眩晕和记分。
    [HarmonyPrefix, HarmonyPatch(typeof(Mousetrap), "IsHittingAnything")]
    private static bool Trigger(Mousetrap __instance, ref RatController rc, ref bool __result)
    {
        if (!Enabled || !__instance.IsServer || !__instance.IsOwner || !__instance.IsSpawned ||
            __instance.HasTriggeredVar.Value || __instance.Pickup.HeldBy)
            return true;
        __result = Pressed(__instance, out rc);
        if (!__result)
            return false;
        bool caught = Target(rc);
        var point = __instance.transform.position;
        var notice = new Cast
        {
            Kind = EffectKind.Trap,
            Actor = caught ? rc.NetworkObjectId : __instance.NetworkObjectId,
            Start = __instance.NetworkManager.ServerTime.Time,
            X = point.x,
            Y = point.y,
            Z = point.z,
            Yaw = caught ? SnareRules.Distance : -1
        };
        if (caught)
        {
            // 再次夹伤刷新路程，旧的救助读条不能直接治好新伤。
            for (int i = 0; i < Attached.Count; i++)
            {
                var previous = Attached[i];
                if (previous._notice.Actor != notice.Actor)
                    continue;
                previous.CancelHelp();
                Attached.RemoveAt(i);
                break;
            }
            Attached.Add(new TrapSnare(rc, notice));
        }
        Session.Emit(notice);
        return false;
    }

    public static bool Tick()
    {
        if (Attached.Count == 0)
            return false;
        if (!Enabled)
        {
            Reset();
            return true;
        }

        double now = GameManager.instance.NetworkManager.ServerTime.Time;
        bool changed = false;
        for (int i = Attached.Count - 1; i >= 0; i--)
        {
            var snare = Attached[i];
            if (snare.Advance(now))
                continue;
            snare.CancelHelp();
            snare.Release(now);
            changed = true;
        }
        return changed;
    }

    private bool Advance(double now)
    {
        if (!RatStatus.CurrentBody(_rat, includeProjection: true) || _rat.NetworkObjectId != _notice.Actor ||
            _rat.RatStateVar.Value == RatController.RatState.Dead || !_rat.CharacterController)
            return false;
        var point = _rat.CharacterController.transform.position;
        bool walking = _rat.CharacterController.enabled && _rat.IsGroundedOrClimbing && !_rat.IsStunnedOrDead() &&
            _rat != Projection.Body && !Puppet.IsShell(_rat) && RatStatus.Free(_rat);
        _walk.Sample(now, walking, point.x, point.z);
        if (_walk.Remaining <= 0)
            return false;
        // 中途加入或错过首帧时也能看到队友的夹子。复用原时间戳，不重播警报。
        if (now >= _repeatAt)
        {
            _repeatAt = now + 1;
            Session.Emit(_notice);
        }
        return true;
    }

    private void CancelHelp()
    {
        // 退出或换课后，旧读条不能再走原版唤醒。关服和已退场的对象不写网络变量。
        if (!_rat || !_rat.IsSpawned || !_rat.IsServer || _rat.NetworkObjectId != _notice.Actor)
            return;
        var net = _rat.NetworkManager;
        if (!net || !net.IsListening || net.ShutdownInProgress)
            return;
        var help = _rat.GetComponentInChildren<RatReviveInteractable>();
        if (help && help.IsTimingVar.Value)
            help.IsTimingVar.Value = false;
    }

    private void Release(double now)
    {
        Attached.Remove(this);
        var notice = _notice;
        notice.Yaw = 0;
        notice.Start = now;
        Session.Emit(notice);
    }

    // 原生候选负责准星、按键、持续一秒和松手取消。房主在读满时重新核对两具身体。
    private static bool CanHelp(RatController helper, RatController target) =>
        helper && target && helper != target && helper.IsSpawned && target.IsSpawned && !helper.HeldObject &&
        !helper.IsStunnedOrDead() && target.RatStateVar.Value != RatController.RatState.Dead && !Projection.IsBody(target) &&
        !Puppet.IsShell(helper) && !Puppet.IsShell(target) && RatStatus.Free(helper) && RatStatus.Free(target) &&
        Vector3.Distance(helper.CharacterController.transform.position, target.CharacterController.transform.position) <=
            Mathf.Max(RatStatus.Reach, helper.MaxInteractDistance + helper.InteractRadius) && RatStatus.ClearPath(helper, target);

    [HarmonyPostfix, HarmonyPatch(typeof(RatReviveInteractable), nameof(RatReviveInteractable.CanBeInteractedBy))]
    private static void OfferHelp(RatReviveInteractable __instance, PlayerController po, ref bool __result)
    {
        if (po is not RatController helper || !LocalView.InMatch)
            return;
        var target = __instance.GetComponentInParent<RatController>();
        if (TrapView.Attached(target))
            __result = (!__instance.IsTimingVar.Value || __instance.InteractingPlayer == helper) && CanHelp(helper, target);
        else if (!__result && (!__instance.IsTimingVar.Value || __instance.InteractingPlayer == helper))
            __result = Devour.Offered(helper, target);
    }

    [HarmonyPostfix, HarmonyPatch(typeof(RatReviveInteractable), nameof(RatReviveInteractable.GetText))]
    private static void HelpCaption(RatReviveInteractable __instance, PlayerController po, ref string __result)
    {
        var target = __instance.GetComponentInParent<RatController>();
        if (TrapView.Attached(target))
            __result = Copy[target.IsStunnedOrDead() ? "revive" : "release"];
        else if (po is RatController eater && Devour.Offered(eater, target))
            __result = Devour.Caption(target);
    }

    [HarmonyPostfix, HarmonyPatch(typeof(RatReviveInteractable), nameof(RatReviveInteractable.GetStatusBarText))]
    private static void HelpProgress(RatReviveInteractable __instance, ref string __result)
    {
        var target = __instance.GetComponentInParent<RatController>();
        if (TrapView.Attached(target))
            __result = Copy[target.IsStunnedOrDead() ? "reviving" : "releasing"];
        else if (__instance.InteractingPlayer is RatController eater && Devour.Offered(eater, target))
            __result = Devour.Progress;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(RatReviveInteractable), nameof(RatReviveInteractable.CompleteStatusInteraction))]
    private static bool FinishHelp(RatReviveInteractable __instance, PlayerController po)
    {
        if (Devour.Finish(__instance, po))
            return false;
        if (!Enabled || !__instance.IsServer)
            return true;
        var target = __instance.GetComponentInParent<RatController>();
        var snare = Find(target);
        if (snare == null)
            return true;
        if (!__instance.IsTimingVar.Value || __instance.InteractingPlayer != po)
            return false;
        if (po is RatController helper && RatStatus.CurrentBody(helper) && RatStatus.CurrentBody(target) &&
            CanHelp(helper, target))
        {
            snare.Release(target.NetworkManager.ServerTime.Time);
            if (target.RatStateVar.Value == RatController.RatState.Stunned)
                return true;
        }
        __instance.IsTimingVar.Value = false;
        __instance.FillAmountVar.Value = 0;
        return false;
    }

    // 触发与复位共用原版盒体。碰撞顺序不固定，物件先压到也要继续找鼠。
    private static bool Pressed(Mousetrap trap, out RatController target)
    {
        var box = trap.CheckCollider;
        var bounds = box.bounds;
        int count;
        // 食物堆满缓冲区时再查一次，避免漏掉后面的鼠。扩容后继续复用。
        while ((count = Physics.OverlapBoxNonAlloc(bounds.center, bounds.extents, Pressure, box.transform.rotation,
            trap.CheckLayerMask, QueryTriggerInteraction.Ignore)) == Pressure.Length)
            Pressure = new Collider[Pressure.Length * 2];

        target = null;
        bool loose = false;
        for (int i = 0; i < count; i++)
        {
            var hit = Pressure[i];
            if (hit.isTrigger || hit.CompareTag("NotReallyRat"))
                continue;
            var rat = hit.GetComponentInParent<RatController>();
            if (rat)
            {
                // 保留原版对其它鼠身体的判断，同时优先让真正能受伤的鼠中夹。
                target = rat;
                if (trap.HasTriggeredVar.Value || Target(rat))
                    break;
                continue;
            }
            if (loose || !hit.attachedRigidbody || hit.GetComponentInParent<PickUpInteractable>() is not { } item ||
                item == trap.Pickup || item.HeldBy)
                continue;
            // 香烟也有 RatEatable，只有能补饱食的食物不压夹。
            loose = !item.TryGetComponent<RatEatable>(out var food) || !(food.FoodAmount > 0);
        }
        System.Array.Clear(Pressure, 0, count);
        return target || loose;
    }

    private static bool Ready(ChefController chef, Mousetrap trap) =>
        trap && trap.IsSpawned && trap.HasTriggeredVar.Value && !trap.Pickup.HeldBy &&
        chef && !chef.IsHoldingItem;

    private static bool LocalTrap(Placeable place, ChefController chef, out Mousetrap trap)
    {
        trap = null;
        return LocalView.TryGetState(chef, out var state) && state.TrapMeters >= 0 &&
            place.TryGetComponent(out trap) && trap.Placeable == place && trap.Pickup.HeldBy != chef;
    }

    [HarmonyPostfix, HarmonyPatch(typeof(Placeable), nameof(Placeable.CanBeInteractedBy))]
    private static void OfferReset(Placeable __instance, PlayerController po, ref bool __result)
    {
        if (!__result && po is ChefController chef && LocalTrap(__instance, chef, out var trap))
            __result = Ready(chef, trap) && !LocalView.Cloaked(chef) && !Pressed(trap, out _);
    }

    [HarmonyPostfix, HarmonyPatch(typeof(Placeable), nameof(Placeable.GetText))]
    private static void ResetCaption(Placeable __instance, PlayerController po, ref string __result)
    {
        if (po is ChefController chef && LocalTrap(__instance, chef, out var trap) && Ready(chef, trap))
            __result = Copy["reset"];
    }

    // 放置键只在空手瞄准已触发的原夹时加一个动作。禁止走原版的放手、传送流程。
    [HarmonyPrefix, HarmonyPatch(typeof(Placeable), nameof(Placeable.CompleteInstantInteraction))]
    private static bool RequestReset(Placeable __instance, PlayerController po)
    {
        if (po is not ChefController chef || !LocalTrap(__instance, chef, out var trap))
            return true;
        if (Ready(chef, trap) && !LocalView.Cloaked(chef))
            __instance.StartTimedInteractionServerRpc(new NetworkBehaviourReference(chef));
        return false;
    }

    [HarmonyPostfix, HarmonyPatch(typeof(Interactable), nameof(Interactable.StartTimedInteractionServerRpc))]
    private static void FinishReset(Interactable __instance)
    {
        if (__instance is RatReviveInteractable help)
            Devour.Start(help);
        if (__instance is not Placeable place || !place.IsServer || !place.IsTimingVar.Value ||
            !place.TryGetComponent<Mousetrap>(out var trap) || trap.Placeable != place)
            return;
        // Placeable 原本只有瞬时放置。借用其原生交互请求，当次即结清，不开启读条。
        var actor = place.InteractingPlayer;
        place.CompleteStatusInteraction(actor);
        if (!Enabled || actor is not ChefController chef || Round.ControlledPlayer(chef.OwnerClientId) != chef ||
            !trap.IsOwner || !Ready(chef, trap) || Cloak.IsActive(chef))
            return;
        var eye = chef.CameraPositionTransform.position;
        // 放置时原点贴着地面。瞄准实际夹口，地板或夹子自身不能成为遮挡物。
        var point = trap.CheckCollider.bounds.center;
        if (!(Vector3.Distance(eye, point) <= chef.MaxGrabDistance + .2f) ||
            (Physics.Linecast(eye, point, out var hit, Walls, QueryTriggerInteraction.Ignore) &&
                hit.collider.GetComponentInParent<Mousetrap>() != trap) ||
            Pressed(trap, out _))
            return;
        trap.PlacedBy = chef;
        trap.HasTriggeredVar.Value = false;
        trap.ResetTrapClientRpc();
    }
}
