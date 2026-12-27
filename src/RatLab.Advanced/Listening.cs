using System.Collections.Generic;
using UnityEngine;

namespace RatLab.Advanced;

/// <summary>发出预警时冻结位置和候选名单，结束时只给厨师一次快照。</summary>
internal static class Listening
{
    private static readonly HashSet<ulong> Warned = new();
    private static Listen _clock = new();
    private static Vector3 _origin, _mark;
    private static ulong? _hit;
    private static double _expires;

    public static void Reset()
    {
        Warned.Clear();
        _clock = new Listen();
        _hit = null;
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
        var style = Session.Members.Chef(chef.OwnerClientId);
        bool listen = style == ChefStyle.Listen;
        if (style == ChefStyle.Hunt && (_clock.Pending || _clock.Remaining(Time.time) > 0 || !Hunt.Begin(chef)))
            return false;
        if (!_clock.TryBegin(Time.time, !chef.IsHoldingItem, CageDistance(chef), listen))
            return false;

        _origin = chef.CharacterController.transform.position;
        Stealth.Break();
        if (!listen)
        {
            _expires = 0;
            if (style == ChefStyle.Scarecrow)
                FieldEffects.Scarecrow(chef);
            return true;
        }
        _expires = chef.NetworkManager.ServerTime.Time + Listen.Windup;
        _hit = null;
        Warned.Clear();
        foreach (var rat in GameManager.instance.RatControllers)
        {
            if (Free(rat) && Vector3.Distance(_origin, rat.CharacterController.transform.position) <= Listen.Radius)
                Warned.Add(rat.NetworkObjectId);
        }
        return true;
    }

    public static bool Resolve()
    {
        if (!_clock.TryResolve(Time.time))
            return false;

        var game = GameManager.instance;
        float nearest = float.PositiveInfinity;
        foreach (var rat in game.RatControllers)
        {
            if (!rat || !Warned.Contains(rat.NetworkObjectId) || !Free(rat))
                continue;
            Vector3 point = rat.CharacterController.transform.position;
            float distance = (point - _origin).sqrMagnitude;
            var velocity = rat.SyncedVelocity.Value;
            velocity.y = 0;
            if (distance >= nearest || !Listen.Audible(distance, velocity.sqrMagnitude, true))
                continue;
            nearest = distance;
            _hit = rat.NetworkObjectId;
            _mark = point;
        }
        _expires = game.NetworkManager.ServerTime.Time + Listen.MarkerSeconds;
        return true;
    }

    public static void Write(PlayerController player, ref Frame frame)
    {
        bool chef = player is ChefController;
        if (chef)
        {
            frame.Wait = _clock.Remaining(Time.time);
            frame.Cooldown = Listen.Cooldown;
        }
        if (_clock.Sequence == 0 || _expires <= player.NetworkManager.ServerTime.Time ||
            (!chef && !Warned.Contains(player.NetworkObjectId)))
            return;

        frame.Sequence = _clock.Sequence;
        frame.CueUntil = _expires;
        if (_clock.Pending)
            frame.Cue = Cue.Windup;
        else if (!chef)
            frame.Cue = _hit == player.NetworkObjectId ? Cue.Detected : Cue.Quiet;
        else if (!_hit.HasValue)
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
