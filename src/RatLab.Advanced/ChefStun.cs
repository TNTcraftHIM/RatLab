using System;
using RatLab.API;
using UnityEngine;

namespace RatLab.Advanced;

// 格斗家成功挣脱后的短暂硬直。它与“不能再次被抓”的保护时间分开，
// 但共用同一时刻，避免不同端各自开始计时。
internal static class ChefStun
{
    private static ChefController _chef;
    private static ulong _actor;
    private static double _until;

    internal static void Apply(ChefController chef, double start)
    {
        if (!chef || !chef.IsSpawned || Session.Epoch == 0)
            return;
        _chef = chef;
        _actor = chef.NetworkObjectId;
        double now = chef.NetworkManager.ServerTime.Time;
        float duration = Fighter.StunSeconds;
        _until = Math.Min(start, now) + duration;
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
    }
}
