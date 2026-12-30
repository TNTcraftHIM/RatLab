using System;

namespace RatLab.Advanced;

/// <summary>真鼠与六只假鼠平分圆周。每对一只同向转，另一只沿起手方向左右反射再旋转。</summary>
internal readonly struct DecoyFormation
{
    internal const int Count = 6;
    internal const float Radius = .30f;
    // 原碗网格与盒体的外径均为 0.215118 米。相邻中心隔两个碗径，给 0.9 米跟拍镜头留出一碗宽。
    private static readonly float BowlRadius = .21511815f / (float)Math.Sin(Math.PI / (Count + 1));
    internal static float RadiusFor(bool bowl) => bowl ? BowlRadius : Radius;
    private readonly float _centerX, _centerZ, _sin, _cos;
    internal bool IsMirror { get; }

    internal static float Turn(int index) => 360f * (index + 1) / (Count + 1);

    // 两侧相邻的假鼠都与真鼠迎面交错。中间一对用房主起手时间定左右，各端不依赖本机帧号。
    internal static bool Mirrored(int index, double start) =>
        index is 0 or 5 || index == 2 + ((long)(start * 1000) & 1);

    internal DecoyFormation(float x, float z, float yaw, double start, int index, bool bowl = false)
    {
        double heading = yaw * Math.PI / 180;
        float radius = RadiusFor(bowl);
        _centerX = x - (float)Math.Sin(heading) * radius;
        _centerZ = z - (float)Math.Cos(heading) * radius;
        IsMirror = Mirrored(index, start);
        // 关于起手轴反射等同于先翻转世界 X，再绕竖轴转两倍起手角。
        double turn = Turn(index) * Math.PI / 180 + (IsMirror ? 2 * heading : 0);
        _sin = (float)Math.Sin(turn);
        _cos = (float)Math.Cos(turn);
    }

    internal (float X, float Z) Direction(float x, float z)
    {
        if (IsMirror)
            x = -x;
        return (x * _cos + z * _sin, z * _cos - x * _sin);
    }

    internal (float X, float Z) Position(float x, float z)
    {
        var delta = Direction(x - _centerX, z - _centerZ);
        return (_centerX + delta.X, _centerZ + delta.Z);
    }
}
