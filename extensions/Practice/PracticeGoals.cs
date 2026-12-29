namespace RatLab.Practice;

// 保存整副任务卡，包括备用项。各课自行处理完成标记、计分和离课时的恢复。
internal static class PracticeGoals
{
    internal static int[] Snapshot()
    {
        var chosen = GameManager.instance.ChosenGoals;
        var goals = new int[chosen.Count];
        for (int i = 0; i < goals.Length; i++)
            goals[i] = chosen[i];
        return goals;
    }

    internal static void Replace(params int[] goals)
    {
        var chosen = GameManager.instance.ChosenGoals;
        chosen.Clear();
        foreach (int goal in goals)
            chosen.Add(goal);
    }
}
