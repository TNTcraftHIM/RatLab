using System.Runtime.InteropServices;

namespace RatLab.Advanced;

// 打牌按下时的两个身体编号。允许选自己，网络对象编号 0 也有效。
[StructLayout(LayoutKind.Sequential, Pack = 1)]
internal partial struct TarotRequest
{
    public ulong Caster, Target;
    public double At;

    public readonly bool Valid(double now) => At is >= 0 and < double.PositiveInfinity &&
        now is >= 0 and < double.PositiveInfinity && At <= now + .1d && now < At + .35d;
}

[StructLayout(LayoutKind.Sequential, Pack = 1)]
internal partial struct TarotResult
{
    public ulong Caster, Target;
    public double Until;
    public TarotCard Card, Reveal;
    // 魔术师、星星记录另一只鼠，天使记录复活后的鼠身。编号 0 有效，只有恋人无搭档时回填 Target。
    public ulong Partner;
    // 受牌者饱食度的变化量（百分点）。搭档读取相反数，只用于显示。
    public sbyte ShareDelta;

    public readonly bool Valid => Until is > 0 and < double.PositiveInfinity &&
        Reveal is >= TarotCard.Sun and <= TarotRules.Last and not TarotCard.Fool &&
        (Card == Reveal || Card == TarotCard.Fool) &&
        (Card switch
        {
            TarotCard.Lovers => ShareDelta is >= -50 and <= 50 && (Partner != Target || ShareDelta == 0),
            TarotCard.Magician or TarotCard.Star or TarotCard.Angel => Partner != Target && ShareDelta == 0,
            _ => Partner == 0 && ShareDelta == 0
        });
}

[StructLayout(LayoutKind.Sequential, Pack = 1)]
internal partial struct GambleReady
{
    public uint Turn;
    public ulong Actor;

    public readonly bool Valid => Turn != 0;
}

internal enum GambleSide : byte { Chef = 1, Rat = 2 }
internal enum GambleResult { Pending, Hit, Miss, Timeout, Cancelled, Preparing, Lifting, Chasing, Escaped }

// 每一方只收到自己的身体编号和房主给出的阶段截止时间。只有准备阶段的鼠收到藏身槽号。
[StructLayout(LayoutKind.Sequential, Pack = 1)]
internal partial struct GambleNotice
{
    public uint Turn;
    public double Until;
    public ulong Actor;
    public GambleSide Side;
    public byte Bowl;
    public GambleResult Result;
    // 三只原生碗按厨师视角从左到右排列。网络编号 0 有效，用阶段区分是否携带编号。
    public ulong Left, Middle, Right;

    public readonly bool Valid
    {
        get
        {
            if (Turn == 0 || Until is not (> 0 and < double.PositiveInfinity) ||
                Side is not (GambleSide.Chef or GambleSide.Rat) ||
                Result is < GambleResult.Pending or > GambleResult.Escaped)
                return false;
            if (Result != GambleResult.Preparing)
                return Bowl == 0 && Left == 0 && Middle == 0 && Right == 0;
            return Left != Middle && Left != Right && Middle != Right &&
                Actor != Left && Actor != Middle && Actor != Right &&
                (Side == GambleSide.Chef ? Bowl == 0 : Bowl is >= 1 and <= 3);
        }
    }
}
