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
    // 室内试飞。标定来自低台看落点、两条穿门路线和持续满拉对照，见 docs/verification.md。
    // 用上一步 Move 的实速算这一帧，碰到墙损失的速度不会凭空回来。
    public void StepWingsuit(ref float vx, ref float vy, ref float vz, float aimX, float aimZ,
        float pitch, float lookY, float dt, float descent, float efficiency, float gravity)
    {
        float horizontal = (float)Math.Sqrt(vx * vx + vz * vz);
        float aim = (float)Math.Sqrt(aimX * aimX + aimZ * aimZ);
        float x = horizontal > .001f ? vx / horizontal : aim > .001f ? aimX / aim : 0f;
        float z = horizontal > .001f ? vz / horizontal : aim > .001f ? aimZ / aim : 1f;

        // 直接转向，反打不用等侧倾回正。Bank 只给提示用，不影响升降。
        float delta = aim > .001f ? (float)Math.Atan2(z * aimX - x * aimZ, x * aimX + z * aimZ) : 0f;
        float limit = 360f * Radians * dt;
        float yaw = Clamp(delta, -limit, limit);
        Bank = 45f * yaw / limit;

        // 从看落点到深俯冲（15°～60°）。45° 时保留低台约 0.37 米的下沉距离。
        float dive = pitch < 0f ? Clamp((-lookY - .259f) * 1.65f, 0f, 1f) : 0f;
        float square = dive * dive;
        const float diveExtra = 2.2f; // 试飞场深俯冲比平视多下降 2.2 米/秒，房规只改基线
        float sink = descent + diveExtra * square * square * dive;
        float pull = Math.Max(0f, pitch);

        // 平视时收敛到缓降。抬头时，升力随水平速度平方减小，越过顶点后重力占上风。
        const float glideResponse = 40f, pullResponse = 9f; // 每秒
        const float liftPerSpeedSquared = 2.6f; // 默认重力下，满拉在水平约 2.4 米/秒时托住自重
        float g = gravity / dt;
        float horizontalSquared = horizontal * horizontal;
        float speedSquared = horizontalSquared + vy * vy;
        float damping = (1f - pull) * glideResponse + pull * pullResponse;
        float acceleration = pull * (liftPerSpeedSquared * horizontalSquared - g) - (1f - pull) * glideResponse * sink;
        float nextY = (vy + acceleration * dt) / (1f + damping * dt);

        // 先把现有速度分给竖直和水平两个方向，升力只转向。再扣阻力与原生每步重力。
        float speed = (float)Math.Sqrt(speedSquared);
        float vertical = Clamp(nextY + gravity, -speed, speed);
        vy = vertical - gravity;
        float cruise = 3f + efficiency;
        float cruiseSquared = cruise * cruise;
        const float pullDrag = 1.1f; // 满拉时增加的阻力，单位为每秒
        float drag = 2f * g * descent * horizontalSquared / (cruiseSquared * cruiseSquared) + pullDrag * pull;
        float forward = (float)Math.Sqrt(Math.Max(0f, speedSquared - vertical * vertical) / (1f + drag * dt));
        float cos = (float)Math.Cos(yaw);
        float sin = (float)Math.Sin(yaw);
        vx = (x * cos + z * sin) * forward;
        vz = (z * cos - x * sin) * forward;
        Path = (float)Math.Atan2(vy, forward) / Radians;
    }
#endif

    private static float Clamp(float value, float low, float high) => Math.Min(high, Math.Max(low, value));

    private static float Approach(float current, float target, float step) =>
        current + Clamp(target - current, -step, step);
}
