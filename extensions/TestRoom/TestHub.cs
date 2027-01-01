using RatLab.API;
using UnityEngine.InputSystem;

namespace RatLab.Practice;

// 暂停、焦点和 H / R 仍由单人房管理。这里只处理当前页的选择。
internal static class TestHub
{
    internal static readonly TextTable Copy = new(typeof(TestHub), "testmenu");
    internal static readonly int[] Pinned = { 21, 23, 18 };
    internal const int Columns = 3;
    internal static int Group { get; private set; }
    internal static int Index { get; private set; }
    internal static (int Group, int Index) Playing { get; private set; }

    internal static void Opened()
    {
        // 局内换边或改选后以实际场景为准。打开菜单会暂停，期间不再逐帧遍历目录。
        Playing = TestCatalog.Current;
        if (Playing.Group >= 0)
            (Group, Index) = Playing;
    }

    internal static void ChooseGroup(int group)
    {
        if (!PracticeHub.Open || (uint)group >= TestCatalog.GroupCount)
            return;
        if (PracticeHub.PickingTarot)
            PracticeHub.Back();
        Group = group;
        Index = Playing.Group == group ? Playing.Index : 0;
    }

    internal static void Enter(int index)
    {
        if (!PracticeHub.Open || !Room.Ready || (uint)index >= TestCatalog.Count(Group))
            return;
        Index = index;
        // 恢复角色控制权后再切换。需要还原实物的目标由 Room.ChangeMap 排队。
        PracticeHub.Close();
        if (Round.Active && !TestCatalog.Enter(Group, index) && Room.Ready)
            PracticeHub.Show(mapFailed: true);
    }

    internal static void OpenMap(int room)
    {
        var (group, index) = TestCatalog.Map(room);
        ChooseGroup(group);
        Enter(index);
    }

    internal static void KeyDown(Key key)
    {
        int count = TestCatalog.Count(Group);
        switch (key)
        {
            case Key.Escape:
                PracticeHub.Close();
                break;
            case Key.PageUp:
            case Key.PageDown:
                int groups = TestCatalog.GroupCount;
                ChooseGroup((Group + groups + (key == Key.PageUp ? -1 : 1)) % groups);
                break;
            case Key.LeftArrow:
            case Key.RightArrow:
                Index = (Index + count + (key == Key.LeftArrow ? -1 : 1)) % count;
                break;
            case Key.UpArrow:
            case Key.DownArrow:
                int column = Index % Columns;
                int next = Index + (key == Key.UpArrow ? -Columns : Columns);
                Index = next < 0 ? column + (count - 1 - column) / Columns * Columns :
                    next >= count ? column : next;
                break;
            case Key.Enter:
            case Key.NumpadEnter:
                Enter(Index);
                break;
            case Key.Digit1:
            case Key.Digit2:
            case Key.Digit3:
                OpenMap(Pinned[(int)key - (int)Key.Digit1]);
                break;
        }
    }
}
