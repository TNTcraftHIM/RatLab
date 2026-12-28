using System;

namespace RatLab.Advanced;

// 连按只改变牵引力，沿用上一物理步的速度。转向随牵引逐步发生，停下后由厨师自己修正。
internal struct RushPull
{
    public const double Interval = .20;
    private const float Damping = 18f;
    private const float Distance = .475f; // 原版厨师的 Drag 为 .8，单次实际约 .38 米。
    private float _drive, _speed;

    public bool Active => _drive != 0 || _speed != 0;

    public void Press(float side) =>
        _drive = Math.Max(-10f, Math.Min(10f, _drive + side * Distance * Damping));

    // 临界阻尼的解析积分。原控制器的 Velocity 使用米/步，移速和转速都按本步时长封顶。
    public (float Side, float Turn, float Walk) Step(float dt)
    {
        if (dt <= 0)
            return (0, 0, 1);
        float t = Damping * dt;
        float decay = (float)Math.Exp(-t);
        float before = _speed + _drive;
        _speed = (_speed + _drive * t) * decay;
        _drive *= decay;
        if (Math.Abs(_speed) + Math.Abs(_drive) < .003f)
            this = default;
        float delta = (before - (_speed + _drive)) / Damping;
        float side = Math.Max(-3.7f * dt, Math.Min(3.7f * dt, delta));
        return (side, side * (10f / Distance), 1f - Math.Min(.85f, Math.Abs(side) * .325f / dt));
    }
}
