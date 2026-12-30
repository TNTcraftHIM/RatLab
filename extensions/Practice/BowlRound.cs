using RatLab.Advanced;

namespace RatLab.Practice;

internal enum BowlPhase { None, Preparing, Choosing, Lifting, Chasing }
internal enum BowlResult { None, Caught, Wrong, Timeout, Escaped, Cancelled }

// 单连接同时扮演厨师和被抽中的鼠。开局、入碗、抓鼠、计时与清场都由 Gamble 统一裁决。
internal static class BowlRound
{
    private static GambleView.Viewer _chef, _mouse;
    internal static bool Enabled => Room.GamblerLesson;
    internal static bool Active => _chef is { Playing: true } || _mouse is { Playing: true };
    internal static GambleResult? Step => _chef?.Notice.Result;
    internal static ChefController Chef => Exercises.Chef;
    internal static RatController Rat => _mouse?.Body as RatController;
    internal static int Answer => _mouse?.Answer ?? 0;
    internal static double Until => Active ? _chef?.Notice.Until ?? _mouse.Notice.Until : 0;
    internal static double ResultUntil => Active ? 0 : _chef?.Notice.Until ?? 0;
    internal static BowlPhase Phase => _chef?.Notice.Result switch
    {
        GambleResult.Preparing => BowlPhase.Preparing,
        GambleResult.Pending => BowlPhase.Choosing,
        GambleResult.Lifting => BowlPhase.Lifting,
        GambleResult.Chasing => BowlPhase.Chasing,
        _ => BowlPhase.None
    };
    internal static BowlResult Result => _chef?.Notice.Result switch
    {
        GambleResult.Hit => BowlResult.Caught,
        GambleResult.Miss => BowlResult.Wrong,
        GambleResult.Timeout => BowlResult.Timeout,
        GambleResult.Escaped => BowlResult.Escaped,
        GambleResult.Cancelled => BowlResult.Cancelled,
        _ => BowlResult.None
    };

    internal static void Receive(PlayerController actor, GambleNotice notice)
    {
        ref var seat = ref (notice.Side == GambleSide.Chef ? ref _chef : ref _mouse);
        if (notice.Result == GambleResult.Preparing)
        {
            if (seat != null && seat.Notice.Turn >= notice.Turn)
                return;
            seat?.Leave();
            seat = new GambleView.Viewer(actor, notice);
            if (actor == Chef)
                Exercises.BowlChefView();
            return;
        }
        if (seat == null || seat.Body != actor)
            return;
        if (notice.Side == GambleSide.Chef && notice.Result is not
            (GambleResult.Pending or GambleResult.Lifting or GambleResult.Chasing))
            Exercises.BowlChefView();
        seat.Apply(notice);
    }

    internal static void Tick()
    {
        _chef?.Tick();
        _mouse?.Tick();
        // 单机两边共用输入。切回鼠之前，不能把厨师正在按的方向当作鼠的新动作。
        if (Step == GambleResult.Pending && Rat && !Rat.IsControlled)
            GambleView.AwaitMove(Rat);
    }

    internal static void Reset()
    {
        if (Active)
        {
            Gamble.Reset();
            if (Room.Ready)
                Exercises.BowlChefView();
            _chef?.Leave();
            _mouse?.Leave();
        }
        _chef = _mouse = null;
        BowlHud.Reset();
    }
}
