using System;
using System.Globalization;

namespace RatLab.QoL;

/// <summary>结算画面放不下时怎么缩、什么时候分两列、长名字在哪折行。尺寸都是画布单位。</summary>
internal static class ResultsRules
{
    // 上下各留这么多空。留 16，32 人又有内鬼时分两列后正好还有 18 像素。
    internal const float Margin = 16;
    // 原版表里的字号。docs/standards.md 要求 1080p 下不小于 18 像素。
    internal const float TextSize = 23;
    private const float Readable = 18, ScreenHeight = 1080;

    /// <param name="reach">整列离屏幕中线最远的一头有多远。</param>
    /// <param name="canvas">画布高。</param>
    internal static float Scale(float reach, float canvas) => Math.Min(1, (canvas * .5f - Margin) / reach);

    /// <summary>放不下，缩小又会让字小到看不清，就把老鼠表分成两列。本来就放得下的不分。</summary>
    internal static bool Split(float reach, float canvas) =>
        Scale(reach, canvas) is < 1 and var scale && TextSize * scale * ScreenHeight / canvas < Readable;

    /// <summary>折成两行。中间三分之一里有空格就在那里断，没有就从正中断，不拆开表情和组合字。</summary>
    internal static string Fold(string name)
    {
        var letters = new StringInfo(name);
        int length = letters.LengthInTextElements, cut = length / 2 + length % 2;
        for (int step = 0; step <= length / 6; step++)
            foreach (int at in new[] { cut - step, cut + step })
                if (letters.SubstringByTextElements(at, 1) == " ")
                    return letters.SubstringByTextElements(0, at) + "\n" + letters.SubstringByTextElements(at + 1);
        return letters.SubstringByTextElements(0, cut) + "\n" + letters.SubstringByTextElements(cut);
    }
}
