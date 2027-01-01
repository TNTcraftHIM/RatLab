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
