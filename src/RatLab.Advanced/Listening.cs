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
    private static double _expires;

    public static void Reset(int rats = 1)
    {
        Warned.Clear();
        Detected.Clear();
        _clock = new Listen(rats);
        _expires = 0;
    }

    private static bool Free(RatController rat) =>
        rat && rat.IsSpawned && !rat.IsStunnedOrDead() && !rat.IsHeldByChef &&
        !rat.EnteredObject && !rat.IsInCage() && !rat.GetCurrentTeleport();

    public static float CageDistance(ChefController chef)
    {
        var cage = GameManager.instance.RatCage;
        return cage ? Vector3.Distance(chef.CharacterController.transform.position, cage.transform.position) : 0f;
    }

    public static bool Begin(ChefController chef)
    {
        if (!chef || !chef.IsSpawned)
            return false;
        var style = Jobs.Style(chef.OwnerClientId);
        if (style == ChefStyle.None)
            return false;
        if (style == ChefStyle.Scarecrow && FieldEffects.DecoyFor(chef.NetworkObjectId))
            return Recall.Begin(chef);
        if (style == ChefStyle.Hunt)
        {
            if (!_clock.CanBegin(Time.time, !chef.IsHoldingItem) || !Hunt.Begin(chef))
                return false;
            Stealth.Break(chef);
            return true;
        }
        if (!_clock.TryBegin(Time.time, !chef.IsHoldingItem, style == ChefStyle.Listen))
            return false;

        Stealth.Break(chef);
        if (style == ChefStyle.Scarecrow)
        {
            FieldEffects.Scarecrow(chef);
            return true;
        }
        _listener = chef.OwnerClientId;
        _expires = chef.NetworkManager.ServerTime.Time + Listen.Windup;
        Detected.Clear();
        Warned.Clear();
        foreach (var rat in GameManager.instance.RatControllers)
        {
            if (Free(rat))
                Warned.Add(rat.NetworkObjectId);
        }
        return true;
    }

    // 追猎只有在连续瞄准成功的那一帧才消耗主技。
    internal static void HuntLocked() => _clock.TryBegin(Time.time, true, listen: false);

    public static bool Resolve()
    {
        if (!_clock.TryResolve(Time.time))
            return false;

        var game = GameManager.instance;
        _expires = game.NetworkManager.ServerTime.Time + Listen.MarkerSeconds;
        foreach (var rat in game.RatControllers)
        {
            if (!Free(rat) || !Warned.Contains(rat.NetworkObjectId))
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
                    Start = _expires,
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
        if (chef)
        {
            frame.Wait = _clock.Remaining(Time.time);
            frame.Cooldown = _clock.Cooldown;
            if (player.OwnerClientId != _listener)
                return;
        }
        if (_expires <= player.NetworkManager.ServerTime.Time ||
            (!chef && !Warned.Contains(player.NetworkObjectId)))
            return;

        frame.Sequence = _clock.Sequence;
        frame.CueUntil = _expires;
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
