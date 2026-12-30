namespace RatLab.Advanced;

// 单次猜碗的底牌只留在房主，不能把本结构放进全员职业帧。
internal readonly struct GambleRules
{
    private readonly ulong _owner;
    private readonly byte _answer;
    internal uint Turn { get; }
    internal double Until { get; }

    internal GambleRules(ulong owner, uint turn, byte bowl, double until)
    {
        _owner = owner;
        Turn = turn;
        _answer = bowl;
        Until = until;
    }

    internal static bool InRange(float dx, float dz, byte range) =>
        range > 0 && dx * dx + dz * dz <= range * range;

    internal bool Valid => Turn != 0 && _answer is >= 1 and <= 3 && Until is > 0 and < double.PositiveInfinity;

    internal bool Expired(double now) => now >= Until;

    internal bool CanChoose(ulong sender, uint turn, byte bowl, double now) =>
        Valid && sender == _owner && turn == Turn && bowl is >= 1 and <= 3 && now >= 0 && now < Until;

    internal GambleResult Resolve(byte choice, double now)
    {
        if (!Valid || !(now is >= 0 and < double.PositiveInfinity))
            return GambleResult.Cancelled;
        if (Expired(now))
            return GambleResult.Timeout;
        if (choice is < 1 or > 3)
            return GambleResult.Cancelled;
        return choice == _answer ? GambleResult.Hit : GambleResult.Miss;
    }

    internal byte Secret(GambleSide side, GambleResult result) =>
        Valid && side is GambleSide.Chef or GambleSide.Rat &&
        (result is GambleResult.Hit or GambleResult.Miss or GambleResult.Timeout ||
            result == GambleResult.Pending && side == GambleSide.Rat) ? _answer : (byte)0;
}
