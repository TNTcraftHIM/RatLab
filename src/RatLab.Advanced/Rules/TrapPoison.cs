namespace RatLab.Advanced;

/// <summary>药夹倒计时。房主判定毒发，客机按收到的余量显示。进挑战房停表，回餐厅后继续。</summary>
internal struct PoisonClock
{
    // 45 秒和 20 到 90 的可调范围是房主定的初值，待试玩。
    internal const byte DefaultSeconds = 45;
    internal static readonly SkillRange Range = new(20, 90, 5);

    private double _until;
    private float _left;

    internal float Total { get; private set; }
    internal bool Paused { get; private set; }
    internal readonly bool Active => Total > 0;

    // 同一次中毒的连续补报只能校短。停表和恢复时以房主余量重新对时。
    internal void Receive(double now, float left, bool paused, float total)
    {
        double deadline = now + left;
        _until = Active && !Paused && !paused ? System.Math.Min(_until, deadline) : deadline;
        _left = left;
        Total = total;
        Paused = paused;
    }

    // 已经中毒时再被药夹夹中，不重新计时。
    internal bool Start(double now, float seconds)
    {
        if (Active)
            return false;
        Total = seconds;
        _until = now + seconds;
        return true;
    }

    // 返回这次调用有没有改变停表状态，调用方据此决定要不要通知各端。
    internal bool Hold(double now, bool away)
    {
        if (!Active || away == Paused)
            return false;
        if (away)
            _left = Left(now);
        else
            _until = now + _left;
        Paused = away;
        return true;
    }

    internal readonly float Left(double now) =>
        !Active ? 0 : Paused ? _left : (float)System.Math.Max(0, _until - now);

    internal readonly bool Expired(double now) => Active && !Paused && now >= _until;
}
