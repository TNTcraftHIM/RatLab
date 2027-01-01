using System.Runtime.InteropServices;
using Unity.Netcode;

namespace RatLab.Advanced;

internal partial struct Frame : INetworkSerializeByMemcpy { }
internal partial struct Tuning : INetworkSerializeByMemcpy { }
internal partial struct Cast : INetworkSerializeByMemcpy { }
internal partial struct MoleView : INetworkSerializeByMemcpy { }
internal partial struct ExileReport : INetworkSerializeByMemcpy { }
internal partial struct TarotResult : INetworkSerializeByMemcpy { }
internal partial struct GambleReady : INetworkSerializeByMemcpy { }
internal partial struct GambleNotice : INetworkSerializeByMemcpy { }
internal partial struct CareRequest : INetworkSerializeByMemcpy { }
internal partial struct SnareRequest : INetworkSerializeByMemcpy { }
internal partial struct CageReport : INetworkSerializeByMemcpy { }

[StructLayout(LayoutKind.Sequential, Pack = 1)]
internal struct PaperRequest : INetworkSerializeByMemcpy
{
    public ulong Actor;
}

// 开始和完成时传目标网络编号加一与单位视线。纸架没有网络编号，用 0。
[StructLayout(LayoutKind.Sequential, Pack = 1)]
internal struct KickRequest : INetworkSerializeByMemcpy
{
    public byte Action;
    public ulong Target;
    public float X, Y, Z;

    public readonly bool Valid => Action switch
    {
        1 or 3 => X * X + Y * Y + Z * Z is >= .999f and <= 1.001f,
        2 => Target == 0 && X == 0 && Y == 0 && Z == 0,
        _ => false
    };
}

[StructLayout(LayoutKind.Sequential, Pack = 1)]
internal struct KickCounts : INetworkSerializeByMemcpy
{
    public byte Bell, Computer, Paper;
}

// 纯任务局只传这六个字段。
[StructLayout(LayoutKind.Sequential, Pack = 1)]
internal struct TaskFrame : INetworkSerializeByMemcpy
{
    public Phase Phase;
    public ulong Actor;
    public int Layout;
    public int TaskProgress;
    public double GoalLockUntil;
    public TaskFeatures Features;

    public readonly Frame Expand() => new()
    {
        Phase = Phase,
        Actor = Actor,
        Layout = Layout,
        TaskProgress = TaskProgress,
        GoalLockUntil = GoalLockUntil,
        Features = Features,
        Style = ChefStyle.None,
        TrapMeters = -1
    };
}
