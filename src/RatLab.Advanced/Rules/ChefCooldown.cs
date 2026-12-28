using System;

namespace RatLab.Advanced;

/// <summary>单厨主技能只在实际生效时计时，时长由开局鼠数决定。</summary>
internal sealed class ChefCooldown
{
    private double _readyAt;
    public float Duration { get; }

    public ChefCooldown(int rats) => Duration = rats >= 12 ? Tuning.Current.ChefLargeCd :
        rats >= 8 ? Tuning.Current.ChefMidCd : Tuning.Current.ChefCd;

    // 抱鼠时缩短送笼路程所花的时间。空手追逐不增加移速。
    public static byte CarryPercent(int rats) => rats >= 12 ? (byte)35 :
        rats >= 8 ? (byte)25 : rats >= 6 ? (byte)15 : (byte)0;

    public float Remaining(double now) => (float)Math.Max(0, _readyAt - now);
    public bool Ready(double now, bool emptyHands) => emptyHands && now >= _readyAt;
    public void Spend(double now) => _readyAt = now + Duration;

    public void Extend(float seconds) => _readyAt += seconds;

    public bool Reduce(double now, float seconds)
    {
        if (now >= _readyAt || !(seconds > 0f))
            return false;
        _readyAt = Math.Max(now, _readyAt - seconds);
        return true;
    }
}
