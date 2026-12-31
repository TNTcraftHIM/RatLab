using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace RatLab.QoL;

/// <summary>人多时让整列结算表都留在画面里，长名字留在自己那一格。只改本机画面。</summary>
[HarmonyPatch(typeof(ScoreScreen), nameof(ScoreScreen.EnterScreen))]
internal static class ResultsFit
{
    // 原版表内宽 460，名字占 97，五个数字格各 73。数字格收到 56，还放得下 40 宽的图标，名字就有 180。
    // 原版按这两个比例分宽度，数字格的比例是 300。
    private const float NameShare = 300f * 180 / 56;
    // 两行 17 号正好占满 50 高的一行，常见的长名字都写得全。再小就只剩 32 个 W 这样的名字，到 10 号还放不下才省略。
    private const float SmallestName = 10;
    // 名字和左边框、右边的数字各隔这么远。
    private const float NameInset = 3;
    // 两张老鼠表之间的空，和原版上下两张表之间一样。
    private const float Gap = 10;
    private static ScoreBoard _second;

    // 原版的旧行要到这一帧结束才销毁，会混进这一次的排版，所以先清掉，上一局的缩放和第二张表也在这里还原。
    [HarmonyPrefix]
    private static void Restore(ScoreScreen __instance)
    {
        if (_second)
            Object.DestroyImmediate(_second.gameObject);
        __instance.RatsScoreBoard.RowsParent.DestroyChildrenImmediate();
        __instance.ChefScoreBoard.RowsParent.DestroyChildrenImmediate();
        __instance.RatsScoreBoard.transform.parent.localScale = Vector3.one;
    }

    // 内鬼那张表由 Advanced 在同一时机插进来，等它放好再量。
    [HarmonyPostfix, HarmonyPriority(Priority.Last)]
    private static void Fit(ScoreScreen __instance)
    {
        var rats = __instance.RatsScoreBoard;
        var column = (RectTransform)rats.transform.parent;
        float canvas = ((RectTransform)__instance.transform).rect.height;
        if (ResultsRules.Split(Reach(__instance, column), canvas))
            Split(rats);
        foreach (var row in column.GetComponentsInChildren<HorizontalLayoutGroup>())
            if (row.GetComponentInParent<ScoreBoard>())
                row.transform.GetChild(0).GetComponent<LayoutElement>().preferredWidth = NameShare;
        column.localScale = Vector3.one * ResultsRules.Scale(Reach(__instance, column), canvas);
        foreach (var row in column.GetComponentsInChildren<ScoreRow>())
            Name(row.GetComponentInChildren<TextMeshProUGUI>());
    }

    // 整列略微倾斜，四角都要量。原版把它摆在屏幕中线上，缩小时也朝中线收。
    private static float Reach(ScoreScreen screen, RectTransform column)
    {
        LayoutRebuilder.ForceRebuildLayoutImmediate(column);
        var corners = new Vector3[4];
        float reach = 0;
        foreach (var part in _second ? new[] { column, (RectTransform)_second.transform } : new[] { column })
        {
            part.GetWorldCorners(corners);
            foreach (var corner in corners)
                reach = Mathf.Max(reach, Mathf.Abs(screen.transform.InverseTransformPoint(corner).y));
        }
        return reach;
    }

    // 照抄一张老鼠表放到右边，后一半的行挪过去。它不占竖排的位置，高度自己量。
    private static void Split(ScoreBoard rats)
    {
        var rows = rats.RowsParent;
        int first = (rows.childCount + 1) / 2;
        _second = Object.Instantiate(rats, rats.transform);
        _second.RowsParent.DestroyChildrenImmediate();
        while (rows.childCount > first)
            rows.GetChild(first).SetParent(_second.RowsParent, false);
        var place = (RectTransform)_second.transform;
        place.anchorMin = place.anchorMax = place.pivot = Vector2.up;
        place.anchoredPosition = new Vector2(((RectTransform)rats.transform).rect.width + Gap, 0);
        _second.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
        _second.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
    }

    private static void Name(TextMeshProUGUI cell)
    {
        cell.fontSizeMin = SmallestName;
        cell.overflowMode = TextOverflowModes.Ellipsis;
        cell.margin = new Vector4(NameInset, 0, NameInset, 0);
        if (cell.GetPreferredValues(cell.text).x > cell.rectTransform.rect.width)
            cell.text = ResultsRules.Fold(cell.text);
    }
}
