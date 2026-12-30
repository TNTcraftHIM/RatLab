using System.Runtime.InteropServices;

namespace RatLab.Advanced;

internal enum DuelPhase : byte { None, Active, Won, Lost, Cancelled }

// 房主将同一对身体、枪和出发地点写给所有人。网络编号 0 有效，是否在场只看 Phase。
[StructLayout(LayoutKind.Sequential, Pack = 1)]
internal struct DuelState
{
    internal static int Seconds => Tuning.Current.DuelSeconds;
    internal static byte Shots => Tuning.Current.DuelShots;
    internal static double StunSeconds => Tuning.Current.DuelStunTenths / 10d;
    internal const float RatSpeed = 3f;
    internal const double ResultSeconds = 1.25;

    public DuelPhase Phase;
    public ulong Chef, Rat, Gun;
    // 服务器时间。Active 到点结束，结果立即回场。Lost 持续到解晕，胜利和取消只留短提示。
    public double Until;
    public float ChefX, ChefY, ChefZ, ChefYaw, RatX, RatY, RatZ, RatYaw;
    public byte Ammo;

    public readonly bool Empty => Phase == DuelPhase.None && Chef == 0 && Rat == 0 && Gun == 0 && Until == 0 &&
        ChefX == 0 && ChefY == 0 && ChefZ == 0 && ChefYaw == 0 && RatX == 0 && RatY == 0 && RatZ == 0 &&
        RatYaw == 0 && Ammo == 0;

    public readonly bool Valid => ValidFor(Shots);

    // 收到首帧时本机还没有应用房主的参数。校验余弹必须用同一帧的上限。
    internal readonly bool ValidFor(byte shots) => Phase == DuelPhase.None ? Empty :
        Phase is >= DuelPhase.Active and <= DuelPhase.Cancelled && Chef != Rat && Gun != Chef && Gun != Rat &&
        Until is > 0 and < double.PositiveInfinity && Ammo <= shots && (Phase != DuelPhase.Active || Ammo > 0) &&
        Finite(ChefX, ChefY, ChefZ) && Finite(RatX, RatY, RatZ) &&
        ChefYaw is >= -360 and <= 360 && RatYaw is >= -360 and <= 360;

    internal static bool Finite(float x, float y, float z) =>
        x is > float.NegativeInfinity and < float.PositiveInfinity &&
        y is > float.NegativeInfinity and < float.PositiveInfinity &&
        z is > float.NegativeInfinity and < float.PositiveInfinity;
}

// Shot = 0 请求挑战 Target 身体。开火时 Target 是当前枪，Shot 是扣弹前的余量。
// 发起人取自连接，射线与命中由房主复核。
[StructLayout(LayoutKind.Sequential, Pack = 1)]
internal partial struct DuelRequest
{
    public ulong Target;
    public float X, Y, Z, Dx, Dy, Dz;
    public byte Shot;
    // 同一把枪可参加多次决斗。房主用本场的截止时间排除上一场迟到的开火请求。
    public double Until;

    public readonly bool Valid => Shot <= DuelState.Shots && DuelState.Finite(X, Y, Z) &&
        (Shot == 0 ? Until == 0 : Until is > 0 and < double.PositiveInfinity) &&
        Dx * Dx + Dy * Dy + Dz * Dz is >= .999f and <= 1.001f;
}
