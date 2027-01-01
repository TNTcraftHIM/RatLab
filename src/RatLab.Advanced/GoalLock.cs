using System;
using HarmonyLib;
using RatLab.API;
using Unity.Netcode;

namespace RatLab.Advanced;

/// <summary>主线结算后暂停当前两项。原版仍负责揭晓目标、计分和胜负。</summary>
[HarmonyPatch]
internal static class GoalLock
{
    private static readonly GoalLockRules Clock = new();
    private static double Now => NetworkManager.Singleton.ServerTime.Time;
    // 原版可能在 Tick 之前就结算最后一星并结束对局。
    private static bool Locked => Clock.Until > 0 && Plugin.Active && Now < Clock.Until;
    internal static double Until => Locked ? Clock.Until : 0;
    internal static bool Tick() => Clock.Tick(Now);
    internal static bool Checking { get; private set; }

    internal static void Reset()
    {
        Checking = false;
        Clock.Reset();
    }

    [HarmonyPrefix, HarmonyPatch(typeof(GameManager), "CheckWinConditions")]
    private static void BeforeCheck(GameManager __instance, out int __state)
    {
        Checking = true;
        __state = Plugin.GoalLockSeconds > 0 && Plugin.Active && __instance == GameManager.instance
            ? __instance.RestaurantRatingVar.Value : 0;
    }

    [HarmonyPostfix, HarmonyPatch(typeof(GameManager), "CheckWinConditions")]
    private static void AfterCheck(GameManager __instance, int __state)
    {
        Checking = false;
        if (__state <= 0 || !Plugin.Active)
            return;
        Clock.Settled(__state, __instance.RestaurantRatingVar.Value, Plugin.GoalLockSeconds, Now);
        // 同帧稍后的微波炉 RPC 已处在锁内，不能等下一次逐帧更新才暂停。
        if (Locked)
            ServiceTask.Pause();
    }

    // 只挡扣星入口。已发出的交付 RPC 仍与原版销毁配对，解锁后原版读取结果。
    // 这里不能重查 GoalIsActive，它会清空并重填 CheckWinConditions 正在遍历的列表。
    [HarmonyPrefix, HarmonyPatch(typeof(GameManager), nameof(GameManager.GoalIsCompleteNow))]
    private static bool CheckGoal(GameGoal goal, ref bool __result)
    {
        if (Locked)
            return false;
        if (!TarotGoal.Settling)
            return true;
        __result = TarotGoal.For(goal) != null;
        return false;
    }

    // 本机房主的锁可能先于下一份广播生效。客机沿用服务器给出的绝对截止时间。
    internal static double Remaining
    {
        get
        {
            double until = Plugin.Active ? Clock.Until : LocalView.GoalLockUntil;
            return until > 0 ? until - Now : 0;
        }
    }

    [HarmonyPrefix, HarmonyPatch(typeof(Interactable), nameof(Interactable.StartInteract))]
    private static bool Start(Interactable __instance, PlayerController po) =>
        Remaining <= 0 || !Paused(__instance, po);

    private static bool Paused(Interactable target, PlayerController actor)
    {
        // 放下任务物和松开读条始终可用。
        if (target is PickUpInteractable item && item.HeldBy == actor)
            return false;
        if (ServiceHeist.Owns(target))
            return true;
        // 酒瓶、酒桶和炉灶下也挂着独立的喝酒与开门交互。桌烛则没有任务父组件。
        if (target is AlcoholInteractable or RotatingDoorInteractable)
            return false;
#if RATLAB_TRIALS
        if (target is BeerTapInteractable && ServiceTask.Revealed(ServiceTask.Pour))
            return true;
        if (target is OpenFaucetInteractable && ServiceTask.Revealed(ServiceTask.Sinks))
            return true;
        if (target is CandleInteractable && ServiceTask.Revealed(ServiceTask.Candles))
            return true;
#endif
        if (target is PaperDispenser or KitchenInteract)
            return true;
        if (target is CandleInteractable)
            return ServiceTask.Revealed(ServiceTask.Relight) || GameManager.instance.GoalIsActive(GameGoal.ExtinguishCandles);
        var goal = target as IGameGoalObject ?? target.GetComponentInParent<IGameGoalObject>();
        return goal != null && GameManager.instance.GoalIsActive(goal.GameGoal);
    }

    // GameScreen.UpdateInteractElements 每帧按候选顺序重写无 ControlName 的交互行。
    // 暂停时优先提示还要等多久。内鬼保留操作和按键，但看不到任务计数。
    internal static void Hint(PlayerController actor, GameScreen screen, TextTable text, bool hideProgress = false)
    {
        double remaining = Remaining;
        var targets = actor.PossibleInteractables;
        if ((!hideProgress && remaining <= 0) || targets.Count == 0 || screen.InteractElements == null)
            return;
        int index = 0;
        string hint = null;
        foreach (var row in screen.InteractElements)
        {
            if (index == targets.Count)
                break;
            if (!row || !row.Enable || row.ControlName != null)
                continue;
            var target = targets[index++];
            if (!target || !row.InteractText)
                continue;
            if (remaining > 0 && Paused(target, actor))
            {
                if (row.ControlText)
                    row.ControlText.text = string.Empty;
                row.InteractText.text = hint ??= text.Format("goals.lock", GoalLockRules.DisplaySeconds(remaining));
            }
            else if (hideProgress && target is BellInteractable or ClogToiletInteractable or PaperDispenser or KitchenInteract)
                row.InteractText.text = TaskBook.WithoutCount(target, row.InteractText.text);
        }
    }

    // 仅房主暂停已揭晓任务的自动增长、输码超时和掉落检测。其他装置仍更新画面。
    internal static bool CanAdvance(IGameGoalObject goal) => !Locked || !GameManager.instance.GoalIsActive(goal.GameGoal);

    [HarmonyPrefix, HarmonyPatch(typeof(SinkOverflow), nameof(SinkOverflow.Update))]
    private static bool Sink(SinkOverflow __instance) => CanAdvance(__instance);

    [HarmonyPrefix, HarmonyPatch(typeof(BeerTapGoal), nameof(BeerTapGoal.Update))]
    private static bool Beer(BeerTapGoal __instance) =>
#if RATLAB_TRIALS
        !ServicePour.Owns(__instance) &&
#endif
        CanAdvance(__instance);

    [HarmonyPrefix, HarmonyPatch(typeof(GasLeakGoal), "Update")]
    private static bool Gas(GasLeakGoal __instance) => CanAdvance(__instance);

    [HarmonyPrefix, HarmonyPatch(typeof(Computer), nameof(Computer.Update))]
    private static bool Hack(Computer __instance) => CanAdvance(__instance);

    [HarmonyPrefix, HarmonyPatch(typeof(SafeInteractable), nameof(SafeInteractable.Update))]
    private static bool Safe(SafeInteractable __instance) => CanAdvance(__instance);

    [HarmonyPrefix, HarmonyPatch(typeof(PhoneInteractable), nameof(PhoneInteractable.Update))]
    private static bool Phone(PhoneInteractable __instance) => CanAdvance(__instance);

    [HarmonyPrefix, HarmonyPatch(typeof(ClogToiletInteractable), nameof(ClogToiletInteractable.Update))]
    private static bool Toilet(ClogToiletInteractable __instance) => CanAdvance(__instance);
}
