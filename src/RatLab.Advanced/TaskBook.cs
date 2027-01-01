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
        [$"gamegoal_{ServiceTask.Doors}_completed"] = "doors.complete",
        [$"gamegoal_{ServiceTask.Candles}_completed"] = "candles.complete",
        [$"gamegoal_{ServiceTask.Relight}_completed"] = "relight.complete",
        [$"gamegoal_{ServiceTask.Pour}_completed"] = "pour.complete",
        [$"gamegoal_{ServiceTask.Sinks}_completed"] = "sinks.complete",
        [$"gamegoal_{ServiceTask.Heist}_completed"] = "heist.complete",
        [$"gamegoal_{ServiceTask.Paper}_completed"] = "paper.complete",
        [$"gamegoal_{ServiceTask.Flour}_completed"] = "flour.complete",
        [$"gamegoal_{ServiceTask.Napkins}_completed"] = "napkins.complete"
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
        if (ServiceTask.IsCustom(goal) || goal == GameGoal.OpenSafe)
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
            Seating.Site(Restaurant.Layout, 12) is 37 or 38)
            return Copy.Format("layout.bottle-complete", args[0].Value);
        // 只有德语原文把吧台写进了保险箱的完成提示。先改模板，再由原版填入玩家名。
        if (string.Equals(term, "gamegoal_OpenSafe_completed", System.StringComparison.OrdinalIgnoreCase) &&
            TextTable.Language == "German" && Seating.Site(Restaurant.Layout, 11) is 34 or 35)
            return LocCache.FillInCached(term.Translate().Replace("Bartresor", "Tresor"), args);
        return Messages.TryGetValue(term, out string key) ? Copy.Format(key, args[0].Value) : term.Translate(args);
    }

    // 三只酒头由原版同步，酒量由房主同步。用低两位区分同一格内的开关变化，任务书和侦察标记同步刷新。
    internal static int DisplayRevision(GameGoal goal) => goal switch
    {
        ServiceTask.Pour => (ServiceTask.Status(goal) << 2) | ServicePour.OpenCount,
        ServiceTask.Ovens => (ServiceTask.Status(goal) << 1) | (Seating.AnnexOven(Restaurant.Layout) ? 1 : 0),
        ServiceTask.Heist => (Seating.Site(Restaurant.Layout, 3) << 2) | ServiceTask.Status(goal),
        ServiceTask.Toilets or ServiceTask.Napkins => (ServiceTask.Status(goal) << 1) | (PaperTask.CanPull ? 1 : 0),
        _ => ServiceTask.Status(goal)
    };

    // 每个编号在一局最多抽到一次。只有状态变化才让原版重写卡片和短清单。
    [HarmonyPrefix, HarmonyPatch(typeof(PlanElement), "Update")]
    private static void Refresh(PlanElement __instance, ref bool ___textCreated)
    {
        var goal = __instance.MyGoal;
        bool safe = goal == GameGoal.OpenSafe;
        if (!safe && !ServiceTask.IsCustom(goal))
            return;
        int status = safe ? SafeSum.Total() : DisplayRevision(goal);
        if (Shown.TryGetValue(goal, out int last) && status == last)
            return;
        Shown[goal] = status;
        ___textCreated = false;
        if (safe)
            return; // 合计只出现在任务书和按键处，短清单不变。
        var screen = GameCanvas.instance ? GameCanvas.instance.GetScreen<GameScreen>() : null;
        if (screen)
            screen.UpdateTodo();
    }

    [HarmonyPostfix, HarmonyPatch(typeof(GoalExtensions), nameof(GoalExtensions.GetGoalLocation))]
    private static void Place(GameGoal goal, ref Location __result)
    {
        __result = goal switch
        {
            ServiceTask.Ovens or ServiceTask.Heist => NextRoom(goal),
            ServiceTask.Flour => ShowRoom(goal) ? SackRoom() : Location.Multiple,
            ServiceTask.Sinks => Location.Multiple,
            ServiceTask.Toilets => Location.RestRoom,
            ServiceTask.Doors => Location.Kitchen,
            ServiceTask.Candles or ServiceTask.Relight or ServiceTask.Napkins => Location.MainRestaurant,
            ServiceTask.Pour => Location.Bar,
            ServiceTask.Paper => Location.RestRoom,
            _ => __result
        };
    }

    // 返厅后上一局名单可能还在。地点行和物品起点都只在局内显示。
    private static bool ShowRoom(GameGoal goal) =>
        ServiceTask.Revealed(goal) && GameManager.instance.CurrentGameState.Value == GameState.InGame;

    // 原版任务书另起一行标地点。只剩一个去处时，这一行与短清单指向同一间房。
    private static Location NextRoom(GameGoal goal)
    {
        if (!ShowRoom(goal))
            return Location.Multiple;
        int status = ServiceTask.Status(goal);
        if (goal == ServiceTask.Heist)
            return HeistRooms(status).Target;
        return (OvenProgress)status switch
        {
            OvenProgress.Kitchen => Location.StorageRoom,
            OvenProgress.Storage => Location.Kitchen,
            _ => Location.Multiple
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
        if (completed && goal == ServiceTask.Toilets)
            status = TaskProgress.ToiletsDone;
        if (completed && goal == ServiceTask.Doors)
            status = 9;
        if (completed && goal is ServiceTask.Candles or ServiceTask.Heist)
            status = 3;
        if (completed && goal == ServiceTask.Relight)
            status = 2 * Relight.Required;
        if (completed && goal == ServiceTask.Pour)
            status = MeteredPour.Complete;
        if (completed && goal == ServiceTask.Sinks)
            status = FaucetHold.Seconds << 2;
        if (completed && goal == ServiceTask.Paper)
            status = PaperTaskRules.Pulls;
        // 面粉袋传的是割过哪几袋。原版结算可能先于最后一帧进度，划线时直接显示已达标。
        if (goal == ServiceTask.Flour)
            status = completed ? FlourTask.Required : FlourTask.Count(status);
        if (completed && goal == ServiceTask.Napkins)
            status = NapkinTask.Required;
        __result = "• " + Caption(goal, status, preferShort && !completed);
        if (!preferShort && !completed && ToolClue(goal, status) is string clue)
            __result += " <size=70%>· " + clue + "</size>";
        if (goal == ServiceTask.Heist && status != 3 && (!preferShort || addLocation) && ShowRoom(goal))
            __result += " <size=70%>· " + HeistClue(status) + "</size>";
        if (addLocation && goal is ServiceTask.Candles or ServiceTask.Relight or ServiceTask.Napkins)
            __result += " <size=70%>(" + Location.MainRestaurant.TranslateEnum() + ")</size>";
        // 侦察标记只取短句，下一处地点直接写进动作。仅双炉还没确定去哪一台时补两个房间。
        if (addLocation && preferShort && !completed && goal == ServiceTask.Ovens &&
            status is 0 or (int)OvenProgress.Idle or 9 && ShowRoom(goal))
            __result += " <size=70%>(" + OvenText("ovens.rooms") + ")</size>";
        return false;
    }

    // 袋子按原物编号分组。前两袋随储藏室移动，后两袋随厨房货架移动。
    private static Location SackRoom()
    {
        int mask = ServiceTask.Status(ServiceTask.Flour);
        bool Left(int i) => (mask & (1 << i)) == 0 && FlourTask.Sack(i);
        return (Left(0) || Left(1), Left(2) || Left(3)) switch
        {
            (true, true) => Location.Multiple,
            (true, false) => Location.StorageRoom,
            (false, true) => Location.Kitchen,
            _ => Location.None
        };
    }

    // 任务书的地点行已经能写单个房间。跨房时补全两处，工具只报起点，不追踪谁叼走了它。
    private static string ToolClue(GameGoal goal, int status)
    {
        if (!ShowRoom(goal))
            return null;
        switch (goal)
        {
            case ServiceTask.Ovens when status == 9:
                return OvenText("ovens.rooms");
            case ServiceTask.Paper when status < PaperTaskRules.Pulls:
                return Copy["paper.clue"];
            case ServiceTask.Toilets when status != TaskProgress.ToiletsDone:
                return Copy.Format("layout.paper", PaperSource());
            case ServiceTask.Relight when status < 2 * Relight.Required:
                return Copy["layout.lighter"];
            case ServiceTask.Napkins when status < NapkinTask.Required:
                return Copy.Format("napkins.tools", PaperSource());
            case ServiceTask.Flour when status < FlourTask.Required:
                var storage = Restaurant.RoomLabel(Location.StorageRoom);
                var knife = Copy.Format("flour.knife", storage);
                if (SackRoom() != Location.Multiple)
                    return knife;
                var shelf = RestaurantMap.AlternateStation(goal, Location.Kitchen, out _) ?? Restaurant.RoomLabel(Location.Kitchen);
                return Copy.Format("flour.sacks", storage, shelf) + " · " + knife;
            default:
                return null;
        }
    }

    private static string RackRoom() => RestaurantMap.AlternateStation(ServiceTask.Paper, Location.RestRoom, out _);

    private static string PaperSource() => PaperTask.CanPull
        ? Copy.Format("layout.paper-rack", RackRoom() ?? Copy["paper.lobby"]) : Copy["paper.lobby"];

    // 组合任务不单独揭晓原版戒指任务。直接从戒指盒取起点，避免再次按旧房间名换算。
    private static (Location Target, Location Ring, Location Sign) HeistRooms(int status)
    {
        int site = Seating.Site(Restaurant.Layout, 3);
        var ring = site == 0 ? GameGoal.StealRing.GetGoalLocation() : Restaurant.Room(site);
        var sign = GameGoal.StealReservedSign.GetGoalLocation();
        var target = status switch
        {
            0 when ring == sign => ring,
            1 => sign,
            2 => ring,
            _ => Location.Multiple
        };
        return (target, ring, sign);
    }

    private static string HeistClue(int status)
    {
        var (target, ring, sign) = HeistRooms(status);
        return target == Location.Multiple
            ? Copy.Format("heist.starts", Restaurant.RoomLabel(ring), Restaurant.RoomLabel(sign))
            : Copy.Format("heist.start", Restaurant.RoomLabel(target));
    }

    private static string OvenText(string key) =>
        RestaurantMap.RoomName(Location.StorageRoom, oven: true) is string name ? Copy.Format(key + ".room", name) : Copy[key];

    // 两侧分别计数。只满一侧时，任务书、短清单和侦察标记都指向另一侧。
    internal static string Toilets(int status, bool brief)
    {
        int male = TaskProgress.Male(status);
        int female = TaskProgress.Female(status);
        string key = status == TaskProgress.ToiletsDone ? "toilets.ready" :
            male == TaskProgress.PerToilet ? "toilets.female" :
            female == TaskProgress.PerToilet ? "toilets.male" :
            brief ? "toilets.short" : "toilets.plan";
        return Copy.Format(key, male, female, TaskProgress.PerToilet);
    }

    private static string Pour(int status, bool brief)
    {
        if (status == MeteredPour.Complete)
            return Copy["pour.ready"];
        if (status == MeteredPour.OverflowCode)
            return Copy["pour.spilled"];
        int taps = ServicePour.OpenCount;
        if (taps == 0 && status == 0)
            return Copy.Format(brief ? "pour.short" : "pour.plan", MeteredPour.MinMarks, MeteredPour.MaxMarks, MeteredPour.Rate);
        if (taps == 0)
            return status < MeteredPour.MinMarks
                ? Copy.Format(brief ? "pour.reopen" : "pour.leak", status, MeteredPour.HoldSeconds, MeteredPour.Rate)
                : Copy.Format("pour.closed", status);
        if (status > MeteredPour.MaxMarks)
            return Copy.Format(brief ? "pour.sip" : "pour.rescue", status, MeteredPour.SipMarks);
        if (brief && status < MeteredPour.MinMarks)
            return Copy.Format("pour.watch", status, taps, MeteredPour.MinMarks, MeteredPour.MaxMarks);
        string next = Copy.Format(status < MeteredPour.MinMarks ? "pour.filling" : "pour.close", status, taps);
        return brief ? next : next + "\n" + Copy.Format("pour.target", MeteredPour.MinMarks, MeteredPour.MaxMarks);
    }

    private static string Sinks(int status, bool brief)
    {
        int seconds = status >> 2;
        string key = seconds >= FaucetHold.Seconds ? "sinks.ready" : (status & 3) switch
        {
            1 => "sinks.restroom",
            2 => "sinks.kitchen",
            3 => "sinks.running",
            _ => brief ? "sinks.short" : "sinks.plan"
        };
        return Copy.Format(key, seconds, FaucetHold.Seconds);
    }

    private static string Caption(GameGoal goal, int status, bool brief) => (goal, status) switch
    {
        (ServiceTask.Ovens, 9) => Copy["ovens.restart"],
        (ServiceTask.Ovens, (int)OvenProgress.Kitchen) => OvenText("ovens.start-storage"),
        (ServiceTask.Ovens, (int)OvenProgress.Storage) => Copy["ovens.start-kitchen"],
        (ServiceTask.Ovens, (int)OvenProgress.Done) => Copy["ovens.ready"],
        (ServiceTask.Ovens, _) => brief ? Copy["ovens.short"] : OvenText("ovens.plan"),
        (ServiceTask.Toilets, _) => Toilets(status, brief),
        (ServiceTask.Heist, 1) => Copy["heist.sign"],
        (ServiceTask.Heist, 2) => Copy["heist.ring"],
        (ServiceTask.Heist, 3) => Copy["heist.ready"],
        (ServiceTask.Heist, _) => Copy[brief ? "heist.short" : "heist.plan"],
        (ServiceTask.Pour, _) => Pour(status, brief),
        (ServiceTask.Sinks, _) => Sinks(status, brief),
        (ServiceTask.Paper, _) => Paper(status, brief),
        (ServiceTask.Flour, _) => Copy.Format(status >= FlourTask.Required ? "flour.ready" :
            brief ? "flour.short" : "flour.plan", status, FlourTask.Required),
        (ServiceTask.Napkins, _) => Copy.Format(status >= NapkinTask.Required ? "napkins.ready" :
            brief ? "napkins.short" : "napkins.plan", status, NapkinTask.Required),
        (ServiceTask.Candles, 1) => Copy["candles.long"],
        (ServiceTask.Candles, 2) => Copy["candles.small"],
        (ServiceTask.Candles, 3) => Copy["candles.ready"],
        (ServiceTask.Candles, _) => Copy[brief ? "candles.short" : "candles.plan"],
        (ServiceTask.Relight, _) => Candles(status, brief),
        (ServiceTask.Doors, 8) => Copy["doors.close"],
        (ServiceTask.Doors, >= 10 and <= TaskProgress.DoorMax) => Copy.Format("doors.hold", (status - 10) / 10f),
        (ServiceTask.Doors, 2 or 3 or 9) => Copy["doors.ready"],
        (ServiceTask.Doors, 1) => Copy["doors.another"],
        _ => Copy[brief ? "doors.short" : "doors.plan"]
    };

    // 前一半数吹灭几支，后一半数点回几支。
    private static string Candles(int status, bool brief)
    {
        int need = Relight.Required;
        return status < need ? Copy.Format(brief ? "relight.short" : "relight.plan", status, need) :
            Copy.Format(status == 2 * need ? "relight.ready" : brief ? "relight.light-short" : "relight.light", status - need, need);
    }

    private static string Paper(int status, bool brief)
    {
        if (status == PaperTaskRules.Pulls)
            return Copy.Format("paper.ready", status, PaperTaskRules.Pulls);
        if (ShowRoom(ServiceTask.Paper) && RackRoom() is string place)
            return Copy.Format("paper.moved", status, PaperTaskRules.Pulls, place);
        return Copy.Format(brief ? "paper.short" : "paper.plan", status, PaperTaskRules.Pulls);
    }

    internal static string PaperPrompt =>
        Copy.Format("paper.pull", ServiceTask.Status(ServiceTask.Paper), PaperTaskRules.Pulls);

    internal static string TakePaperPrompt => Copy["paper.take"];
    internal static string FlourPrompt => Copy["flour.cut"];
    internal static string NapkinPrompt => Copy["napkins.burn"];
}
