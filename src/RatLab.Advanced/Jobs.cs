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
    private static RotationDeck _deck;
    private static ulong _wildcard;
    private static double _rotationAt;
    private static Dictionary<ulong, Job> _assigned;
    private static HashSet<ulong> _openingRats;
    private static float _escapeUntil;

    public static void Start(Dictionary<ulong, Job> assigned, Dictionary<ulong, ChefStyle> styles, int layout = 0,
        System.Func<Job, bool> enabled = null, bool quickCarry = false, bool cageHunger = false)
    {
        // 练习房换课可以直接重抽，上一轮的抓持订阅也要一起结束。
        if (_assigned != null)
            End();
        FieldEffects.Clear();
        Restaurant.Apply(layout);
        RoleRuntime.Begin(assigned, styles, allRats: enabled == null && assigned.ContainsValue(Job.Wildcard));
        ChefSkills.Start(assigned.Count, styles, quickCarry);
        CageHunger.Reset(cageHunger);
        _assigned = assigned;
        // Keep the first roster separate from live role changes and late joins.
        // Wildcard rotation and recruitment may replace a job, but never a seat.
        _openingRats = new HashSet<ulong>(assigned.Keys);
        foreach (var pair in _assigned)
        {
            if (pair.Value == Job.Wildcard)
            {
                _wildcard = pair.Key;
                _deck = new RotationDeck(assigned.Values, enabled, n => Random.Range(0, n));
            }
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
        _escapeUntil = 0f;
        ChefStun.Reset();
        foreach (var grip in Grips.Values)
            cleanup.Run(grip.Unsubscribe);
        Grips.Clear();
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

    // 百变鼠只换招，冷却和储备随各自的技能保留。离体时先让通灵师完成归位。
    internal static bool RotateNow() => Rotate();

    private static bool Rotate()
    {
        if (_deck == null || Shepherd.IsMole(_wildcard))
            return false;
        double now = GameManager.instance.NetworkManager.ServerTime.Time;
        if (now < _rotationAt)
            return false;
        var last = _assigned[_wildcard];
        if (Projection.Busy(_wildcard))
            return false;
        EndStruggle(_wildcard);
        var skill = _deck.Next();
        _assigned[_wildcard] = skill;
        _rotationAt = now + RoleRuntime.HostNumber(Job.Wildcard, Wildcard.Rotation);
        return true;
    }

    public static void BecomeMole(ulong id, ulong? former)
    {
        // 席位只覆盖当前职业。收起已发动的技能，保留原来的储备、冷却和百变牌组。
        if (former is ulong previous)
        {
            // 同帧死去又被换掉的内鬼，死亡时还没有恢复原职业。
            EndStruggle(previous);
        }
        EndStruggle(id);
    }

    internal static Job Assigned(ulong id) =>
        Shepherd.IsMole(id) ? Job.Mole :
        _assigned != null && _assigned.TryGetValue(id, out var job) && !RoleRuntime.Off(id, RoleRuntime.Of(job)) ? job : Job.None;

    // 到点还没换招的这一刻，上一招已经不能再放。
    internal static bool RotationDue(ulong id) => _deck != null && id == _wildcard && !Shepherd.IsMole(id) &&
        GameManager.instance.NetworkManager.ServerTime.Time >= _rotationAt;

    internal static bool OpeningRat(ulong id) => _openingRats != null && _openingRats.Contains(id);

    public static bool Use(RatController rat) => TryUse(rat);

    private static bool TryUse(RatController rat)
    {
        if (_assigned == null || !rat || !rat.IsSpawned || rat.IsStunnedOrDead() || Puppet.IsShell(rat) ||
            Duel.Contains(rat) || Gamble.Contains(rat))
            return false;
        ulong id = Plugin.Seat(rat);
        // 归位或借尸交还控制后，鼠身的 Update 可能又读到同一次嘲讽。
        if (rat.ControllingClientIdVar.Value != rat.OwnerClientId)
            return false;
        var job = Assigned(id);
        // 本帧的原版嘲讽可能先于轮换到达。到点后只允许已离体的幽灵归位。
        double now = rat.NetworkManager.ServerTime.Time;
        if (RotationDue(id))
            return false;
        var role = RoleRuntime.Of(job);
        // 被登记职业接管按键后，拉扯由 RoleRuntime 统一处理；其余职业与普通鼠被抱时走原版嘲讽挣扎。
        return rat.IsHeldByChef && (role == null || !RoleGate.TakesTug(role)) && TugFree(rat, job, now);
    }

    public static bool Tick()
    {
        if (_assigned == null)
            return false;
        bool changed = TrapSnare.Tick();
        changed |= Puppet.Tick();
        changed |= GoalLock.Tick();
        changed |= ServiceTask.Tick();
        changed |= ChefSkills.Tick();
        changed |= Rotate();
        // 排在换招和策反后面，换走的职业当帧就收尾。
        changed |= RoleRuntime.Tick();
        return changed;
    }

    // 只有格斗家成功挣脱才会开启厨师免疫。普通拉扯不触发免疫，也不受它限制。
    private static float EscapeLock => Mathf.Max(0, _escapeUntil - Time.time);

    internal static double EscapeReadyAt(ulong id) => _cooldowns?.EscapeReadyAt(id) ?? 0d;

    private static bool Escape(RatController rat, ChefController chef, double now, float cooldown)
    {
        ulong id = Plugin.Seat(rat);
        if (EscapeLock > 0 || !_cooldowns.TryEscape(id, now, cooldown, () =>
            Capture.TryEscape(rat, Balance.GrabLockSeconds, Balance.ProtectionSeconds)))
            return false;
        _escapeUntil = Time.time + Balance.EscapeImmunitySeconds;
        ChefStun.Apply(chef, now, Fighter.StunSeconds, "chef.stunned");
        Session.Emit(new Cast { Kind = EffectKind.FighterStun, Actor = chef.NetworkObjectId, Start = now }, chef.OwnerClientId);
        Fighter.Escaped(id, now + cooldown);
        return true;
    }

    internal static bool Pull(RatController rat) =>
        TugFree(rat, Assigned(Plugin.Seat(rat)), rat.NetworkManager.ServerTime.Time);

    private static bool TugFree(RatController rat, Job job, double now)
    {
        if (!Tug.TryHolder(rat, out var chef))
            return false;
        ulong id = Plugin.Seat(rat);
        bool canEscape = job == Job.Fighter && EscapeLock <= 0 && _cooldowns.EscapeWait(id, now) <= 0;
        int required = canEscape ? Fighter.EscapePresses : 0;
        var grip = StruggleFor(rat);
        ulong holder = chef.NetworkObjectId;
        // 原版放手会立即解绑。末次按键先确认有放手组件，再发拉扯，最后尝试挣脱。
        if (grip.WillEscape(holder, canEscape, required))
        {
            var pickup = rat.GetComponentInChildren<RatPickupInteractable>();
            if (!pickup || !pickup.IsSpawned || pickup.Rat != rat)
                return false;
        }
        if (grip.NeedsPull(holder) && !Tug.Try(rat))
            return false;
        // 原版放手回调可能同步结束本局。此时不得再广播旧局的个人帧。
        if (grip.RecordPress(holder, canEscape, required))
            return Escape(rat, chef, now, Fighter.CooldownSeconds);

        // 普通拉扯完成一组时计数归零。首键、格斗家还在累计时和练习房都不抽签。
        if (grip.Count(holder) != 0 || !Session.Roles || GameManager.instance.InTestModeVar.Value ||
            !EscapeLuck.Hand(Random.Range))
            return true;
        if (!Capture.TryEscape(rat, disarmSeconds: 0f, safeSeconds: 0f))
            return false;
        if (rat.IsOwner)
            LocalView.ConsumeTaunt();
        if (rat && Round.ControlledPlayer(id) == rat)
            Session.Emit(new Cast { Kind = EffectKind.LuckyEscape, Actor = rat.NetworkObjectId, Start = now }, id);
        return true;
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

    // 非重复职业已有人抽到时，百变鼠的牌组中不会有这一招。每次广播或单发重新核对当前身体。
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
        ulong? wispActor = null;
        return StateFor(player, ref wispActor);
    }

    internal static Frame StateFor(PlayerController player, ref ulong? wispActor)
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
        result.WispActorPlusOne = wispActor ??= WispActor(now);
        if (player is ChefController)
        {
            result.Job = Job.Chef;
            result.GripLock = Mathf.Max(Capture.BlockSecondsLeft(id), Recall.Left(result.Actor, now));
            result.EscapeLock = EscapeLock;
        }
        else if (player is GhostController)
        {
            result.Job = RoleRuntime.AsGhost(id) ?? Job.Ghost;
            if (player == Projection.Spirit && _deck != null && id == _wildcard)
                result.RotationAt = _rotationAt;
        }
        else if (player is RatController)
        {
            // 开局名单以外的鼠没有职业，仍须收到敲锅预警与厨师隐身状态。
            result.Job = Assigned(id);
            if (result.Job != Job.Mole && _deck != null && id == _wildcard)
                result.RotationAt = _rotationAt;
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
        ChefSkills.Write(player, ref result);
        RoleRuntime.Write(id, ref result);
        // 内鬼断线后，职业计时器要到下一帧才收起。期间发给牧羊人的状态也按此刻的传送资格计算。
        if (result.Style == ChefStyle.Shepherd && player is ChefController shepherd)
            result.BoostUntil = ShepherdJump.Until(shepherd);
        // 新内鬼继承的是剩余时间。冷却条的满刻度仍按本局完整的报点间隔计算。
        if (result.Job == Job.Mole)
            result.Cooldown = Shepherd.ReportDuration;
        // 傀儡师的脱身加速独立于伪装持续：替身或原物被抓后伪装已收招，揭碗时伪装仍在继续，两处都由 Puppet 记截止时刻。
        if (result.Job == Job.Puppeteer && player is RatController puppeteer)
        {
            result.BoostUntil = Puppet.BoostUntil(puppeteer);
            if (result.BoostUntil > 0 && (Duel.Contains(puppeteer) || RatStatus.CageBlocks(puppeteer, result.Job)))
                result.BoostUntil = 0;
        }
        // 格斗家爆发和挣脱各自计时：被抱时给本人显示挣脱冷却与厨师免疫，松手后回到爆发冷却。
        if (result.Job == Job.Fighter && player is RatController held && held.IsHeldByChef)
        {
            result.Wait = _cooldowns.EscapeWait(id, now);
            result.EscapeLock = EscapeLock;
        }
        if (result.Job is not (Job.Chef or Job.Ghost))
            result.CageMultiplier = CageHunger.Multiplier(id);
        return result;
    }
}
