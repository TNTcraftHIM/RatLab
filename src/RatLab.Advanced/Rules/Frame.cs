using System.Runtime.InteropServices;

namespace RatLab.Advanced;

// 发送端和接收端用同一份布局。频道名带插件版本，增删字段不用兼容旧版，协议文档的字段表要跟着改。
internal enum Phase { Off, Match, Tasks }

[System.Flags]
internal enum TaskFeatures : byte
{
    None = 0, Cables = 1, Bottle = 2, Notes = 4, Phone = 8, CageCheck = 16,
    FastPoison = 32, PoisonTraps = 64,
    All = Cables | Bottle | Notes | Phone | CageCheck | FastPoison | PoisonTraps
}

internal enum CloakPhase : byte { None, Entering, Hidden, Leaving }

internal enum Cue { None, Windup, Heard, Miss, Detected, Quiet, FollowWindup, Rooted, Watched, MoleDown, Listening }

[StructLayout(LayoutKind.Sequential, Pack = 1)]
internal partial struct Frame
{
    public ulong Actor;
    // 鼠的技能增益或牧羊人本人收到的传送截止时间，均按服务器时钟。
    public double BoostUntil;
    public Phase Phase;
    public Job Job;
    public float EscapeLock;
    public float Wait;
    public float GripLock;
    // 普通技能是完整冷却时长，储备技能是收招后距离开始回充的剩余秒数。Wait 始终表示还要多久能发动。
    public float Cooldown;
    public Cue Cue;
    public int Sequence;
    public float X, Y, Z;
    public double CueUntil;
    // 职业局全员共用。0 表示无幽影，1 表示其身体网络编号为 0。
    public ulong WispActorPlusOne;
    public double HiddenUntil;
    // 屏息只写给当前厨师本人，身体编号由本帧直接取得。
    public readonly ulong HiddenActor => Job == Job.Chef && HiddenUntil > 0 ? Actor : 0;
    public float BreathWait, BreathCharge;
    public float Energy;
    public ChefStyle Style;
    public int Layout;
    // 同一次抱持中有效的嘲讽次数。每两次拉动一次，只有格斗家能跨组累计。
    public int Struggle;
    public float MoveWait;
    public int CageSite;
    public ulong CloakActor;
    public double CloakAt;
    public CloakPhase Cloak;
    public int TaskProgress;
    // 百变鼠下次轮换的服务器时间。普通身份为 0，Job 始终是当前实际职业。
    public double RotationAt;
    public byte CarryBoost;
    // 本体和替身的网络编号。替身可为鼠或实际持有的物品。仅两个编号同时为 0 表示未套身。
    public ulong PuppetActor, PuppetShell;
    public double GoalLockUntil;
    // 内鬼身份跟随玩家。0 表示没有内鬼，1 表示房主本人。
    public ulong MoleOwnerPlusOne;
    public double HuntUntil;
    // 界面显示实际在笼鼠数，效果在 HuntRules 内统一封顶。
    public byte HuntTier;
    // 保留旧字段位置。−1 关闭，0 健康，12 受伤。治疗进度另由 Trap 事件更新。
    public float TrapMeters;
    // 本局锁定的任务内容与职业局开关。
    public TaskFeatures Features;
    // 决斗双方与留在餐厅的玩家都需要原地、阶段与截止时刻。
    public DuelState Duel;
    // 只有这只鼠的拥有端进挑战，其余人仅显示餐厅里的暂离牌。
    public ExileState Exile;
    // 只发给枪手本人。召回原枪和持枪决斗各自计时，拿放枪只切换当前提示。
    public double GunRecallUntil;
    // 仅表示本人当前笼内的自然饥饿倍率。0 沿用原版，离体时仍以原身为准。
    public byte CageMultiplier;
}

// 仅保留给旧的练习/传输样例构造 RolePress。运行时不再走旧的 Plugin/Jobs 请求链。
[StructLayout(LayoutKind.Sequential, Pack = 1)]
internal struct PuppetRequest
{
    public ulong Actor, Target;
    public double At;
    public float X, Y, Z, Dx, Dy, Dz;

    public readonly bool Valid(double now) => Actor != Target &&
        At is >= 0 and < double.PositiveInfinity && now is >= 0 and < double.PositiveInfinity &&
        At <= now + .1d && now < At + 1d &&
        DuelState.Finite(X, Y, Z) && DuelState.Finite(Dx, Dy, Dz) && (Dx != 0 || Dy != 0 || Dz != 0);
}

// 同次伤势沿用开始时刻。自疗的按下、保持和松开只作用于本人，时机判定也可指向队友。
[StructLayout(LayoutKind.Sequential, Pack = 1)]
internal partial struct CareRequest
{
    public const byte StartAction = 1, Hold = 2, Stop = 3, Cue = 4, UntrapCue = 5;
    public ulong Actor, Target;
    public double Start;
    public byte Action, Detail;

    public readonly bool Valid => Start is >= 0 and < double.PositiveInfinity && Action switch
    {
        StartAction or Hold or Stop => Actor == Target && Detail == 0,
        Cue or UntrapCue => Detail <= 1,
        _ => false
    };
}

[StructLayout(LayoutKind.Sequential, Pack = 1)]
internal partial struct SnareRequest
{
    // 题号随 Cast.X 下发，取可由单精度精确表示的正整数。
    public const uint MaxTurn = 16777215;
    public ulong Actor;
    public uint Turn;
    public byte Direction;

    public readonly bool Valid => Turn is >= 1 and <= MaxTurn && Direction is >= 1 and <= 4;
}

[StructLayout(LayoutKind.Sequential, Pack = 1)]
internal partial struct CageReport
{
    public ulong Actor, Door;
    public byte Result;

    public readonly bool Valid => Actor != Door && Result is >= 1 and <= 3;
}

internal static class TrapSignal
{
    // Poison 跟在同一次受伤的通知后面：X 是剩余秒数，Y 为 1 表示停表，Z 是房主设的总秒数。
    internal const float Injury = 12f, Mark = -1f, Cry = -2f, Poison = -3f;
    internal const int Stunned = 1, Awake = 2, Done = 4;
}

internal enum EffectKind
{
    Rat = 1, Scarecrow, Swapped, Swapping, NoSwap, ThunderDrop, Breath, Echo,
    RecallStart, RecallLand, RecallBlocked, Tug = 12, Trap, Alert, ChefChoice, ShepherdJump, MoleMark, PoisonAlarm,
    Patrol, ExileFailed, NoCageSite, ExileReturned, Bowl, SnarePrompt, WardenEnd, WardenHold, Away, ExileRing, FighterStun
}

// 放逐者的圈以 Yaw 区分三件事。Lit 的 Start 是熄灭时刻，另两种是发生时刻。Empty 只发给厨师本人。
internal static class ExileRingSignal
{
    internal const float Lit = 0, Taken = 1, Empty = 2;
}

// Tug 仅发给抱鼠的厨师。Actor 是被抱鼠，Start 是拉动时刻，X 为左右方向（−1 或 1）。
// 魔术师换位的 Actor 是对方。牧羊人落点只发给本人，Actor 是厨师，Start 是报点窗口截止。
// ShepherdJump 的 Yaw 是落地朝向。-1 表示暂无可用落点，XYZ 此时必须全为零。
// MoleMark 仅发给报点者，Start 是结果截止时间。Yaw=0 是目标及其快照，Yaw=1 是本人未命中。
// PoisonAlarm 仅发给厨师，Actor 是厨师身体，Start 和坐标记录拿取毒饵的时刻与位置。
// 放逐结果只发给原厨师。Actor 是原厨师身体，Start 为结算时刻。
// ExileFailed 带原回场点，ExileReturned 表示通关，XYZ 和 Yaw 全为零。
// NoCageSite 只发给搬笼的厨师。Actor 是厨师身体，Start 为房主判定无空位的时刻，不含位置。
// Bowl 的 Actor 是真碗的网络编号。Start 为施放时刻，XYZ 与 Yaw 给出分身起点及朝向。
// Trap 以 Yaw 区分夹口、受伤、痛叫和解除。受伤时 XYZ 依次为治疗比例、状态和秒数。
// SnarePrompt 只发给受困鼠。Start 为脱夹截止时间，XYZ 为题号、方向和进度，全零清题。
// WardenEnd 指原厨师，WardenHold 指被扣鼠身，Start 都沿用本次机器厨师的放置时刻。
// Away 广播猜碗两人的原位和朝向，Start 是最晚回来的时刻，0 表示已经回来。选碗和题面仍只发给本人。
// ExileRing 的 Actor 是放圈的厨师，XYZ 是圆心。圈的大小各端按同步的房规自己算。
// Patrol 的 Actor 和 Start 沿用放置事件，只同步机器厨师的位置和朝向。RecallStart 带停步姿态和读条截止时间。
[StructLayout(LayoutKind.Sequential, Pack = 1)]
internal partial struct Cast
{
    public EffectKind Kind;
    public ulong Actor;
    public double Start;
    public float X, Y, Z, Yaw;

    public readonly bool ValidTug => Kind == EffectKind.Tug && Start is >= 0 and < double.PositiveInfinity &&
        X is -1 or 1 && Y == 0 && Z == 0 && Yaw == 0;
}
