using HarmonyLib;

namespace RatLab.Rooms;

/// <summary>只改原版已经揭晓的任务文案。保留任务身份、地点枚举和原版计数。</summary>
[HarmonyPatch]
internal static class RoomHints
{
    private static bool Custom(GameGoal goal) =>
        BranchRound.OwnsStations && goal is GameGoal.RingBell or GameGoal.OverflowSinkKitchen;

    private static string LocationFor(GameGoal goal) =>
        Custom(goal) ? RoomsPlugin.Words.Format("rooms.zone", (char)('A' + BranchRound.RoomNumber(goal))) : null;

    [HarmonyPostfix, HarmonyPatch(typeof(PlanElement), nameof(PlanElement.GetGoalText))]
    private static void Describe(GameGoal goal, bool addLocation, ref string __result)
    {
        // 原版题名里写着厨房。自制图的任务书、短清单和完成划线都用同一个无地点题名。
        if (LocationFor(goal) is string place)
        {
            __result = "• " + RoomsPlugin.Words[goal == GameGoal.RingBell ? "rooms.bell" : "rooms.sink"];
            if (addLocation)
                __result += $" <size=70%>({place})</size>";
            return;
        }
        // 只改原版已经写出的地点括号，保持任务增强追加的物品线索和进度原样。
        if (!addLocation || (NativeAnnex.Room == 0 && !NativeDispatch.HasAlternateStations))
            return;
        var room = goal.GetGoalLocation();
        if (StationName(goal, room) is string name)
            __result = __result.Replace($" <size=70%>({room.TranslateEnum()})</size>", $" <size=70%>({name})</size>");
    }

    private static string StationName(GameGoal goal, Location room) =>
        NativeDispatch.AlternateStation(goal, room, out _) ?? NativeAnnex.AnnexLocation(goal, room);

    private static bool ChangesLocations =>
        BranchRound.OwnsStations || BranchRound.Passage || NativeDispatch.HasAlternateStations;

    [HarmonyPostfix, HarmonyPatch(typeof(GameScreen), nameof(GameScreen.InitializePlanElements))]
    private static void Refresh(GameScreen __instance)
    {
        // 客机上牌组变更可能晚于首次绘制。地图扩展单独安装时也要刷新右下角清单。
        if (ChangesLocations)
            __instance.UpdateTodo();
    }

    internal static void RefreshLocations()
    {
        if (!ChangesLocations)
            return;
        // 迟到的地图确认可能晚于原版 InitLevel。用当前名单重建已缓存地点的卡片，
        // 仍由 PlanElement.Update 判断揭晓和划线，短清单随上面的后缀刷新。
        var screen = GameCanvas.instance ? GameCanvas.instance.GetScreen<GameScreen>() : null;
        if (screen)
            screen.InitializePlanElements();
    }

    // 任务增强在进度变化时也会让旧卡片失效。等它撤销缓存后再判断本帧是否重写地点。
    [HarmonyPrefix, HarmonyPriority(Priority.Last), HarmonyPatch(typeof(PlanElement), "Update")]
    private static void WasBlank(bool ___textCreated, out bool __state) => __state = !___textCreated;

    [HarmonyPostfix, HarmonyPatch(typeof(PlanElement), "Update")]
    private static void LocationLine(PlanElement __instance, bool ___textCreated, bool __state)
    {
        if (!__state || !___textCreated)
            return;
        var goal = __instance.MyGoal;
        var place = LocationFor(goal);
        if (place == null && (NativeAnnex.Room != 0 || NativeDispatch.HasAlternateStations))
            place = StationName(goal, goal.GetGoalLocation());
        if (place == null)
            return;
        __instance.GoalText.text = PlanElement.GetGoalText(goal) + "\n<i>" +
            "label_location".Translate(LocParam.Create("location", place));
    }

    [HarmonyPrefix, HarmonyPatch(typeof(GameScreen), nameof(GameScreen.ShowGoalCompletedMessage))]
    private static void BeforeMessage(GameScreen __instance, GameGoal goal, out int __state) =>
        __state = Custom(goal) ? __instance.GameMessageParent.childCount : -1;

    [HarmonyPostfix, HarmonyPatch(typeof(GameScreen), nameof(GameScreen.ShowGoalCompletedMessage))]
    private static void AfterMessage(GameScreen __instance, GameGoal goal, string userName, int __state)
    {
        // 原版先追加标题，再按需追加剩余星数。只换本次标题，保留原声效和旧消息。
        if (__state < 0 || __state >= __instance.GameMessageParent.childCount)
            return;
        var item = __instance.GameMessageParent.GetChild(__state).GetComponent<GameMessageElement>();
        if (item && item.MessageText)
            item.MessageText.text = RoomsPlugin.Words.Format(
                goal == GameGoal.RingBell ? "rooms.bell-complete" : "rooms.sink-complete",
                string.IsNullOrWhiteSpace(userName) ? RoomsPlugin.Words["rooms.rat"] : userName);
    }
}
