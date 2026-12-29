using System;

namespace RatLab.Advanced;

/// <summary>伤势按连续的水平路程恢复。暂停期间和恢复后的首个采样点不补算位移。</summary>
internal sealed class SnareRules
{
    public const float Distance = 12f;
    private double _last = double.NaN;
    private float _x, _z;
    private double _walked;

    public float Remaining => Math.Max(0, Distance - (float)_walked);

    public void Sample(double now, bool walking, float x, float z)
    {
        if (!walking || !(now >= 0 && now < double.PositiveInfinity) ||
            !(Math.Abs(x) < float.PositiveInfinity && Math.Abs(z) < float.PositiveInfinity))
        {
            _last = double.NaN;
            return;
        }

        if (now <= _last)
            return;
        double elapsed = now - _last;
        double dx = (double)x - _x, dz = (double)z - _z;
        double step = Math.Sqrt(dx * dx + dz * dz);
        // 管道和换位可能在两帧间完成。长时间缺样或位置跳变时从新落点重新计步。
        if (elapsed is > 0 and <= .25 && step <= Math.Min(.8, .2 + 8 * elapsed))
            _walked += step;
        _last = now;
        _x = x;
        _z = z;
    }
}
