using HarmonyLib;
using RatLab.API;

namespace RatLab.Advanced;

// 搬房只改变世界坐标。任务书、短清单和侦察标记仍按本端已摆好的机关读取房间名。
[HarmonyPatch]
internal static partial class Restaurant
{
    private static readonly TextTable Copy = new(typeof(Restaurant), "tasks");

    // 编号与 Seating 一致。27 号未通过复核，保留空位。
    private static readonly (Location Room, float X, float Y, float Z, float Turn)[] Sites =
    {
        (Location.BackOffice, -11.855f, .454f, .330f, 0),
        (Location.Kitchen, -1.50f, .003f, -10.50f, 0),
        (Location.StorageRoom, -3.50f, .003f, -19.40f, 90),
        (Location.Bar, 9.60f, .003f, -7.65f, 90),
        (Location.MainRestaurant, 11.80f, .003f, 2.40f, 90),
        (Location.Hearth, 6.85f, .003f, -3.65f, 0),
        (Location.Kitchen, 1.20f, 1.3985f, -7.71f, 270),     // 砧板间的厨柜
        (Location.Hearth, 2.887f, 1.7535f, -1.177f, 0),      // 壁炉台
        (Location.BackOffice, -10.84f, .8415f, -6.51f, 0),   // 台灯旁矮柜
        (Location.Bar, 2.80f, 1.395f, -6.63f, 90),           // 吧台背柜
        (Location.Kitchen, -2.45f, .359f, -2.27f, 0),        // 中岛下层
        (Location.MainRestaurant, 0, 1.146f, 7.225f, 180),   // 靠窗双人桌
        (Location.Bar, 5.63f, .345f, -5.20f, 270),           // 出酒台下层
        (Location.BackOffice, -6.785f, 1.104f, .850f, 246.69f),
        (Location.MainRestaurant, -3.80f, 2.360f, 8.799f, 0), // 西侧书柜旁
        (Location.StorageRoom, .949f, 2.311f, -14.350f, 180), // 东墙壁架
        (Location.Entrance, 13.593f, 1.533f, 8.789f, 0),
        (Location.StorageRoom, -4.949f, 1.747f, -14.099f, 0),
        (Location.Kitchen, -5.249f, 1.457f, -5.553f, 0),      // 咖啡机、安眠药
        (Location.Bar, 2.751f, 1.454f, -8.14f, 0),
        (Location.Kitchen, -5.249f, 1.201f, -2.32f, 0),
        (Location.None, 34.6015f, .0133f, -12.4396f, 0),
        (Location.BackOffice, -11.79f, .857f, -6.615f, 0),
        (Location.StorageRoom, -1.775f, .399f, -20.70f, 0),
        (Location.BackOffice, -12.651f, .611f, 1.906f, 0),    // 电视、录像带
        (Location.MainRestaurant, 10.43f, .611f, -9.896f, 180),
        default,
        (Location.None, 34.474f, .0954f, -12.5335f, 0),
        (Location.StorageRoom, -1.775f, .414f, -20.70f, 90),
        (Location.BackOffice, -7.835f, .795f, .55f, 90),
        (Location.Bar, 4.060f, 2.6172f, -9.949f, 270),        // 跨房接线盒
        (Location.MainRestaurant, -4.160f, 2.652f, 7.949f, 90),
        (Location.Bar, 5.666f, .500f, -8.419f, 0),           // 保险箱
        (Location.BackOffice, -12.39f, .164f, -6.355f, 90),
        (Location.StorageRoom, -.65f, .164f, -22.38f, 90),
        (Location.Bar, 2.798f, 2.223f, -7.952f, 0),         // 酒瓶
        (Location.Kitchen, -.777f, 1.145f, -2.22f, 0),
        (Location.MainRestaurant, 13.519f, 1.1335f, -6.67f, 0) // 长桌东缘，两把椅子之间
    };
    internal static readonly GameGoal[] Goals =
    {
        GameGoal.RingBell, GameGoal.PrankCall, GameGoal.StealRing, GameGoal.HackComputer,
        GameGoal.TriggerAlarm, GameGoal.ChewCables, GameGoal.SleepingPill, GameGoal.PlayTape,
        GameGoal.OpenSafe, GameGoal.PushBottle
    };

    internal static Location Room(int site) => Sites[site - 1].Room;

    internal static string RoomLabel(Location room) => RestaurantMap.RoomName(room) ?? room.TranslateEnum();

    internal static string SiteName(int site) => site switch
    {
        22 or 28 => Copy["layout.nest"],
        > 0 and not 11 and not 13 and not 27 when site <= Sites.Length => RoomLabel(Room(site)),
        _ => string.Empty
    };

    // 药片和录像带各有巡览站，但对应的是咖啡机和电视的同一个任务。
    internal static int Station(GameGoal goal) => goal switch
    {
        GameGoal.PlayTape => 9,
        GameGoal.OpenSafe => 11,
        GameGoal.PushBottle => 12,
        _ => System.Array.IndexOf(Goals, goal) + 1
    };

    internal static Location NoteRoom(int site) => site switch
    {
        33 => Location.Bar,
        34 => Location.Kitchen,
        35 => Location.BackOffice,
        _ => Location.None
    };

    // 课程可改物件和纸条的位置。联机和无场景测试编译时会省去未实现的调用。
    static partial void AdjustGoalSite(int layout, int station, ref int site);
    static partial void AdjustPhonePaper(ref int site);
    static partial void ExtraClue(GameGoal goal, ref string clue);

    private static int GoalSite(int layout, int station)
    {
        int site = Seating.Site(layout, station);
        AdjustGoalSite(layout, station, ref site);
        return site;
    }

    private static int RevealedSite(GameGoal goal, bool includeCompleted = false)
    {
        int index = Station(goal);
        if (index == 0 || goal == GameGoal.HackComputer)
            return 0;
        int site = GoalSite(Layout, index);
        var game = GameManager.instance;
        if (site == 0 || !game || game.CurrentGameState.Value != GameState.InGame)
            return 0;
        if (game.GoalCompleted(goal))
            return includeCompleted ? site : 0;
        // 短清单正在遍历 GetCurrentGoals 的共享列表，沿用扩展任务直接读名单的揭晓判定。
        return game.InTestModeVar.Value || ServiceTask.Revealed(goal) ? site : 0;
    }

    [HarmonyPostfix, HarmonyPatch(typeof(GoalExtensions), nameof(GoalExtensions.GetGoalLocation))]
    private static void RoomHint(GameGoal goal, ref Location __result)
    {
        int site = RevealedSite(goal);
        if (site > 0)
            __result = Room(site);
    }

    // 短清单只标目的地，侦察只用题名。任务书才补起点，拾取后不跟踪持有者。
    [HarmonyPostfix, HarmonyPatch(typeof(PlanElement), nameof(PlanElement.GetGoalText))]
    private static void ClueHint(GameGoal goal, bool preferShort, bool addLocation, ref string __result)
    {
        // 原版可选独立的短题名。跨房后直接用中性题名，不能靠匹配完整译文去掉厨房或吧台。
        if (goal is GameGoal.RingBell or GameGoal.OpenSafe or GameGoal.PushBottle)
        {
            int site = RevealedSite(goal, includeCompleted: true);
            if (site > 0 && Room(site) != (goal == GameGoal.RingBell ? Location.Kitchen : Location.Bar))
            {
                string key = goal switch
                {
                    GameGoal.RingBell => "layout.bell",
                    GameGoal.OpenSafe => "layout.safe",
                    _ => "layout.bottle"
                };
                __result = "• " + Copy[key];
                if (addLocation)
                {
                    var room = Room(site);
                    string name = RestaurantMap.AlternateStation(goal, room, out _) ?? RoomLabel(room);
                    __result += " <size=70%>(" + name + ")</size>";
                }
            }
        }
        if (preferShort)
            return;
        string clue = ClueText(goal);
        if (clue.Length != 0)
            __result += "\n<i>" + clue + "</i>";
#if RATLAB_TRIALS
        if (goal == GameGoal.OpenSafe)
            SafeSum.Append(ref __result);
#endif
    }

    internal static string ClueText(GameGoal goal)
    {
        if (goal is not (GameGoal.SleepingPill or GameGoal.PlayTape or GameGoal.OpenSafe))
        {
            string clue = string.Empty;
            ExtraClue(goal, ref clue);
            return clue;
        }
        int site = RevealedSite(goal);
        if (site == 0)
            return string.Empty;
        // 鼠窝的药片和录像带没有房间枚举。便利贴无论读一张还是两张，都在同一间房起步。
        var (source, key) = goal switch
        {
            GameGoal.SleepingPill => (Room(Seating.Site(Layout, 8)), "layout.pill"),
            GameGoal.PlayTape => (Room(Seating.Site(Layout, 10)), "layout.tape"),
            _ => (NoteRoom(site), "layout.note")
        };
        return TaskBook.MaterialHint(key, Room(site), source) ?? string.Empty;
    }
}
