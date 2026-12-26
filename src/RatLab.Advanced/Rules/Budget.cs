using System;
using System.Collections.Generic;

namespace RatLab.Advanced;

/// <summary>每局重建。冷却按玩家编号记录，复活换角色对象不会刷新次数。</summary>
internal sealed class Budget
{
    private readonly Dictionary<ulong, float> _personal = new();
    private readonly float _teamDelay;
    private readonly float _personalDelay;
    private float _readyAt;

    public int Left { get; private set; }

    private Budget(int uses, float teamDelay, float personalDelay)
    {
        Left = uses;
        _teamDelay = teamDelay;
        _personalDelay = personalDelay;
    }

    public static Budget Tricks(int cooks) => new(cooks > 1 ? 3 : 2, 20f, 45f);
    public static Budget Escapes(int cooks) => new(cooks > 1 ? 2 : 1, 40f, float.PositiveInfinity);
    public static Budget Scans() => new(2, 35f, 35f);

    // -1 表示次数用尽。一次性技能不向网络发送 Infinity。
    public float Wait(ulong player, float now)
    {
        _personal.TryGetValue(player, out float ready);
        if (Left == 0 || float.IsPositiveInfinity(ready))
            return -1f;
        return Math.Max(0f, Math.Max(_readyAt, ready) - now);
    }

    public bool TryUse(ulong player, float now, Func<bool> activate)
    {
        if (Wait(player, now) != 0 || !activate())
            return false;

        Left--;
        _readyAt = now + _teamDelay;
        _personal[player] = now + _personalDelay;
        return true;
    }
}
