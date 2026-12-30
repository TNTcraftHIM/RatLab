using RatLab.Practice;

namespace RatLab.Advanced;

// 只随练习房编译。摆放和任务书共同读取这堂课的戒指盒位置。
internal static partial class Restaurant
{
    static partial void AdjustGoalSite(int layout, int station, ref int site)
    {
        if (Practice.Room.Current == Course.Ring && station == Station(GameGoal.StealRing))
            site = TrainingRules.RingSite(Course.Ring, layout);
    }

    static partial void AdjustPhonePaper(ref int site)
    {
        if (PhoneRelay.Active)
            site = PhoneRelay.PaperSite;
    }

    static partial void ExtraClue(GameGoal goal, ref string clue)
    {
        if (goal == GameGoal.PrankCall && PhoneRelay.Active && RevealedSite(goal) > 0)
            clue = PhoneRelay.Hint;
    }
}
