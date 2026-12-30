using System;

namespace RatLab.Advanced;

/// <summary>伤势按连续的水平路程恢复。暂停期间和恢复后的首个采样点不补算位移。</summary>
internal sealed class SnareRules
{
    public const float Distance = 12f;
    private double _last = double.NaN;
    private float _x, _z;
    private double _walked;
    private (float X, float Z)? _landing;

    public float Remaining => Math.Max(0, Distance - (float)_walked);

    public void Swapped(float x, float z, bool local)
    {
        if (local)
            (_x, _z) = (x, z);
        else
            _landing = (x, z);
    }

    public void Sample(double now, bool walking, float x, float z)
    {
        if (!walking || !(now >= 0 && now < double.PositiveInfinity) ||
            !(Math.Abs(x) < float.PositiveInfinity && Math.Abs(z) < float.PositiveInfinity))
        {
            _last = double.NaN;
            _landing = null;
            return;
        }

        if (now <= _last)
            return;
        double elapsed = now - _last;
        double step = From(_x, _z);
        // 换位后房主可能仍收到出发处的坐标。新点更接近落点时，从落点接着算真实步行。
        if (_landing is { } landing)
        {
            double afterSwap = From(landing.X, landing.Z);
            if (afterSwap <= step)
            {
                step = afterSwap;
                _landing = null;
            }
        }
        // 管道可能在两帧间通过。长时间缺样或位置跳变时从新落点重新计步。
        if (elapsed is > 0 and <= .25 && step <= Math.Min(.8, .2 + 8 * elapsed))
            _walked += step;
        _last = now;
        _x = x;
        _z = z;

        double From(float startX, float startZ)
        {
            double dx = (double)x - startX, dz = (double)z - startZ;
            return Math.Sqrt(dx * dx + dz * dz);
        }
    }
}
