using HarmonyLib;
using RatLab.Practice;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.Advanced;

internal sealed partial class TrapSnare
{
    // 这堂课的进度随伤势保留。再次眩晕会重建行走计数，但不会丢掉已经包扎的部分。
    private CareCheck _care;

    internal static CareCheck CareFor(RatController rat)
    {
        if (Room.Current != Course.Traps || !Room.Ready || !Enabled || !rat || !rat.IsSpawned ||
            rat.RatStateVar.Value == RatController.RatState.Dead)
            return null;
        var snare = Find(rat);
        return snare?._walk != null ? snare._care ??= new CareCheck() : null;
    }

    internal static float CareProgress(RatController rat) => CareFor(rat)?.Progress ?? 0f;

    static partial void CheckWalkingRecovery(ref bool walking)
    {
        // 本课保留同一份伤势和痛叫，只能通过独立的治疗动作消除。
        if (Room.Current == Course.Traps)
            walking = false;
    }

    internal static bool CanTreatSelf(RatController rat) =>
        Room.Current == Course.Traps && Room.Ready && Enabled && rat && rat.IsSpawned && rat.IsServer &&
        rat.IsControlled && rat.RatStateVar.Value == RatController.RatState.Normal && rat != CaughtTrap.Target &&
        Find(rat)?._walk != null && Target(rat) && RatStatus.Free(rat) &&
        rat.GetComponentInChildren<RatReviveInteractable>() is { } help && !help.IsTimingVar.Value;

    // 两种治疗共用同一份伤势和结束通知。开始后若队友接手或伤势已消失，旧自疗不能结算。
    internal static bool TreatSelf(RatController rat)
    {
        if (!CanTreatSelf(rat))
            return false;
        var snare = Find(rat);
        snare._care = null;
        snare.Release(rat.NetworkManager.ServerTime.Time);
        return true;
    }

    partial void CheckRescue(RatController.RatState previous, RatController.RatState current)
    {
        if (Room.Current != Course.Traps)
            return;
        if (current == RatController.RatState.Dead)
            _care = null;
        if (current == RatController.RatState.Stunned && _rat.IsControlled)
            SelfCare.Cancel();
        // 普通扶起不能在自然醒后变成治疗。拆夹则跟着同一把夹子继续读满四秒。
        if (previous == RatController.RatState.Stunned && current == RatController.RatState.Normal &&
            _rat != CaughtTrap.Target)
            CancelHelp();
    }

    partial void ResolveRescue(ref bool treat)
    {
        if (Room.Current != Course.Traps)
            return;
        bool caught = _rat == CaughtTrap.Target;
        treat = !caught && _rat.RatStateVar.Value == RatController.RatState.Normal;
        if (treat)
            _care = null;
        // 原版救醒会同步写回清醒。先解除夹子和订阅，避免把这次扶起当成自然醒。
        if (caught)
            CaughtTrap.Clear(completed: true);
    }
}

// 只跟随地夹课的这一只原夹。伤势和队友扶起仍由 TrapSnare 处理。
[HarmonyPatch]
internal static class CaughtTrap
{
    internal const float Duration = 30f;
    internal const float HelpSeconds = 4f;
    internal const float TreatSeconds = 4f;
    private static RatController _contact;
    private static RatReviveInteractable _rescue;
    private static BreakFree _escape;
    private static float _until;

    internal static RatController Target => TrapSnare.PracticeCatch.Rat;
    internal static bool Awake => _escape != null;
    internal static float SecondsLeft => Awake ? Mathf.Max(0f, _until - Time.time) : 0f;
    internal static int Progress => _escape?.Index ?? 0;

    // 原版也允许杂物和已经倒下的鼠压夹。先记下压夹前清醒的身体，
    // 再等同一次 Update 完成原版眩晕、警报和记分。
    [HarmonyPostfix, HarmonyPatch(typeof(Mousetrap), "IsHittingAnything")]
    private static void Contact(Mousetrap __instance, ref RatController rc, bool __result)
    {
        if (Room.Current != Course.Traps || __instance != Exercises.PracticeTrap)
            return;
        _contact = __result && Plugin.TrapsEnabled && !__instance.HasTriggeredVar.Value && !__instance.Pickup.HeldBy &&
            rc && rc.IsSpawned && rc.IsOwner && !rc.IsHeldByChef && !rc.EnteredObject &&
            rc.RatStateVar.Value == RatController.RatState.Normal ? rc : null;
    }

    [HarmonyPostfix, HarmonyPatch(typeof(Mousetrap), "Update")]
    private static void Triggered(Mousetrap __instance)
    {
        if (_contact is null || __instance != Exercises.PracticeTrap)
            return;
        var rat = _contact;
        _contact = null;
        if (Target || !rat || !Room.Ready || Room.Current != Course.Traps || !__instance.HasTriggeredVar.Value ||
            rat.RatStateVar.Value != RatController.RatState.Stunned)
            return;
        TrapSnare.PracticeCatch = (__instance, rat);
        _rescue = rat.GetComponentInChildren<RatReviveInteractable>();
        rat.RatStateVar.OnValueChanged += StateChanged;
        rat.HeldByVar.OnValueChanged += PickedUp;
    }

    private static void PickedUp(NetworkBehaviourReference _, NetworkBehaviourReference __) => Clear();

    // 只有仍在夹中的鼠自然醒来才开始计时，切换操作者不重算。
    private static void StateChanged(RatController.RatState before, RatController.RatState after)
    {
        if (before != RatController.RatState.Stunned || after != RatController.RatState.Normal)
        {
            Clear();
            return;
        }
        _until = Time.time + Duration;
        _escape = new BreakFree();
    }

    internal static void Tick(bool playing)
    {
        var (trap, rat) = TrapSnare.PracticeCatch;
        if (rat is null)
            return;
        if (!Room.Ready || !Plugin.TrapsEnabled || !rat || !rat.IsSpawned || rat.IsHeldByChef || rat.EnteredObject ||
            !trap || !trap.IsSpawned || trap != Exercises.PracticeTrap || !trap.HasTriggeredVar.Value || trap.Pickup.HeldBy)
        {
            Clear();
            return;
        }
        if (Awake && (SecondsLeft <= 0 || _escape.Tick(playing && rat.IsControlled && rat.CanControlCharacter(), SecondsLeft)))
            Clear();
    }

    internal static void Hide() => _escape?.Hide();

    internal static void Clear(bool completed = false)
    {
        _contact = null;
        // 原版每帧重读所需时长。提前离夹时先停条，防止把拆夹进度带到治疗里。
        if (!completed && _rescue && _rescue.IsSpawned && _rescue.IsTimingVar.Value &&
            _rescue.InteractingPlayer is RatController helper)
        {
            _rescue.StopInteract(helper);
            helper.LastInteractedInteractables.Remove(_rescue);
        }
        _rescue = null;
        if (Target is { } rat)
        {
            rat.RatStateVar.OnValueChanged -= StateChanged;
            rat.HeldByVar.OnValueChanged -= PickedUp;
            TrapSnare.PracticeCatch = default;
        }
        _escape?.Clear();
        _escape = null;
        _until = 0;
    }

    private static RatController Patient(RatReviveInteractable action)
    {
        if (Room.Current != Course.Traps)
            return null;
        var rat = action.GetComponentInParent<RatController>();
        return rat && TrapSnare.Remaining(rat) > 0 ? rat : null;
    }

    // 拆夹和治伤都用同一条原生进度条，不能只凭时长判断队友正在治疗。
    internal static RatController TreatmentTarget(RatReviveInteractable action)
    {
        if (!action || action == _rescue || !action.IsTimingVar.Value || action.InteractingPlayer is not RatController)
            return null;
        var rat = Patient(action);
        return rat && !rat.IsStunnedOrDead() ? rat : null;
    }

    // 原生 E 起手会同时清空秒表与进度。只为清醒伤鼠回填，随后仍由原版推进和结算。
    [HarmonyPostfix, HarmonyPatch(typeof(Interactable), nameof(Interactable.StartTimedInteractionServerRpc))]
    private static void ResumeCare(Interactable __instance, ref float ___interactionTimer)
    {
        if (__instance is not RatReviveInteractable action || ___interactionTimer != 0f ||
            TreatmentTarget(action) is not { } rat)
            return;
        float progress = TrapSnare.CareProgress(rat);
        ___interactionTimer = progress * TreatSeconds;
        action.FillAmountVar.Value = progress;
    }

    // 原版停止读条可能先于练习房的下一帧。每次推进后就记到伤鼠身上。
    [HarmonyPostfix, HarmonyPatch(typeof(Interactable), nameof(Interactable.LateUpdate))]
    private static void SaveCare(Interactable __instance)
    {
        if (__instance is RatReviveInteractable action && TreatmentTarget(action) is { } rat)
            TrapSnare.CareFor(rat)?.Advance(action.FillAmountVar.Value, TreatSeconds);
    }

    // 拆夹跨自然醒仍是一条。普通晕态保留原生时长，醒着的伤鼠才用治疗时长。
    [HarmonyPostfix, HarmonyPatch(typeof(RatReviveInteractable), nameof(RatReviveInteractable.InteractionTime), MethodType.Getter)]
    private static void RescueTime(RatReviveInteractable __instance, ref float __result)
    {
        if (__instance == _rescue)
            __result = HelpSeconds;
        else if (Patient(__instance) is { } rat && !rat.IsStunnedOrDead())
            __result = TreatSeconds;
    }

    [HarmonyPostfix, HarmonyPriority(Priority.Last)]
    [HarmonyPatch(typeof(RatReviveInteractable), nameof(RatReviveInteractable.GetText))]
    private static void RescueAction(RatReviveInteractable __instance, ref string __result)
    {
        if (__instance == _rescue)
            __result = Room.Lessons.Format("trap.unclip", HelpSeconds);
        else if (Patient(__instance) is { } rat)
            __result = rat.IsStunnedOrDead() ? Room.Lessons["trap.wake-action"] :
                Room.Lessons.Format("trap.treat-action", TreatSeconds);
    }

    [HarmonyPostfix, HarmonyPriority(Priority.Last)]
    [HarmonyPatch(typeof(RatReviveInteractable), nameof(RatReviveInteractable.GetStatusBarText))]
    private static void RescueProgress(RatReviveInteractable __instance, ref string __result)
    {
        if (__instance == _rescue)
            __result = Room.Lessons["trap.unclipping"];
        else if (Patient(__instance) is { } rat && rat.IsStunnedOrDead())
            __result = Room.Lessons["trap.waking"];
    }

    // 原版捡起鼠夹就会自动复位。让出交互键给真正的抓鼠与救援。
    [HarmonyPostfix, HarmonyPriority(Priority.Last)]
    [HarmonyPatch(typeof(PickUpInteractable), nameof(PickUpInteractable.CanBeInteractedBy))]
    private static void OfferPickup(PickUpInteractable __instance, ref bool __result)
    {
        if (!Pickup(__instance))
            __result = false;
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(PickUpInteractable), nameof(PickUpInteractable.CompleteInstantInteraction))]
    private static bool Pickup(PickUpInteractable __instance) =>
        !TrapSnare.PracticeCatch.Trap || __instance != TrapSnare.PracticeCatch.Trap.Pickup;
}
