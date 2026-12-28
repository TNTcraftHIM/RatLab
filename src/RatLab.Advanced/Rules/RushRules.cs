using System;

namespace RatLab.Advanced;

internal static class RushRules
{
    public const float Charge = 0, Push = 1, Toss = 2, Stop = 3, Pull = 4, StunPush = 5, EscapeStun = 6;
    public const float StunSeconds = 1f;
    public const int MinShoveTenths = 5, MaxShoveTenths = 50, DefaultShoveTenths = 35;
    public const float Range = 2f, TossDistance = 2f;
    private const float Travel = .28f, Flight = .60f, Height = 1.05f;

    // 房主等一次下行施放和上行位置同步。迟到的消息不能在一帧内补完位移。
    public static float Lifetime(float phase, float shove = DefaultShoveTenths / 10f) =>
        phase == EscapeStun ? StunSeconds : Duration(phase, shove) + .30f;

    // 短推保留原来 0.18 秒的节奏。默认 3.5 米用 0.315 秒，最长 5 米用 0.45 秒。
    private static float Duration(float phase, float shove) =>
        phase == Charge ? Travel : phase is Push or StunPush ? Math.Max(.18f, shove * .09f) : Flight;

    public static bool Valid(float phase, float x, float y, float z)
    {
        // 挣脱只晕厨师。此阶段不能附带方向、击退距离或高度。
        if (phase == EscapeStun)
            return x == 0 && y == 0 && z == 0;
        if (x * x + z * z is not (> .999f and < 1.001f))
            return false;
        // 只有推厨师的 Y 存本次水平击退距离（米），只接受房规支持的十分之一米档位。
        if (phase is Push or StunPush)
            return y >= MinShoveTenths / 10f && y <= MaxShoveTenths / 10f && y == (float)Math.Round(y * 10f) / 10f;
        return phase is Charge or Toss && y == 0;
    }

    public static (float Forward, float Up, bool Done) Step(float phase, float elapsed, float dt,
        float shove = DefaultShoveTenths / 10f)
    {
        if (phase == EscapeStun)
            return (0, 0, true);
        float duration = Duration(phase, shove);
        float seconds = Math.Max(0, Math.Min(dt, duration - elapsed));
        float distance = phase == Charge ? Range : phase is Push or StunPush ? shove : TossDistance;
        float midpoint = BowlingRules.Midpoint(elapsed, seconds) / duration;
        // 水平推力从均速的 125% 衰减到 75%。按区间中点积分，最后一步只走余量。
        if (phase is Push or StunPush)
            distance *= 1.25f - .5f * midpoint;
        float rise = phase == Toss ? 4f * Height * (1f - 2f * midpoint) : 0;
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
