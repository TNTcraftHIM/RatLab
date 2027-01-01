namespace RatLab.Advanced;

internal static class TaskKickRules
{
    // 每成功踹一次，下次能退的比例减半（#15720）。用 double 保留整数精度，次数加一也不会溢出。
    private static double Amount(double current, int kicks) =>
        current > 0 && kicks >= 0 ? current * System.Math.Pow(.5, kicks + 1d) : 0;

    internal static int Loss(int current, int kicks) => (int)Amount(current, kicks);

    internal static float Loss(float current, int kicks)
    {
        float loss = (float)Amount(current, kicks);
        // 扣量虽大于零，写回原版 float 计时器后仍可能与原值相同。
        return current - loss < current ? loss : 0f;
    }
}
