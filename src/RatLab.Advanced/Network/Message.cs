using System.Runtime.InteropServices;
using Unity.Netcode;

namespace RatLab.Advanced;

// 每条对局消息依次是局次编号、种类和正文。频道名里带着插件版本，两端的这份名单总是一样，改顺序不影响兼容。
internal enum Message : byte
{
    // 房主发给客机。
    State = 1, Tasks, Numbers, Effect, Signal, Say, Refuse, Away, Gamble, Card,
    // 本人发给房主。
    Press, Send, Choice, Report, Exile, Ready, Care, Snare, Cage,
    // 抽纸请求带鼠身编号。没有进度或实物可同步时，房主反向发空正文通知飘纸。
    Paper,
    // 厨师发给房主，房主再转给被看见的侦察员。
    Sight,
    // 厨师请求踹机，房主只向厨师同步成功次数。
    Kick, KickCounts,
    // 鼠向房主报告割袋或餐巾操作。
    Kitchen = 24,
    // 手动破坏成功后，房主通知所有人在机关处播放短音。
    SabotageSound = 25,
    // 笼内自救只报开始、读满或松手，是否钻出由房主判。
    Slip = 26
}

internal enum SlipAction : byte { Start = 1, Try, Stop }

// 个人状态的线上写法。职业在各台电脑上的编号不同，线上只传散列。Frame.Job 只留下身体种类：鼠、厨师或幽灵。
[StructLayout(LayoutKind.Sequential, Pack = 1)]
internal struct StateMessage : INetworkSerializeByMemcpy
{
    public ulong Role;
    public Frame Frame;

    internal StateMessage(in Frame frame)
    {
        Role = frame.Job == Job.Chef ? RoleKeys.Of(frame.Style) : RoleKeys.Of(frame.Job);
        Frame = frame;
        if (frame.Job == Job.Chef)
            Frame.Style = ChefStyle.None;
        else if (frame.Job != Job.Ghost)
            Frame.Job = Job.None;
    }

    // 本机没装的职业当作没有职业，其余状态照常显示。
    internal readonly Frame Read()
    {
        var frame = Frame;
        if (frame.Job == Job.Chef)
            frame.Style = RoleKeys.Style(Role);
        else if (frame.Job != Job.Ghost)
            frame.Job = RoleKeys.Job(Role);
        return frame;
    }
}

// RolePress 的线上写法。
[StructLayout(LayoutKind.Sequential, Pack = 1)]
internal struct PressMessage : INetworkSerializeByMemcpy
{
    public ulong Role;
    public double At;
    public float X, Y, Z, Dx, Dy, Dz;
    public ulong TargetPlusOne;

    internal PressMessage(in RolePress press)
    {
        Role = press.Role;
        At = press.At;
        (X, Y, Z) = (press.Eye.x, press.Eye.y, press.Eye.z);
        (Dx, Dy, Dz) = (press.Aim.x, press.Aim.y, press.Aim.z);
        TargetPlusOne = press.TargetPlusOne;
    }

    internal readonly RolePress Read() => new(Role, At, new(X, Y, Z), new(Dx, Dy, Dz), TargetPlusOne);

    internal readonly bool Valid(double now) => At >= 0 && At <= now + .1d && now < At + 1d &&
        DuelState.Finite(X, Y, Z) && Dx * Dx + Dy * Dy + Dz * Dz is >= .999f and <= 1.001f;
}
