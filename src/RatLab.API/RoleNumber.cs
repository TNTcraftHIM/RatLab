namespace RatLab.API;

/// <summary>
/// 房主能在设置页调的一个整数，存在作者自己的配置文件里。登记时核对范围，开局锁定，本局内不变。
/// 读数时用 <see cref="RoleLogic.Number"/>、<see cref="RoleView.Number"/> 或 <see cref="RoleSignal.Number"/>。
/// </summary>
public sealed class RoleNumber
{
    /// <param name="key">配置文件里的键名，也是词表里 <c>职业名.键名</c> 的后半段。小写字母、数字和连字符，发布后别改。</param>
    /// <param name="initial">默认值。这四个数都是除以 <paramref name="scale"/> 之前的整数。</param>
    /// <param name="min">最小值。</param>
    /// <param name="max">最大值。</param>
    /// <param name="step">滑条每格走多少。</param>
    /// <param name="scale">存的整数除以它才是实际的值。10 就是调到十分之一。换了它就要换键名，不然旧设置会读错。</param>
    public RoleNumber(string key, int initial, int min, int max, int step = 1, int scale = 1)
    {
        Key = key;
        Initial = initial;
        Min = min;
        Max = max;
        Step = step;
        Scale = scale;
    }

    internal string Key { get; }
    internal int Initial { get; }
    internal int Min { get; }
    internal int Max { get; }
    internal int Step { get; }
    internal int Scale { get; }
}
