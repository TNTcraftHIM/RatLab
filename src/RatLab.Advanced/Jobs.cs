using System.Collections.Generic;
using RatLab.API;
using UnityEngine;

namespace RatLab.Advanced;

/// <summary>房主锁定本局职业，瞬发技按时间恢复，持续技消耗本人储备。</summary>
internal static class Jobs
{
    private static Cooldowns _cooldowns;
    private static readonly Dictionary<ulong, Reservoir> Energy = new();
    private static Dictionary<ulong, Job> _assigned = new();
    private static float _recallAfter;

    public static void Start(IReadOnlyList<ulong> rats, Assignment mode)
    {
        Projection.End(false);
        Listening.Reset();
        Stealth.Reset();
        Powers.Reset();
        _assigned = JobDraw.Distribute(rats, mode, Session.Members.Choice, max => Random.Range(0, max));
        Energy.Clear();
        foreach (var pair in _assigned)
        {
            if (pair.Value == Job.Scout)
                Energy[pair.Key] = Reservoir.Scout();
            if (pair.Value == Job.Medium)
                Energy[pair.Key] = Reservoir.Spirit();
        }
        _cooldowns = new Cooldowns();
    }

    public static bool Use(RatController rat)
    {
        ulong id = rat.OwnerClientId;
        if (!_assigned.TryGetValue(id, out var job) || rat.ControllingClientIdVar.Value != id)
            return false;
        if (Energy.TryGetValue(id, out var energy))
        {
            if (energy.Active)
                return job == Job.Scout && energy.End(Time.time);
            if (!energy.CanStart(Time.time) || !Free(rat))
                return false;
            if (job == Job.Medium)
            {
                if (!Projection.TryLeave(rat))
                    return false;
                // The same F press can still be visible after switching to the ghost.
                _recallAfter = Time.time + .3f;
            }
            return energy.Begin(Time.time);
        }
        return _cooldowns.TryUse(job, id, rat.NetworkObjectId, rat.NetworkManager.ServerTime.Time, () => job switch
        {
            Job.Fighter => Escape(rat),
            Job.Trickster => Trick(rat),
            Job.Shaman => Free(rat) && Powers.TryThunder(rat),
            _ => false
        });
    }

    public static bool Return(ulong id)
    {
        if (Time.time < _recallAfter ||
            !Energy.TryGetValue(id, out var energy) || !energy.Active || energy.Expired(Time.time))
            return false;
        return Projection.TryReturn(id) && energy.End(Time.time);
    }

    public static bool Tick()
    {
        bool changed = Stealth.Tick();
        changed |= Listening.Resolve();
        foreach (var pair in Energy)
        {
            var energy = pair.Value;
            if (!energy.Active)
                continue;
            bool expired = energy.Expired(Time.time);
            if (_assigned[pair.Key] == Job.Medium)
            {
                if (!expired && Projection.Spirit && Projection.Body.RatStateVar.Value != RatController.RatState.Dead)
                    continue;
                Projection.End(expired);
            }
            else
            {
                var player = GameManager.instance.GetControlledPlayerControllerForClient(pair.Key);
                if (!expired && player is RatController rat && rat.IsSpawned && !rat.IsStunnedOrDead() && !rat.IsHeldByChef)
                    continue;
            }
            changed |= energy.End(Time.time);
        }
        return changed;
    }

    // 同一位厨师在挣脱后短暂免疫。复用禁抓结束时间，免疫期间仍可正常抓鼠。
    private static float EscapeLock(ulong chefId) =>
        Capture.BlockSecondsLeft(chefId, Balance.EscapeImmunitySeconds - Balance.GrabLockSeconds);

    private static bool Escape(RatController rat)
    {
        var cage = GameManager.instance.RatCage;
        if (!cage || !rat.HeldByVar.Value.TryGet(out ChefController chef) || EscapeLock(chef.OwnerClientId) > 0)
            return false;
        float distance = Vector3.Distance(rat.CharacterController.transform.position, cage.transform.position);
        return Balance.CanEscape(distance) &&
            Capture.TryEscape(rat, Balance.GrabLockSeconds, Balance.ProtectionSeconds);
    }

    private static bool Free(RatController rat) =>
        !rat.IsHeldByChef && !rat.EnteredObject && !rat.IsInCage() && !rat.GetCurrentTeleport();

    private static bool Trick(RatController rat)
    {
        if (!rat.IsSprinting || rat.SprintAmountVar.Value <= 0f || rat.HeldObject || !Free(rat))
            return false;
        var game = GameManager.instance;
        var points = new List<Vector3>();
        foreach (var spawn in Object.FindObjectsByType<CageSpawn>(FindObjectsSortMode.None))
        {
            var point = spawn.transform.position;
            if (Vector3.Distance(point, rat.CharacterController.transform.position) < 4f)
                continue;
            if (game.RatControllers.Exists(other => other && other.IsSpawned
                && other.RatStateVar.Value != RatController.RatState.Dead
                && Vector3.Distance(point, other.CharacterController.transform.position) < 2f))
                continue;
            points.Add(point);
        }
        if (points.Count > 0)
            game.ShowAlertClientRpc(points[Random.Range(0, points.Count)]);
        return true;
    }

    public static Frame State(PlayerController player)
    {
        ulong id = player.OwnerClientId;
        var result = new Frame { Phase = Phase.Match, Actor = player.NetworkObjectId, StormUntil = Powers.StormUntil };
        if (player is ChefController)
        {
            result.Job = Job.Chef;
            result.GripLock = Capture.BlockSecondsLeft(id);
            result.EscapeLock = EscapeLock(id);
        }
        else if (player is RatController || player == Projection.Spirit)
        {
            if (!_assigned.TryGetValue(id, out result.Job))
                return result;
            if (Energy.TryGetValue(id, out var energy))
            {
                result.Energy = energy.Left(Time.time);
                result.Wait = energy.Wait(Time.time);
                if (energy.Active)
                    result.BoostUntil = player.NetworkManager.ServerTime.Time + result.Energy;
            }
            else
            {
                result.Cooldown = Cooldowns.Duration(result.Job);
                result.Wait = _cooldowns.Wait(result.Job, id, player.NetworkManager.ServerTime.Time);
                if (result.Job == Job.Trickster)
                    result.BoostUntil = _cooldowns.BoostUntil(id, player.NetworkObjectId);
                if (result.Job == Job.Fighter && ((RatController)player).HeldByVar.Value.TryGet(out ChefController chef))
                    result.EscapeLock = EscapeLock(chef.OwnerClientId);
            }
        }
        else
            result.Job = Job.Ghost;

        Stealth.Write(ref result);
        Listening.Write(player, ref result);
        return result;
    }
}
