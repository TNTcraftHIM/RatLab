using HarmonyLib;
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
    internal static void Reset() => Clock.Reset();

    [HarmonyPrefix, HarmonyPatch(typeof(GameManager), "CheckWinConditions")]
    private static void BeforeCheck(GameManager __instance, out int __state) =>
        __state = Plugin.GoalLockSeconds > 0 && Plugin.Active && __instance == GameManager.instance
            ? __instance.RestaurantRatingVar.Value : 0;

    [HarmonyPostfix, HarmonyPatch(typeof(GameManager), "CheckWinConditions")]
    private static void AfterCheck(GameManager __instance, int __state)
    {
        if (__state <= 0 || !Plugin.Active)
            return;
        Clock.Settled(__state, __instance.RestaurantRatingVar.Value, Plugin.GoalLockSeconds, Now);
        // 同帧稍后的开门或微波炉 RPC 已处在锁内，不能等下一次逐帧更新才暂停。
        if (Locked)
            ServiceTask.Pause();
    }

    // 只挡扣星入口。已发出的交付 RPC 仍与原版销毁配对，解锁后原版读取结果。
    // 这里不能重查 GoalIsActive，它会清空并重填 CheckWinConditions 正在遍历的列表。
    [HarmonyPrefix, HarmonyPatch(typeof(GameManager), nameof(GameManager.GoalIsCompleteNow))]
    private static bool CheckGoal() => !Locked;

    [HarmonyPrefix, HarmonyPatch(typeof(Interactable), nameof(Interactable.StartInteract))]
    private static bool Start(Interactable __instance, PlayerController po)
    {
        // 本机房主的锁可能先于下一份广播生效。放下任务物和松开读条始终可用。
        double until = Plugin.Active ? Clock.Until : LocalView.GoalLockUntil;
        if (until <= 0 || Now >= until || (__instance is PickUpInteractable item && item.HeldBy == po))
            return true;
        // 酒瓶、酒桶和炉灶下也挂着独立的喝酒与开门交互。桌烛则没有任务父组件。
        if (__instance is AlcoholInteractable or RotatingDoorInteractable)
            return true;
        if (__instance is CandleInteractable)
            return !GameManager.instance.GoalIsActive(GameGoal.ExtinguishCandles);
        var goal = __instance as IGameGoalObject ?? __instance.GetComponentInParent<IGameGoalObject>();
        return goal == null || !GameManager.instance.GoalIsActive(goal.GameGoal);
    }

    [HarmonyPrefix, HarmonyPatch(typeof(Interactable), nameof(Interactable.LateUpdate))]
    private static bool AdvanceTimer(Interactable __instance) =>
        Clock.Until == 0 || __instance is not IGameGoalObject goal || !__instance.IsTimingVar.Value || CanAdvance(goal);

    // 仅房主暂停已揭晓任务的自动增长、输码超时和掉落检测。其他装置仍更新画面。
    private static bool CanAdvance(IGameGoalObject goal) => !Locked || !GameManager.instance.GoalIsActive(goal.GameGoal);

    [HarmonyPrefix, HarmonyPatch(typeof(SinkOverflow), nameof(SinkOverflow.Update))]
    private static bool Sink(SinkOverflow __instance) => CanAdvance(__instance);

    [HarmonyPrefix, HarmonyPatch(typeof(BeerTapGoal), nameof(BeerTapGoal.Update))]
    private static bool Beer(BeerTapGoal __instance) => CanAdvance(__instance);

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
