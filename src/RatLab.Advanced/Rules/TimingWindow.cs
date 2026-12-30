namespace RatLab.Advanced;

internal sealed class TimingWindow
{
    internal enum Cue : byte { Show, Hit, Miss, Skip }
    internal const float Trigger = .4f;
    private const int Chance = 40;
    private const int Scale = 1400;
    internal const int CageOpen = 850, CageClose = 1150;
    private readonly int _open, _close;
    internal float GreenStart => (float)_open / Scale;
    internal float GreenEnd => (float)_close / Scale;
    private int _start = -1;
    internal int Elapsed { get; private set; }
    internal float Progress => (float)Elapsed / Scale;
    internal bool Done { get; private set; }

    internal TimingWindow(bool healing = false) =>
        (_open, _close) = healing ? (800, 1200) : (CageOpen, CageClose);

    // 采用原版实际开锁时长。快速救援可能缩短读条，来不及完整走过绿区就不出题。
    internal static bool CageFits(float duration) =>
        duration > 0 && duration < float.PositiveInfinity &&
        System.Math.Round(duration * Trigger * 1000f) + CageClose < System.Math.Round(duration * 1000f);

    // 时间只来自当前操作的有效进度。只在第一次到达提示点时抽签。
    internal Cue Step(int elapsed, int total, bool guaranteed, System.Random draw, bool bound, bool changed, bool down,
        int? start = null)
    {
        if (Done)
            return Cue.Skip;
        if (_start < 0)
        {
            if ((start ?? elapsed) + _close >= total || !guaranteed && draw.Next(100) >= Chance)
                return Finish(Cue.Skip);
            _start = start ?? elapsed;
            changed = true;
        }
        Elapsed = elapsed - _start;
        // 接手或改键时先显示新键。剩余时间不足以看清就收起，不让新操作者背上旧失误。
        if (!bound || changed && _close - Elapsed < 300)
            return Finish(Cue.Skip);
        if (Elapsed >= _close)
            return Finish(Cue.Miss);
        if (changed || !down)
            return Cue.Show;
        return Finish(Elapsed >= _open ? Cue.Hit : Cue.Miss);
    }

    private Cue Finish(Cue result)
    {
        Done = true;
        return result;
    }
}
