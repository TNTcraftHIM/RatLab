namespace RatLab.Advanced;

internal static class WispRules
{
    public const float MinOpacity = .1f;
    public const float FullSpeed = 1.5f;

    // 使用原版同步的实际移速。异常值与冲刺一样，显示原身。
    public static float Opacity(float speed) => speed is >= 0f and < FullSpeed
        ? MinOpacity + (1f - MinOpacity) * (speed / FullSpeed)
        : 1f;
}
