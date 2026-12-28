using System.Collections.Generic;
using System.Reflection.Emit;
using HarmonyLib;
using RatLab.API;

namespace RatLab.Advanced;

// 沿用原版揭晓、划线和计分。补齐新增任务的文案，换场时避免在完成提示中引用旧位置。
[HarmonyPatch]
internal static class TaskBook
{
    private static readonly TextTable Copy = new(typeof(TaskBook), "tasks");
    private static readonly Dictionary<GameGoal, int> Shown = new();
    private static readonly Dictionary<string, string> Messages = new()
    {
        [$"gamegoal_{ServiceTask.Ovens}_completed"] = "ovens.complete",
        [$"gamegoal_{ServiceTask.Toilets}_completed"] = "toilets.complete",
        [$"gamegoal_{ServiceTask.Doors}_completed"] = "doors.complete"
    };

    // 初始化早于 PlanElement.Update。新卡片先遮住，避免首帧露出未揭晓的任务或缺词标记。
    [HarmonyTranspiler, HarmonyPatch(typeof(GameScreen), nameof(GameScreen.InitializePlanElements))]
    private static IEnumerable<CodeInstruction> Initialize(IEnumerable<CodeInstruction> instructions)
    {
        // 名单可能晚于换场帧到达。原版名单回调只重建任务卡，没有刷新短清单。
        yield return new CodeInstruction(OpCodes.Ldarg_0);
        yield return new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(GameScreen), nameof(GameScreen.UpdateTodo)));
        foreach (var instruction in Transpilers.MethodReplacer(instructions,
            AccessTools.Method(typeof(Extensions), nameof(Extensions.TranslateEnum), generics: new[] { typeof(GameGoal) }),
            AccessTools.Method(typeof(TaskBook), nameof(InitialText))))
            yield return instruction;
    }

    private static string InitialText(GameGoal goal)
    {
        if (ServiceTask.IsCustom(goal))
            Shown.Remove(goal);
        return "•  ???";
    }

    // 只换这个通知中的标题。沿用原版提供的玩家名、剩余任务数和两方音效。
    [HarmonyTranspiler, HarmonyPatch(typeof(GameScreen), nameof(GameScreen.ShowGoalCompletedMessage))]
    private static IEnumerable<CodeInstruction> Completion(IEnumerable<CodeInstruction> instructions) =>
        Transpilers.MethodReplacer(instructions,
            AccessTools.Method(typeof(S), nameof(S.Translate), new[] { typeof(string), typeof(LocParam[]) }),
            AccessTools.Method(typeof(TaskBook), nameof(Message)));

    private static string Message(string term, LocParam[] args)
    {
        // 原版完成提示写死了“厨房铃铛”和“酒架”。只在地点改变时替换。
        if (string.Equals(term, "gamegoal_RingBell_completed", System.StringComparison.OrdinalIgnoreCase) &&
            Seating.Site(Restaurant.Layout, 1) is > 0 and not 7)
            return Copy.Format("layout.bell-complete", args[0].Value);
        if (string.Equals(term, "gamegoal_PushBottle_completed", System.StringComparison.OrdinalIgnoreCase) &&
            Seating.Site(Restaurant.Layout, 12) == 37)
            return Copy.Format("layout.bottle-complete", args[0].Value);
        return Messages.TryGetValue(term, out string key) ? Copy.Format(key, args[0].Value) : term.Translate(args);
    }

    // 每个编号在一局最多抽到一次。只有状态变化才让原版重写卡片和短清单。
    [HarmonyPrefix, HarmonyPatch(typeof(PlanElement), "Update")]
    private static void Refresh(PlanElement __instance, ref bool ___textCreated)
    {
        var goal = __instance.MyGoal;
        if (!ServiceTask.IsCustom(goal))
            return;
        int status = ServiceTask.Status(goal);
        if (Shown.TryGetValue(goal, out int last) && status == last)
            return;
        Shown[goal] = status;
        ___textCreated = false;
        var screen = GameCanvas.instance ? GameCanvas.instance.GetScreen<GameScreen>() : null;
        if (screen)
            screen.UpdateTodo();
    }

    [HarmonyPostfix, HarmonyPatch(typeof(GoalExtensions), nameof(GoalExtensions.GetGoalLocation))]
    private static void Place(GameGoal goal, ref Location __result)
    {
        __result = goal switch
        {
            ServiceTask.Ovens => Location.Multiple,
            ServiceTask.Toilets => Location.RestRoom,
            ServiceTask.Doors => Location.Kitchen,
            _ => __result
        };
    }

    // 短清单正在遍历 GetCurrentGoals 的共享列表，这里不能再用 GoalIsActive 重填它。
    [HarmonyPrefix, HarmonyPatch(typeof(PlanElement), nameof(PlanElement.GetGoalText))]
    private static bool Describe(GameGoal goal, bool preferShort, bool addLocation, ref string __result)
    {
        if (!ServiceTask.IsCustom(goal))
            return true;
        bool completed = GameManager.instance.GoalCompleted(goal);
        int status = completed ? 0 : ServiceTask.Status(goal);
        __result = "• " + Caption(goal, status, preferShort && !completed);
        if (addLocation)
            __result += " <size=70%>(" + Room(goal, status) + ")</size>";
        return false;
    }

    // 进度记录的是已做的一侧，短清单括号里指向还缺的一侧。
    private static string Room(GameGoal goal, int status) => (goal, status) switch
    {
        (ServiceTask.Ovens, (int)OvenProgress.Kitchen) => Location.StorageRoom.TranslateEnum(),
        (ServiceTask.Ovens, (int)OvenProgress.Storage) => Location.Kitchen.TranslateEnum(),
        (ServiceTask.Ovens, _) => Copy["ovens.rooms"],
        (ServiceTask.Toilets, (int)OvenProgress.Male) => Copy["toilets.female"],
        (ServiceTask.Toilets, (int)OvenProgress.Female) => Copy["toilets.male"],
        _ => goal.GetGoalLocation().TranslateEnum()
    };

    private static string Caption(GameGoal goal, int status, bool brief) => (goal, status) switch
    {
        (ServiceTask.Ovens, 9) => Copy["ovens.restart"],
        (ServiceTask.Ovens, (int)OvenProgress.Kitchen) => Copy[brief ? "ovens.half" : "ovens.start-storage"],
        (ServiceTask.Ovens, (int)OvenProgress.Storage) => Copy[brief ? "ovens.half" : "ovens.start-kitchen"],
        (ServiceTask.Ovens, (int)OvenProgress.Done) => Copy["ovens.ready"],
        (ServiceTask.Ovens, _) => Copy[brief ? "ovens.short" : "ovens.plan"],
        (ServiceTask.Toilets, (int)OvenProgress.Male) => Copy[brief ? "toilets.half" : "toilets.need-female"],
        (ServiceTask.Toilets, (int)OvenProgress.Female) => Copy[brief ? "toilets.half" : "toilets.need-male"],
        (ServiceTask.Toilets, (int)OvenProgress.ToiletsDone) => Copy["toilets.ready"],
        (ServiceTask.Toilets, _) => Copy[brief ? "toilets.short" : "toilets.plan"],
        (ServiceTask.Doors, 8) => Copy["doors.close"],
        (ServiceTask.Doors, >= 10 and <= 30) => Copy.Format("doors.hold", (status - 10) / 10f),
        (ServiceTask.Doors, 2 or 3 or 9) => Copy["doors.ready"],
        (ServiceTask.Doors, 1) => Copy["doors.another"],
        _ => Copy[brief ? "doors.short" : "doors.plan"]
    };
}
