using System.Collections.Generic;
using RatLab.API;

namespace RatLab.Advanced;

/// <summary>单厨主技能的入口与冷却。流派各自决定何时命中、向谁反馈。</summary>
internal static partial class ChefSkills
{
    private static ChefCooldown _cooldown;
    private static byte _carryBoost;
    private static Dictionary<ulong, ChefStyle> _styles;
    private static ChefController _pendingGun;

    private static ChefStyle Style(ulong id) => _styles.TryGetValue(id, out var style) &&
        !RoleRuntime.Off(id, RoleRuntime.Of(style)) ? style : ChefStyle.None;

    internal static ChefStyle Assigned(ulong id) => _styles == null ? ChefStyle.None : Style(id);

    internal static bool RequiresAim(ChefStyle style) => style is ChefStyle.Gunslinger or ChefStyle.Exile;

    internal static bool Gunslinger => _styles != null && _styles.ContainsValue(ChefStyle.Gunslinger) &&
        !ChefChoice.CanChange;

    public static void Start(int rats, Dictionary<ulong, ChefStyle> styles, bool quickCarry)
    {
        _styles = styles;
        _carryBoost = quickCarry ? ChefCooldown.CarryPercent(rats) : (byte)0;
        _cooldown = new ChefCooldown(rats);
        Shepherd.Start(rats);
    }

    public static void End()
    {
        ChefChoice.Lock();
        _pendingGun = null;
        Duel.Reset();
        Exile.Reset();
        Gamble.Reset();
        _styles = null;
        _carryBoost = 0;
        _cooldown = null;
        Cloak.Reset();
        Shepherd.Reset();
        Hunt.Reset();
        Listening.Reset();
        Sentry.Reset();
    }

    internal static void Offer(ChefController chef, int rats, System.Func<int, int> pick, System.Func<ChefStyle, bool> enabled)
    {
        ChefChoice.Prepare(chef, Style(chef.OwnerClientId), rats, pick, enabled);
        if (Style(chef.OwnerClientId) == ChefStyle.Gunslinger)
            _pendingGun = chef;
    }

    internal static bool Choose(ChefController chef, byte action)
    {
        if (!ChefChoice.Select(chef, action, out var style))
            return false;
        _styles[chef.OwnerClientId] = style;
        _pendingGun = style == ChefStyle.Gunslinger ? chef : null;
        return true;
    }

    // 无备选、确认选择和选择到期共用一次发枪机会。先发该玩家的身份帧，再走原版拾取。
    internal static void Grant()
    {
        if (!_pendingGun || ChefChoice.CanChange)
            return;
        var chef = _pendingGun;
        _pendingGun = null;
        if (chef.IsSpawned && Round.ControlledPlayer(chef.OwnerClientId) == chef)
            DuelSupply.Grant(chef);
    }

    private static bool RecallGun(ChefController chef)
    {
        double now = chef.NetworkManager.ServerTime.Time;
        if (_pendingGun || ChefChoice.CanChange || !Duel.CanRecall(chef) ||
            now < _cooldown.GunRecallUntil || RatStatus.Interacting(chef))
            return false;

        // 原版拾取确认拿到同一把枪后才扣费。回调若已换局，不能触碰下一局的冷却和屏息。
        uint epoch = Session.Epoch;
        if (epoch == 0 || !DuelSupply.Grant(chef) || Session.Epoch != epoch)
            return false;
        _cooldown.SpendGunRecall(now);
        Stealth.Break(chef);
        return true;
    }

    internal static bool Challenge(ChefController chef, DuelRequest request)
    {
        if (!chef || !chef.IsServer || !chef.IsSpawned)
            return false;
        var style = Style(chef.OwnerClientId);
        double now = chef.NetworkManager.ServerTime.Time;
        if (!RequiresAim(style) || _cooldown.Remaining(now) > 0)
            return false;
        bool started = style == ChefStyle.Exile ? Exile.Begin(chef, request, now) : Duel.Begin(chef, request, now);
        if (!started)
            return false;
        ChefChoice.Lock();
        _pendingGun = null;
        // 枪手等激光亮完、两人真的进场才扣，见 DuelEntered。
        if (style == ChefStyle.Exile)
        {
            Stealth.Break(chef);
            _cooldown.Spend(now);
        }
        return true;
    }

    internal static void DuelEntered(ChefController chef, double now)
    {
        Stealth.Break(chef);
        _cooldown.Spend(now);
    }

    // 赢了决斗，剩余冷却减半，让枪手能接着打。待试玩。
    internal static void DuelWon(double now) => _cooldown.Halve(now);

    internal static void HalveExileCooldown(double now) => _cooldown.Halve(now);

    public static bool Begin(ChefController chef)
    {
        if (!chef || !chef.IsServer || !chef.IsSpawned || Duel.Contains(chef) || Duel.Stunned(chef) ||
            Gamble.Contains(chef))
            return false;
        var style = Style(chef.OwnerClientId);
        // 已迁移到 Role API 的厨师由 RoleRuntime 接管，旧入口不能重复施放。
        if (RoleRuntime.Of(style) != null)
            return false;
        if (style == ChefStyle.Gunslinger)
            return RecallGun(chef);
        if (RequiresAim(style))
            return false;
        if (style == ChefStyle.Shepherd)
        {
            if (!Shepherd.Begin(chef))
                return false;
            Stealth.Break(chef);
            return true;
        }
        if (style == ChefStyle.Scarecrow && FieldEffects.DecoyFor(chef.NetworkObjectId))
            return Recall.Begin(chef);
        if (style == ChefStyle.Cloak)
        {
            bool entering = !Cloak.IsActive(chef);
            if ((entering && chef.IsHoldingItem) || !Cloak.Toggle(chef))
                return false;
            if (entering)
                Stealth.Break(chef);
            return true;
        }

        double now = chef.NetworkManager.ServerTime.Time;
        if (style == ChefStyle.Listen && Listening.Follow(chef, now))
        {
            Stealth.Break(chef);
            _cooldown.Extend(Listen.ExtraCooldown);
            return true;
        }
        if (!_cooldown.Ready(now, !chef.IsHoldingItem))
            return false;
        switch (style)
        {
            case ChefStyle.Gambler:
                if (!Gamble.Start(chef, now))
                    return false;
                break;
            case ChefStyle.Hunter:
                if (!Hunt.Begin(chef))
                    return false;
                break;
            case ChefStyle.Listen:
                if (!Listening.Begin(chef))
                    return false;
                break;
            case ChefStyle.Scarecrow:
                FieldEffects.Scarecrow(chef);
                break;
            default:
                return false;
        }
        Stealth.Break(chef);
        _cooldown.Spend(now, style);
        if (style == ChefStyle.Hunter)
            _cooldown.Reduce(now, HuntRules.CooldownReduction(_cooldown.DurationFor(style), Hunt.Tier));
        return true;
    }

    public static bool Tick()
    {
        bool changed = Cloak.Tick();
        if (RoleRuntime.Of(ChefStyle.Listen) == null)
            changed |= Listening.Resolve();
        changed |= Sentry.Tick();
        changed |= Recall.Tick();
        changed |= Shepherd.Tick();
        changed |= Hunt.Tick();
        if (!Gamble.Idle)
            changed |= Gamble.Tick(GameManager.instance.NetworkManager.ServerTime.Time);
        changed |= Duel.Tick();
        changed |= Exile.Tick();
        return changed;
    }

    public static void Write(PlayerController player, ref Frame frame)
    {
        frame.Duel = Duel.State;
        frame.Exile = Exile.State;
        if (player is ChefController)
        {
            frame.Style = Style(player.OwnerClientId);
            frame.CarryBoost = _carryBoost;
            if (frame.Style == ChefStyle.Gunslinger)
                frame.GunRecallUntil = _cooldown.GunRecallUntil;
            if (frame.Style is not (ChefStyle.Cloak or ChefStyle.Shepherd))
            {
                frame.Wait = _cooldown.Remaining(player.NetworkManager.ServerTime.Time);
                frame.Cooldown = _cooldown.DurationFor(frame.Style) +
                    (frame.Style == ChefStyle.Listen && Listening.Repeated ? Listen.ExtraCooldown : 0);
            }
        }
        Hunt.Write(ref frame);
        Shepherd.Write(player, ref frame);
        Cloak.Write(ref frame);
        // 监听提示仍沿用原来的 Cue 帧，判定本身由 EchoChef.OnTick 驱动。
        Listening.Write(player, ref frame);
        Sentry.Write(player, ref frame);
    }
}
