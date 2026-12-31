using System.Collections.Generic;
using UnityEngine;

namespace RatLab.Advanced;

// 一次按键。所有职业共用这一种请求，职业用 Role.Key 认。
internal readonly struct RolePress
{
    internal RolePress(ulong role, double at, Vector3 eye, Vector3 aim, ulong targetPlusOne)
    {
        Role = role;
        At = at;
        Eye = eye;
        Aim = aim;
        TargetPlusOne = targetPlusOne;
    }

    internal readonly ulong Role;
    // 按下时的服务器时间。迟到的请求不能等冷却结束后才生效。
    internal readonly double At;
    internal readonly Vector3 Eye, Aim;
    // 选中对象的网络编号加一。0 是没选中，和现有的状态帧一样写法。
    internal readonly ulong TargetPlusOne;
}

// 一个职业本局锁定的数值，顺序同 Role.Numbers，都是除以 scale 之前的整数。没填冷却的厨师在末尾多一项通用冷却。
internal readonly struct RoleValues
{
    internal RoleValues(ulong role, int[] values)
    {
        Role = role;
        Values = values;
    }

    internal readonly ulong Role;
    internal readonly int[] Values;
}

/// <summary>
/// 运行底子要联机那边发的东西。局次编号由联机那边加，每条都走可靠有序通道。
/// 收件人就是本机时不走网络，直接调 <see cref="IRoleInbox"/> 的对应方法。
/// </summary>
internal interface IRoleWire
{
    // 本人发给房主。
    void Press(in RolePress press);
    void Send(ulong role, byte code, byte[] data);

    // 房主发给一个人。
    void Signal(ulong to, ulong role, ulong owner, byte code, byte[] data);
    void Say(ulong to, ulong role, string key);
    void Refuse(ulong to, ulong role, string key);

    // 房主发给全员，包括自己。数值每局只发一次，排在每人的首份状态帧之后、所有通知之前。
    void SignalAll(ulong role, ulong owner, byte code, byte[] data);
    void Numbers(IReadOnlyList<RoleValues> roles);
    void Away(ulong body, bool away);
}

/// <summary>
/// 联机那边收到以后调这里，由 RoleRuntime 实现。联机那边先核对局次、发件人和格式：
/// 数是有限的，<see cref="RolePress.Aim"/> 长度是 1，时刻不在未来也不太旧。职业编号认不认识由这里判断。
/// </summary>
internal interface IRoleInbox
{
    // 只在房主那边。sender 是发件人的联机编号。
    void OnPress(ulong sender, in RolePress press);
    void OnSend(ulong sender, ulong role, byte code, byte[] data);

    // 在收件人那边，房主自己也算。
    void OnSignal(ulong role, ulong owner, byte code, byte[] data);
    void OnSay(ulong role, string key);
    void OnRefuse(ulong role, string key);
    void OnNumbers(IReadOnlyList<RoleValues> roles);
    void OnAway(ulong body, bool away);
}
