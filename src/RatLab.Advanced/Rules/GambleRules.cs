namespace RatLab.Advanced;

// 选碗和抓鼠分别以房主确认的原生交互为准。准备握手不消耗玩家的选择时间。
internal sealed class GambleRules
{
    // 三碗到齐并传送、房主确认位置并入碗、拥有端确认占用，各留出约一段 1.6 秒的同步等待。
    internal const double PrepareSeconds = 5, LiftSeconds = .15, ChaseSeconds = 1.4;
    private double _since;
    private bool _chefReady, _ratReady;
    internal uint Turn { get; }
    internal byte Answer { get; }
    internal int Choice { get; private set; }
    internal GambleResult Phase { get; private set; }
    internal double Until { get; private set; }

    internal GambleRules(uint turn, byte answer, double now)
    {
        Turn = turn;
        Answer = answer;
        Phase = GambleResult.Preparing;
        _since = now;
        Until = now + PrepareSeconds;
    }

    internal static bool InRange(float dx, float dz, byte range) =>
        range > 0 && dx * dx + dz * dz <= range * range;

    internal bool Valid => Turn != 0 && Answer is >= 1 and <= 3 && _since >= 0 &&
        Until > _since && Until < double.PositiveInfinity;

    internal bool Expired(double now) => now >= Until;

    private bool In(GambleResult phase, double now) =>
        Valid && Phase == phase && _since <= now && now < Until;

    internal bool Ready(GambleSide side, uint turn, double now)
    {
        if (turn != Turn || !In(GambleResult.Preparing, now))
            return false;
        if (side == GambleSide.Chef && !_chefReady)
            _chefReady = true;
        else if (side == GambleSide.Rat && !_ratReady)
            _ratReady = true;
        else
            return false;
        return true;
    }

    internal bool Open(double now, byte seconds)
    {
        if (!_chefReady || !_ratReady || seconds == 0 || !In(GambleResult.Preparing, now))
            return false;
        Phase = GambleResult.Pending;
        _since = now;
        Until = now + seconds;
        return true;
    }

    internal bool CanLift(double now) => In(GambleResult.Pending, now);
    internal bool CanCatch(double now) => In(GambleResult.Chasing, now);

    internal bool Lift(int slot, double at)
    {
        if (slot is < 1 or > 3 || !CanLift(at))
            return false;
        Choice = slot;
        Phase = GambleResult.Lifting;
        _since = at;
        Until = at + LiftSeconds;
        return true;
    }

    // 按实际放下碗的时刻起算追抓时间。揭对碗本身不构成抓获。
    internal GambleResult FinishLift(double now)
    {
        if (Phase == GambleResult.Lifting && Expired(now) && now < double.PositiveInfinity)
        {
            if (Choice != Answer)
                return Phase = GambleResult.Miss;
            Phase = GambleResult.Chasing;
            _since = now;
            Until = now + ChaseSeconds;
        }
        return Phase;
    }

    internal byte Secret(GambleSide side) =>
        Valid && Phase == GambleResult.Preparing && side == GambleSide.Rat ? Answer : (byte)0;
}
