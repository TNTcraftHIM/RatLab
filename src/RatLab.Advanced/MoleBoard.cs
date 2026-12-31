using TMPro;
using UnityEngine;

namespace RatLab.Advanced;

/// <summary>结算画面上内鬼单独的一张表，在厨师表下面、老鼠表上面。列和老鼠表一样，整张照抄老鼠表，再把内鬼那一行挪过来。</summary>
internal static class MoleBoard
{
    private static ScoreBoard _board;
    private static Transform _gap;

    // below 是老鼠表里排在内鬼后面的行数。重进这一幕时，旧行要到这一帧结束才销毁，新行都接在它们后面，所以从末尾往前数。
    internal static void Show(ScoreScreen screen, int below)
    {
        var rats = screen.RatsScoreBoard;
        var row = rats.RowsParent.GetChild(rats.RowsParent.childCount - 1 - below);
        var column = rats.transform.parent;
        int place = rats.transform.GetSiblingIndex();
        _board = Object.Instantiate(rats, column);
        // 原版的 DestroyRows 拖到帧末才销毁，QoL 同一帧里量高度会多算这些行。
        _board.RowsParent.DestroyChildrenImmediate();
        row.SetParent(_board.RowsParent, false);
        _board.transform.SetSiblingIndex(place);
        // 老鼠表上面的空隙也抄一份，隔开两张表。
        _gap = Object.Instantiate(column.GetChild(place - 1), column);
        _gap.SetSiblingIndex(place + 1);
        // 原版表头的第一格关着不显示。身份写在这里，名字那格就不用挤。
        var title = _board.GetComponentInChildren<TextMeshProUGUI>();
        title.enabled = true;
        title.text = Words.JobName(Job.Mole);
        title.color = Color.black;
    }

    internal static void Clear()
    {
        HudArt.DestroyOwned(_board);
        HudArt.DestroyOwned(_gap);
        _board = null;
        _gap = null;
    }
}
