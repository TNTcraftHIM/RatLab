using System;
using System.Collections.Generic;

namespace RatLab.Advanced;

internal static class ComputerQuestions
{
    internal enum Kind { Multiply, Add, Subtract, Missing }

    internal static IEnumerable<Kind> Draw(int count, Func<int, int> pick)
    {
        // 一组内不重复。原版难度不足四题时，也留一个随机位置给乘法。
        while (count > 0)
        {
            var group = new[] { Kind.Multiply, Kind.Add, Kind.Subtract, Kind.Missing };
            int size = Math.Min(count, group.Length);
            for (int i = group.Length - 1; i > 1; i--)
            {
                int j = 1 + pick(i);
                (group[i], group[j]) = (group[j], group[i]);
            }
            int slot = pick(size);
            (group[0], group[slot]) = (group[slot], group[0]);
            for (int i = 0; i < size; i++)
                yield return group[i];
            count -= size;
        }
    }

    internal static (int A, int B, int Answer, string Text) Make(Kind kind, int a, int b, Func<int, int> pick)
    {
        // 沿用原版抽出的两个数。乘法缩到一位数，题面只用电脑字体已有的 ASCII 字符。
        switch (kind)
        {
            case Kind.Multiply:
                a = 2 + pick(8);
                b = 2 + pick(8);
                return (a, b, a * b, $"{a}x{b} = ?");
            case Kind.Missing:
            case Kind.Subtract:
                if (a < b)
                    (a, b) = (b, a);
                // 缺项题把较大数放在等号右边，题面不比原版两位数加法长。
                return (a, b, a - b, kind == Kind.Missing ? $"?+{b} = {a}" : $"{a}-{b} = ?");
            default:
                return (a, b, a + b, $"{a}+{b} = ?");
        }
    }
}
