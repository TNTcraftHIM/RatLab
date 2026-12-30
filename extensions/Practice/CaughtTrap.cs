using HarmonyLib;
using RatLab.Advanced;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.Practice;

// 只跟随地夹课的这一只原夹。伤势和队友扶起仍由 TrapSnare 处理。
[HarmonyPatch]
internal static class CaughtTrap
{
    internal const float Duration = 30f;
    internal const float HelpSeconds = 4f;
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

    // 队友扶起时会先治伤再叫醒。自然醒才开始计时，切换操作者不重算。
    private static void StateChanged(RatController.RatState before, RatController.RatState after)
    {
        if (before != RatController.RatState.Stunned || after != RatController.RatState.Normal ||
            TrapSnare.Remaining(Target) <= 0)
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
        // 初次晕倒要等下一次 Jobs.Tick 才登记伤势，不能用当帧的零路程判断救援成功。
        if (!Awake)
            return;
        if (TrapSnare.Remaining(rat) <= 0)
            Clear();
        else if (SecondsLeft <= 0 || _escape.Tick(playing && rat.IsControlled && rat.CanControlCharacter(), SecondsLeft))
        {
            // 原版每帧读取完成门槛。提前脱夹时先停下这一条拆夹，避免下一帧按一秒治疗直接结算。
            if (_rescue && _rescue.IsSpawned && _rescue.IsTimingVar.Value && _rescue.InteractingPlayer is RatController helper)
            {
                _rescue.StopInteract(helper);
                helper.LastInteractedInteractables.Remove(_rescue);
            }
            Clear();
        }
    }

    internal static void Hide() => _escape?.Hide();

    internal static void Clear()
    {
        _contact = null;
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

    // 同一次原生扶起可以跨过自然醒，时长只跟着夹住的身体。松键、离开和读满仍走原版。
    [HarmonyPostfix, HarmonyPatch(typeof(RatReviveInteractable), nameof(RatReviveInteractable.InteractionTime), MethodType.Getter)]
    private static void RescueTime(RatReviveInteractable __instance, ref float __result)
    {
        if (__instance == _rescue)
            __result = HelpSeconds;
    }

    [HarmonyPostfix, HarmonyPriority(Priority.Last)]
    [HarmonyPatch(typeof(RatReviveInteractable), nameof(RatReviveInteractable.GetText))]
    private static void RescueAction(RatReviveInteractable __instance, ref string __result)
    {
        if (__instance == _rescue)
            __result = Room.Lessons.Format("trap.unclip", HelpSeconds);
    }

    [HarmonyPostfix, HarmonyPriority(Priority.Last)]
    [HarmonyPatch(typeof(RatReviveInteractable), nameof(RatReviveInteractable.GetStatusBarText))]
    private static void RescueProgress(RatReviveInteractable __instance, ref string __result)
    {
        if (__instance == _rescue)
            __result = Room.Lessons["trap.unclipping"];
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
