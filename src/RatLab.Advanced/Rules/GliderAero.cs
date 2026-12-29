using System;

namespace RatLab.Advanced;

// 静风中的三自由度质点滑翔。速度取自上一步的实际位移，姿态只保留迎角与滚转。
internal struct GliderAero
{
    private const float Radians = (float)Math.PI / 180f;
    private const float StallAngle = 16f;
    private const float LiftSlope = .09f;
    private const float MaxLift = StallAngle * LiftSlope;

    public float Bank { get; private set; }
    public float Alpha { get; private set; }
    public float Path { get; private set; }
    public bool Stalled => Alpha > StallAngle;

    // 俯看前方落点时留出平飞范围。约低头 44° 全俯冲，抬头 30° 全拉起。
    public static float Pitch(float lookY, float moveY)
    {
        float pitch = Clamp((lookY - .087f) * 2.45f, 0, 1) -
            Clamp((-lookY - .259f) * 2.30f, 0, 1);
        return moveY < -.05f ? Math.Max(pitch, -moveY) : pitch;
    }

    // 速度为米/秒，目标航向在水平面。pitch 从 -1（压低）到 +1（拉起）。
    // 原版 Gravity 是每物理步扣掉的速度，不能再乘 dt。
    public void Step(ref float vx, ref float vy, ref float vz, float aimX, float aimZ,
        float pitch, bool sprint, float gravity, float dt)
    {
        float horizontal = (float)Math.Sqrt(vx * vx + vz * vz);
        float speed = (float)Math.Sqrt(horizontal * horizontal + vy * vy);
        float aim = (float)Math.Sqrt(aimX * aimX + aimZ * aimZ);
        float x = horizontal > .001f ? vx / horizontal : aim > .001f ? aimX / aim : 0f;
        float z = horizontal > .001f ? vz / horizontal : aim > .001f ? aimZ / aim : 1f;
        if (speed < .001f)
        {
            vy -= gravity;
            Path = -90f;
            return;
        }

        // 以航向差控制滚转。转向来自倾斜的升力，镜头和输入不会直接旋转速度。
        float g = gravity / dt;
        float delta = aim > .001f ? (float)Math.Atan2(z * aimX - x * aimZ, x * aimX + z * aimZ) : 0f;
        float bank = (float)Math.Atan2(horizontal * delta, g * .14f) / Radians;
        Bank = Approach(Bank, Clamp(bank, -62f, 62f), 300f * dt);
        float roll = Bank * Radians;
        float cb = (float)Math.Cos(roll);
        float sb = (float)Math.Sin(roll);

        // 动压乘面积再除质量，冲刺收翼减小面积。俯仰控制器跟随期望航迹角，
        // 速度不足时拉杆可越过临界迎角。单独给方向或抬头都不会增加动能。
        float loading = sprint ? .90f : 1.45f;
        float pressure = loading * speed * speed;
        float flight = (float)Math.Atan2(vy, horizontal);
        pitch = Clamp(pitch, -1f, 1f);
        float pull = Math.Max(pitch, 0f);
        float target = (-8f + pitch * 48f) * Radians;
        float request = (g * horizontal / speed + speed * (target - flight) / .105f) / cb;
        float stallSpeed = (float)Math.Sqrt(g / (loading * MaxLift));
        float limit = StallAngle + 12f * pull * (Stalled ? 1f : Clamp((1.35f - speed / stallSpeed) / .35f, 0f, 1f));
        float commanded = Clamp(request / (pressure * LiftSlope), -3f, limit);
        Alpha = Approach(Alpha, commanded, 225f * dt);
        float separation = Math.Max(0f, (Alpha - StallAngle) / 12f);
        float lift = LiftSlope * Math.Min(Alpha, StallAngle) - separation;
        float drag = .032f + .06f * lift * lift + .42f * separation;

        // 先积分二次阻力，再沿垂直于空速的升力方向旋转，最后扣重力。
        // 显式向量相加会让升力每步凭空增速。原版 Move 执行本步末速度乘 dt。
        float slowed = speed / (1f + loading * speed * drag * dt);
        float turn = loading * lift * slowed * dt;
        float tangent = slowed * (float)Math.Cos(turn) / speed;
        float normal = slowed * (float)Math.Sin(turn);
        float forward = tangent * horizontal - normal * cb * vy / speed;
        vx = x * forward + z * normal * sb;
        vz = z * forward - x * normal * sb;
        vy = tangent * vy + normal * cb * horizontal / speed - gravity;
        Path = (float)Math.Atan2(vy, Math.Sqrt(vx * vx + vz * vz)) / Radians;
    }

#if RATLAB_PRACTICE
    // 试飞课。参考 Barba 等 Numerical MOOC 的 PhugoidFullModel，按空速方向分解阻力和升力。
    // https://github.com/numerical-mooc/numerical-mooc/blob/master/lessons/01_phugoid/01_03_PhugoidFullModel.ipynb
    public void StepWingsuit(ref float vx, ref float vy, ref float vz, float aimX, float aimZ,
        float pitch, float lookY, float gravity, float dt, float descent, float efficiency)
    {
        const float loading = 3.6f;
        float horizontal = (float)Math.Sqrt(vx * vx + vz * vz);
        float speed = (float)Math.Sqrt(horizontal * horizontal + vy * vy);
        if (speed < .001f)
        {
            vy -= gravity;
            Path = -90f;
            return;
        }
        float aim = (float)Math.Sqrt(aimX * aimX + aimZ * aimZ);
        float x = horizontal > .001f ? vx / horizontal : aim > .001f ? aimX / aim : 0f;
        float z = horizontal > .001f ? vz / horizontal : aim > .001f ? aimZ / aim : 1f;
        float g = gravity / dt;
        float stallSpeed = (float)Math.Sqrt(g / (loading * MaxLift));

        // 室内转弯由侧倾控制。反打时先卸掉旧侧倾，俯冲不产生反向推力。
        float steer = aim > .001f ? (z * aimX - x * aimZ) / aim : 0f;
        if (x * aimX + z * aimZ < 0f)
            steer = steer < 0f ? -1f : 1f;
        float bank = 68f * Clamp(horizontal * steer / 3f, -1f, 1f);
        Bank = Approach(Bank, bank, (Bank * bank < 0f ? 680f : 340f) * dt);
        float roll = Bank * (2.4f / 68f);
        float yaw = Clamp(gravity * roll / Math.Max(horizontal, stallSpeed), Math.Min(0f, steer), Math.Max(0f, steer));

        // 看落点时只轻压机头。15° 开始俯冲，60° 到底，低速时先贴近缓降航迹。
        float dive = pitch < 0f ? Clamp((-lookY - .259f) * 1.65f, 0f, 1f) : 0f;
        dive *= dive;
        float pull = Math.Max(pitch, 0f);
        float maxSink = Math.Max(descent, 2.8f);
        float sink = descent + dive * (Clamp(.44f * horizontal + .4f, descent, maxSink) - descent);
        float targetY = .64f * speed * pull - sink * (1f - pull);
        float upright = 1f / (float)Math.Sqrt(1f + roll * roll);
        float request = (g + (targetY - vy) / .06f) / upright;
        float limit = StallAngle + 12f * pull * (Stalled ? 1f : Clamp((1.35f - speed / stallSpeed) / .35f, 0f, 1f));
        float command = Clamp(request / (loading * speed * speed * LiftSlope), 0f, limit);
        Alpha = Approach(Alpha, command, 340f * dt);
        float separation = Math.Max(0f, (Alpha - StallAngle) / 12f);
        float lift = LiftSlope * Math.Min(Alpha, StallAngle) - separation;
        float drag = (.025f + .05f * lift * lift) / efficiency + .42f * separation;

        // 二次阻力消耗动能。两次垂直于速度的增量均归一化，转弯和拉起只改变方向。
        float slowed = speed / (1f + loading * speed * drag * dt);
        float turn = loading * lift * slowed * dt * upright;
        float scale = slowed / (speed * (float)Math.Sqrt(1f + turn * turn));
        float forward = Math.Max(0f, (horizontal - vy * turn) * scale);
        float along = forward / (float)Math.Sqrt(1f + yaw * yaw);
        vx = (x + z * yaw) * along;
        vz = (z - x * yaw) * along;
        // 限降只耗散向下动量。拉杆时保留短暂下冲，失速后加快下沉。
        float cap = descent + dive * (maxSink - descent);
        if (Stalled)
            cap = Math.Max(cap, 1.8f);
        float floor = Math.Max(-maxSink, Math.Min(-cap, vy + 2f * gravity));
        vy = Math.Max(floor, (vy + horizontal * turn) * scale - gravity);
        Path = (float)Math.Atan2(vy, forward) / Radians;
    }
#endif

    private static float Clamp(float value, float low, float high) => Math.Min(high, Math.Max(low, value));

    private static float Approach(float current, float target, float step) =>
        current + Clamp(target - current, -step, step);
}
