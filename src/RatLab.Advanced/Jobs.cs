using System.Collections.Generic;
using RatLab.API;
using UnityEngine;

namespace RatLab.Advanced;

/// <summary>房主锁定本局职业，瞬发技按时间恢复，持续技消耗本人储备。</summary>
internal static class Jobs
{
    private static Cooldowns _cooldowns;
    private static readonly Dictionary<ulong, Struggle> Grips = new();
    private static readonly Dictionary<ulong, Reservoir> Energy = new();
    private static Dictionary<ulong, Job> _assigned = new();
    private static Dictionary<ulong, ChefStyle> _styles = new();
    private static float _recallAfter;

    public static ChefStyle Style(ulong id) => _styles[id];

    public static void Start(Dictionary<ulong, Job> assigned, Dictionary<ulong, ChefStyle> styles, int layout = 0)
    {
        FieldEffects.Clear();
        Restaurant.Apply(layout);
        Restaurant.PlaceRing();
        Projection.End(false);
        Listening.Reset();
        Stealth.Reset();
        Powers.Reset();
        Bait.Reset();
        Hunt.Reset();
        _assigned = assigned;
        _styles = styles;
        Energy.Clear();
        foreach (var pair in _assigned)
        {
            if (pair.Value == Job.Scout)
                Energy[pair.Key] = Reservoir.Scout();
            if (pair.Value == Job.Medium)
                Energy[pair.Key] = Reservoir.Spirit();
        }
        _cooldowns = new Cooldowns();
        Grips.Clear();
        CageMove.Reset();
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
        bool intercept = job == Job.Fighter && !rat.IsHeldByChef;
        if (job == Job.Fighter && rat.IsHeldByChef)
            return Strain(rat);
        return _cooldowns.TryUse(job, id, rat.NetworkObjectId, rat.NetworkManager.ServerTime.Time, () => job switch
        {
            Job.Fighter => Free(rat) && !rat.HeldObject && Intercept.Try(rat),
            Job.Trickster => Free(rat) && !rat.HeldObject && FieldEffects.TryDecoy(rat),
            Job.Magician => Swap.Try(rat),
            Job.Shaman => Free(rat) && Powers.TryThunder(rat),
            _ => false
        }, intercept);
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
        changed |= Hunt.Tick();
        changed |= Bait.Tick();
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
    internal static float EscapeLock(ulong chefId) =>
        Capture.BlockSecondsLeft(chefId, Balance.EscapeImmunitySeconds - Balance.GrabLockSeconds);

    private static bool Strain(RatController rat)
    {
        var id = rat.OwnerClientId;
        double now = rat.NetworkManager.ServerTime.Time;
        var cage = GameManager.instance.RatCage;
        if (!cage || _cooldowns.Wait(Job.Fighter, id, now) > 0 ||
            !rat.HeldByVar.Value.TryGet(out ChefController chef) || EscapeLock(chef.OwnerClientId) > 0 ||
            !rat.GetComponentInChildren<RatPickupInteractable>().CanDropVar.Value ||
            !Balance.CanEscape(Vector3.Distance(rat.CharacterController.transform.position, cage.transform.position)))
        {
            Grips.Remove(id);
            return false;
        }
        if (!Grips.TryGetValue(id, out var grip))
            Grips[id] = grip = new Struggle();
        if (!grip.Press(chef.NetworkObjectId, now))
            return false;
        if (grip.Count(chef.NetworkObjectId, now) < Struggle.Required)
            return true;
        Grips.Remove(id);
        return _cooldowns.TryUse(Job.Fighter, id, rat.NetworkObjectId, now, () =>
            Capture.TryEscape(rat, Balance.GrabLockSeconds, Balance.ProtectionSeconds));
    }

    private static bool Free(RatController rat) =>
        !rat.IsHeldByChef && !rat.EnteredObject && !rat.IsInCage() && !rat.GetCurrentTeleport();

    public static Frame State(PlayerController player)
    {
        ulong id = player.OwnerClientId;
        var result = new Frame { Phase = Phase.Match, Actor = player.NetworkObjectId, StormUntil = Powers.StormUntil, Layout = Restaurant.Layout };
        result.MoveWait = CageMove.Remaining;
        result.CageSite = CageMove.LastSite;
        if (player is ChefController)
        {
            result.Job = Job.Chef;
            result.Style = Style(id);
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
                result.Cooldown = _cooldowns.Total(result.Job, id);
                result.Wait = _cooldowns.Wait(result.Job, id, player.NetworkManager.ServerTime.Time);
                if (result.Job == Job.Trickster)
                    result.BoostUntil = _cooldowns.BoostUntil(id, player.NetworkObjectId);
                if (result.Job == Job.Fighter && ((RatController)player).HeldByVar.Value.TryGet(out ChefController chef))
                {
                    result.EscapeLock = EscapeLock(chef.OwnerClientId);
                    if (!((RatController)player).GetComponentInChildren<RatPickupInteractable>().CanDropVar.Value)
                        Grips.Remove(id);
                    else if (Grips.TryGetValue(id, out var progress))
                        result.Struggle = progress.Count(chef.NetworkObjectId, player.NetworkManager.ServerTime.Time);
                }
                else
                    Grips.Remove(id);
            }
        }
        else
            result.Job = Job.Ghost;

        Stealth.Write(ref result);
        Hunt.Write(player, ref result);
        Bait.Write(ref result);
        Listening.Write(player, ref result);
        return result;
    }
}
