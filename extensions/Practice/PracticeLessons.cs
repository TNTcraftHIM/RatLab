using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RatLab.Advanced;
using RatLab.API;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RatLab.Practice;

// 临时借用原版计分和任务书。重练与换课共用同一条退出路径。
[HarmonyPatch]
internal static class PracticeLessons
{
    private static State _state;

    [HarmonyPrepare]
    private static bool Prepare() => Room.LegacyChecks && Room.Lesson != TaskLesson.None;

    internal static bool Begin(TaskLesson lesson)
    {
        if (lesson == TaskLesson.None || _state != null || !Room.LocalLesson(lesson) ||
            !GameManager.instance.InTestModeVar.Value || RoomChecks.TestingGoalLock)
            return false;
        _state = new State(lesson);
        bool ready = false;
        try
        {
            ready = lesson switch
            {
                TaskLesson.Candles => CandleLesson.Begin(hidden: false),
                TaskLesson.CoffeeReturn => CoffeeReturnLesson.Begin(),
                TaskLesson.LastCall => LastCallLesson.Begin(),
                _ => false
            };
            return ready;
        }
        finally
        {
            if (!ready)
                End();
        }
    }

    // LevelStartClientRpc 会另抽保险箱密码、电线和电脑题。这里只替换本课的任务对象，
    // 由 ChosenGoals 的原版回调重画任务书。其他已做过的机关不能在新课里继续扣星。
    internal static void RefreshGoals()
    {
        IGameGoalObject target = Room.Lesson switch
        {
            TaskLesson.Candles => CandleLesson.Active,
            TaskLesson.CoffeeReturn => CoffeeReturnLesson.Machine,
            TaskLesson.LastCall => LastCallLesson.Beer,
            _ => throw new System.InvalidOperationException()
        };
        _state.Show(target);
    }

    internal static void End()
    {
        var state = _state;
        if (state == null)
            return;
        _state = null;
        bool restore = state.Game && state.Game == GameManager.instance && Room.LocalLesson(state.Lesson);
        try
        {
            switch (state.Lesson)
            {
                case TaskLesson.Candles:
                    CandleLesson.End(restore);
                    break;
                case TaskLesson.CoffeeReturn:
                    CoffeeReturnLesson.End(restore);
                    break;
                case TaskLesson.LastCall:
                    LastCallLesson.End(restore);
                    break;
            }
        }
        finally
        {
            state.End(restore);
        }
    }

    internal static void Tick()
    {
        if (CoffeeReturnLesson.Active && Exercises.Mice[0].IsPoisoned && Exercises.Mice[0].PoisonTimer >= .5f)
            Room.Retry();
    }

    internal static void Assist(Key key)
    {
        switch (Room.Lesson)
        {
            case TaskLesson.Candles when key is Key.T or Key.G:
                CandleLesson.Active?.Next(key == Key.T);
                break;
            case TaskLesson.CoffeeReturn:
                CoffeeReturnLesson.Assist(key);
                break;
            case TaskLesson.LastCall when key == Key.V:
                LastCallLesson.SwitchSide();
                break;
            case TaskLesson.LastCall when key == Key.T:
                LastCallLesson.Focus();
                break;
        }
    }

    // 原生完成通知会停留十秒。只回收本课结算新增的行，保留已在屏幕上的消息。
    [HarmonyPrefix, HarmonyPatch(typeof(GameScreen), nameof(GameScreen.ShowGoalCompletedMessage))]
    private static void Before(GameScreen __instance, GameGoal goal, out int __state) =>
        __state = _state?.Goal == goal ? __instance.GameMessageParent.childCount : -1;

    [HarmonyPostfix, HarmonyPatch(typeof(GameScreen), nameof(GameScreen.ShowGoalCompletedMessage))]
    private static void After(GameScreen __instance, int __state)
    {
        if (__state < 0 || _state == null)
            return;
        var parent = __instance.GameMessageParent;
        for (int i = __state; i < parent.childCount; i++)
        {
            var row = parent.GetChild(i);
            _state.Notices.Add(row.gameObject);
            // 专课只有这一张卡。保留完成标题和音效，第二行改为本课可用的操作。
            if (i == __state + 1 && row.TryGetComponent<GameMessageElement>(out var message))
                message.MessageText.text = PracticeHud.Copy["hub.controls"];
        }
    }

    private sealed class State
    {
        internal readonly GameManager Game = GameManager.instance;
        internal readonly TaskLesson Lesson;
        internal readonly List<GameObject> Notices = new();
        internal GameGoal? Goal { get; private set; }
        private readonly int[] _goals = RoomChecks.LayoutGoals();
        private readonly int _count, _rating, _seconds = Plugin.GoalLockSeconds;
        private readonly ScoreData[] _scores;
        private readonly bool _newTodo;
        private readonly HashSet<GameGoal> _completed;
        private readonly Dictionary<GameGoal, IGameGoalObject> _targets;
        private IGameGoalObject _original;
        private bool _done;

        internal State(TaskLesson lesson)
        {
            Lesson = lesson;
            _count = Game.GoalCountVar.Value;
            _rating = Game.RestaurantRatingVar.Value;
            _scores = Enumerable.Range(0, Game.ScoreDatas.Count).Select(i => Game.ScoreDatas[i]).ToArray();
            _newTodo = GameCanvas.instance.GetScreen<GameScreen>().HasNewTodo;
            _completed = AccessTools.FieldRefAccess<GameManager, HashSet<GameGoal>>(Game, "hasCompleted");
            _targets = AccessTools.FieldRefAccess<GameManager, Dictionary<GameGoal, IGameGoalObject>>(Game, "goalToObject");
        }

        internal void Show(IGameGoalObject target)
        {
            var goal = target.GameGoal;
            _original = _targets[goal];
            Goal = goal;
            _done = _completed.Remove(goal);
            _targets[goal] = target;
            RoomChecks.LayoutGoals(new[] { (int)goal });
        }

        internal void End(bool restore)
        {
            GoalLock.Reset();
            Plugin.GoalLockSeconds = _seconds;
            if (restore)
                Game.InTestModeVar.Value = true;
            RoomChecks.EndLessonGoals();
            if (!restore)
                return;
            Game.GoalCountVar.Value = _count;
            Game.RestaurantRatingVar.Value = _rating;
            if (Goal is not GameGoal goal)
                return;
            foreach (var notice in Notices)
                if (notice)
                    Object.Destroy(notice);
            _targets[goal] = _original;
            if (_done)
                _completed.Add(goal);
            else
                _completed.Remove(goal);
            Game.ScoreDatas.Clear();
            foreach (var score in _scores)
                Game.ScoreDatas.Add(score);
            RoomChecks.LayoutGoals(_goals);
            var screen = GameCanvas.instance ? GameCanvas.instance.GetScreen<GameScreen>() : null;
            if (screen)
                screen.HasNewTodo = _newTodo;
        }
    }
}

internal static partial class RoomChecks
{
    internal static void EndLessonGoals() => TestingGoalLock = false;
}
