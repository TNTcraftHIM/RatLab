using RatLab.API;
using UnityEngine.InputSystem;

namespace RatLab.Practice;

internal static class PracticeHub
{
    internal const int PageSize = 6;
    internal static bool Open { get; private set; }
    internal static bool MapFailed { get; private set; }
    internal static int Group { get; private set; }
    internal static int Index { get; private set; }
    internal static int Page => Index / PageSize;
    internal static int Pages => (PracticeCatalog.Count(Group) + PageSize - 1) / PageSize;

    internal static void Show(bool mapFailed = false)
    {
        if (Open || !Room.Ready || !PracticeFocus.Begin())
            return;
        Open = true;
        MapFailed = mapFailed;
        // 辅助动作也能换变体。每次展开时都以实际正在玩的课为准。
        var current = PracticeCatalog.Current;
        Group = Index = 0;
        for (int group = 0; group < PracticeCatalog.GroupCount; group++)
            for (int i = 0; i < PracticeCatalog.Count(group); i++)
                if (PracticeCatalog.At(group, i) == current)
                {
                    Group = group;
                    Index = i;
                    return;
                }
    }

    internal static void Close()
    {
        if (!Open)
            return;
        Open = false;
        MapFailed = false;
        try
        {
            PracticeMenu.Hide();
        }
        finally
        {
            PracticeFocus.End();
        }
    }

    internal static void ChooseGroup(int group)
    {
        if (!Open || (uint)group >= PracticeCatalog.GroupCount)
            return;
        Group = group;
        Index = 0;
        MapFailed = false;
    }

    private static int Wrap(int value, int count) => (value % count + count) % count;

    internal static void Move(int delta)
    {
        if (Open)
            Index = Wrap(Index + delta, PracticeCatalog.Count(Group));
    }

    internal static void Turn(int delta)
    {
        if (Open && Pages > 1)
            Index = Wrap(Page + delta, Pages) * PageSize;
    }

    internal static void Enter(int index)
    {
        if (!Open || !Room.Ready || (uint)index >= PracticeCatalog.Count(Group))
            return;
        var entry = PracticeCatalog.At(Group, index);
        // 传送和持物会检查原版角色控制权，先恢复游戏画面。
        Close();
        if (Round.Active && !entry.Enter())
            Room.Trace($"Could not enter practice lesson {entry.Id}");
    }

    internal static void Tool(int index)
    {
        if (!Open || !Room.Ready || (uint)index >= PracticeTools.Count)
            return;
        // 归还原版控制权时可能结束长按，位置相同的按钮此时未必还是原来的动作。
        string label = PracticeTools.Label(index);
        Close();
        if (Round.Active && PracticeTools.Label(index) == label)
            PracticeTools.Run(index);
    }

    internal static void KeyDown(Key key)
    {
        if (!Room.Ready)
            return;
        if (key == Key.H)
        {
            if (Open)
                Close();
            else
                Show();
            return;
        }
        if (key == Key.R)
        {
            Close();
            Room.Retry();
            return;
        }
        if (!Open)
            return;
        switch (key)
        {
            case Key.Escape:
                Close();
                break;
            case Key.UpArrow:
                Move(-1);
                break;
            case Key.DownArrow:
                Move(1);
                break;
            case Key.LeftArrow:
                ChooseGroup(Wrap(Group - 1, PracticeCatalog.GroupCount));
                break;
            case Key.RightArrow:
                ChooseGroup(Wrap(Group + 1, PracticeCatalog.GroupCount));
                break;
            case Key.PageUp:
                Turn(-1);
                break;
            case Key.PageDown:
                Turn(1);
                break;
            case Key.Enter:
            case Key.NumpadEnter:
                Enter(Index);
                break;
        }
    }
}
