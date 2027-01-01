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

// 长按完成时只发一次，带上该任务此前成功回退的次数。目标为网络编号加一，纸架用 0。
[StructLayout(LayoutKind.Sequential, Pack = 1)]
internal struct KickRequest : INetworkSerializeByMemcpy
{
    public byte Previous;
    public ulong Target;
    public float X, Y, Z;

    public readonly bool Valid => X * X + Y * Y + Z * Z is >= .999f and <= 1.001f;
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

// 割袋用四只面粉袋的固定序号，餐巾用桌烛或纸团的网络编号。两者都带按下时的鼠身和口中物。
[StructLayout(LayoutKind.Sequential, Pack = 1)]
internal struct KitchenRequest : INetworkSerializeByMemcpy
{
    public byte Action;
    public ulong Actor, Target, Held;

    public readonly bool Valid => Action == 1 && Target < 4 || Action == 2;
}
