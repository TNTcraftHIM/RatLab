using System.Runtime.InteropServices;

namespace RatLab.Advanced;

internal enum ExileKind : byte { None, Rope, Order }

// 房主选关并记录回程点。编号 0 有效，全零帧表示没有人被放逐。
[StructLayout(LayoutKind.Sequential, Pack = 1)]
internal struct ExileState
{
    internal static int Seconds => Tuning.Current.ExileSeconds;
    internal static float MissCost => Tuning.Current.ExileMissCost / 100f;
    public ExileKind Kind;
    public uint Seed;
    public ulong Chef, Rat;
    public double Until;
    public float RatX, RatY, RatZ, RatYaw;

    // 放逐先等概率抽跳缝或方向挑战。方向挑战由同一个种子确定记单或跟按。
    internal readonly bool Memory => Kind == ExileKind.Order && (Seed & 1u) == 0;

    public readonly bool Empty => Kind == ExileKind.None && Seed == 0 && Chef == 0 && Rat == 0 &&
        Until == 0 && RatX == 0 && RatY == 0 && RatZ == 0 && RatYaw == 0;

    public readonly bool Valid => Kind == ExileKind.None ? Empty :
        Kind is ExileKind.Rope or ExileKind.Order && Seed != 0 && Chef != Rat &&
        Until is > 0 and < double.PositiveInfinity && DuelState.Finite(RatX, RatY, RatZ) &&
        RatYaw is >= -360 and <= 360;

    // 方向挑战到时只由房主补算最后一次。跳缝到时仍按实际碰撞数结算。
    internal readonly float Cost(byte misses, bool timedOut) => Kind switch
    {
        ExileKind.Rope => MissCost * misses,
        ExileKind.Order => MissCost * System.Math.Min(OrdersRound.Limit, misses + (timedOut ? 1 : 0)),
        _ => 0f
    };
}

internal enum ExileEvent : byte { None, Entered, Miss, Won, Fell, Cancelled }

// 只报累计失误和结束事件，不接收饱食值、位置或奖励。
[StructLayout(LayoutKind.Sequential, Pack = 1)]
internal partial struct ExileReport
{
    public ulong Rat;
    public double Until;
    public ExileEvent Event;
    public byte Misses;

    public readonly bool Valid => Until is > 0 and < double.PositiveInfinity && Event switch
    {
        ExileEvent.Entered or ExileEvent.Cancelled => Misses == 0,
        ExileEvent.Miss => Misses is > 0 and <= RopeRound.Limit,
        ExileEvent.Won => Misses < RopeRound.Limit,
        ExileEvent.Fell => Misses == RopeRound.Limit,
        _ => false
    };

    internal readonly bool Matches(in ExileState state, bool entered, byte previous, double now)
    {
        // 房主本人可能在起手同一帧确认入场。先按起手时的顺序相加，避免回减产生负尾差。
        double elapsed = now + ExileState.Seconds - state.Until;
        if (!Valid || !state.Valid || state.Kind == ExileKind.None || Rat != state.Rat ||
            Until != state.Until || !(elapsed >= 0 && now < state.Until))
            return false;
        if (Event == ExileEvent.Cancelled)
            return true;
        if (Event == ExileEvent.Entered)
            return !entered;
        if (!entered || Misses < previous)
            return false;
        if (state.Kind == ExileKind.Order)
        {
            // 记单首轮展示 2 秒，重试至少 2.8 秒，全对至少 7.79 秒。
            // 跟按首键最早 0.12 秒，重试至少 0.95 秒，18 键至少 2.16 秒。
            if (Event == ExileEvent.Won)
                return Misses == previous && elapsed >= (state.Memory ? 7 + 3 * Misses : 2 + Misses);
            if (Misses != previous + 1)
                return false;
            return Event switch
            {
                ExileEvent.Miss when Misses < OrdersRound.Limit => state.Memory
                    ? elapsed >= 2 * Misses
                    : now >= state.Until - ExileState.Seconds + (Misses == 1 ? .1 : 1),
                ExileEvent.Fell => Misses == OrdersRound.Limit && elapsed >= (state.Memory ? 7 : 2),
                _ => false
            };
        }
        // 加速档前三根最早 2.00、4.16、6.28 秒，最后一根最早 21.78 秒。跨帧可撞多根。
        return elapsed >= 2 * Misses && Event switch
        {
            ExileEvent.Miss => Misses > previous,
            ExileEvent.Won => elapsed >= 21,
            ExileEvent.Fell => true,
            _ => false
        };
    }
}
