namespace RatLab.API;

/// <summary>边用边耗、停了慢慢回的储备，用来代替冷却和持续时间。开局是满的。</summary>
public sealed class RoleReserve
{
    /// <param name="seconds">装满能用几秒。</param>
    /// <param name="minStart">至少剩几秒才能发动。</param>
    /// <param name="minSpend">每次发动至少扣几秒，提前收招也照扣。</param>
    /// <param name="rest">收招后等几秒才开始回。</param>
    /// <param name="refill">每补回 1 秒要等几秒。</param>
    public RoleReserve(RoleNumber seconds, float minStart, float minSpend, RoleNumber rest, RoleNumber refill)
    {
        Seconds = seconds;
        MinStart = minStart;
        MinSpend = minSpend;
        Rest = rest;
        Refill = refill;
    }

    internal RoleNumber Seconds { get; }
    internal float MinStart { get; }
    internal float MinSpend { get; }
    internal RoleNumber Rest { get; }
    internal RoleNumber Refill { get; }
}
