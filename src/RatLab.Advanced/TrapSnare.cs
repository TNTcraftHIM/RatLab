using System.Collections.Generic;
using HarmonyLib;
using RatLab.API;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.Advanced;

/// <summary>地上的机关始终由原版管理。每具受伤的身体只记录一段剩余路程。</summary>
[HarmonyPatch]
internal sealed partial class TrapSnare
{
    private static readonly TextTable Copy = new(typeof(TrapSnare), "traps");
    private static readonly List<TrapSnare> Attached = new();
    private static (ChefController Chef, Placeable Place, int Frame) _carryAim;
#if RATLAB_PRACTICE
    // 练习房登记原夹和被夹身体。即使起身时短暂腾空，原夹仍不可复位。
    internal static (Mousetrap Trap, RatController Rat) PracticeCatch { get; set; }
#endif
    private static Collider[] Pressure = new Collider[32];
    private static readonly int Walls = LayerMask.GetMask("Default", "Cage", "DontPush");
    private readonly RatController _rat;
    private Cast _notice;
    private SnareRules _walk;
    private double _repeatAt;

    private TrapSnare(RatController rat)
    {
        _rat = rat;
        _notice = new Cast { Kind = EffectKind.Trap, Actor = rat.NetworkObjectId, Yaw = SnareRules.Distance };
        rat.RatStateVar.OnValueChanged += StateChanged;
    }

    private static bool Enabled => Plugin.Active && Plugin.TrapsEnabled;

    public static void Reset()
    {
        _carryAim = default;
        foreach (var snare in Attached)
            snare.Detach();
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
        return player is RatController rat ? Find(rat)?._walk?.Remaining ?? 0 : 0;
    }

    internal static void Swapped(RatController rat, Vector3 landing) =>
        Find(rat)?._walk?.Swapped(landing.x, landing.z, rat.IsOwner);

    private static bool Target(RatController rat) => RatStatus.CurrentBody(rat) && rat != Projection.Body &&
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
        var point = __instance.transform.position;
        Session.Emit(new Cast
        {
            Kind = EffectKind.Trap,
            Actor = __instance.NetworkObjectId,
            Start = __instance.NetworkManager.ServerTime.Time,
            X = point.x,
            Y = point.y,
            Z = point.z,
            Yaw = -1
        });
        return false;
    }

    // 夹口只报位置。所有伤势都等鼠拥有端真正写入眩晕，已经晕着时再次压夹不重算。
    internal static bool ObserveStun(RatController rat, double now)
    {
        if (!rat || !rat.IsSpawned || rat.RatStateVar.Value != RatController.RatState.Stunned || !rat.CharacterController ||
            Find(rat) != null || !Enabled || !RatStatus.CurrentBody(rat, includeProjection: true))
            return false;
        var snare = new TrapSnare(rat);
        Attached.Add(snare);
        return snare.Injure(now);
    }

    // 练习房单独试用受伤规则。正式插件与无场景测试编译时省去这些调用。
    partial void CheckRescue(RatController.RatState previous, RatController.RatState current);
    partial void ResolveRescue(ref bool treat);
    static partial void CheckWalkingRecovery(ref bool walking);

    // 醒来和再次眩晕可能在同一帧。直接跟随这具身体的状态变化，避免旧读条治好新伤。
    private void StateChanged(RatController.RatState previous, RatController.RatState current)
    {
        CheckRescue(previous, current);
        if (previous == RatController.RatState.Normal && current == RatController.RatState.Stunned &&
            Enabled && RatStatus.CurrentBody(_rat) && _rat.NetworkObjectId == _notice.Actor)
            Injure(_rat.NetworkManager.ServerTime.Time);
    }

    private bool Injure(double now)
    {
        if (_rat == Projection.Body || Puppet.IsShell(_rat))
            return false;
        if (_walk != null)
            CancelHelp();
        _walk = new SnareRules();
        _notice.Start = now;
        _repeatAt = now + 1;
        Session.Emit(_notice);
        return true;
    }

    public static bool Tick()
    {
        if (!Enabled)
        {
            if (Attached.Count == 0)
                return false;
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
            snare.Detach();
            snare.Release(now);
            Attached.RemoveAt(i);
            changed = true;
        }
        foreach (var rat in GameManager.instance.RatControllers)
            changed |= ObserveStun(rat, now);
        return changed;
    }

    private bool Advance(double now)
    {
        if (!RatStatus.CurrentBody(_rat, includeProjection: true) || _rat.NetworkObjectId != _notice.Actor ||
            _rat.RatStateVar.Value == RatController.RatState.Dead || !_rat.CharacterController)
            return false;
        // 客机救醒后尚未回写清醒，或离体时受晕。等这一段晕态结束，不能重复附伤。
        if (_walk == null)
            return _rat.RatStateVar.Value == RatController.RatState.Stunned;
        var point = _rat.CharacterController.transform.position;
        bool walking = _rat.CharacterController.enabled && _rat.IsGroundedOrClimbing && !_rat.IsStunnedOrDead() &&
            _rat != Projection.Body && !Puppet.IsShell(_rat) && RatStatus.Free(_rat);
        CheckWalkingRecovery(ref walking);
        _walk.Sample(now, walking, point.x, point.z);
        if (_walk.Remaining <= 0)
            return false;
        // 中途加入或错过首帧时也能看到队友的伤势。复用原时间戳，不重置痛叫间隔。
        if (now >= _repeatAt)
        {
            _repeatAt = now + 1;
            Session.Emit(_notice);
        }
        return true;
    }

    private void Detach()
    {
        _rat.RatStateVar.OnValueChanged -= StateChanged;
        if (_walk != null)
            CancelHelp();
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
        if (_walk == null)
            return;
        _walk = null;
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
        if (Puppet.IsShell(target))
            __result = false;
        else if (TrapView.Attached(target))
            __result = (!__instance.IsTimingVar.Value || __instance.InteractingPlayer == helper) && CanHelp(helper, target);
    }

    [HarmonyPostfix, HarmonyPatch(typeof(RatReviveInteractable), nameof(RatReviveInteractable.GetText))]
    private static void HelpCaption(RatReviveInteractable __instance, ref string __result)
    {
        var target = __instance.GetComponentInParent<RatController>();
        if (TrapView.Attached(target))
            __result = Copy[target.IsStunnedOrDead() ? "revive" : "release"];
    }

    [HarmonyPostfix, HarmonyPatch(typeof(RatReviveInteractable), nameof(RatReviveInteractable.GetStatusBarText))]
    private static void HelpProgress(RatReviveInteractable __instance, ref string __result)
    {
        var target = __instance.GetComponentInParent<RatController>();
        if (TrapView.Attached(target))
            __result = Copy[target.IsStunnedOrDead() ? "reviving" : "releasing"];
    }

    [HarmonyPrefix, HarmonyPatch(typeof(RatReviveInteractable), nameof(RatReviveInteractable.CompleteStatusInteraction))]
    private static bool FinishHelp(RatReviveInteractable __instance, PlayerController po)
    {
        if (!Enabled || !__instance.IsServer)
            return true;
        var target = __instance.GetComponentInParent<RatController>();
        var snare = Find(target);
        if (snare?._walk == null)
            return true;
        if (!__instance.IsTimingVar.Value || __instance.InteractingPlayer != po)
            return false;
        if (po is RatController helper && RatStatus.CurrentBody(helper) && RatStatus.CurrentBody(target) &&
            CanHelp(helper, target))
        {
            bool treat = true;
            snare.ResolveRescue(ref treat);
            if (treat)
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
                // 进场帧和原版位置同步可能相隔几个物理步。不能用离场前的旧碰撞体压夹。
                if (Duel.Contains(rat))
                    continue;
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
#if RATLAB_PRACTICE
        trap != PracticeCatch.Trap &&
#endif
        chef && !chef.HeldObject && (chef.HeldRat is not { } rat ||
            rat && rat.IsSpawned && rat.HeldByVar.Value.TryGet(out ChefController holder) && holder == chef);

    private static bool LocalTrap(Placeable place, ChefController chef, out Mousetrap trap)
    {
        trap = null;
        return LocalView.TryGetState(chef, out var state) && state.TrapMeters >= 0 &&
            place.TryGetComponent(out trap) && trap.Placeable == place && trap.Pickup.HeldBy != chef;
    }

    [HarmonyPostfix, HarmonyPatch(typeof(Placeable), nameof(Placeable.CanBeInteractedBy))]
    private static void OfferReset(Placeable __instance, PlayerController po, ref bool __result)
    {
        if (__result || po is not ChefController chef || !LocalTrap(__instance, chef, out var trap) ||
            !Ready(chef, trap) || LocalView.Cloaked(chef) || Pressed(trap, out _))
            return;
        if (!chef.HeldRat)
            __result = true;
        // 原版一旦选中 Placeable 就不再提供放鼠。先记下准星扫到的第一只空夹，等原版选完。
        else if (_carryAim.Chef != chef || _carryAim.Frame != Time.frameCount)
            _carryAim = (chef, __instance, Time.frameCount);
    }

    internal static void OfferCarryReset(ChefController chef)
    {
        var (actor, place, frame) = _carryAim;
        _carryAim = default;
        if (actor != chef || frame != Time.frameCount || !place || !place.isActiveAndEnabled || !chef.HeldRat)
            return;
        // 刚抓住时暂不能放下。此后两键并存，遇到送笼等其它操作让原版优先。
        var targets = chef.PossibleInteractables;
        if (targets.Count == 0 || (targets.Count == 1 && targets[0] is RatPickupInteractable drop && drop.Rat == chef.HeldRat))
            targets.Add(place);
    }

    [HarmonyPostfix, HarmonyPatch(typeof(Placeable), nameof(Placeable.GetText))]
    private static void ResetCaption(Placeable __instance, PlayerController po, ref string __result)
    {
        if (po is ChefController chef && LocalTrap(__instance, chef, out var trap) && Ready(chef, trap))
            __result = Copy["reset"];
    }

    // 复位只借用放置键。不放下手中的鼠，也不挪动原夹。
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
