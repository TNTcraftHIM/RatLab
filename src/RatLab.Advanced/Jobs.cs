using System.Collections.Generic;
using RatLab.API;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.Advanced;

/// <summary>房主锁定本局职业，瞬发技按时间恢复，持续技消耗本人储备。</summary>
internal static class Jobs
{
    private static Cooldowns _cooldowns;
    private static readonly Dictionary<ulong, (RatController Rat, Struggle Progress, System.Action Unsubscribe)> Grips = new();
    private static readonly Dictionary<(ulong Player, Job Skill), Reservoir> Energy = new();
    private static RotationDeck _deck;
    private static ulong _wildcard;
    private static double _rotationAt;
    private static Dictionary<ulong, Job> _assigned;
    private static float _recallAfter, _escapeUntil;

    public static void Start(Dictionary<ulong, Job> assigned, Dictionary<ulong, ChefStyle> styles, int layout = 0,
        System.Func<Job, bool> enabled = null, bool quickCarry = false)
    {
        // 练习房换课可以直接重抽，上一轮的抓持订阅也要一起结束。
        if (_assigned != null)
            End();
        FieldEffects.Clear();
        Restaurant.Apply(layout);
        ChefSkills.Start(assigned.Count, styles, quickCarry);
        _assigned = assigned;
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
        Rotate();
    }

    public static void End()
    {
        _assigned = null;
        _deck = null;
        _wildcard = 0;
        _rotationAt = 0;
        _cooldowns = null;
        _recallAfter = _escapeUntil = 0f;
        Energy.Clear();
        foreach (var grip in Grips.Values)
            grip.Unsubscribe();
        Grips.Clear();
        Projection.End(false);
        ChefSkills.End();
        Stealth.Reset();
        ServiceTask.Reset();
        CageMove.Reset();
        Swap.Reset();
        Puppet.Release();
        GoalLock.Reset();
        TrapSnare.Reset();
        Strongman.Reset();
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
        if (last == Job.Puppeteer)
            Puppet.Release();
        if (Energy.TryGetValue((_wildcard, last), out var energy) && energy.Active)
        {
            if (last == Job.Medium)
                return false;
            energy.End(Time.time);
        }
        EndStruggle(_wildcard);
        var skill = _deck.Next();
        _assigned[_wildcard] = skill;
        PrepareEnergy(_wildcard, skill);
        _rotationAt = now + Tuning.Current.RotationSeconds;
        return true;
    }

    public static void BecomeMole(ulong id, ulong? former)
    {
        // 换人不恢复上一位被策反前的职业、百变牌组或旧技能储备。
        if (former is ulong previous)
            _assigned[previous] = Job.None;
        if (_deck != null && id == _wildcard)
        {
            _deck = null;
            _rotationAt = 0;
        }
        EndStruggle(id);
        Energy.Remove((id, Job.Scout));
        Energy.Remove((id, Job.Medium));
        _assigned[id] = Job.Mole;
    }

    internal static bool HasJob(ulong id, Job job) =>
        _assigned != null && _assigned.TryGetValue(id, out var assigned) && assigned == job &&
        !(_deck != null && _wildcard == id && GameManager.instance.NetworkManager.ServerTime.Time >= _rotationAt);

    public static bool Use(RatController rat, float? yaw = null)
    {
        ulong id = rat.OwnerClientId;
        if (_assigned == null || !_assigned.TryGetValue(id, out var job) || job is Job.None or Job.Mole ||
            rat.ControllingClientIdVar.Value != id || Puppet.IsShell(rat) || RatStatus.CageBlocks(rat, job))
            return false;
        // 本帧的原版嘲讽可能先于轮换到达。到点后只允许已离体的幽灵归位。
        double now = rat.NetworkManager.ServerTime.Time;
        if (_deck != null && id == _wildcard && now >= _rotationAt)
            return false;
        // 需要朝向的客机技能只走带角度的请求，同一次原版嘲讽不能再发动。
        bool aimed = job is Job.Trickster or Job.Strongman;
        if (yaw.HasValue && (!aimed || rat.IsOwner || yaw.Value is not (>= 0f and < 360f)))
            return false;
        if (!yaw.HasValue && aimed && !rat.IsOwner && !GameManager.instance.InTestModeVar.Value)
            return false;
        if (Energy.TryGetValue((id, job), out var energy))
        {
            if (energy.Active)
                return job == Job.Scout && energy.End(Time.time);
            if (!energy.CanStart(Time.time) || !RatStatus.Free(rat))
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
        if (job == Job.Puppeteer && Puppet.IsActor(rat))
            return Puppet.Release();
        if (job == Job.Strongman && rat.IsHeldByChef)
            return TugFree(rat);
        if (job == Job.Fighter && rat.IsHeldByChef)
            return Escape(rat, now);
        return _cooldowns.TryUse(job, id, rat.NetworkObjectId, now, () => job switch
        {
            Job.Puppeteer => Puppet.TryStart(rat),
            Job.Strongman => Strongman.Charge(rat, yaw),
            Job.Fighter => RatStatus.Free(rat),
            Job.Trickster => RatStatus.Free(rat) && !rat.HeldObject && FieldEffects.TryDecoy(rat, yaw),
            Job.Magician => Swap.Try(rat),
            Job.Shaman => RatStatus.Free(rat) && Powers.TryThunder(rat),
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
        if (_assigned == null)
            return false;
        bool changed = Plugin.BreathEnabled && Stealth.Tick();
        StrongRush.Tick();
        changed |= Strongman.Tick();
        changed |= TrapSnare.Tick();
        changed |= Puppet.Tick();
        changed |= GoalLock.Tick();
        changed |= ServiceTask.Tick();
        changed |= ChefSkills.Tick();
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
                if (!expired && player is RatController rat && rat.IsSpawned && !rat.IsStunnedOrDead() &&
                    !rat.IsHeldByChef && !RatStatus.CageBlocks(rat, pair.Key.Skill))
                    continue;
            }
            changed |= energy.End(Time.time);
        }
        changed |= Rotate();
        return changed;
    }

    // 只有格斗家挣脱会开启厨师的格斗免疫。大力士单独结算眩晕。
    private static float EscapeLock => Mathf.Max(0, _escapeUntil - Time.time);

    private static bool Escape(RatController rat, double now)
    {
        if (EscapeLock > 0 || !_cooldowns.TryUse(Job.Fighter, rat.OwnerClientId, rat.NetworkObjectId, now, () =>
            Capture.TryEscape(rat, Balance.GrabLockSeconds, Balance.ProtectionSeconds)))
            return false;
        _escapeUntil = Time.time + Balance.EscapeImmunitySeconds;
        return true;
    }

    private static bool TugFree(RatController rat)
    {
        // 原版抱持组件可能先于持有引用销毁。先确认仍能放手，避免扣掉最后一笔力量。
        var pickup = rat.GetComponentInChildren<RatPickupInteractable>();
        if (!pickup || !pickup.IsSpawned || pickup.Rat != rat ||
            !rat.HeldByVar.Value.TryGet(out ChefController chef) || !Strongman.Pull(rat))
            return false;
        if (StruggleFor(rat).RecordTug(chef.NetworkObjectId) &&
            Capture.TryEscape(rat, 0f, Balance.ProtectionSeconds))
            ChefStun.Escape(chef);
        return true;
    }

    // 同一位厨师可能在两次广播之间放下又抓回。持有者一变，本次连按立即结束。
    private static Struggle StruggleFor(RatController rat)
    {
        ulong id = rat.OwnerClientId;
        if (Grips.TryGetValue(id, out var previous))
        {
            if (previous.Rat == rat)
                return previous.Progress;
            EndStruggle(id);
        }
        var grip = new Struggle();
        var holder = rat.HeldByVar;
        holder.OnValueChanged += Released;
        Grips[id] = (rat, grip, Unsubscribe);
        return grip;

        void Unsubscribe() => holder.OnValueChanged -= Released;

        void Released(NetworkBehaviourReference previous, NetworkBehaviourReference current)
        {
            if (Grips.TryGetValue(id, out var active) && active.Progress == grip)
                EndStruggle(id);
        }
    }

    internal static void EndStruggle(ulong id)
    {
        if (!Grips.TryGetValue(id, out var grip))
            return;
        grip.Unsubscribe();
        Grips.Remove(id);
    }

    public static Frame State(PlayerController player)
    {
        if (_assigned == null)
            return default;
        ulong id = player.OwnerClientId;
        var result = new Frame { Phase = Phase.Match, Actor = player.NetworkObjectId, Layout = Restaurant.Layout, Tuning = Tuning.Current };
        result.GoalLockUntil = GoalLock.Until;
        result.TrapMeters = TrapSnare.Remaining(player);
        if (Puppet.Active)
        {
            result.PuppetActor = Puppet.Actor.NetworkObjectId;
            result.PuppetShell = Puppet.Shell.NetworkObjectId;
        }
        result.MoveWait = CageMove.Remaining(id);
        result.TaskProgress = ServiceTask.Progress;
        result.CageSite = CageMove.LastSite;
        if (player is ChefController)
        {
            result.Job = Job.Chef;
            result.GripLock = Mathf.Max(Capture.BlockSecondsLeft(id), Recall.Left(result.Actor, player.NetworkManager.ServerTime.Time));
            result.EscapeLock = EscapeLock;
        }
        else if (player is RatController || player == Projection.Spirit)
        {
            // 开局名单以外的鼠没有职业，仍须收到敲锅预警与厨师隐身状态。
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
                if (result.Job == Job.Strongman)
                {
                    result.Energy = Strongman.Energy(id);
                    result.BoostUntil = Strongman.Until((RatController)player);
                }
                result.Cooldown = Cooldowns.Duration(result.Job);
                result.Wait = _cooldowns.Wait(result.Job, id, player.NetworkManager.ServerTime.Time);
                if (result.Job is Job.Trickster or Job.Fighter)
                    result.BoostUntil = _cooldowns.BoostUntil(result.Job, id, player.NetworkObjectId);
                if (result.Job == Job.Fighter && ((RatController)player).IsHeldByChef)
                    result.EscapeLock = EscapeLock;
                if (result.Job == Job.Strongman && ((RatController)player).HeldByVar.Value.TryGet(out ChefController chef))
                {
                    if (Grips.TryGetValue(id, out var grip) && grip.Rat == player)
                        result.Struggle = grip.Progress.Count(chef.NetworkObjectId);
                }
                else
                    EndStruggle(id);
            }
            if (result.BoostUntil > 0 && player is RatController rat && RatStatus.CageBlocks(rat, result.Job))
                result.BoostUntil = 0;
        }
        else
            result.Job = Job.Ghost;

        if (Plugin.BreathEnabled)
            Stealth.Write(ref result);
        else
            result.BreathWait = -1;
        ChefSkills.Write(player, ref result);
        Devour.Warn(player, ref result);
        return result;
    }
}
