using System;

namespace RatLab.Advanced;

/// <summary>主技能默认按开局鼠数计时，赌徒用自己的冷却。召枪另计，只有拿到枪才消耗。</summary>
internal sealed class ChefCooldown
{
    internal const int SmallRats = 7, MidRats = 10, LargeRats = 13;

    private double _readyAt;
    public float Duration { get; }
    public double GunRecallUntil { get; private set; }

    public ChefCooldown(int rats)
    {
        var tuning = Tuning.Current;
        Duration = rats switch
        {
            <= SmallRats => tuning.ChefCd,
            < MidRats => Interpolate(tuning.ChefCd, tuning.ChefMidCd, rats - SmallRats, MidRats - SmallRats),
            < LargeRats => Interpolate(tuning.ChefMidCd, tuning.ChefLargeCd, rats - MidRats, LargeRats - MidRats),
            _ => tuning.ChefLargeCd
        };
    }

    // 只在相邻的两个预设之间取最近整秒，保留房主自定义的升降方向。
    private static int Interpolate(int from, int to, int step, int span) =>
        (from * (span - step) + to * step + span / 2) / span;

    // 按开局鼠数插值到整百分比，仅提高抱鼠时的行走和蹲走加速度。
    public static byte CarryPercent(int rats) => (byte)(rats switch
    {
        <= 3 => 0,
        // 3～8 只每多一只加 5 个百分点，保留原 6 只时 15%、8 只时 25%。
        <= 8 => (rats - 3) * 5,
        < 12 => Interpolate(25, 35, rats - 8, 4),
        _ => 35
    });

    public float Remaining(double now) => (float)Math.Max(0, _readyAt - now);
    public bool Ready(double now, bool emptyHands) => emptyHands && now >= _readyAt;
    public float DurationFor(ChefStyle style) => style == ChefStyle.Gambler ? Tuning.Current.GambleCooldown : Duration;

    public void Spend(double now, ChefStyle style = ChefStyle.None) => _readyAt = now + DurationFor(style);
    public void SpendGunRecall(double now) => GunRecallUntil = now + Tuning.Current.GunRecallCd;

    public void Extend(float seconds) => _readyAt += seconds;

    public bool Halve(double now) => Reduce(now, Remaining(now) * .5f);

    public bool Reduce(double now, float seconds)
    {
        if (now >= _readyAt || !(seconds > 0f))
            return false;
        _readyAt = Math.Max(now, _readyAt - seconds);
        return true;
    }
}
