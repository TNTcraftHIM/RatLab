using System;

namespace RatLab.Advanced;

/// <summary>同一名厨师连续操作同一道题才算一次。任一条件消失即重新计时。</summary>
internal sealed class Rewind
{
    public const float Seconds = 2.5f;
    private float _startedAt;
    private int _puzzle;

    public ulong? Operator { get; private set; }
    public bool Spent { get; private set; }
    public float Progress { get; private set; }

    // 最后一题提交与原版标记完成相隔一帧，因此必须同时检查索引上界。
    public static bool CanRewind(int solved, int total, bool completed, bool inputEmpty) =>
        solved > 0 && solved < total && !completed && inputEmpty;

    public void Interrupt()
    {
        Operator = null;
        Progress = 0f;
    }

    public bool Tick(ulong chef, int puzzle, float now)
    {
        if (Spent)
            return false;
        if (Operator != chef || _puzzle != puzzle)
        {
            Operator = chef;
            _puzzle = puzzle;
            _startedAt = now;
        }

        Progress = Math.Max(0f, Math.Min(1f, (now - _startedAt) / Seconds));
        Spent = Progress >= 1f;
        return Spent;
    }
}
