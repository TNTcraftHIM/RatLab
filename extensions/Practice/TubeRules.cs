using System;
using System.Collections.Generic;

namespace RatLab.Practice;

// 只用真实管根的水平坐标。顺序由当前场景的槽位表决定，不依赖网络对象号。
internal static class TubeRules
{
    internal static bool Legal((int Room, float X, float Z) a, (int Room, float X, float Z) b)
    {
        float x = a.X - b.X, z = a.Z - b.Z;
        return a.Room != b.Room && x * x + z * z >= 49f;
    }

    internal static List<(int A, int B)> Options((int Room, float X, float Z)[] slots, int a, int b)
    {
        var pairs = new List<(int, int)>();
        for (int i = 0; i < slots.Length; i++)
        {
            if (i == a || i == b)
                continue;
            for (int j = i + 1; j < slots.Length; j++)
            {
                if (j == a || j == b || !Legal(slots[i], slots[j]))
                    continue;
                // 换掉两处实体洞，至少去一个新房间。没有上局时列出全部合法配对。
                if (a >= 0 && b >= 0 &&
                    (slots[i].Room == slots[a].Room || slots[i].Room == slots[b].Room) &&
                    (slots[j].Room == slots[a].Room || slots[j].Room == slots[b].Room))
                    continue;
                pairs.Add((i, j));
            }
        }
        return pairs;
    }

    internal static (int A, int B) Draw(List<(int A, int B)> pairs, Func<int, int> choose)
    {
        var pair = pairs[choose(pairs.Count)];
        return choose(2) == 0 ? pair : (pair.B, pair.A);
    }
}
