using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace RatLab.Advanced;

internal static partial class NativeHud
{
    private static GameScreen _moleMapScreen;
    private static TextMeshProUGUI _hiddenMoleTodo;
    private static readonly List<Transform> HiddenPlanRows = new();

    internal static void DrawMoleMap(bool mole)
    {
        if (mole)
            MoleHighlights.HideTasks();
        var screen = mole && GameCanvas.instance ? GameCanvas.instance.GetScreen<GameScreen>() : null;
        if (!ReferenceEquals(screen, _moleMapScreen))
        {
            RestoreMoleMap();
            if (screen)
            {
                _moleMapScreen = screen;
                // 原版任务书由纵向布局排列。收起任务和星数，保留 GameObject/Map 和原版展开动画。
                foreach (Transform row in screen.TodoList)
                {
                    if (!row.gameObject.activeSelf || (row != screen.PlanParent &&
                        row.name is not ("Title" or "StarRating" or "Subtitle" or "Subtitle (1)" or "Spacer" or "Spacer (1)")))
                        continue;
                    HiddenPlanRows.Add(row);
                    HudArt.Visible(row, false);
                }
            }
        }
        if (!screen)
            return;
        // 原版每帧开关短清单物件。只停绘文字，练习教学归还这行后也能接手。
        if (screen.TodoText.enabled)
        {
            _hiddenMoleTodo = screen.TodoText;
            _hiddenMoleTodo.enabled = false;
        }
        // 交互行由原版每帧重写，换身或个人帧中断时也要收起上面的计数。
        var actor = GameManager.instance.GetControlledPlayerController();
        if (actor)
            GoalLock.Hint(actor, screen, Text, hideProgress: true);
    }

    private static void RestoreMoleMap()
    {
        if (_hiddenMoleTodo)
            _hiddenMoleTodo.enabled = true;
        _hiddenMoleTodo = null;
        foreach (var row in HiddenPlanRows)
            HudArt.Visible(row, true);
        HiddenPlanRows.Clear();
        if (_moleMapScreen)
            _moleMapScreen.UpdateTodo();
        _moleMapScreen = null;
    }
}
