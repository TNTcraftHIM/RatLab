using System.Collections.Generic;
using UnityEngine;

namespace RatLab.Advanced;

/// <summary>全图预警时锁定自由鼠名单，结算时只向敲锅者发送每只命中鼠的位置快照。</summary>
internal static class Listening
{
    private static readonly HashSet<ulong> Warned = new();
    private static readonly HashSet<ulong> Detected = new();
    private static Listen _clock = new();
    private static ulong _listener;
    private static Vector3 _mark;
    public static bool Repeated => _clock.Follow;

    public static void Reset()
    {
        Warned.Clear();
        Detected.Clear();
        _clock = new Listen();
    }

    public static bool Begin(ChefController chef)
    {
        if (!_clock.TryBegin(chef.NetworkManager.ServerTime.Time))
            return false;

        _listener = chef.OwnerClientId;
        Detected.Clear();
        Warned.Clear();
        foreach (var rat in GameManager.instance.RatControllers)
        {
            if (RatStatus.CanLocate(rat))
                Warned.Add(rat.NetworkObjectId);
        }
        return true;
    }

    public static bool Follow(ChefController chef, double now)
    {
        if (chef.OwnerClientId != _listener || chef.IsHoldingItem || Detected.Count == 0 ||
            !_clock.TryBegin(now, true))
            return false;

        // 追加只检查第一声留下的身体。结算时能否被探测由原版当前状态决定。
        Warned.Clear();
        Warned.UnionWith(Detected);
        Detected.Clear();
        return true;
    }

    public static bool Resolve()
    {
        var game = GameManager.instance;
        if (!_clock.TryResolve(game.NetworkManager.ServerTime.Time))
            return false;

        foreach (var rat in game.RatControllers)
        {
            if (!RatStatus.CanLocate(rat) || !Warned.Contains(rat.NetworkObjectId))
                continue;
            var velocity = rat.SyncedVelocity.Value;
            if ((!_clock.Follow && !Listen.Audible(velocity.x, velocity.z)) || !Detected.Add(rat.NetworkObjectId))
                continue;

            // 首个标记随个人状态刷新，其余标记只在结算时单发一次，共用到期时间。
            Vector3 point = rat.CharacterController.transform.position;
            if (Detected.Count == 1)
                _mark = point;
            else
                Session.Emit(new Cast
                {
                    Kind = EffectKind.Echo,
                    Actor = rat.NetworkObjectId,
                    Start = _clock.Until,
                    X = point.x,
                    Y = point.y,
                    Z = point.z
                }, _listener);
        }
        return true;
    }

    public static void Write(PlayerController player, ref Frame frame)
    {
        bool chef = player is ChefController;
        if (chef ? player.OwnerClientId != _listener : !Warned.Contains(player.NetworkObjectId))
            return;

        bool hit = chef ? Detected.Count > 0 : Detected.Contains(player.NetworkObjectId);
        double until = _clock.Until;
        if (!_clock.Pending && hit)
        {
            if (!_clock.Follow)
                until = _clock.FollowUntil;
            else if (!chef)
                until = _clock.RootUntil;
        }
        if (until <= player.NetworkManager.ServerTime.Time)
            return;

        frame.Sequence = _clock.Sequence;
        frame.CueUntil = until;
        if (_clock.Pending)
            frame.Cue = _clock.Follow ? Cue.FollowWindup : Cue.Windup;
        else if (!hit)
            frame.Cue = chef ? Cue.Miss : Cue.Quiet;
        else
        {
            frame.Cue = _clock.Follow ? Cue.Rooted : chef ? Cue.Heard : Cue.Detected;
            if (chef)
            {
                frame.X = _mark.x;
                frame.Y = _mark.y;
                frame.Z = _mark.z;
            }
        }
    }
}
