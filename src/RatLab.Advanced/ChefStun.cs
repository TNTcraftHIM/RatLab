using RatLab.API;
using UnityEngine;

namespace RatLab.Advanced;

// 击退遇墙可提前停止，眩晕仍按这次命中的服务器时刻结束。普通禁抓不会触发眩晕。
internal static class ChefStun
{
    private static ChefController _chef;
    private static ulong _actor;
    private static double _start, _until;

    // 只在房主确认同一次抱持已成功挣脱后调用。原版放手同步与本包到达的次序不作假设。
    internal static void Escape(ChefController chef)
    {
        if (!chef || !chef.IsServer || !chef.IsSpawned || chef.HeldRat || Session.Epoch == 0)
            return;
        double now = chef.NetworkManager.ServerTime.Time;
        Apply(chef, now);
        Session.Emit(new Cast
        {
            Kind = EffectKind.Rush,
            Actor = chef.NetworkObjectId,
            Start = now,
            Yaw = RushRules.EscapeStun
        }, chef.OwnerClientId);
    }

    internal static void Apply(ChefController chef, double start)
    {
        // 同一击的原始时刻用于去重。服务器时钟略领先时，本地也最多锁住一秒。
        if (_chef == chef && _actor == chef.NetworkObjectId && start <= _start)
            return;
        _chef = chef;
        _actor = chef.NetworkObjectId;
        _start = start;
        _until = System.Math.Min(start, chef.NetworkManager.ServerTime.Time) + RushRules.StunSeconds;
        if (chef.IsServer)
            Capture.BlockGrabs(chef, Left(chef));
        if (chef.IsOwner)
        {
            // 放手同步可能比眩晕包晚到。只清本机尚未播放的拉扯，不重置房主的间隔和方向记录。
            Tug.Unbind();
            Bowling.CancelAim();
        }
    }

    internal static float Left(ChefController chef) =>
        _chef && chef == _chef && chef.IsSpawned && chef.NetworkObjectId == _actor && Session.Epoch != 0
            ? Mathf.Max(0, (float)(_until - chef.NetworkManager.ServerTime.Time)) : 0;

    internal static bool Active(ChefController chef) => Left(chef) > 0;

    internal static void Reset() => _chef = null;
}
