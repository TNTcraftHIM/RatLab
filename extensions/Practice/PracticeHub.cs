using RatLab.Advanced;
using RatLab.API;
using UnityEngine.InputSystem;

namespace RatLab.Practice;

internal static class PracticeHub
{
    internal const int TarotColumns = 4;
    internal static bool Open { get; private set; }
    internal static bool MapFailed { get; private set; }
    internal static bool PickingTarot { get; private set; }
    internal static int Index { get; private set; }
#if RATLAB_TEST_ROOM
    // 测试房的普通列表由 TestHub 管理，只有选牌页借用这里的光标。
    internal static int Count => (int)TarotRules.Last + 1;
#else
    internal const int PageSize = 6;
    internal static int Group { get; private set; }
    // Index 只指向眼前的列表。展开一行时记住它，返回时连同原页一起恢复。
    internal static int Parent { get; private set; } = -1;
    private static bool _welcomed;
    internal static bool Home => Group == PracticeCatalog.GroupCount;
    internal static int Count => PickingTarot ? (int)TarotRules.Last + 1 : Home ? PracticeCatalog.Featured.Length :
        Parent < 0 ? PracticeCatalog.Count(Group) : PracticeCatalog.OptionCount(Group, Parent);
    internal static int Page => Home || PickingTarot ? 0 : Index / PageSize;
    internal static int Pages => Home || PickingTarot ? 1 : (Count + PageSize - 1) / PageSize;
#endif

    internal static void PickTarot()
    {
        if (Room.Current != Course.Tarot || !Room.Ready)
            return;
        if (!Open)
            Show();
        if (!Open)
            return;
#if !RATLAB_TEST_ROOM
        PracticeCatalog.Locate(PracticeCatalog.Current, out int group, out _, out _);
        ChooseGroup(group);
#endif
        PickingTarot = true;
        Index = (int)Exercises.SelectedTarot;
    }

    internal static void Show(bool mapFailed = false)
    {
        if (Open || !Room.Ready || !PracticeFocus.Begin())
            return;
        Open = true;
        MapFailed = mapFailed;
#if RATLAB_TEST_ROOM
        TestHub.Opened();
#else
        if (!_welcomed && Room.Hub && !mapFailed)
        {
            _welcomed = true;
            ChooseGroup(PracticeCatalog.GroupCount);
            return;
        }
        // 辅助动作也能换变体。每次展开时都以实际正在玩的课为准。
        PracticeCatalog.Locate(PracticeCatalog.Current, out int group, out int row, out int option);
        Group = group;
        Parent = PracticeCatalog.OptionCount(group, row) > 1 ? row : -1;
        Index = Parent < 0 ? row : option;
#endif
    }

    internal static void Close()
    {
        if (!Open)
            return;
        Open = false;
        PickingTarot = false;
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

#if !RATLAB_TEST_ROOM
    internal static void ChooseGroup(int group)
    {
        if (!Open || (uint)group > PracticeCatalog.GroupCount)
            return;
        Group = group;
        PickingTarot = false;
        Parent = -1;
        Index = 0;
        MapFailed = false;
    }

    internal static void Turn(int delta)
    {
        if (Open && Pages > 1)
            Index = Wrap(Page + delta, Pages) * PageSize;
    }
#endif

    internal static void Back()
    {
        if (PickingTarot)
        {
            PickingTarot = false;
#if !RATLAB_TEST_ROOM
            PracticeCatalog.Locate(PracticeCatalog.Current, out _, out int row, out _);
            Index = row;
#endif
            return;
        }
#if !RATLAB_TEST_ROOM
        if (Parent >= 0)
        {
            Index = Parent;
            Parent = -1;
            return;
        }
#endif
        Close();
    }

    private static int Wrap(int value, int count) => (value % count + count) % count;

    internal static void Move(int delta)
    {
        if (Open)
            Index = Wrap(Index + delta, Count);
    }

    internal static void Enter(int index)
    {
        if (!Open || !Room.Ready || (uint)index >= Count)
            return;
        if (PickingTarot)
        {
            Close();
            Exercises.SelectTarot((TarotCard)index);
            return;
        }
#if !RATLAB_TEST_ROOM
        if (!Home && Parent < 0 && PracticeCatalog.OptionCount(Group, index) > 1)
        {
            Parent = index;
            Index = 0;
            MapFailed = false;
            return;
        }
        var entry = Home ? PracticeCatalog.Featured[index] :
            Parent < 0 ? PracticeCatalog.At(Group, index) : PracticeCatalog.At(Group, Parent, index);
        // 传送和持物会检查原版角色控制权，先恢复游戏画面。
        Close();
        if (Round.Active && !entry.Enter())
            Room.Trace($"Could not enter practice lesson {entry.Id}");
#endif
    }

    internal static void Tool(int index)
    {
        if (!Open || !Room.Ready || (uint)index >= PracticeTools.Count)
            return;
        if (PracticeTools.IsTarotPicker(index))
        {
            PickTarot();
            return;
        }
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
#if RATLAB_TEST_ROOM
        if (!PickingTarot)
        {
            TestHub.KeyDown(key);
            return;
        }
#endif
        switch (key)
        {
            case Key.Escape:
                Back();
                break;
            case Key.UpArrow:
                Move(PickingTarot ? -TarotColumns : -1);
                break;
            case Key.DownArrow:
                Move(PickingTarot ? TarotColumns : 1);
                break;
            case Key.LeftArrow when PickingTarot:
                Move(-1);
                break;
            case Key.RightArrow when PickingTarot:
                Move(1);
                break;
#if !RATLAB_TEST_ROOM
            case Key.LeftArrow:
                ChooseGroup(Wrap(Group - 1, PracticeCatalog.GroupCount + 1));
                break;
            case Key.RightArrow:
                ChooseGroup(Wrap(Group + 1, PracticeCatalog.GroupCount + 1));
                break;
            case Key.PageUp:
                Turn(-1);
                break;
            case Key.PageDown:
                Turn(1);
                break;
#endif
            case Key.Enter:
            case Key.NumpadEnter:
                Enter(Index);
                break;
        }
    }
}
