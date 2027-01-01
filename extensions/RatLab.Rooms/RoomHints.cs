using HarmonyLib;

namespace RatLab.Rooms;

/// <summary>只改原版已经揭晓的任务文案。保留任务身份、地点枚举和原版计数。</summary>
[HarmonyPatch]
internal static class RoomHints
{
    [HarmonyPostfix, HarmonyPatch(typeof(PlanElement), nameof(PlanElement.GetGoalText))]
    private static void Describe(GameGoal goal, bool addLocation, ref string __result)
    {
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
        BranchRound.Passage || NativeDispatch.HasAlternateStations;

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
        if (!__state || !___textCreated || (NativeAnnex.Room == 0 && !NativeDispatch.HasAlternateStations))
            return;
        var goal = __instance.MyGoal;
        var room = goal.GetGoalLocation();
        if (StationName(goal, room) is not string place)
            return;
        __instance.GoalText.text = PlanElement.GetGoalText(goal) + "\n<i>" +
            "label_location".Translate(LocParam.Create("location", place));
    }
}
