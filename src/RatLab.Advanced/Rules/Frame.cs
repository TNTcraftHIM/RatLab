using System.Runtime.InteropServices;

namespace RatLab.Advanced;

// 同一代协议的发送端和接收端共享布局。增删字段须同步更新频道版本和长度测试。
internal enum Phase { Off, Lobby, Match }

internal enum Cue { None, Windup, Heard, Miss, Detected, Quiet }

[StructLayout(LayoutKind.Sequential, Pack = 1)]
internal partial struct Frame
{
    public ulong Actor;
    public double BoostUntil;
    public Phase Phase;
    public Job Job;
    public int Confirmed;
    public int Players;
    public float EscapeLock;
    public float Wait;
    public float GripLock;
    public float Cooldown;
    public Assignment Mode;
    public Cue Cue;
    public int Sequence;
    public float X, Y, Z;
    public double CueUntil;
    public ulong HiddenActor;
    public double HiddenUntil;
    public float BreathWait, BreathCharge;
    public double StormUntil;
    public float Energy;
    public ChefStyle Style;
    public int Layout;
    public int Struggle;
    public float MoveWait;
    public int CageSite;
    public ulong HuntTarget;
    public double HuntUntil;
    public int HuntPhase;
    public ulong BaitItem;
    public double BaitUntil;
    public float BaitWait;
}

internal enum EffectKind { Rat = 1, Scarecrow, Swapped, Swapping, NoSwap }

// 场景效果广播，换位提示单发。换位时 Actor 指对方，只在接收端读取显示名。
[StructLayout(LayoutKind.Sequential, Pack = 1)]
internal partial struct Cast
{
    public EffectKind Kind;
    public ulong Actor;
    public double Start;
    public float X, Y, Z, Yaw;
}
