namespace RatLab.Practice;

internal sealed class BottleTiming
{
    internal enum Cue { Show, Hit, Miss, Skip }
    internal const float Trigger = .4f;
    private const int Chance = 40;
    private const int Open = 800, Close = 1200, Scale = 1400;
    internal const float GreenStart = (float)Open / Scale, GreenEnd = (float)Close / Scale;
    private int _start = -1;
    internal int Elapsed { get; private set; }
    internal float Progress => (float)Elapsed / Scale;
    internal bool Done { get; private set; }

    // 只在当前鼠确实推着瓶子且进度已到触发点时取样。按键以刚刚按下为准。
    internal Cue Step(int pushed, int total, bool tour, System.Random draw, bool bound, bool changed, bool down)
    {
        if (Done)
            return Cue.Skip;
        if (_start < 0)
        {
            if (pushed + Close >= total || !tour && draw.Next(100) >= Chance)
                return Finish(Cue.Skip);
            _start = pushed;
            changed = true;
        }
        Elapsed = pushed - _start;
        // 接手或改键时先显示新键。剩余时间不足以看清就收起，不让新操作者背上旧失误。
        if (!bound || changed && Close - Elapsed < 300)
            return Finish(Cue.Skip);
        if (Elapsed >= Close)
            return Finish(Cue.Miss);
        if (changed || !down)
            return Cue.Show;
        return Finish(Elapsed >= Open ? Cue.Hit : Cue.Miss);
    }

    private Cue Finish(Cue result)
    {
        Done = true;
        return result;
    }
}
