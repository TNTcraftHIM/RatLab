using System;

namespace RatLab.API;

// 职业代码读写本局状态只经过这三个接口，由 RatLab.Advanced 的 Roles 目录实现。
// API 里不放玩法，也不知道是谁在运行职业。
internal interface IRoleWords
{
    float Number(RoleNumber number);
    void Say(string key);
}

// RoleLogic 的另一头，只在房主那边。
internal interface IRoleHost : IRoleWords
{
    PlayerController Player { get; }
    bool Active { get; }
    float Left { get; set; }
    float Wait { get; set; }
    float Cooldown { get; }
    void Stop();
    void Occupy(PlayerController player);
    void Release(PlayerController player);
    void Refuse(string key);
    void SignalSelf(byte code, byte[] data);
    void SignalTo(PlayerController player, byte code, byte[] data);
    void SignalAll(byte code, byte[] data);
}

// RoleView 的另一头，只在本人那边。
internal interface IRoleSeat : IRoleWords
{
    PlayerController Player { get; }
    bool Active { get; }
    float Left { get; }
    float Wait { get; }
    void Send(byte code, byte[] data);
    PlayerController Nearest(float degrees, float metres, Func<PlayerController, bool> fits);
}
