using HarmonyLib;

namespace RatLab.Rooms;

/// <summary>只改原版已经揭晓的任务文案。保留任务身份、地点枚举和原版计数。</summary>
[HarmonyPatch]
internal static class RoomHints
{
    private static string LocationFor(GameGoal goal)
    {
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
    private static void ShortName(GameGoal goal, bool addLocation, ref string __result)
    {
        if (addLocation && LocationFor(goal) is string location)
            __result = __result.Replace("(" + goal.GetGoalLocation().TranslateEnum() + ")", "(" + location + ")");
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
}
