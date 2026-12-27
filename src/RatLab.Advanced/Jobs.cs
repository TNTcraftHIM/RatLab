using System.Collections.Generic;
using RatLab.API;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.Advanced;

/// <summary>房主锁定本局职业，瞬发技按时间恢复，持续技消耗本人储备。</summary>
internal static class Jobs
{
    private static Cooldowns _cooldowns;
    private static readonly Dictionary<ulong, Struggle> Grips = new();
    private static readonly Dictionary<(ulong Player, Job Skill), Reservoir> Energy = new();
    private static RotationDeck _deck;
    private static ulong _wildcard;
    private static double _rotationAt;
    private static Dictionary<ulong, Job> _assigned = new();
    private static Dictionary<ulong, ChefStyle> _styles = new();
    private static float _recallAfter, _escapeUntil;

    public static ChefStyle Style(ulong id) => _styles.TryGetValue(id, out var style) ? style : ChefStyle.None;

    public static void Start(Dictionary<ulong, Job> assigned, Dictionary<ulong, ChefStyle> styles, int layout = 0,
        System.Func<Job, bool> enabled = null)
    {
        FieldEffects.Clear();
        Restaurant.Apply(layout);
        Projection.End(false);
        Listening.Reset(assigned.Count);
        Stealth.Reset();
        BonusOvens.Reset();
        Hunt.Reset();
        _assigned = assigned;
        _styles = styles;
        Energy.Clear();
        _deck = null;
        _rotationAt = 0;
        foreach (var pair in _assigned)
        {
            if (pair.Value == Job.Wildcard)
            {
                _wildcard = pair.Key;
                _deck = new RotationDeck(assigned.Values, enabled, n => Random.Range(0, n));
            }
            else
                PrepareEnergy(pair.Key, pair.Value);
        }
        _cooldowns = new Cooldowns();
        Grips.Clear();
        _escapeUntil = 0f;
        CageMove.Reset();
        Swap.Reset();
        Rotate();
    }

    private static void PrepareEnergy(ulong id, Job job)
    {
        if (job is not (Job.Scout or Job.Medium) || Energy.ContainsKey((id, job)))
            return;
        Energy[(id, job)] = job == Job.Scout ? Reservoir.Scout() : Reservoir.Spirit();
    }

    // 百变鼠只换招，冷却和储备随各自的技能保留。离体时先让通灵师完成归位。
    private static bool Rotate()
    {
        if (_deck == null)
            return false;
        double now = GameManager.instance.NetworkManager.ServerTime.Time;
        if (now < _rotationAt)
            return false;
        var last = _assigned[_wildcard];
        if (Energy.TryGetValue((_wildcard, last), out var energy) && energy.Active)
        {
            if (last == Job.Medium)
                return false;
            energy.End(Time.time);
        }
        Grips.Remove(_wildcard);
        var skill = _deck.Next();
        _assigned[_wildcard] = skill;
        PrepareEnergy(_wildcard, skill);
        _rotationAt = now + Tuning.Current.RotationSeconds;
        return true;
    }

    public static bool Use(RatController rat, float? yaw = null)
    {
        ulong id = rat.OwnerClientId;
        if (!_assigned.TryGetValue(id, out var job) || job == Job.None || rat.ControllingClientIdVar.Value != id)
            return false;
        // 本帧的原版嘲讽可能先于轮换到达。到点后只允许已离体的幽灵归位。
        double now = rat.NetworkManager.ServerTime.Time;
        if (_deck != null && id == _wildcard && now >= _rotationAt)
            return false;
        // 客机诈骗师只走带朝向的请求。原版嘲讽 RPC 先到或后到都不再触发第二次。
        if (yaw.HasValue && (job != Job.Trickster || rat.IsOwner || yaw.Value is not (>= 0f and < 360f)))
            return false;
        if (!yaw.HasValue && job == Job.Trickster && !rat.IsOwner && !GameManager.instance.InTestModeVar.Value)
            return false;
        if (Energy.TryGetValue((id, job), out var energy))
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
        if (job == Job.Fighter && rat.IsHeldByChef)
            return Strain(rat);
        return _cooldowns.TryUse(job, id, rat.NetworkObjectId, now, () => job switch
        {
            Job.Fighter => Free(rat),
            Job.Trickster => Free(rat) && !rat.HeldObject && FieldEffects.TryDecoy(rat, yaw),
            Job.Magician => Swap.Try(rat),
            Job.Shaman => Free(rat) && Powers.TryThunder(rat),
            _ => false
        });
    }

    public static bool Return(ulong id)
    {
        if (Time.time < _recallAfter ||
            !Energy.TryGetValue((id, Job.Medium), out var energy) || !energy.Active || energy.Expired(Time.time))
            return false;
        return Projection.TryReturn(id) && energy.End(Time.time);
    }

    public static bool Tick()
    {
        bool changed = Plugin.BreathEnabled && Stealth.Tick();
        changed |= BonusOvens.Tick(Plugin.ExtraTasks);
        changed |= Listening.Resolve();
        changed |= Hunt.Tick();
        changed |= Recall.Tick();
        foreach (var pair in Energy)
        {
            var energy = pair.Value;
            if (!energy.Active)
                continue;
            bool expired = energy.Expired(Time.time);
            if (pair.Key.Skill == Job.Medium)
            {
                if (!expired && Projection.Spirit && Projection.Body.RatStateVar.Value != RatController.RatState.Dead)
                    continue;
                Projection.End(expired);
            }
            else
            {
                var player = GameManager.instance.GetControlledPlayerControllerForClient(pair.Key.Player);
                if (!expired && player is RatController rat && rat.IsSpawned && !rat.IsStunnedOrDead() && !rat.IsHeldByChef)
                    continue;
            }
            changed |= energy.End(Time.time);
        }
        changed |= Rotate();
        return changed;
    }

    // 只有挣脱赋予短时免疫。稻草人的禁抓窗口不会影响下一只格斗者。
    private static float EscapeLock => Mathf.Max(0, _escapeUntil - Time.time);

    private static bool Strain(RatController rat)
    {
        var id = rat.OwnerClientId;
        double now = rat.NetworkManager.ServerTime.Time;
        if (_cooldowns.Wait(Job.Fighter, id, now) > 0 ||
            !rat.HeldByVar.Value.TryGet(out ChefController chef) || EscapeLock > 0)
        {
            Grips.Remove(id);
            return false;
        }
        if (!Grips.TryGetValue(id, out var grip))
            Grips[id] = grip = BeginStruggle(rat);
        if (!grip.Press(chef.NetworkObjectId, now))
            return false;
        if (grip.Count(chef.NetworkObjectId, now) < Struggle.Required)
            return true;
        Grips.Remove(id);
        bool escaped = _cooldowns.TryUse(Job.Fighter, id, rat.NetworkObjectId, now, () =>
            Capture.TryEscape(rat, Balance.GrabLockSeconds, Balance.ProtectionSeconds));
        if (escaped)
            _escapeUntil = Time.time + Balance.EscapeImmunitySeconds;
        return escaped;
    }

    // 同一位厨师可能在两次广播之间放下又抓回。持有者一变，本次连按立即结束。
    private static Struggle BeginStruggle(RatController rat)
    {
        ulong id = rat.OwnerClientId;
        var grip = new Struggle();
        rat.HeldByVar.OnValueChanged += Released;
        return grip;

        void Released(NetworkBehaviourReference previous, NetworkBehaviourReference current)
        {
            rat.HeldByVar.OnValueChanged -= Released;
            if (Grips.TryGetValue(id, out var active) && active == grip)
                Grips.Remove(id);
        }
    }

    private static bool Free(RatController rat) =>
        !rat.IsHeldByChef && !rat.EnteredObject && !rat.GetCurrentTeleport();

    public static Frame State(PlayerController player)
    {
        ulong id = player.OwnerClientId;
        var result = new Frame { Phase = Phase.Match, Actor = player.NetworkObjectId, Layout = Restaurant.Layout, Tuning = Tuning.Current };
        result.MoveWait = CageMove.Remaining(id);
        result.Ovens = BonusOvens.State;
        result.CageSite = CageMove.LastSite;
        if (player is ChefController)
        {
            result.Job = Job.Chef;
            result.Style = Style(id);
            result.GripLock = Capture.BlockSecondsLeft(id);
            result.EscapeLock = EscapeLock;
        }
        else if (player is RatController || player == Projection.Spirit)
        {
            // 开局名单之外的鼠没有职业，仍须收到敲锅和追猎的个人预警。
            _assigned.TryGetValue(id, out result.Job);
            if (_deck != null && id == _wildcard)
                result.RotationAt = _rotationAt;
            if (Energy.TryGetValue((id, result.Job), out var energy))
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
                if (result.Job is Job.Trickster or Job.Fighter)
                    result.BoostUntil = _cooldowns.BoostUntil(result.Job, id, player.NetworkObjectId);
                if (result.Job == Job.Fighter && ((RatController)player).HeldByVar.Value.TryGet(out ChefController chef))
                {
                    result.EscapeLock = EscapeLock;
                    if (Grips.TryGetValue(id, out var progress))
                        result.Struggle = progress.Count(chef.NetworkObjectId, player.NetworkManager.ServerTime.Time);
                }
                else
                    Grips.Remove(id);
            }
        }
        else
            result.Job = Job.Ghost;

        if (Plugin.BreathEnabled)
            Stealth.Write(ref result);
        else
            result.BreathWait = -1;
        Hunt.Write(player, ref result);
        Listening.Write(player, ref result);
        return result;
    }
}
