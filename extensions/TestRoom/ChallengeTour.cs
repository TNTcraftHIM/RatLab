using HarmonyLib;
using RatLab.Advanced;
using RatLab.API;
using RatLab.Rooms;
using UnityEngine;

namespace RatLab.Practice;

// 练习房保留本机控制权和重练入口。进度只读原版机关，不触发胜负、发分或改完成名单。
[HarmonyPatch]
internal static class ChallengeTour
{
    private static readonly TextTable Copy = new(typeof(ChallengeTour), "challenges");
    private static System.Action _restore;
    internal static NewAlarmInteractable Alarm { get; private set; }
    internal static bool AlarmNext { get; private set; }

    internal static string Hint(string id) => Copy["hint." + id];

    internal static string Action(string id) => Copy.Prompt(
        id is "branch" or "quayside" or "twinlocks" or "switchback" or "practice" ? "use.branch" : "use.remix",
        HudArt.Binding("Interact_Use"));

    internal static void BeginRemix(int layout, int spot)
    {
        var game = GameManager.instance;
        var plan = new RemixPlan(RemixPlan.Select(spot * RemixPlan.Layouts, game.LevelThemeVar.Value, layout + 1));
        RemixStage.Prepare(plan);
        var alarm = Alarm = RemixStage.Build(plan);
        int count = alarm.CompletionsVar.Value, digit = alarm.SelectedNumberVar.Value;
        var owner = alarm.CompletedBy;
        float success = AccessTools.FieldRefAccess<NewAlarmInteractable, float>(alarm, "succesTimer");
        float timer = AccessTools.FieldRefAccess<NewAlarmInteractable, float>(alarm, "topTermTimer");
        int index = AccessTools.FieldRefAccess<NewAlarmInteractable, int>(alarm, "curTopIndex");
        string top = alarm.TopText.text;
        _restore = () =>
        {
            if (!alarm || !alarm.IsSpawned || !alarm.IsServer)
                return;
            alarm.IsCompletedVar.Value = false;
            alarm.CompletionsVar.Value = count;
            alarm.SelectedNumberVar.Value = digit;
            alarm.CompletedBy = owner;
            AccessTools.FieldRefAccess<NewAlarmInteractable, float>(alarm, "succesTimer") = success;
            AccessTools.FieldRefAccess<NewAlarmInteractable, float>(alarm, "topTermTimer") = timer;
            AccessTools.FieldRefAccess<NewAlarmInteractable, int>(alarm, "curTopIndex") = index;
            alarm.TopText.text = top;
        };
        alarm.CompletionsVar.Value = 0;
        alarm.CompletedBy = null;
        AccessTools.FieldRefAccess<NewAlarmInteractable, float>(alarm, "succesTimer") = -1f;
        AccessTools.FieldRefAccess<NewAlarmInteractable, float>(alarm, "topTermTimer") = 2f;
        SetGoals(GameGoal.TriggerAlarm);
    }

    internal static void BeginBranch()
    {
        var bell = RoomStations.Bell;
        var sink = RoomStations.Sink;
        var rings = (bell.RingTimesVar.Value, bell.LastRingTimeVar.Value, bell.CompletedBy);
        var basin = (sink.IsOpenVar.Value, sink.IsOverflownVar.Value, sink.FillAmountVar.Value, sink.CompletedBy);
        _restore = () =>
        {
            if (bell && bell.IsSpawned && bell.IsServer)
                (bell.RingTimesVar.Value, bell.LastRingTimeVar.Value, bell.CompletedBy) = rings;
            if (sink && sink.IsSpawned && sink.IsServer)
                (sink.IsOpenVar.Value, sink.IsOverflownVar.Value, sink.FillAmountVar.Value, sink.CompletedBy) = basin;
        };
        SetGoals(GameGoal.OverflowSinkKitchen);
    }

    private static void SetGoals(GameGoal second)
    {
        var game = GameManager.instance;
        var original = PracticeGoals.Snapshot();
        _restore += () =>
        {
            if (game && game == GameManager.instance && Round.Active)
                PracticeGoals.Replace(original);
        };
        PracticeGoals.Replace((int)GameGoal.RingBell, (int)second);
    }

    internal static void End()
    {
        var restore = _restore;
        _restore = null;
        Alarm = null;
        AlarmNext = false;
        restore?.Invoke();
    }

    internal static bool VisitAlarm(RatController rat)
    {
        if (!Alarm)
            return false;
        AlarmNext = !AlarmNext;
        if (AlarmNext)
            return false;
        var feet = Alarm.transform.position + RemixStage.AlarmFront * .232f - Vector3.up * .123f;
        rat.TeleportTo(feet, Quaternion.LookRotation(Alarm.Button.position - feet));
        Physics.SyncTransforms();
        rat.FirstPersonCameraPosition.LookAt(Alarm.Button.position);
        GameCamera.instance.HardsetPosition();
        return true;
    }

    private static string BellProgress => Room.Lessons.Format("map.bell-count",
        RoomStations.Bell.RingTimesVar.Value, GameDifficultySettings.Current.BellRingAmount);
    private static string AlarmProgress => Copy.Format("alarm", Alarm.CompletionsVar.Value, GameDifficultySettings.Current.AlarmPresses);
    private static string AlarmSite => AnnexNames.Words[NativeRemix.Layout switch
    {
        1 or 2 => "rooms.remix-south-wall",
        3 => "rooms.remix-store-wall",
        _ => "rooms.remix-east-wall"
    }];
    private static bool Near(Component station) =>
        Vector3.Distance(Exercises.Mice[0].CharacterController.transform.position, station.transform.position) < .45f;

    internal static (string Goal, string Hint) RemixLesson()
    {
        var goal = Copy.Format("progress", BellProgress, AlarmProgress);
        if (Exercises.Chef.IsControlled)
            return (goal, Room.Lessons[NativeRemix.Layout == NativeRemix.MousePassage ? "remix.intercept" :
                NativeRemix.Layout == NativeRemix.DoubleLoop ? "remix.cut" : "remix.loop"]);
        if (RoomStations.Bell.IsCompleted && Alarm.IsCompleted)
            return (goal, Copy["done"]);
        if (!Alarm.IsCompleted && Near(Alarm))
            return (goal, Copy.Prompt("press", Alarm.SelectedNumberVar.Value, PracticeHud.UseKey));
        if (RoomStations.Bell.IsCompleted)
            return (goal, Copy.Format("find.alarm", AlarmSite));
        if (Near(RoomStations.Bell))
            return (goal, Room.Lessons.Prompt("bell.ring", PracticeHud.UseKey));
        return (goal, Room.Lessons[NativeRemix.Layout == 3
            ? NativeRemix.Spot == 0 ? "remix.se" : "remix.ne"
            : NativeRemix.Spot == 0 ? "remix.office" : "remix.shelf"]);
    }

    internal static (string Goal, string Hint) BranchLesson()
    {
        var sink = RoomStations.Sink;
        int level = sink.IsCompleted ? 100 : Mathf.Clamp(Mathf.RoundToInt(sink.FillAmountVar.Value * 100), 0, 99);
        string goal = Copy.Format("progress", BellProgress, Room.Lessons.Format("map.level", level));
        if (Exercises.Chef.IsControlled)
            return (goal, Room.Lessons["branch.catch"]);
        if (RoomStations.Bell.IsCompleted && sink.IsCompleted)
            return (goal, Copy["done"]);
        if (!RoomStations.Bell.IsCompleted && Near(RoomStations.Bell))
            return (goal, Room.Lessons.Prompt("bell.ring", PracticeHud.UseKey));
        if (!sink.IsCompleted && !sink.IsOpenVar.Value && Near(RoomStations.Tap))
            return (goal, Copy.Prompt("tap", PracticeHud.UseKey));
        if (RoomStations.Bell.IsCompleted)
            return (goal, sink.IsOpenVar.Value ? Copy["running"] : Room.Lessons["branch.fill"]);
        return (goal, Room.Lessons[sink.IsOpenVar.Value || sink.IsCompleted ? "branch.ring" : "branch.both"]);
    }

    // 原版任务卡的铃位写死在厨房。按实际摆位标注重组图，拼房另有 BranchMap。
    [HarmonyPostfix, HarmonyPatch(typeof(PlanElement), "Update")]
    private static void ShowStations(PlanElement __instance)
    {
        if (!Alarm || !InputController.instance.GetShowTodo())
            return;
        bool bell = __instance.MyGoal == GameGoal.RingBell;
        if (!bell && __instance.MyGoal != GameGoal.TriggerAlarm)
            return;
        string site = bell ? AnnexNames.Words[(NativeRemix.Layout, NativeRemix.Spot) switch
        {
            (3, 0) => "rooms.remix-office-se",
            (3, 1) => "rooms.remix-store-ne",
            (_, 0) => "rooms.remix-office",
            _ => "rooms.remix-store"
        }] : AlarmSite;
        HudArt.Set(__instance.GoalText, (bell ? BellProgress : AlarmProgress) + "\n" + site);
    }
}
