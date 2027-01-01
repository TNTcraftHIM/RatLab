using HarmonyLib;

namespace RatLab.Rooms;

/// <summary>只改原版已经揭晓的任务文案。保留任务身份、地点枚举和原版计数。</summary>
[HarmonyPatch]
internal static class RoomHints
{
    private static string LocationFor(GameGoal goal)
    {
        // 只有独立挑战改任务位置、标题和完成消息。扩建仅区分原房与新增房间的名字。
        if (!BranchRound.OwnsStations)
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
        if (goal is not (GameGoal.RingBell or GameGoal.OverflowSinkKitchen))
            return null;
        return RoomsPlugin.Words.Format("rooms.zone", (char)('A' + BranchRound.RoomNumber(goal)));
    }

    [HarmonyPostfix, HarmonyPatch(typeof(PlanElement), nameof(PlanElement.GetGoalText))]
    private static void Describe(GameGoal goal, bool addLocation, ref string __result)
    {
        if (LocationFor(goal) is not string place)
        {
            // 只改原版已经写出的地点括号，保持任务增强追加的物品线索和进度原样。
            if (addLocation && (NativeAnnex.Room != 0 || NativeDispatch.HasAlternateStations))
            {
                var room = goal.GetGoalLocation();
                if (StationName(goal, room) is string name)
                    __result = __result.Replace($" <size=70%>({room.TranslateEnum()})</size>", $" <size=70%>({name})</size>");
            }
            return;
        }
        // 原版铃和水槽在题名中写死了“厨房”。改地点时，任务卡、短清单与完成划线必须一起改。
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
        string place = LocationFor(goal);
        if (place == null && (NativeAnnex.Room != 0 || NativeDispatch.HasAlternateStations))
        {
            var room = goal.GetGoalLocation();
            place = StationName(goal, room);
        }
        if (place == null)
            return;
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
            }, string.IsNullOrWhiteSpace(userName) ? RoomsPlugin.Words["rooms.rat"] : userName);
    }
}
