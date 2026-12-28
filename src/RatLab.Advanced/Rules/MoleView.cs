using System;
using System.Runtime.InteropServices;

namespace RatLab.Advanced;

// 第三人称绕身角度仅存在于本人相机。只传镜头参数和身体编号，目标与坐标均由房主取得。
[StructLayout(LayoutKind.Sequential, Pack = 1)]
internal partial struct MoleView
{
    public ulong Actor;
    public float Yaw, Pitch, Distance, Fov, Aspect;

    public bool Valid => Yaw is >= 0f and < 360f && Pitch is >= -90f and <= 90f &&
        Distance is >= 0f and <= 64f && Fov is > 0f and <= 120f && Aspect is >= .2f and <= 5f;

    public bool Matches(ulong actor, bool firstPerson, float range, float maxFov) =>
        Valid && Actor == actor && Fov <= maxFov && (firstPerson ? Distance == 0f : Distance > 0f && Distance <= range);

    // Unity 的视角以垂直方向计，x、y、z 为相机空间内的坐标。
    public float HalfHeight => (float)Math.Tan(Fov * (Math.PI / 360d));

    public static bool OnScreen(float x, float y, float depth, float near, float far, float halfHeight, float aspect)
    {
        float height = depth * halfHeight;
        return depth >= near && depth <= far && Math.Abs(y) <= height && Math.Abs(x) <= height * aspect;
    }
}
