using System.Collections.Generic;
using System.Reflection.Emit;
using HarmonyLib;
using RatLab.API;

namespace RatLab.Advanced;

// 沿用原版揭晓、划线和计分。补齐新增任务的文案，换场时避免在完成提示中引用旧位置。
[HarmonyPatch]
internal static partial class TaskBook
{
    private static readonly TextTable Copy = new(typeof(TaskBook), "tasks");
    private static readonly Dictionary<GameGoal, int> Shown = new();
    private static readonly Dictionary<string, string> Messages = new()
    {
        [$"gamegoal_{ServiceTask.Ovens}_completed"] = "ovens.complete",
        [$"gamegoal_{ServiceTask.Toilets}_completed"] = "toilets.complete",
#if RATLAB_TRIALS
        [$"gamegoal_{ServiceTask.Doors}_completed"] = "doors.complete",
        [$"gamegoal_{ServiceTask.Candles}_completed"] = "candles.complete",
        [$"gamegoal_{ServiceTask.Pour}_completed"] = "pour.complete",
        [$"gamegoal_{ServiceTask.Sinks}_completed"] = "sinks.complete",
#endif
        [$"gamegoal_{ServiceTask.Relight}_completed"] = "relight.complete",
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
        // 原版对没有枚举名的任务使用十进制编号。只替换本局已登记任务的完成行。
        const string prefix = "gamegoal_", suffix = "_completed";
        if (term.StartsWith(prefix, System.StringComparison.Ordinal) && term.EndsWith(suffix, System.StringComparison.Ordinal) &&
            term.Length > prefix.Length + suffix.Length &&
            int.TryParse(term.Substring(prefix.Length, term.Length - prefix.Length - suffix.Length), out int id) &&
            ServiceTask.External((GameGoal)id) is { } entry)
            return entry.Words.Format(entry.Name + ".complete", args[0].Value);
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

    // 地点或纸架提示变了，即使进度没变也要刷新任务书和侦察标记。
    internal static int DisplayRevision(GameGoal goal) => goal switch
    {
#if RATLAB_TRIALS
        ServiceTask.Pour => (ServiceTask.Status(goal) << 2) | ServicePour.OpenCount,
#endif
        ServiceTask.Ovens => (ServiceTask.Status(goal) << 1) | (Seating.AnnexOven(Restaurant.Layout) ? 1 : 0),
        ServiceTask.Heist => (Seating.Site(Restaurant.Layout, 3) << 2) | ServiceTask.Status(goal),
        ServiceTask.Napkins => (ServiceTask.Status(goal) << 1) | (PaperTask.CanPull ? 1 : 0),
        _ => ServiceTask.Status(goal)
    };

    private static bool Changed(GameGoal goal, int status)
    {
        if (Shown.TryGetValue(goal, out int last) && status == last)
            return false;
        Shown[goal] = status;
        return true;
    }

    // 每个编号在一局最多抽到一次。只有状态变化才让原版重写卡片和短清单。
    [HarmonyPrefix, HarmonyPatch(typeof(PlanElement), "Update")]
    private static void Refresh(PlanElement __instance, ref bool ___textCreated)
    {
        var goal = __instance.MyGoal;
#if RATLAB_TRIALS
        if (goal == GameGoal.OpenSafe)
        {
            // 试验中的合计只出现在任务书和按键处，短清单不变。
            if (Changed(goal, SafeSum.Total()))
                ___textCreated = false;
            return;
        }
#endif
        if (!ServiceTask.IsCustom(goal) || !Changed(goal, DisplayRevision(goal)))
            return;
        ___textCreated = false;
        var screen = GameCanvas.instance ? GameCanvas.instance.GetScreen<GameScreen>() : null;
        if (screen)
            screen.UpdateTodo();
    }

    [HarmonyPostfix, HarmonyPatch(typeof(GoalExtensions), nameof(GoalExtensions.GetGoalLocation))]
    private static void Place(GameGoal goal, ref Location __result)
    {
        if (ServiceTask.External(goal) is { } entry)
        {
            // 原版任务书总会翻译地点行。没指定房间时沿用跨房任务的地点。
            __result = entry.Location == Location.None ? Location.Multiple : entry.Location;
            return;
        }
        __result = goal switch
        {
            ServiceTask.Ovens or ServiceTask.Heist => NextRoom(goal),
            ServiceTask.Flour => ShowRoom(goal) ? SackRoom() : Location.Multiple,
#if RATLAB_TRIALS
            ServiceTask.Sinks => Location.Multiple,
            ServiceTask.Doors => Location.Kitchen,
            ServiceTask.Candles => Location.MainRestaurant,
            ServiceTask.Pour => Location.Bar,
#endif
            ServiceTask.Relight or ServiceTask.Napkins => Location.MainRestaurant,
            ServiceTask.Toilets or ServiceTask.Paper => Location.RestRoom,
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
        if (ServiceTask.External(goal) is { } entry)
        {
            __result = "• " + entry.Words[preferShort ? entry.Name : entry.Name + ".detail"];
            if (addLocation && entry.Location != Location.None)
                __result += " <size=70%>(" + Restaurant.RoomLabel(entry.Location) + ")</size>";
            return false;
        }
        bool completed = GameManager.instance.GoalCompleted(goal);
        int status = completed ? 0 : ServiceTask.Status(goal);
#if RATLAB_TRIALS
        if (TrialText(goal, status, completed, preferShort && !completed, addLocation) is string trial)
        {
            __result = "• " + trial;
            return false;
        }
#endif
        if (completed && goal == ServiceTask.Ovens)
            status = (int)OvenProgress.Done;
        if (completed && goal == ServiceTask.Toilets)
            status = TaskProgress.ToiletsDone;
        if (completed && goal == ServiceTask.Heist)
            status = 3;
        if (completed && goal == ServiceTask.Relight)
            status = 2 * Relight.Required;
        if (completed && goal == ServiceTask.Paper)
            status = PaperTaskRules.Pulls;
        // 面粉袋传的是割过哪几袋。原版结算可能先于最后一帧进度，划线时直接显示已达标。
        if (goal == ServiceTask.Flour)
            status = completed ? FlourTask.Required : FlourTask.Count(status);
        if (completed && goal == ServiceTask.Napkins)
            status = NapkinTask.Required;
        // 左上和任务书用同一句。地点照原版写：左上跟在句尾，任务书另起一行。
        __result = "• " + Caption(goal, status);
        if (completed)
            return false;
        if (!preferShort)
        {
            if (Clue(goal, status) is string clue)
                __result += "\n<i>" + clue + "</i>";
        }
        else if (addLocation && Where(goal, status) is string place)
            __result += " <size=70%>(" + place + ")</size>";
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

    // 左上句尾的地点。句子里已经写明去哪一间时不重复。
    private static string Where(GameGoal goal, int status)
    {
        if (!ShowRoom(goal))
            return null;
        switch (goal)
        {
            case ServiceTask.Ovens:
                return BothOvens(status) ? Pair(Location.Kitchen.TranslateEnum(), StorageName(goal)) : null;
            case ServiceTask.Heist:
                var (target, ring, sign) = HeistRooms(status);
                return target == Location.Multiple ? Pair(Restaurant.RoomLabel(ring), Restaurant.RoomLabel(sign)) :
                    Restaurant.RoomLabel(target);
            case ServiceTask.Flour:
                return SackRoom() switch
                {
                    Location.Multiple => Pair(Restaurant.RoomLabel(Location.StorageRoom), ShelfName(goal)),
                    Location.Kitchen => ShelfName(goal),
                    var room => Restaurant.RoomLabel(room)
                };
            case ServiceTask.Paper:
                return RackRoom() ?? Restaurant.RoomLabel(Location.RestRoom);
            default:
                return goal.GetGoalLocation().TranslateEnum();
        }
    }

    // 任务书的地点行由原版写。分在两间房时补全两处，要先找东西时写东西在哪。只报起点，不追踪谁叼走了它。
    private static string Clue(GameGoal goal, int status)
    {
        if (!ShowRoom(goal))
            return null;
        switch (goal)
        {
            case ServiceTask.Ovens when BothOvens(status):
                return OvenText("ovens.rooms");
            case ServiceTask.Heist when HeistRooms(status) is { Target: Location.Multiple } rooms:
                return Copy.Format("heist.places", Restaurant.RoomLabel(rooms.Ring), Restaurant.RoomLabel(rooms.Sign));
            // 双厕开局已在附近补足纸团。烧纸要从餐厅去别处取纸。
            case ServiceTask.Napkins:
                return MaterialHint("layout.paper", goal.GetGoalLocation(), Location.RestRoom,
                    PaperTask.CanPull ? RackRoom() : null);
            case ServiceTask.Relight when status >= Relight.Required:
                return MaterialHint("layout.lighter", goal.GetGoalLocation(), Location.Kitchen);
            case ServiceTask.Flour when SackRoom() == Location.Multiple:
                return Copy.Format("flour.sacks", Restaurant.RoomLabel(Location.StorageRoom), ShelfName(goal));
            default:
                return null;
        }
    }

    private static string Pair(string first, string second) => Copy.Format("layout.pair", first, second);

    private static bool BothOvens(int status) => status is 0 or (int)OvenProgress.Idle or 9;

    private static string StorageName(GameGoal goal) =>
        RestaurantMap.RoomName(Location.StorageRoom, oven: true) ?? Location.StorageRoom.TranslateEnum();

    private static string ShelfName(GameGoal goal) =>
        RestaurantMap.AlternateStation(goal, Location.Kitchen, out _) ?? Restaurant.RoomLabel(Location.Kitchen);

    private static string RackRoom() => RestaurantMap.AlternateStation(ServiceTask.Paper, Location.RestRoom, out _);

    // 只提示绕路的起点。原版的鼠窝没有房间枚举，换房的纸架沿用原编号但有本局自己的房名。
    internal static string MaterialHint(string key, Location destination, Location source, string alternate = null)
    {
        if (source == Location.None || (alternate == null && source == destination))
            return null;
        return Copy.Format(key, alternate ?? Restaurant.RoomLabel(source));
    }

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

    private static string OvenText(string key) =>
        RestaurantMap.RoomName(Location.StorageRoom, oven: true) is string name ? Copy.Format(key + ".room", name) : Copy[key];

    // 两侧分别计数。堵满一侧后换成原版那句单厕任务，任务书、短清单和侦察标记都指向另一侧。
    internal static string Toilets(int status)
    {
        int male = TaskProgress.Male(status);
        int female = TaskProgress.Female(status);
        string key = status == TaskProgress.ToiletsDone ? "toilets.goal" :
            male == TaskProgress.PerToilet ? "toilets.female" :
            female == TaskProgress.PerToilet ? "toilets.male" : "toilets.goal";
        return Copy.Format(key, male, female, TaskProgress.PerToilet);
    }

    private static string Caption(GameGoal goal, int status) => (goal, status) switch
    {
        (ServiceTask.Ovens, 9) => Copy["ovens.restart"],
        (ServiceTask.Ovens, (int)OvenProgress.Kitchen) => OvenText("ovens.start-storage"),
        (ServiceTask.Ovens, (int)OvenProgress.Storage) => Copy["ovens.start-kitchen"],
        (ServiceTask.Ovens, _) => Copy.Format("ovens.goal", status == (int)OvenProgress.Done ? 2 : 0),
        (ServiceTask.Toilets, _) => Toilets(status),
        (ServiceTask.Heist, 1) => Copy["heist.sign"],
        (ServiceTask.Heist, 2) => Copy["heist.ring"],
        (ServiceTask.Heist, _) => Copy.Format("heist.goal", status == 3 ? 2 : 0),
        (ServiceTask.Paper, _) => Copy.Format("paper.goal", status, PaperTaskRules.Pulls),
        (ServiceTask.Flour, _) => Copy.Format("flour.goal", status, FlourTask.Required),
        (ServiceTask.Napkins, _) => Copy.Format("napkins.goal", status, NapkinTask.Required),
        (ServiceTask.Relight, _) => Candles(status),
        _ => throw new System.ArgumentOutOfRangeException(nameof(goal), goal, null)
    };

    // 前一半数熄灭几支，后一半数点回几支。
    private static string Candles(int status)
    {
        int need = Relight.Required;
        return status < need ? Copy.Format("relight.goal", status, need) : Copy.Format("relight.light", status - need, need);
    }

    internal static string WithoutCount(Interactable target, string action)
    {
        if (target is PaperDispenser)
            return TakePaperPrompt;
        // 原版堵厕和按铃都把次数放在末尾的括号里，中文和日文的铃用全角括号。
        int count = System.Math.Max(action.LastIndexOf('('), action.LastIndexOf('（'));
        return count > 0 ? action.Substring(0, count).TrimEnd() : action;
    }

    internal static string PaperPrompt =>
        Copy.Format("paper.pull", ServiceTask.Status(ServiceTask.Paper), PaperTaskRules.Pulls);

    internal static string TakePaperPrompt => Copy["paper.take"];
    internal static string FlourPrompt =>
        Copy.Format("flour.cut", FlourTask.Count(ServiceTask.Status(ServiceTask.Flour)), FlourTask.Required);
    internal static string NapkinPrompt =>
        Copy.Format("napkins.burn", ServiceTask.Status(ServiceTask.Napkins), NapkinTask.Required);
}
