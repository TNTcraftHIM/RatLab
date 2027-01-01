namespace RatLab.Advanced;

// 只从鼠实际打开第二个龙头起累计。关掉任意一侧暂停，保留尚不足一秒的部分。
internal sealed class FaucetHold
{
    internal const int Seconds = 8;
    private double? _since;
    private double _elapsed;
    // 只给显示和结算消除浮点尾差，不在每帧截断已累计的零头。
    internal double Elapsed => System.Math.Round(_elapsed, 9);
    internal bool Done => Elapsed >= Seconds;

    internal void Observe(double now, bool bothOpen, bool openedByRat = false)
    {
        if (Done)
            return;
        if (!bothOpen)
            _since = null;
        else if (_since is double previous)
        {
            if (now > previous)
            {
                _elapsed = System.Math.Min(Seconds, _elapsed + (now - previous));
                _since = now;
            }
        }
        else if (openedByRat)
            _since = now;
    }

    internal void Pause(double now, double unlock, bool bothOpen)
    {
        Observe(now, bothOpen);
        // 直接记下解锁时刻。重复收到同一把锁或跨帧恢复也不会吞掉已积攒的时间。
        if (_since is double previous && unlock > previous)
            _since = unlock;
    }
}
