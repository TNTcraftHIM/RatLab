using System;
using RatLab.API;
using UnityEngine;

namespace RatLab.Advanced;

// 格斗家挣脱或萨满落雷后，厨师短暂不能动。它与“不能再次被抓”的保护时间分开，
// 但共用同一时刻，避免不同端各自开始计时。
internal static class ChefStun
{
    private static ChefController _chef;
    private static ulong _actor;
    private static double _until;

    /// <summary>正中那句话的词条，写明是谁让厨师动不了。</summary>
    internal static string Reason { get; private set; }
    internal static float Duration { get; private set; }

    internal static void Apply(ChefController chef, double start, float duration, string reason)
    {
        if (!chef || !chef.IsSpawned || Session.Epoch == 0)
            return;
        _chef = chef;
        _actor = chef.NetworkObjectId;
        double now = chef.NetworkManager.ServerTime.Time;
        _until = Math.Min(start, now) + duration;
        Reason = reason;
        Duration = duration;
        if (chef.IsServer)
            Capture.BlockGrabs(chef, duration);
    }

    internal static bool Active(ChefController chef) => Left(chef) > 0;

    internal static float Left(ChefController chef) =>
        _chef && chef == _chef && chef.IsSpawned && chef.NetworkObjectId == _actor && Session.Epoch != 0
            ? Mathf.Max(0, (float)(_until - chef.NetworkManager.ServerTime.Time)) : 0;

    internal static void Reset()
    {
        _chef = null;
        _actor = 0;
        _until = 0;
        Duration = 0;
    }
}
