using System.Collections.Generic;
using HarmonyLib;
using RatLab.API;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.Advanced;

/// <summary>地夹沿用原版触发。房主按伤鼠保存治疗进度，拆夹和治疗各有一次按键判定。</summary>
[HarmonyPatch]
internal sealed partial class TrapSnare
{
    private static readonly TextTable Copy = new(typeof(TrapSnare), "traps");
    private static readonly List<TrapSnare> Attached = new();
    private static (ChefController Chef, Placeable Place, int Frame) _carryAim;
    internal const float SelfSeconds = 8f, TreatSeconds = 4f, HelpSeconds = 4f;
    internal const float RepeatSeconds = 8f;
    private const double PulseLifetime = .35;
    private const float CuePoint = TimingWindow.Trigger;
    private static Collider[] Pressure = new Collider[32];
    private static readonly int Walls = LayerMask.GetMask("Default", "Cage", "DontPush");
    // level4 六个原夹的木板宽 .20 米、长 .23348 米，以夹根为中心。
    private const float PlateHalfWidth = .10f, PlateHalfLength = .117f;
    private readonly RatController _rat;
    private RatReviveInteractable _revive;
    private Cast _notice;
    private bool _injured, _answered, _untrapAnswered, _bandaging;
    private float _progress, _elapsed;
    private double _repeatAt, _lastPulse, _advancedAt, _nextProgress;
    private Vector3 _origin;
    private PoisonClock _poison;

    private TrapSnare(RatController rat)
    {
        _rat = rat;
        _notice = new Cast { Kind = EffectKind.Trap, Actor = rat.NetworkObjectId, Yaw = TrapSignal.Injury };
        rat.RatStateVar.OnValueChanged += StateChanged;
    }

    private static bool Enabled => Plugin.Active && Plugin.TrapsEnabled;

    public static void Reset()
    {
        _carryAim = default;
        CaughtTrap.Reset();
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
        return player is RatController rat && Find(rat)?._injured == true ? TrapSignal.Injury : 0;
    }

    internal static void Swapped(RatController rat, Vector3 landing)
    {
        if (Find(rat) is { } snare)
            snare._bandaging = false;
    }

    internal static bool Caught(RatController rat) => rat && CaughtTrap.Held(rat);
    internal static bool Poisoned(RatController rat) =>
        rat && rat.IsSpawned && (rat.IsServer ? Find(rat)?._poison.Active == true : TrapView.Poisoned(rat));
    // 放逐/决斗在交付身体的同一帧就停毒，避免下一次物理步先扣掉半秒。
    internal static void Away(RatController rat, double now)
    {
        if (Find(rat) is not { _poison.Active: true } snare || !snare._poison.Hold(now, true))
            return;
        snare.Publish(now);
    }
    internal static float CareProgress(RatController rat) =>
        rat && rat.IsServer ? Find(rat)?._progress ?? 0 : TrapView.CareProgress(rat);
    internal static float CareElapsed(RatController rat) =>
        rat && rat.IsServer ? Find(rat)?._elapsed ?? 0 : TrapView.CareElapsed(rat);
    internal static bool CueDone(RatController rat) =>
        rat && rat.IsServer ? Find(rat)?._answered == true : TrapView.CueDone(rat);
    internal static bool UntrapDone(RatController rat) =>
        rat && rat.IsServer ? Find(rat)?._untrapAnswered == true : TrapView.UntrapDone(rat);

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
        // 夹子一弹药就用掉。只有真夹住一只鼠时，这份药才跟着这次扣留记到它身上。
        bool coated = TrapCoat.Use(__instance);
        if (rc && rc.RatStateVar.Value == RatController.RatState.Normal && Target(rc))
            CaughtTrap.Contact(__instance, rc, coated);
        var point = __instance.transform.position;
        Session.Emit(new Cast
        {
            Kind = EffectKind.Trap,
            Actor = __instance.NetworkObjectId,
            Start = __instance.NetworkManager.ServerTime.Time,
            X = point.x,
            Y = point.y,
            Z = point.z,
            Yaw = TrapSignal.Mark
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

    // 扣留由夹口接触和实际眩晕共同确认。普通眩晕只附伤，不会把队友的唤醒条变成治疗。
    private void StateChanged(RatController.RatState previous, RatController.RatState current)
    {
        if (!Enabled || !_rat || !_rat.IsSpawned || _rat.NetworkObjectId != _notice.Actor)
            return;
        double now = _rat.NetworkManager.ServerTime.Time;
        if (current == RatController.RatState.Dead)
        {
            CancelHelp();
            Release(now);
        }
        else if (previous == RatController.RatState.Normal && current == RatController.RatState.Stunned &&
            RatStatus.CurrentBody(_rat))
            Injure(now);
        else if (previous == RatController.RatState.Stunned && current == RatController.RatState.Normal && _injured)
        {
            if (Caught(_rat))
            {
                CaughtTrap.Awakened(_rat, now);
                Publish(now);
            }
            else
                CancelHelp();
        }
    }

    private bool Injure(double now)
    {
        if (_rat == Projection.Body || Puppet.IsShell(_rat))
            return false;
        _bandaging = false;
        if (_injured)
            CancelHelp();
        else
        {
            _injured = true;
            _notice.Start = now;
        }
        CaughtTrap.Stunned(_rat, now);
        if (CaughtTrap.TakeCoat(_rat))
            _poison.Start(now, Plugin.PoisonSeconds);
        Publish(now);
        return true;
    }

    internal static void Changed(RatController rat)
    {
        if (rat && rat.IsSpawned && Find(rat) is { _injured: true } snare)
        {
            if (!Caught(rat))
                snare._untrapAnswered = false;
            snare.Publish(rat.NetworkManager.ServerTime.Time);
        }
    }

    // 受伤、脱夹和治愈通知所有人。治疗条只同步给当事者，其余人偶尔补一次，供迟到的身体绑定。
    private void Publish(double now, RatController operatorRat = null)
    {
        var state = _notice;
        bool caught = Caught(_rat);
        state.X = _progress;
        int hold = !caught ? 0 : _rat.IsStunnedOrDead() ? TrapSignal.Stunned : TrapSignal.Awake;
        // 同一只鼠能先拆夹再治疗。只下发当前动作的判定结果，不覆盖另一份记录。
        bool done = caught ? _untrapAnswered : _answered;
        state.Y = hold | (done ? TrapSignal.Done : 0);
        state.Z = caught ? CaughtTrap.Remaining(_rat, now) : _elapsed;
        _nextProgress = now + .10;
        if (!operatorRat)
        {
            _repeatAt = now + RepeatSeconds;
            Session.Emit(state);
            if (_poison.Active)
                Session.Emit(new Cast
                {
                    Kind = EffectKind.Trap,
                    Actor = state.Actor,
                    Start = state.Start,
                    X = _poison.Left(now),
                    Y = _poison.Paused ? 1 : 0,
                    Z = _poison.Total,
                    Yaw = TrapSignal.Poison
                });
            return;
        }
        Session.Emit(state, _rat.OwnerClientId);
        if (operatorRat.OwnerClientId != _rat.OwnerClientId)
            Session.Emit(state, operatorRat.OwnerClientId);
    }

    public static bool Tick()
    {
        if (!Enabled)
        {
            bool hadInjuries = Attached.Count > 0;
            Reset();
            return hadInjuries;
        }

        double now = GameManager.instance.NetworkManager.ServerTime.Time;
        CaughtTrap.Tick(now);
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
        if (!_injured)
            return _rat.RatStateVar.Value == RatController.RatState.Stunned;
        if (_poison.Active)
        {
            // 鼠被带进决斗、放逐或赌局的小房间时，队友够不着，毒先停表。被抱着或关在笼里照常走。
            if (_poison.Hold(now, Duel.Contains(_rat) || Gamble.Contains(_rat)))
                Publish(now);
            if (_poison.Expired(now))
            {
                // 死亡由原版通知各端。鼠的拥有端写入死亡后，StateChanged 再清掉这次伤势。
                _poison = default;
                RatStatus.DropForMove(_rat);
                _rat.KillMeServerRpc();
                return true;
            }
        }
        if (_bandaging)
            Bandage(now);
        if (!_injured)
            return false;
        if (now >= _repeatAt)
            Publish(now);
        return true;
    }

    private void Detach()
    {
        _rat.RatStateVar.OnValueChanged -= StateChanged;
        if (_injured)
            CancelHelp();
    }

    internal static void CancelHelp(RatController rat)
    {
        if (rat)
            Find(rat)?.CancelHelp();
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
        {
            help.IsTimingVar.Value = false;
            help.FillAmountVar.Value = 0;
        }
    }

    private void Release(double now)
    {
        if (!_injured)
            return;
        _injured = _answered = _untrapAnswered = _bandaging = false;
        _progress = _elapsed = 0;
        _poison = default;
        var notice = _notice;
        notice.Yaw = 0;
        notice.Start = now;
        Session.Emit(notice);
    }

    // 只在这次伤势内复用救援组件。客机可能晚一帧才绑定，组件销毁后也要重新找。
    internal static bool HelpIdle(RatController rat, ref RatReviveInteractable help)
    {
        if (!help)
        {
            help = rat.GetComponentInChildren<RatReviveInteractable>();
            if (!help)
                return false;
        }
        return !help.IsTimingVar.Value;
    }

    // 本地只判断是否能起手。房主在每次有效推进前再查身体、互斥的 E 读条和水平移动。
    internal static bool CanTreatSelf(RatController rat) => rat && rat.IsSpawned && rat.CharacterController &&
        rat.CharacterController.enabled && rat.RatStateVar.Value == RatController.RatState.Normal &&
        !rat.HeldObject && !Caught(rat) && RatStatus.Free(rat) && !Puppet.IsShell(rat) && !Projection.IsBody(rat) &&
        (rat.IsServer
            ? Enabled && Find(rat) is { _injured: true, _poison.Active: false } snare && HelpIdle(rat, ref snare._revive)
            : TrapView.HelpIdle(rat) && !TrapView.Poisoned(rat));

    private bool Still() => CanTreatSelf(_rat) && _rat.IsGroundedVar.Value && _rat.moveTimer == 0f &&
        !_rat.GetCurrentInteractable();

    private void Bandage(double now)
    {
        if (now - _lastPulse > PulseLifetime || !Still() ||
            (_rat.CharacterController.transform.position - _origin).sqrMagnitude > .0001f)
        {
            _bandaging = false;
            Publish(now, _rat);
            return;
        }
        if (now <= _advancedAt)
            return;
        float amount = (float)(now - _advancedAt) / SelfSeconds;
        _advancedAt = now;
        Credit(_progress + amount, SelfSeconds, now, _rat);
        if (_progress >= 1)
            Release(now);
    }

    private void Credit(float progress, float seconds, double now, RatController operatorRat)
    {
        if (!(progress > _progress))
            return;
        float next = Mathf.Min(1f, progress);
        float cueStart = Mathf.Max(CuePoint, _progress);
        if (next > cueStart)
            _elapsed += (next - cueStart) * seconds;
        _progress = next;
        if (now >= _nextProgress && _progress < 1)
            Publish(now, operatorRat);
    }

    internal static bool Receive(ulong sender, CareRequest request)
    {
        if (!Enabled || !request.Valid || Round.ControlledPlayer(sender) is not RatController actor || !actor || !actor.IsServer ||
            !actor.IsSpawned || actor.NetworkObjectId != request.Actor || Plugin.Seat(actor) != sender)
            return false;
        var snare = Attached.Find(s => s._notice.Actor == request.Target);
        if (snare == null || !snare._injured || snare._notice.Start != request.Start || !snare._rat ||
            !snare._rat.IsSpawned || snare._rat.NetworkObjectId != request.Target)
            return false;
        double now = actor.NetworkManager.ServerTime.Time;
        if (request.Action is CareRequest.Cue or CareRequest.UntrapCue)
            return snare.Answer(actor, request.Action == CareRequest.UntrapCue, request.Detail != 0, now);
        if (actor != snare._rat)
            return false;
        if (request.Action == CareRequest.Stop)
        {
            if (!snare._bandaging)
                return false;
            snare._bandaging = false;
            snare.Publish(now, actor);
            return true;
        }
        if (!snare.Still())
            return false;
        if (request.Action == CareRequest.StartAction)
        {
            if (snare._bandaging)
                return false;
            snare._origin = actor.CharacterController.transform.position;
            snare._bandaging = true;
            snare._advancedAt = now;
        }
        else if (!snare._bandaging || now - snare._lastPulse > PulseLifetime)
            return false;
        snare._lastPulse = now;
        return true;
    }

    private bool Answer(RatController actor, bool untrap, bool hit, double now)
    {
        if (untrap != Caught(_rat) || (untrap ? _untrapAnswered : _answered))
            return false;
        if (!untrap && (_progress < CuePoint || _rat.IsStunnedOrDead()))
            return false;
        if (actor == _rat)
        {
            if (untrap || !_bandaging || now - _lastPulse > PulseLifetime || !Still())
                return false;
        }
        else
        {
            var help = _rat.GetComponentInChildren<RatReviveInteractable>();
            if (!help || !help.IsTimingVar.Value || help.InteractingPlayer != actor || !CanHelp(actor, _rat) ||
                (untrap && !(help.FillAmountVar.Value >= CuePoint && help.FillAmountVar.Value < 1f)))
                return false;
        }
        // 拆夹本身仍由原生 E 读满。中途松手、换人或伤鼠醒来均不重开本次扣留的题面。
        if (untrap)
            _untrapAnswered = true;
        else
            _answered = true;
        Publish(now, untrap ? null : actor);
        if (!hit)
            Session.Emit(new Cast { Kind = EffectKind.Trap, Actor = _notice.Actor, Start = _notice.Start, Yaw = TrapSignal.Cry });
        return true;
    }

    // 原生候选负责准星和松手取消。房主在起手和读满时重新核对两具身体。
    private static bool CanHelp(RatController helper, RatController target) =>
        helper && target && helper != target && helper.IsSpawned && target.IsSpawned && !helper.HeldObject &&
        !helper.IsStunnedOrDead() && target.RatStateVar.Value != RatController.RatState.Dead && !Projection.IsBody(target) &&
        !Puppet.IsShell(helper) && !Puppet.IsShell(target) && RatStatus.Free(helper) && RatStatus.Helpable(target) &&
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

    private static RatController Patient(RatReviveInteractable action)
    {
        var rat = action.GetComponentInParent<RatController>();
        return rat && (rat.IsServer ? Find(rat)?._injured == true : TrapView.Attached(rat)) ? rat : null;
    }

    internal static RatController TreatmentTarget(RatReviveInteractable action)
    {
        if (!action || !action.IsTimingVar.Value || action.InteractingPlayer is not RatController)
            return null;
        var rat = Patient(action);
        return rat && !Caught(rat) && !rat.IsStunnedOrDead() ? rat : null;
    }

    internal static RatController UntrapTarget(RatReviveInteractable action)
    {
        if (!action || !action.IsTimingVar.Value || action.InteractingPlayer is not RatController)
            return null;
        var rat = Patient(action);
        return rat && Caught(rat) ? rat : null;
    }

    [HarmonyPostfix, HarmonyPatch(typeof(RatReviveInteractable), nameof(RatReviveInteractable.InteractionTime), MethodType.Getter)]
    private static void Duration(RatReviveInteractable __instance, ref float __result)
    {
        if (Patient(__instance) is not { } rat)
            return;
        if (Caught(rat))
            __result = HelpSeconds;
        else if (!rat.IsStunnedOrDead())
            __result = TreatSeconds;
    }

    [HarmonyPostfix, HarmonyPatch(typeof(RatReviveInteractable), nameof(RatReviveInteractable.GetText))]
    private static void HelpCaption(RatReviveInteractable __instance, ref string __result)
    {
        if (Patient(__instance) is { } rat)
            __result = Caught(rat) ? Copy.Format("trap.unclip", HelpSeconds) :
                rat.IsStunnedOrDead() ? Copy["trap.wake-action"] :
                Copy.Format(Poisoned(rat) ? "trap.cure-action" : "trap.treat-action", TreatSeconds);
    }

    [HarmonyPostfix, HarmonyPatch(typeof(RatReviveInteractable), nameof(RatReviveInteractable.GetStatusBarText))]
    private static void HelpProgress(RatReviveInteractable __instance, ref string __result)
    {
        if (Patient(__instance) is { } rat)
            __result = Copy[Caught(rat) ? "trap.unclipping" : rat.IsStunnedOrDead() ? "trap.waking" : "releasing"];
    }

    // 原生 E 起手同时清空秒表与显示值。中断只停止读条，下一位从同一份进度接手。
    [HarmonyPostfix, HarmonyPatch(typeof(Interactable), nameof(Interactable.StartTimedInteractionServerRpc))]
    private static void ResumeCare(Interactable __instance, ref float ___interactionTimer)
    {
        if (__instance is not RatReviveInteractable action || !action.IsServer || !Enabled ||
            !action.IsTimingVar.Value || ___interactionTimer != 0f || Patient(action) is not { } rat)
            return;
        var snare = Find(rat);
        if (action.InteractingPlayer is not RatController helper || !RatStatus.CurrentBody(helper) ||
            !RatStatus.CurrentBody(rat) || !CanHelp(helper, rat))
        {
            snare.CancelHelp();
            return;
        }
        snare._bandaging = false;
        if (Caught(rat) || rat.IsStunnedOrDead())
            return;
        ___interactionTimer = snare._progress * TreatSeconds;
        action.FillAmountVar.Value = snare._progress;
        if (snare._progress > 0)
            snare.Publish(rat.NetworkManager.ServerTime.Time, helper);
    }

    [HarmonyPostfix, HarmonyPatch(typeof(Interactable), nameof(Interactable.LateUpdate))]
    private static void SaveCare(Interactable __instance)
    {
        if (__instance is not RatReviveInteractable action || !action.IsServer || !Enabled ||
            TreatmentTarget(action) is not { } rat || action.InteractingPlayer is not RatController helper)
            return;
        var snare = Find(rat);
        if (!RatStatus.CurrentBody(helper) || !RatStatus.CurrentBody(rat) || !CanHelp(helper, rat))
        {
            snare.CancelHelp();
            return;
        }
        snare.Credit(action.FillAmountVar.Value, TreatSeconds, rat.NetworkManager.ServerTime.Time, helper);
    }

    [HarmonyPrefix, HarmonyPatch(typeof(RatReviveInteractable), nameof(RatReviveInteractable.CompleteStatusInteraction))]
    private static bool FinishHelp(RatReviveInteractable __instance, PlayerController po)
    {
        if (!Enabled || !__instance.IsServer || Patient(__instance) is not { } target)
            return true;
        if (!__instance.IsTimingVar.Value || __instance.InteractingPlayer != po)
            return false;
        if (po is RatController helper && RatStatus.CurrentBody(helper) && RatStatus.CurrentBody(target) &&
            CanHelp(helper, target))
        {
            // 拆夹可跨自然醒。拆完仍晕就交还原版叫醒，清醒时也不能把拆夹结算当成治疗。
            if (Caught(target))
                CaughtTrap.Free(target);
            else if (target.RatStateVar.Value == RatController.RatState.Normal)
                Find(target).Release(target.NetworkManager.ServerTime.Time);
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
        PlateBox(trap, out var center, out var halfExtents, out var rotation);
        int count;
        // 食物堆满缓冲区时再查一次，避免漏掉后面的鼠。扩容后继续复用。
        while ((count = Physics.OverlapBoxNonAlloc(center, halfExtents, Pressure, rotation,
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
                // 进场或被机器厨师抱起后，旧碰撞体可能尚未移开，不能再触发原生眩晕或重复计分。
                if (Duel.Contains(rat) || Sentry.Held(rat))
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

    internal static void PlateBox(Mousetrap trap, out Vector3 center, out Vector3 halfExtents, out Quaternion rotation)
    {
        // 原触发盒偏向夹口约 5.7 厘米。以木板定平面中心，保留原触发高度和已覆盖的区域。
        trap.CheckCollider.ToWorldSpaceBox(out center, out halfExtents, out rotation);
        var origin = trap.transform.position;
        var offset = Quaternion.Inverse(rotation) * (center - origin);
        center = origin + rotation * new Vector3(0f, offset.y, 0f);
        halfExtents.x = Mathf.Max(PlateHalfWidth, halfExtents.x + Mathf.Abs(offset.x));
        halfExtents.z = Mathf.Max(PlateHalfLength, halfExtents.z + Mathf.Abs(offset.z));
    }

    private static bool Ready(ChefController chef, Mousetrap trap) =>
        trap && trap.IsSpawned && trap.HasTriggeredVar.Value && !trap.Pickup.HeldBy &&
        !CaughtTrap.Locked(trap) &&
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
            !place.TryGetComponent<Mousetrap>(out var trap) || trap.Placeable != place || TrapCoat.Holding(place))
            return;
        // Placeable 原本只有瞬时放置。借用其原生交互请求，当次即结清，不开启读条。抹药要把条读完，上面已放行。
        var actor = place.InteractingPlayer;
        place.CompleteStatusInteraction(actor);
        if (!Enabled || actor is not ChefController chef || Round.ControlledPlayer(chef.OwnerClientId) != chef ||
            !trap.IsOwner || !Ready(chef, trap) || Cloak.IsActive(chef) || !InReach(chef, trap) || Pressed(trap, out _))
            return;
        trap.PlacedBy = chef;
        trap.HasTriggeredVar.Value = false;
        trap.ResetTrapClientRpc();
    }

    // 复位和抹药共用。放置时原点贴着地面，所以瞄准实际夹口，地板或夹子自身不能成为遮挡物。
    internal static bool InReach(ChefController chef, Mousetrap trap)
    {
        var eye = chef.CameraPositionTransform.position;
        var point = trap.CheckCollider.bounds.center;
        return Vector3.Distance(eye, point) <= chef.MaxGrabDistance + .2f &&
            !(Physics.Linecast(eye, point, out var hit, Walls, QueryTriggerInteraction.Ignore) &&
                hit.collider.GetComponentInParent<Mousetrap>() != trap);
    }

    // 中毒的鼠借原版的中毒滤镜：越接近毒发，画面越绿。
    [HarmonyPostfix, HarmonyPatch(typeof(RatController), nameof(RatController.GetPoisonAmount))]
    private static void Sicken(RatController __instance, ref float __result) =>
        __result = Mathf.Max(__result, TrapView.PoisonAmount(__instance));
}
