using System.Collections.Generic;
using RatLab.API;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.Advanced;

/// <summary>房主锁定本局职业，瞬发技按时间恢复，持续技消耗本人储备。</summary>
internal static partial class Jobs
{
    private static Cooldowns _cooldowns;
    private static readonly Dictionary<ulong, (RatController Rat, Struggle Progress, System.Action Unsubscribe)> Grips = new();
    private static readonly Dictionary<(ulong Player, Job Skill), Reservoir> Energy = new();
    private static RotationDeck _deck;
    private static ulong _wildcard;
    private static double _rotationAt;
    private static Dictionary<ulong, Job> _assigned;
    private static HashSet<ulong> _openingRats;
    private static float _recallAfter, _escapeUntil;
    private static (ulong Player, int Frame)? _spiritReturn;

    public static void Start(Dictionary<ulong, Job> assigned, Dictionary<ulong, ChefStyle> styles, int layout = 0,
        System.Func<Job, bool> enabled = null, bool quickCarry = false, bool cageHunger = false)
    {
        // 练习房换课可以直接重抽，上一轮的抓持订阅也要一起结束。
        if (_assigned != null)
            End();
        FieldEffects.Clear();
        Restaurant.Apply(layout);
        RoleRuntime.Begin(assigned.Keys, styles.Keys);
        ChefSkills.Start(assigned.Count, styles, quickCarry);
        CageHunger.Reset(cageHunger);
        _assigned = assigned;
        // Keep the first roster separate from live role changes and late joins.
        // Wildcard rotation and recruitment may replace a job, but never a seat.
        _openingRats = new HashSet<ulong>(assigned.Keys);
        foreach (var pair in _assigned)
        {
            if (pair.Value is Job.Medium or Job.Tarot or Job.Wildcard)
                FirstLife.Track(pair.Key);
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
        // 放物和销毁幽灵会触发原版回调。若已重开，不能继续清理下一局。
        int round = Round.Id;
        var cleanup = new Cleanup(() => round == Round.Id && _assigned == null);
        _assigned = null;
        _deck = null;
        _wildcard = 0;
        _openingRats = null;
        _rotationAt = 0;
        _cooldowns = null;
        _recallAfter = _escapeUntil = 0f;
        ChefStun.Reset();
        _spiritReturn = null;
        Energy.Clear();
        foreach (var grip in Grips.Values)
            cleanup.Run(grip.Unsubscribe);
        Grips.Clear();
        FirstLife.Reset();
        Stealth.Reset();
        CageMove.Reset();
        CageHunger.Reset();
        Swap.Reset();
        GoalLock.Reset();
        Tug.Reset();

        // 清完本地记录后逐项归还场景对象。某项失败仍要让其他模块完成回收。
        cleanup.Run(RoleRuntime.End);
        cleanup.Run(() => Projection.End(false));
        cleanup.Run(ChefSkills.End);
        cleanup.Run(ServiceTask.Reset);
        cleanup.Run(() => Puppet.Release());
        cleanup.Run(TrapSnare.Reset);
        cleanup.Finish();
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
        if (_deck == null || Shepherd.IsMole(_wildcard))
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
        // 席位只覆盖当前职业。收起已发动的技能，保留原来的储备、冷却和百变牌组。
        if (former is ulong previous)
        {
            // 同帧死去又被换掉的内鬼，死亡时还没有恢复原职业。
            FirstLife.CheckDeath();
            EndStruggle(previous);
        }
        EndStruggle(id);
        if (Energy.TryGetValue((id, Assigned(id)), out var energy))
            energy.End(Time.time);
    }

    internal static Job Assigned(ulong id) =>
        Shepherd.IsMole(id) ? Job.Mole :
        _assigned != null && _assigned.TryGetValue(id, out var job) && !RoleRuntime.Off(id, RoleRuntime.Of(job)) ? job : Job.None;

    // 到点还没换招的这一刻，上一招已经不能再放。
    internal static bool RotationDue(ulong id) => _deck != null && id == _wildcard && !Shepherd.IsMole(id) &&
        GameManager.instance.NetworkManager.ServerTime.Time >= _rotationAt;

    internal static bool OpeningRat(ulong id) => _openingRats != null && _openingRats.Contains(id);

    public static bool Use(RatController rat, float? yaw = null) => TryUse(rat, yaw, null);

    // 延迟到达的请求不能等冷却结束后才生效。实际施放仍以房主收到请求的时间起算。
    internal static bool UseTarot(RatController rat, ulong target, double at) =>
        rat && rat.IsServer && rat.IsSpawned && _cooldowns != null &&
        _cooldowns.Wait(Job.Tarot, Plugin.Seat(rat), at) <= 0 && TryUse(rat, null, target);

    internal static bool UsePuppet(RatController rat, PuppetRequest request) =>
        rat && rat.IsServer && rat.IsSpawned && rat.NetworkObjectId == request.Actor && _cooldowns != null &&
        _cooldowns.Wait(Job.Puppeteer, Plugin.Seat(rat), request.At) <= 0 && TryUse(rat, null, null, request);

    private static bool TryUse(RatController rat, float? yaw, ulong? tarotTarget, PuppetRequest? prop = null)
    {
        if (_assigned == null || !rat || !rat.IsSpawned || rat.IsStunnedOrDead() || Puppet.IsShell(rat) ||
            Duel.Contains(rat) || Gamble.Contains(rat))
            return false;
        ulong id = Plugin.Seat(rat);
        // 归位或借尸交还控制后，鼠身的 Update 可能又读到同一次嘲讽。
        if (rat.ControllingClientIdVar.Value != rat.OwnerClientId || _spiritReturn == (id, Time.frameCount))
            return false;
        var job = Assigned(id);
        // 本帧的原版嘲讽可能先于轮换到达。到点后只允许已离体的幽灵归位。
        double now = rat.NetworkManager.ServerTime.Time;
        if (RotationDue(id))
            return false;
        var role = RoleRuntime.Of(job);
        // 被抱时只认原版嘲讽。瞄准和抽牌请求不能再算一次挣扎。
        if (rat.IsHeldByChef)
            return !yaw.HasValue && !tarotTarget.HasValue && !prop.HasValue &&
                (role == null || !RoleGate.TakesTug(role)) && TugFree(rat, job, now);
        // 登记过的职业只认按键请求，原版嘲讽照旧出声，不算按键。
        if (role != null || job is Job.None or Job.Mole || RatStatus.Restrained(rat) || RatStatus.CageBlocks(rat, job))
            return false;
        // 披物请求只能起手。迟到或重复的请求不能解除已有伪装，也不能发动轮换后的新技能。
        if (prop.HasValue && job != Job.Puppeteer)
            return false;
        // 房主和客机都明确选定抽牌对象。原版嘲讽不能再给自己抽一张。
        if (tarotTarget is ulong target)
            return job == Job.Tarot && !rat.HeldObject &&
                _cooldowns.TryUse(job, id, rat.NetworkObjectId, now, () => Tarot.Draw(rat, target));
        if (job == Job.Tarot)
            return false;
        // 需要朝向的客机技能只走带角度的请求，同一次原版嘲讽不能再发动。
        bool aimed = job == Job.Trickster;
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
        if (job == Job.Puppeteer && (Puppet.IsActor(rat) || Puppet.IsPropActor(rat)))
            return !prop.HasValue && Puppet.Uncover();
        return _cooldowns.TryUse(job, id, rat.NetworkObjectId, now, () => job switch
        {
            Job.Puppeteer => Puppet.TryStart(rat, prop),
            Job.Fighter => RatStatus.Free(rat),
            Job.Trickster => RatStatus.CanDecoy(rat) && !rat.HeldObject && FieldEffects.TryDecoy(rat, yaw),
            Job.Magician => Swap.Try(rat),
            _ => false
        });
    }

    public static bool Return(ulong id, bool afterlife = false)
    {
        Reservoir energy = null;
        if (afterlife)
        {
            if (Round.ControlledPlayer(id) is not GhostController ghost)
                return false;
            if (FirstLife.Skill(ghost) == Job.Tarot)
            {
                // 抽牌可能同步复活。先消费本人这一次，即使翻成愚者也不能重抽。
                FirstLife.Consume(id);
                if (!Tarot.LastDraw(ghost))
                    return false;
            }
            else if (!Projection.TryRevive(id))
                return false;
        }
        else if (Time.time < _recallAfter || !Energy.TryGetValue((id, Job.Medium), out energy) ||
            !energy.Active || energy.Expired(Time.time) || !Projection.TryReturn(id))
            return false;
        _spiritReturn = (id, Time.frameCount);
        return afterlife || energy.End(Time.time);
    }

    public static bool Tick()
    {
        if (_assigned == null)
            return false;
        bool changed = Plugin.BreathEnabled && Stealth.Tick();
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
                    !rat.IsHeldByChef && !Duel.Contains(rat) && !RatStatus.CageBlocks(rat, pair.Key.Skill))
                    continue;
            }
            changed |= energy.End(Time.time);
        }
        changed |= FirstLife.CheckDeath();
        changed |= Rotate();
        // 排在换招和策反后面，换走的职业当帧就收尾。
        changed |= RoleRuntime.Tick();
        return changed;
    }

    // 只有格斗家成功挣脱才会开启厨师免疫。普通拉扯不触发免疫，也不受它限制。
    private static float EscapeLock => Mathf.Max(0, _escapeUntil - Time.time);

    private static bool Escape(RatController rat, ChefController chef, double now)
    {
        if (EscapeLock > 0 || !_cooldowns.TryEscape(Plugin.Seat(rat), now, () =>
            Capture.TryEscape(rat, Balance.GrabLockSeconds, Balance.ProtectionSeconds)))
            return false;
        _escapeUntil = Time.time + Balance.EscapeImmunitySeconds;
        ChefStun.Apply(chef, now);
        Session.Emit(new Cast { Kind = EffectKind.FighterStun, Actor = chef.NetworkObjectId, Start = now }, chef.OwnerClientId);
        return true;
    }

    internal static bool Pull(RatController rat) =>
        TugFree(rat, Assigned(Plugin.Seat(rat)), rat.NetworkManager.ServerTime.Time);

    private static bool TugFree(RatController rat, Job job, double now)
    {
        if (!Tug.TryHolder(rat, out var chef))
            return false;
        ulong id = Plugin.Seat(rat);
        if (job == Job.Magician && _cooldowns.TryUse(job, id, rat.NetworkObjectId, now, () => Swap.Try(rat)))
            return true;

        bool canEscape = job == Job.Fighter && EscapeLock <= 0 && _cooldowns.EscapeWait(id, now) <= 0;
        var grip = StruggleFor(rat);
        ulong holder = chef.NetworkObjectId;
        // 原版放手会立即解绑。末次按键先确认有放手组件，再发拉扯，最后尝试挣脱。
        if (grip.WillEscape(holder, canEscape))
        {
            var pickup = rat.GetComponentInChildren<RatPickupInteractable>();
            if (!pickup || !pickup.IsSpawned || pickup.Rat != rat)
                return false;
        }
        if (grip.NeedsPull(holder) && !Tug.Try(rat))
            return false;
        // 原版放手回调可能同步结束本局。此时不得再广播旧局的个人帧。
        return !grip.RecordPress(holder, canEscape) || Escape(rat, chef, now);
    }

    // 同一位厨师可能在两次广播之间放下又抓回。持有者一变，本次连按立即结束。
    private static Struggle StruggleFor(RatController rat)
    {
        ulong id = Plugin.Seat(rat);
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

    // 视野由真人厨师的镜头判断。房主只给当时控制该身体的侦察员转发，不向厨师暴露职业名单。
    internal static ulong? ScoutRecipient(ulong sender, ulong chefActor, ulong ratActor)
    {
        if (_assigned == null || Round.ControlledPlayer(sender) is not ChefController chef || !chef ||
            !chef.IsSpawned || chef.IsBotVar.Value || chef.NetworkObjectId != chefActor || Duel.Contains(chef))
            return null;
        foreach (var rat in GameManager.instance.RatControllers)
        {
            if (!rat || !rat.IsSpawned || rat.NetworkObjectId != ratActor)
                continue;
            ulong id = rat.OwnerClientId;
            if (Assigned(id) != Job.Scout || Shepherd.IsMole(id) ||
                (_deck != null && id == _wildcard && rat.NetworkManager.ServerTime.Time >= _rotationAt) ||
                Round.ControlledPlayer(id) != rat)
                return null;
            return id;
        }
        return null;
    }

    // 非重复职业已有人抽到时，百变鼠的牌组中不会有这一招。每次发帧重新核对当前身体。
    private static ulong WispActor(double now)
    {
        foreach (var pair in _assigned)
        {
            if (pair.Value != Job.Wisp || Shepherd.IsMole(pair.Key) ||
                (_deck != null && pair.Key == _wildcard && now >= _rotationAt))
                continue;
            if (Round.ControlledPlayer(pair.Key) is RatController rat && !Duel.Contains(rat))
                return rat.NetworkObjectId + 1;
        }
        return 0;
    }

    public static Frame State(PlayerController player)
    {
        if (_assigned == null)
            return default;
        ulong id = Plugin.Seat(player);
        double now = player.NetworkManager.ServerTime.Time;
        var result = new Frame { Phase = Phase.Match, Actor = player.NetworkObjectId, Layout = Restaurant.Layout };
        result.GoalLockUntil = GoalLock.Until;
        result.TrapMeters = TrapSnare.Remaining(player);
        Puppet.Write(ref result);
        result.MoveWait = CageMove.Remaining(id);
        result.TaskProgress = ServiceTask.Progress;
        result.CageSite = CageMove.LastSite;
        result.WispActorPlusOne = WispActor(now);
        if (player is ChefController)
        {
            result.Job = Job.Chef;
            result.GripLock = Mathf.Max(Capture.BlockSecondsLeft(id), Recall.Left(result.Actor, now));
            result.EscapeLock = EscapeLock;
        }
        else if (player is GhostController ghost && ghost != Projection.Spirit)
            result.Job = RoleRuntime.AsGhost(id) ?? FirstLife.Skill(ghost);
        else if (player is RatController || player == Projection.Spirit)
        {
            // 开局名单以外的鼠没有职业，仍须收到敲锅预警与厨师隐身状态。
            result.Job = Assigned(id);
            if (result.Job != Job.Mole && _deck != null && id == _wildcard)
                result.RotationAt = _rotationAt;
            if (Energy.TryGetValue((id, result.Job), out var energy))
            {
                result.Energy = energy.Left(Time.time);
                result.Wait = energy.Wait(Time.time);
                if (energy.Active)
                    result.BoostUntil = now + result.Energy;
                else
                    result.Cooldown = energy.Cooldown(Time.time);
            }
            else
            {
                result.Cooldown = Cooldowns.Duration(result.Job);
                result.Wait = _cooldowns.Wait(result.Job, id, now);
                if (result.Job == Job.Fighter && player is RatController held && held.IsHeldByChef)
                    result.Wait = _cooldowns.EscapeWait(id, now);
                if (result.Job is Job.Trickster or Job.Fighter)
                    result.BoostUntil = _cooldowns.BoostUntil(result.Job, id, player.NetworkObjectId);
                else if (result.Job == Job.Puppeteer && player is RatController puppeteer)
                    result.BoostUntil = Puppet.BoostUntil(puppeteer);
                if (result.Job == Job.Fighter && player is RatController fighter && fighter.IsHeldByChef)
                    result.EscapeLock = EscapeLock;
            }
            if (result.BoostUntil > 0 && player is RatController rat &&
                (Duel.Contains(rat) || RatStatus.CageBlocks(rat, result.Job)))
                result.BoostUntil = 0;
        }
        else
            result.Job = Job.Ghost;

        if (Grips.TryGetValue(id, out var grip))
        {
            if (grip.Rat == player && Tug.TryHolder(grip.Rat, out var chef))
                result.Struggle = grip.Progress.Count(chef.NetworkObjectId);
            else
                EndStruggle(id);
        }
        if (Plugin.BreathEnabled)
            Stealth.Write(ref result);
        else
            result.BreathWait = -1;
        ChefSkills.Write(player, ref result);
        RoleRuntime.Write(id, ref result);
        if (result.Job is not (Job.Chef or Job.Ghost))
            result.CageMultiplier = CageHunger.Multiplier(id);
        return result;
    }
}
