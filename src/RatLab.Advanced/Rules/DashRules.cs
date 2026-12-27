using System;

namespace RatLab.Advanced;

internal static class DashRules
{
    public const float Windup = .4f;
    public const float Travel = .32f;
    public const float Duration = Windup + Travel;
    public const float Distance = 2.4f;

    // 迟到的施法只走剩余物理步，不在一帧内补跑，也不延长禁抓。
    public static float Step(float age, float dt, float left) =>
        age >= Windup && age < Duration ? Math.Min(left, Distance * dt / Travel) : 0f;
}
