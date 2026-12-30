using System;
using HarmonyLib;
using RatLab.API;

namespace RatLab.Advanced;

// 世界牌只在这一次原版结算中替代目标的完成判定和署名，不改机关或任务缓存。
internal static class TarotGoal
{
    private sealed class Credit : IGameGoalObject
    {
        public GameGoal GameGoal { get; }
        public PlayerController CompletedBy { get; set; }
        public bool IsCompleted => true;
        internal readonly int RoundId = Round.Id;

        internal Credit(GameGoal goal, RatController recipient)
        {
            GameGoal = goal;
            CompletedBy = recipient;
        }
    }

    private static readonly Action<GameManager> Settle = (Action<GameManager>)
        AccessTools.Method(typeof(GameManager), "CheckWinConditions").CreateDelegate(typeof(Action<GameManager>));
    private static Credit _credit;
    internal static bool Settling => _credit != null;

    internal static bool Complete(RatController recipient)
    {
        var game = GameManager.instance;
        if (Settling || GoalLock.Checking || !Plugin.Active || !game || !game.IsServer ||
            game.CurrentGameState.Value != GameState.InGame || game.CurrentGameResult.Value != GameResult.None ||
            game.RestaurantRatingVar.Value <= 0 || GoalLock.Until > 0 || !recipient || !recipient.IsServer ||
            recipient.RatStateVar.Value == RatController.RatState.Dead ||
            !RatStatus.CurrentBody(recipient, includeProjection: true))
            return false;
#if !RATLAB_PRACTICE
        if (!Session.Roles)
            return false;
#endif
        // 自然完成等候扣星时让原版先结算，不能抢走完成者或在末星再扣一次。
        var visible = game.GetCurrentGoals();
        if (visible.Count == 0)
            return false;
        var goal = visible[0];
        if (game.GoalIsCompleteNow(goal))
            return false;
        if (visible.Count > 1)
        {
            var other = visible[1];
            if (game.GoalIsCompleteNow(other))
                return false;
            if (UnityEngine.Random.Range(0, 2) == 1)
                goal = other;
        }

        _credit = new Credit(goal, recipient);
        try
        {
            Settle(game);
            return game.GoalCompleted(goal);
        }
        finally
        {
            _credit = null;
        }
    }

    // 原版先扣星并登记完成，再查一次机关取得完成者。只在后一次查询提供受牌鼠。
    internal static IGameGoalObject For(GameGoal goal) =>
        _credit != null && _credit.RoundId == Round.Id && _credit.GameGoal == goal ? _credit : null;
}
