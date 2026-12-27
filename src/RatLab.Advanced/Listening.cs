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
            if (!Listen.Audible(velocity.x, velocity.z) || !Detected.Add(rat.NetworkObjectId))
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
        if (_clock.Until <= player.NetworkManager.ServerTime.Time ||
            (chef ? player.OwnerClientId != _listener : !Warned.Contains(player.NetworkObjectId)))
            return;

        frame.Sequence = _clock.Sequence;
        frame.CueUntil = _clock.Until;
        if (_clock.Pending)
            frame.Cue = Cue.Windup;
        else if (!chef)
            frame.Cue = Detected.Contains(player.NetworkObjectId) ? Cue.Detected : Cue.Quiet;
        else if (Detected.Count == 0)
            frame.Cue = Cue.Miss;
        else
        {
            frame.Cue = Cue.Heard;
            frame.X = _mark.x;
            frame.Y = _mark.y;
            frame.Z = _mark.z;
        }
    }
}
