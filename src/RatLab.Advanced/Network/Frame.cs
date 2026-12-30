using System.Runtime.InteropServices;
using Unity.Netcode;

namespace RatLab.Advanced;

internal partial struct Frame : INetworkSerializeByMemcpy { }
internal partial struct Cast : INetworkSerializeByMemcpy { }
internal partial struct MoleView : INetworkSerializeByMemcpy { }
internal partial struct DuelRequest : INetworkSerializeByMemcpy { }
internal partial struct ExileReport : INetworkSerializeByMemcpy { }
internal partial struct TarotRequest : INetworkSerializeByMemcpy { }
internal partial struct TarotResult : INetworkSerializeByMemcpy { }
internal partial struct PuppetRequest : INetworkSerializeByMemcpy { }
internal partial struct GambleReady : INetworkSerializeByMemcpy { }
internal partial struct GambleNotice : INetworkSerializeByMemcpy { }
internal partial struct CareRequest : INetworkSerializeByMemcpy { }
internal partial struct SnareRequest : INetworkSerializeByMemcpy { }
internal partial struct CageReport : INetworkSerializeByMemcpy { }

// 纯任务局只传六个字段。保留阶段，含局次共 33 字节，与 29 字节警觉消息区分。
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
        Tuning = Tuning.Defaults,
        Style = ChefStyle.None,
        TrapMeters = -1,
        BreathWait = -1
    };
}
