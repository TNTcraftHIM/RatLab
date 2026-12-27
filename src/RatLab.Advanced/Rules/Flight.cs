using System;

namespace RatLab.Advanced;

internal struct Flight
{
    private static float DescentPerSecond => Tuning.Current.GlideDescentTenths / 10f;
    private static float CostPerSecond => Tuning.Current.GlideCost / 100f;
    public bool Exhausted { get; private set; }

    public void Land() => Exhausted = false;

    public static bool RecordGlide(bool grounded, float vertical, float height, ref float startJumpY)
    {
        if (grounded || vertical >= 0f)
            return false;
        startJumpY = height;
        return true;
    }

    public bool LimitDescent(ref float y, float gravity, float dt, float airborne, float energy)
    {
        if (energy <= 0f)
            Exhausted = true;

        // 原版保留 0.2 秒离地起跳宽限。y 是每步位移，原版稍后还会扣除重力。
        float floor = -Math.Max(0f, DescentPerSecond - gravity) * dt;
        if (Exhausted || airborne <= 0.2f || y >= floor)
            return false;
        y = floor;
        return true;
    }

    public float Spend(float before, float after, float dt)
    {
        // 扣除额外滑翔消耗，保留正常冲刺扣费，抵消同帧的自然回体。
        float left = Math.Max(0f, Math.Min(before, after) - CostPerSecond * dt);
        if (left <= 0f)
            Exhausted = true;
        return left;
    }

    public static bool Active(double remaining, float duration) =>
        remaining > 0d && remaining <= duration + 0.3d;
}
