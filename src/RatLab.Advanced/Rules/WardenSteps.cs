using System;

namespace RatLab.Advanced;

/// <summary>假人动画不派发原版事件。按行走片段的播放速度经过左右落脚点，每帧最多响一次。</summary>
internal struct WardenSteps
{
    // ChefAnimationController 的 Walking 状态以 1.5 倍速播放 root|walk_forward。
    private const float Duration = 4f / 3f, Left = .111675f, Right = .77198f;
    private const float Idle = .01f;
    private float _time;

    internal static float Playback(float speed) =>
        speed > Idle ? Math.Max(.25f, Math.Min(1.5f, speed / 3f)) : 1f;

    internal bool Tick(float speed, float deltaTime)
    {
        if (!(speed > Idle && deltaTime > 0))
            return false;
        float next = _time + deltaTime * 1.5f * Playback(speed);
        bool step = (_time < Left && next >= Left) || (_time < Right && next >= Right) || next >= Duration + Left;
        _time = next % Duration;
        return step;
    }
}
