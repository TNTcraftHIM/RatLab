using System;

namespace RatLab.Advanced;

internal static class RushRules
{
    public const float Charge = 0, Push = 1, Toss = 2, Stop = 3, Pull = 4;
    public const float Range = 2f, PushDistance = 1f, TossDistance = 2f;
    private const float Travel = .28f, PushTime = .18f, Flight = .60f, Height = 1.05f;

    // 房主等一次下行施放和上行位置同步。迟到的消息不能在一帧内补完位移。
    public static float Lifetime(float phase) => Duration(phase) + .30f;

    private static float Duration(float phase) => phase == Charge ? Travel : phase == Push ? PushTime : Flight;

    public static bool Valid(float phase, float x, float y, float z) =>
        phase is Charge or Push or Toss && y == 0 && x * x + z * z is > .999f and < 1.001f;

    public static (float Forward, float Up, bool Done) Step(float phase, float elapsed, float dt)
    {
        float duration = Duration(phase);
        float seconds = Math.Min(dt, duration - elapsed);
        float distance = phase == Charge ? Range : phase == Push ? PushDistance : TossDistance;
        float rise = phase == Toss ? 4f * Height * (1f - 2f * BowlingRules.Midpoint(elapsed, seconds) / duration) : 0;
        return (distance * seconds / duration, rise * seconds / duration, elapsed + dt >= duration);
    }

    // 同帧的多个本机物理步共用一个网络时刻。允许已经走完的步长，但不延长房主判定窗口。
    public static bool OnPath(float age, float forward, float side, float height, float simulated = 0) =>
        age >= 0 && age < Lifetime(Charge) && forward >= -.02f && forward <= Range + .05f &&
        forward <= Range * (Math.Max(age, simulated) + .05f) / Travel && Math.Abs(side) <= .15f && Math.Abs(height) <= 1f;

    // 取两根竖直胶囊中心轴的最近距离，地面上的鼠能撞到高个厨师的腿。
    public static float Contact(float along, float side, float height, float radius, float halfHeight,
        float length, float wall)
    {
        if (along < 0)
            return float.PositiveInfinity;
        float gap = Math.Max(0, Math.Abs(height) - Math.Max(0, halfHeight - radius));
        return BowlingRules.Contact(along, along * along + side * side + gap * gap, radius + .02f, length, wall);
    }
}
