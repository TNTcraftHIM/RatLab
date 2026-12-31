using System;

namespace RatLab.Advanced;

/// <summary>镜面穿过起手时两只鼠的中点，方向固定。直接映射同步位姿，晚收到施法消息也无需补跑。</summary>
internal readonly struct MirrorMotion
{
    public const float Spacing = .32f;
    private readonly float _x, _z, _yaw, _rightX, _rightZ;

    public static bool Active(double start, double now, float seconds) => (float)(now - start) < seconds;

    public MirrorMotion(float x, float z, float yaw)
    {
        _x = x;
        _z = z;
        _yaw = yaw;
        double angle = yaw * Math.PI / 180;
        _rightX = (float)Math.Cos(angle);
        _rightZ = -(float)Math.Sin(angle);
    }

    public (float X, float Z, float Yaw) Reflect(float x, float z, float yaw)
    {
        float side = (x - _x) * _rightX + (z - _z) * _rightZ;
        return (x - 2 * side * _rightX, z - 2 * side * _rightZ, 2 * _yaw - yaw);
    }
}
