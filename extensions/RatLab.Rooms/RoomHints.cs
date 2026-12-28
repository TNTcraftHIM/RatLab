using HarmonyLib;

namespace RatLab.Rooms;

/// <summary>只改原版已经揭晓的任务文案。保留任务身份、地点枚举和原版计数。</summary>
[HarmonyPatch]
internal static class RoomHints
{
    private static string LocationFor(GameGoal goal)
    {
        if (BranchRound.Passage)
            return null;
        if (BranchRound.Remix is RemixPlan plan)
        {
            if (goal == GameGoal.RingBell)
                return RoomsPlugin.Words[(plan.Layout, plan.Spot) switch
                {
                    (3, 0) => "rooms.remix-office-se",
                    (3, 1) => "rooms.remix-store-ne",
                    (_, 0) => "rooms.remix-office",
                    _ => "rooms.remix-store"
                }];
            if (goal == GameGoal.TriggerAlarm)
                return RoomsPlugin.Words[plan.Layout switch
                {
                    0 or NativeRemix.DoubleLoop or NativeRemix.MousePassage => "rooms.remix-east-wall",
                    1 or 2 => "rooms.remix-south-wall",
                    _ => "rooms.remix-store-wall"
                }];
            return null;
        }
        if (!BranchRound.Enabled || goal is not (GameGoal.RingBell or GameGoal.OverflowSinkKitchen))
            return null;
        int room = BranchRound.Shortcut;
        if (room == 0)
            return RoomsPlugin.Words.Format("rooms.zone", (char)('A' + BranchRound.RoomNumber(goal)));
        if (goal != GameGoal.RingBell)
            return null;
        return RoomsPlugin.Words[room == 1 ? "rooms.store" : "rooms.office"];
    }

    [HarmonyPostfix, HarmonyPatch(typeof(PlanElement), nameof(PlanElement.GetGoalText))]
    private static void Describe(GameGoal goal, bool addLocation, ref string __result)
    {
        // 原版铃和水槽在题名中写死了“厨房”。改地点时，任务卡、短清单与完成划线必须一起改。
        if (LocationFor(goal) is not string place)
            return;
        string key = goal switch
        {
            GameGoal.RingBell => "rooms.bell",
            GameGoal.TriggerAlarm => "rooms.remix-alarm",
            _ => "rooms.sink"
        };
        __result = "• " + RoomsPlugin.Words[key];
        if (addLocation)
            __result += " <size=70%>(" + place + ")</size>";
    }

    [HarmonyPostfix, HarmonyPatch(typeof(GameScreen), nameof(GameScreen.InitializePlanElements))]
    private static void Refresh(GameScreen __instance)
    {
        // 客机上牌组变更可能晚于首次绘制。地图扩展单独安装时也要刷新右下角清单。
        if (BranchRound.Enabled && !BranchRound.Passage)
            __instance.UpdateTodo();
    }

    [HarmonyPrefix, HarmonyPatch(typeof(PlanElement), "Update")]
    private static void WasBlank(bool ___textCreated, out bool __state) => __state = !___textCreated;

    [HarmonyPostfix, HarmonyPatch(typeof(PlanElement), "Update")]
    private static void LocationLine(PlanElement __instance, bool ___textCreated, bool __state)
    {
        if (!__state || !___textCreated || LocationFor(__instance.MyGoal) is not string place)
            return;
        var goal = __instance.MyGoal;
        __instance.GoalText.text = PlanElement.GetGoalText(goal) + "\n<i>" +
            "label_location".Translate(LocParam.Create("location", place));
    }

    [HarmonyPrefix, HarmonyPatch(typeof(GameScreen), nameof(GameScreen.ShowGoalCompletedMessage))]
    private static void BeforeMessage(GameScreen __instance, GameGoal goal, out int __state) =>
        __state = LocationFor(goal) == null ? -1 : __instance.GameMessageParent.childCount;

    [HarmonyPostfix, HarmonyPatch(typeof(GameScreen), nameof(GameScreen.ShowGoalCompletedMessage))]
    private static void AfterMessage(GameScreen __instance, GameGoal goal, string userName, int __state)
    {
        // 原版先追加标题，再选择性追加剩余星数。只改本次新标题，保留原声效与旧消息。
        if (__state < 0 || __state >= __instance.GameMessageParent.childCount)
            return;
        var item = __instance.GameMessageParent.GetChild(__state).GetComponent<GameMessageElement>();
        if (item && item.MessageText)
            item.MessageText.text = RoomsPlugin.Words.Format(goal switch
            {
                GameGoal.RingBell => "rooms.bell-complete",
                GameGoal.TriggerAlarm => "rooms.remix-alarm-complete",
                _ => "rooms.sink-complete"
            }, string.IsNullOrEmpty(userName) ? "Rat" : userName);
    }
}
