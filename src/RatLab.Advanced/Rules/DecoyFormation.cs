using System;

namespace RatLab.Advanced;

/// <summary>真身和假身平分圆周。同向和反向交替，向左或向右横移都能两两交错。</summary>
internal readonly struct DecoyFormation
{
    internal const int Count = 5; // 房主 #16969，算上真身共六只。
    internal const float Radius = .30f; // 假鼠离圆心的距离，单位米，待试玩。
    // 原碗网格与盒体的外径均为 0.215118 米。相邻中心隔两个碗径，给 0.9 米跟拍镜头留出一碗宽。
    private static readonly float BowlRadius = .21511815f / (float)Math.Sin(Math.PI / (Count + 1));
    internal static float RadiusFor(bool bowl) => bowl ? BowlRadius : Radius;
    private readonly float _centerX, _centerZ, _sin, _cos;
    internal bool IsMirror { get; }

    internal static float Turn(int index) => 360f * (index + 1) / (Count + 1);

    internal DecoyFormation(float x, float z, float yaw, int index, bool bowl = false)
    {
        double heading = yaw * Math.PI / 180;
        float radius = RadiusFor(bowl);
        _centerX = x - (float)Math.Sin(heading) * radius;
        _centerZ = z - (float)Math.Cos(heading) * radius;
        // 假身从真身右邻开始编号，首尾两只都与真身反向转。
        IsMirror = index % 2 == 0;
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
