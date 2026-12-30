using System;

namespace RatLab.Advanced;

internal sealed class OrdersRound
{
    internal const int Groups = 3, MaxCount = 2 * Groups + 2, Limit = 3;
    private const float PreviewSeconds = 2f, FinalPreviewSeconds = 2.35f;
    private const float MemoryRetry = .8f, FollowRetry = .95f;
    private enum Phase { Preview, Answer, Wrong, Late, Won, Timeout }

    private readonly Random _random;
    private int _lastGroupEnd = -1;
    private Phase _phase;
    private float _started;
    private bool _released;

    internal bool Memory { get; }
    internal int Group { get; private set; }
    internal int[] Sequence { get; private set; }
    internal int Count => Sequence.Length;
    internal int Index { get; private set; }
    internal int Errors { get; private set; }
    internal bool Showing => _phase == Phase.Preview;
    internal bool Retrying => !Failed && _phase is Phase.Wrong or Phase.Late;
    internal bool Late => _phase == Phase.Late;
    internal bool Won => _phase == Phase.Won;
    internal bool Failed => Errors >= Limit;
    internal bool TimedOut => _phase == Phase.Timeout;
    internal bool Ended => Won || Failed || TimedOut;
    internal float Window => _phase switch
    {
        Phase.Preview => Group == Groups ? FinalPreviewSeconds : PreviewSeconds,
        Phase.Answer when !Memory => Group switch { 1 => 1.25f, 2 => .9f, _ => .65f },
        Phase.Wrong or Phase.Late when !Failed => Memory ? MemoryRetry : FollowRetry,
        _ => 0f
    };
    internal float Deadline => Window > 0f ? _started + Window : 0f;

    // 房主只计必经的展示和重试。记单最快在第一组犯错，每次都要重看这一组。
    internal static float EarliestAnswer(bool memory, int retries, bool won)
    {
        if (!memory)
            return retries * FollowRetry;
        float preview = won ? (Groups - 1) * PreviewSeconds + FinalPreviewSeconds : PreviewSeconds;
        return preview + retries * (MemoryRetry + PreviewSeconds);
    }

    internal OrdersRound(bool memory, int seed, float now)
    {
        Memory = memory;
        _random = new Random(seed);
        NextGroup(now);
    }

    private void NextGroup(float now)
    {
        if (Group > 0)
            _lastGroupEnd = Sequence[Count - 1];
        Group++;
        Sequence = new int[2 * Group + (Memory ? 1 : 2)];
        Index = 0;
        DrawRemaining();
        Prompt(now);
    }

    private void DrawRemaining()
    {
        // 每组前三个方向互异，跨组也不连出同一方向。
        int previous = Index == 0 ? _lastGroupEnd : Sequence[Index - 1];
        for (int i = Index; i < Count; i++)
        {
            int direction;
            do
            {
                direction = _random.Next(4);
            }
            while (direction == previous || i == 2 && direction == Sequence[0]);
            Sequence[i] = previous = direction;
        }
    }

    private void Prompt(float now)
    {
        if (Memory)
            Index = 0;
        else if (_phase == Phase.Wrong)
        {
            // 等错位提示结束才回退。重抽防止靠逐键排除猜完，超时则保留原题。
            Index = Math.Max(0, Index - 1);
            DrawRemaining();
        }
        _phase = Memory ? Phase.Preview : Phase.Answer;
        _started = now;
    }

    // now 为宿主本轮已用秒数。每帧传入单次按下的方向（上、下、左、右为 0～3），无按下传 -1。
    internal void Tick(float now, int pressed, bool held)
    {
        if (Ended)
            return;

        // 松开全部方向键或摇杆回中后再计一次。长按、多键和斜推都不算松开。
        bool tap = _released && pressed is >= 0 and < 4;
        _released = !held && pressed == -1;

        // 先结算玩家按键时看见的题面。切换提示的这一帧不把旧按键带到下一题。
        if (Window > 0f && now >= Deadline)
        {
            if (Showing)
                _phase = Phase.Answer;
            else if (Retrying)
                Prompt(now);
            else
                Miss(now, Phase.Late);
            return;
        }
        if (_phase != Phase.Answer || !tap)
            return;

        if (pressed != Sequence[Index])
            Miss(now, Phase.Wrong);
        else if (++Index < Count)
            _started = now;
        else if (Group < Groups)
            NextGroup(now);
        else
            _phase = Phase.Won;
    }

    internal void Timeout()
    {
        if (!Ended)
            Miss(0f, Phase.Timeout);
    }

    private void Miss(float now, Phase phase)
    {
        Errors++;
        _phase = phase;
        _started = now;
    }
}
