using System;

namespace RatLab.Advanced;

/// <summary>单厨主技能只在实际生效时计时，时长由开局鼠数决定。</summary>
internal sealed class ChefCooldown
{
    private double _readyAt;
    public float Duration { get; }

    public ChefCooldown(int rats) => Duration = rats >= 12 ? Tuning.Current.ChefLargeCd :
        rats >= 8 ? Tuning.Current.ChefMidCd : Tuning.Current.ChefCd;

    public float Remaining(double now) => (float)Math.Max(0, _readyAt - now);
    public bool Ready(double now, bool emptyHands) => emptyHands && now >= _readyAt;
    public void Spend(double now) => _readyAt = now + Duration;
}
