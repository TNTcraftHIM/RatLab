using System.Collections.Generic;
using RatLab.API;

namespace RatLab.Advanced;

internal static class TaskKick
{
    // 按本局任务记成功次数，三个酒头共用一项，两个水槽各算一项。
    private static readonly Dictionary<GameGoal, int> Kicks = new();

    internal static bool CanKick(GameGoal goal)
    {
        if (!Plugin.Active || !Plugin.TaskKickEnabled || GoalLock.Checking || TarotGoal.Settling ||
            GoalLock.Until > 0 || GameManager.instance.RestaurantRatingVar.Value <= 0 || !ServiceTask.Revealed(goal))
            return false;

        // 查询扩展任务的 IsCompleted 会锁存完成者。抽纸直接读房主本帧的实际计数。
        return goal switch
        {
            ServiceTask.Paper => !PaperTask.Done,
            GameGoal.OverflowSinkKitchen or GameGoal.OverflowSinkToilet or GameGoal.EmptyBeerTaps or
                GameGoal.RingBell or GameGoal.HackComputer => !GameManager.instance.GoalIsCompleteNow(goal),
            _ => false
        };
    }

    internal static int Count(GameGoal goal) => Kicks.TryGetValue(goal, out int count) ? count : 0;

    // 由机关确认实际写回了更小的进度后调用。
    internal static void Record(GameGoal goal)
    {
        Kicks[goal] = Count(goal) + 1;
#if !RATLAB_PRACTICE
        // 客机厨师按相同次数判断长按能否回退。关水、关酒仍用原版操作。
        if (goal is not (GameGoal.RingBell or GameGoal.HackComputer or ServiceTask.Paper))
            return;
        foreach (var chef in GameManager.instance.ChefControllers)
            if (chef && !chef.IsBotVar.Value && Round.ControlledPlayer(chef.OwnerClientId) == chef)
                Session.SendKickCounts(chef.OwnerClientId, (byte)Count(GameGoal.RingBell),
                    (byte)Count(GameGoal.HackComputer), (byte)Count(ServiceTask.Paper));
#endif
    }

#if !RATLAB_PRACTICE
    internal static void Receive(byte bell, byte computer, byte paper)
    {
        // 本局次数只增不减。即使每次都等到差一步完成，最后一脚也必须能退至少一格。
        static bool Valid(GameGoal goal, byte count, int limit) =>
            count >= Count(goal) && (count == 0 || TaskKickRules.Loss(limit - 1, count - 1) > 0);

        var difficulty = GameDifficultySettings.Current;
        if (!Valid(GameGoal.RingBell, bell, difficulty.BellRingAmount) ||
            !Valid(GameGoal.HackComputer, computer, difficulty.ComputerPuzzleCount) ||
            !Valid(ServiceTask.Paper, paper, PaperTaskRules.Pulls))
            return;
        Kicks[GameGoal.RingBell] = bell;
        Kicks[GameGoal.HackComputer] = computer;
        Kicks[ServiceTask.Paper] = paper;
    }
#endif

    internal static void Reset()
    {
        Kicks.Clear();
#if !RATLAB_PRACTICE
        KickAction.Reset();
#endif
    }
}
