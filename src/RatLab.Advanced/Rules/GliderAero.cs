using System;

namespace RatLab.Advanced;

// 看哪飞哪。低头换速度，抬头换高度，一直抬着就慢慢往下飘。
// 只用上一步 Move 的实速，碰撞损失的速度不会带回下一步。
internal struct GliderAero
{
    private const float Radians = (float)Math.PI / 180f;

    // 镜头仰角对应航迹比平飞陡或缓多少度，中间按直线插值。-15 度是平时跑动的镜头，对应平飞。待试玩。
    // 低头那一半决定俯冲加速有多快。房主 #13231、#15232。
    private static readonly (float Look, float Climb)[] Course =
    {
        (-75f, -58f), (-60f, -43f), (-45f, -26f), (-35f, -14f), (-25f, -5f), (-15f, 0f), (0f, 3f), (15f, 20f), (30f, FullPull)
    };
    private const float FullPull = 40f;      // 拉到底时航迹抬高的度数。待试玩
    private const float Response = .13f;     // 航迹追上镜头的秒数。待试玩
    private const float CatchUp = .6f;       // 平飞时慢了，追回巡航速度的秒数。待试玩
    private const float EaseOff = .8f;       // 平飞时快了，降回巡航速度的秒数。待试玩
    private const float MaxDip = .5f;        // 平飞时为捡速度最多压到的坡度，取正弦，合 30 度。待试玩
    private const float MaxFloat = .2f;      // 平飞时太快最多飘起的坡度，取正弦，合 12 度。待试玩
    private const float MaxLift = 3f;        // 最多拉出几倍自重的升力。待试玩
    private const float MaxPush = 1f;        // 低头时最多往下压几倍自重。待试玩
    private const float HoverSpeed = 1.5f;   // 飞到每秒几米才托得住自重。待试玩
    private const float LiftDrag = .3f;      // 拉起和转弯多出的升力换算成阻力的比例。待试玩
    private const float DroopSpeed = 2.3f;   // 拉着不放又慢到每秒几米，机头开始低下去。待试玩
    private const float DroopAngle = -34f;   // 机头最后低到的度数。待试玩
    private const float SlowDrag = .6f;      // 抬着飞得比平飞慢时多出的阻力，几倍平飞阻力。待试玩
    private const float SlowPull = 6f;       // 拉到六分之一，上面这份阻力就算足。待试玩
    private const float FloatDrag = .9f;     // 上面这份阻力的上限，几倍自重。待试玩
    private const float FloatSpeed = 1.6f;   // 飞到每秒几米，这个上限减半。待试玩
    private const float TurnLift = 2.2f;     // 转弯最多用几倍自重的侧向升力。待试玩
    private const float TurnTime = .12f;     // 小幅转向追上镜头的秒数。待试玩

    // 转弯的倾角，向右为正，单位是度。
    public float Bank { get; private set; }

    // 当前速度是巡航速度的几倍。冲刺时按冲刺的巡航算。
    public float Pace { get; private set; }

    // 速度为米/秒，目标航向在水平面，look 是镜头仰角（度），back 是后拉 0～1。
    // 原版 Gravity 是每物理步扣掉的速度，不能再乘 dt。
    public void Step(ref float vx, ref float vy, ref float vz, float aimX, float aimZ, float look, float back,
        float descent, float efficiency, float gravity, float dt)
    {
        float g = gravity / dt;
        float horizontal = (float)Math.Sqrt(vx * vx + vz * vz);
        float speed = (float)Math.Sqrt(horizontal * horizontal + vy * vy);
        float cruise = 3f + efficiency;
        float trim = (float)Math.Sqrt(cruise * cruise + descent * descent);
        // 平飞时每千克的阻力，正好花掉按房规下沉放出的势能。
        float level = g * descent / trim;
        float square = speed * speed / (trim * trim);

        float heading = (float)(horizontal > 0f ? Math.Atan2(vx, vz) : Math.Atan2(aimX, aimZ));
        float error = horizontal > 0f && (aimX != 0f || aimZ != 0f)
            ? (float)Math.Atan2(vz * aimX - vx * aimZ, vx * aimX + vz * aimZ) : 0f;
        float limit = horizontal * error / (TurnLift * g);
        float turn = error / (float)Math.Sqrt(TurnTime * TurnTime + limit * limit);
        float side = horizontal * turn / g;
        Bank = (float)Math.Atan(side) / Radians;
        heading += turn * dt;

        float climb = Climb(look);
        if (back > .05f)
            climb = Math.Max(climb, back * FullPull);
        float pull = Clamp(climb / FullPull, 0f, 1f);
        // 平飞的坡度由速度自己找。先抵掉阻力，慢了再压低一点捡速度，快了就飘起来一点。
        // 下降滑杆调大后平飞本来就陡，上限跟着放宽。
        float fall = level * Math.Min(1f, square) + (trim - speed) / (speed < trim ? CatchUp : EaseOff);
        float slope = -(float)Math.Asin(Clamp(fall / g, -MaxFloat, Math.Max(MaxDip, level / g)));
        float target = slope * (1f - pull) + climb * Radians;
        // 拉过一半就算拉着不放。
        target += (DroopAngle * Radians - target) * Math.Min(1f, 2f * pull) * Clamp(DroopSpeed - speed, 0f, 1f);

        // 能给的升力随速度平方涨。慢了托不住，机头自己往下掉。
        // 停在半空时没有航迹可用，从竖直下落算起，不然拉着不放会一直悬着。
        float path = speed > 0f ? (float)Math.Atan2(vy, horizontal) : -90f * Radians;
        float weight = (float)Math.Cos(path);
        // 按指数逼近，物理步长短不同，转过的角度也一样。
        float swing = (target - path) * (1f - (float)Math.Exp(-dt / Response));
        float lift = Clamp(weight + speed * swing / (g * dt), -MaxPush,
            Math.Min(MaxLift, speed * speed / (HoverSpeed * HoverSpeed)));
        // 最陡停在 89 度。滑杆拉满再低头到底会算过垂直，翻成倒飞。
        path = Math.Max(path + (lift - weight) * g / Math.Max(speed, .4f) * dt, -89f * Radians);

        float bend = (lift - weight) * (lift - weight) + side * side;
        // 越慢越费力，微微抬头也不能一直飘着不掉。没拉时不算，免得停住时除以零。
        float slow = pull > 0f ? Math.Min(level * SlowDrag * Math.Min(1f, SlowPull * pull) * Math.Max(0f, 1f / square - 1f),
            g * FloatDrag / (1f + speed * speed / (FloatSpeed * FloatSpeed))) : 0f;
        float drag = level * (square + LiftDrag * bend) + slow;
        // 原版按步末速度移动，高度差是 v'·sin·dt。解 v'² + 2(g·sin + 阻力)·dt·v' = v²，总能量只减不增。
        float loss = (g * (float)Math.Sin(path) + drag) * dt;
        speed = (float)Math.Sqrt(speed * speed + loss * loss) - loss;
        Pace = speed / trim;
        float forward = (float)Math.Cos(path) * speed;
        vx = (float)Math.Sin(heading) * forward;
        vz = (float)Math.Cos(heading) * forward;
        vy = (float)Math.Sin(path) * speed;
    }

    private static float Climb(float look)
    {
        var low = Course[0];
        foreach (var high in Course)
        {
            if (look <= high.Look)
                return look <= low.Look ? low.Climb
                    : low.Climb + (high.Climb - low.Climb) * (look - low.Look) / (high.Look - low.Look);
            low = high;
        }
        return low.Climb;
    }

    private static float Clamp(float value, float low, float high) => Math.Min(high, Math.Max(low, value));
}
