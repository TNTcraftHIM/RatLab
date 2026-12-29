using System;
using System.Collections.Generic;

namespace RatLab.Advanced;

internal static class ComputerQuestions
{
    internal enum Kind { Multiply, Add, Subtract, Missing, Divide }

    internal static IEnumerable<Kind> Draw(int count, Func<int, int> pick)
    {
        // 每组最多五题。短组保留乘法，至少两题时也保留整除，其余题型无放回抽取。
        while (count > 0)
        {
            var group = new[] { Kind.Multiply, Kind.Divide, Kind.Add, Kind.Subtract, Kind.Missing };
            int size = Math.Min(count, group.Length);
            for (int i = 2; i < size && size < group.Length; i++)
            {
                int j = i + pick(group.Length - i);
                (group[i], group[j]) = (group[j], group[i]);
            }
            // 洗乱选中的题型，乘除没有固定位置。
            for (int i = size - 1; i > 0; i--)
            {
                int j = pick(i + 1);
                (group[i], group[j]) = (group[j], group[i]);
            }
            for (int i = 0; i < size; i++)
                yield return group[i];
            count -= size;
        }
    }

    internal static (int A, int B, int Answer, string Text) Make(Kind kind, int a, int b, Func<int, int> pick)
    {
        // 加减和缺项沿用原版操作数。乘除只用 2～9 的乘法表，键盘只需输入数字。
        switch (kind)
        {
            case Kind.Multiply:
                a = 2 + pick(8);
                b = 2 + pick(8);
                return (a, b, a * b, $"{a}x{b} = ?");
            case Kind.Divide:
                int quotient = 2 + pick(8);
                b = 2 + pick(8);
                a = quotient * b;
                return (a, b, quotient, $"{a}/{b} = ?");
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
