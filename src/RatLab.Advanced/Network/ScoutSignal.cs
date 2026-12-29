using System.Runtime.InteropServices;
using Unity.Netcode;

namespace RatLab.Advanced;

// 单次观测只涉及两个身体。房主转发原始采样时刻，迟到的消息不会多亮一轮。
[StructLayout(LayoutKind.Sequential, Pack = 1)]
internal struct ScoutSignal : INetworkSerializeByMemcpy
{
    public ulong Chef, Rat;
    public double SampledAt;
    public byte Seen;

    public readonly bool Valid(double now) => Chef != Rat && Seen <= 1 &&
        now is >= 0 and < double.PositiveInfinity && SampledAt is >= 0 and < double.PositiveInfinity &&
        SampledAt <= now + .1d && now < SampledAt + .35d;
}
