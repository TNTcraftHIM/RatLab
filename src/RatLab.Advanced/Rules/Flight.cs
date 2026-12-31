using System;

namespace RatLab.Advanced;

internal struct Flight
{
    // 这些重载只给旧的纯规则测试保留，运行中的滑翔分支必须传入 Role API 数值。
    private static float LegacyDescentPerSecond => Tuning.Defaults.GlideDescentTenths / 10f;
    private static float LegacyCostPerSecond => Tuning.Defaults.GlideCost / 100f;
    private static float LegacyKickCost => Tuning.Defaults.WallCost / 100f;
    private const float GroundGrace = .2f;
    private float _wallX, _wallZ, _clearAt;
    public bool Exhausted { get; private set; }

    public void Land() => this = default;

    public bool CanClimb(float energy) =>
        !Exhausted && energy > 0 && _wallX == 0 && _wallZ == 0;

    public bool CanKick(bool pressed, float airborne, float energy, bool climbing = false) =>
        pressed && (climbing || airborne > GroundGrace) && energy >= LegacyKickCost && CanClimb(energy);

    public bool CanKick(bool pressed, float airborne, float energy, float kickCost, bool climbing = false) =>
        pressed && (climbing || airborne > GroundGrace) && energy >= kickCost && CanClimb(energy);

    public static float ClimbStep(float gravity, float dt) => (1.2f + gravity) * dt;

    // 只补本步水平推力，原版随后加上基础推力、限速并施加空气阻力。
    public static float GlideStep(float acceleration, bool sprinting, float dt, in Tuning tuning) =>
        acceleration * ((tuning.GlideSpeed + (sprinting ? tuning.GlideSprint : 0)) / 100f) * dt;

    public static float GlideStep(float acceleration, bool sprinting, float dt, float speedPercent, float sprintPercent) =>
        acceleration * ((speedPercent + (sprinting ? sprintPercent : 0f)) / 100f) * dt;

    public bool CanOpen(float airborne, float energy)
    {
        if (energy <= 0f)
            Exhausted = true;
        return !Exhausted && airborne > GroundGrace;
    }

    // 直接沿用原版冲刺一整条体力能维持的时长。原版已扣过的部分不重复收取。
    public float SpendClimb(float before, float after, float dt, float sprintDuration) =>
        Charge(before - dt / sprintDuration, after, 0f);

    public static bool IsWall(float normalY) => Math.Abs(normalY) <= .2f;

    // 蹬开后必须真正离墙再接触。撞在窄缝里或沿墙滑动时，连按不能原地爬升。
    public void PushOff(float x, float z, float normalX, float normalZ)
    {
        _wallX = normalX;
        _wallZ = normalZ;
        _clearAt = x * normalX + z * normalZ + .08f;
    }

    public void ObservePosition(float x, float z)
    {
        if (x * _wallX + z * _wallZ >= _clearAt)
            _wallX = _wallZ = 0;
    }

    public static bool RecordGlide(bool grounded, float vertical, float height, ref float startJumpY,
        bool rose = false)
    {
        if (grounded || (vertical >= 0f && !rose))
            return false;
        startJumpY = height;
        return true;
    }

    public bool LimitDescent(ref float y, float gravity, float dt, float airborne, float energy)
    {
        return LimitDescent(ref y, gravity, dt, airborne, energy, LegacyDescentPerSecond);
    }

    public bool LimitDescent(ref float y, float gravity, float dt, float airborne, float energy,
        float descentPerSecond)
    {
        // 原版保留 0.2 秒离地起跳宽限。y 是每步位移，原版稍后还会扣除重力。
        float floor = -Math.Max(0f, descentPerSecond - gravity) * dt;
        if (!CanOpen(airborne, energy) || y >= floor)
            return false;
        y = floor;
        return true;
    }

    public float SpendKick(float before, float after) => Charge(before, after, LegacyKickCost);

    public float SpendKick(float before, float after, float kickCost) => Charge(before, after, kickCost);

    public float Spend(float before, float after, float dt) => Charge(before, after, LegacyCostPerSecond * dt);

    public float Spend(float before, float after, float dt, float costPerSecond) => Charge(before, after, costPerSecond * dt);

    private float Charge(float before, float after, float cost)
    {
        // 保留正常冲刺扣费，抵消同帧的自然回体。
        float left = Math.Max(0f, Math.Min(before, after) - cost);
        if (left <= 0f)
            Exhausted = true;
        return left;
    }

    public static bool Active(double remaining, float duration) =>
        remaining > 0d && remaining <= duration + 0.3d;
}
