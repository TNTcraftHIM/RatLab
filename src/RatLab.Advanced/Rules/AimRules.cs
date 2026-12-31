namespace RatLab.Advanced;

/// <summary>放逐者的落点圈按身位算。一个身位是鼠的身宽，即它角色半径的两倍。</summary>
internal static class AimRules
{
    // 放逐者最远把圈放到 12 米外，房主定。
    internal const float SpotRange = 12f;
    // 圈上下各管 1.5 米：瞄地面够得到桌面上的鼠，瞄桌面够得到桌下的鼠。待试玩。
    internal const float SpotReach = 1.5f;

    // 幽影显形到 25% 别人才看得清，预览从这一档起才认它。
    internal const float SeenOpacity = .25f;

    internal static float RingBodies => Tuning.Current.ExileRingTenths / 10f;
    internal static double RingSeconds => Tuning.Current.ExileStayTenths / 10d;

    // 设置里的数是直径，所以半径 = 身位数 × 鼠的半径。
    internal static float RingRadius(float body) => RingBodies * body;

    // 沾到圈就算，所以再让出这只鼠自己的半径。
    internal static bool Touches(float dx, float dy, float dz, float body)
    {
        float reach = RingRadius(body) + body;
        return dy >= -SpotReach && dy <= SpotReach && dx * dx + dz * dz <= reach * reach;
    }

    // 圈里有几只时带走离圆心最近的，同距取编号小的。
    internal static (int Offset, ulong Id) RingRank(float dx, float dz, ulong id) =>
        ((int)((dx * dx + dz * dz) * 1000000f + .5f), id);

    // 圈还有停留时间才亮。停留调成 0 秒，或客机收到时已经到点，就不亮灯、不出感叹号、不响警示音。
    internal static bool RingLit(double until, double now) => until > now;

    // 上一只被放逐的席位不能紧接着再被放逐。场上没有别的鼠可抓时不限制。房主定。
    internal static bool MayBanish(ulong? last, ulong seat, bool others) => !others || last != seat;
}

// 房主端的一次落圈。圈从按下亮到带走一只鼠，或到停留结束。
internal struct ExileRing
{
    public bool Live;
    public float X, Y, Z;
    public double Until;

    internal static ExileRing Drop(float x, float y, float z, double now) =>
        new() { Live = true, X = x, Y = y, Z = z, Until = now + AimRules.RingSeconds };

    // 先判有没有鼠沾圈，再问是否到点。停留 0 秒也就只判落下的那一刻。
    internal readonly bool Expired(double now) => now >= Until;
}
