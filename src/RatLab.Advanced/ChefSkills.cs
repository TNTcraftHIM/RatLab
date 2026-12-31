using System.Collections.Generic;
using RatLab.API;

namespace RatLab.Advanced;

/// <summary>单厨主技能的入口与冷却。流派各自决定何时命中、向谁反馈。</summary>
internal static partial class ChefSkills
{
    private static ChefCooldown _cooldown;
    private static byte _carryBoost;
    private static Dictionary<ulong, ChefStyle> _styles;

    private static ChefStyle Style(ulong id) => _styles.TryGetValue(id, out var style) &&
        !RoleRuntime.Off(id, RoleRuntime.Of(style)) ? style : ChefStyle.None;

    internal static ChefStyle Assigned(ulong id) => _styles == null ? ChefStyle.None : Style(id);

    internal static bool RequiresAim(ChefStyle style) => style is ChefStyle.Gunslinger or ChefStyle.Exile;

    internal static bool HasGunslinger => _styles != null && _styles.ContainsValue(ChefStyle.Gunslinger) &&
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
        Duel.Reset();
        _styles = null;
        _carryBoost = 0;
        _cooldown = null;
        Cloak.Reset();
        Shepherd.Reset();
        Hunt.Reset();
    }

    internal static void Offer(ChefController chef, int rats, System.Func<int, int> pick, System.Func<ChefStyle, bool> enabled)
    {
        ChefChoice.Prepare(chef, Style(chef.OwnerClientId), rats, pick, enabled);
    }

    internal static bool Choose(ChefController chef, byte action)
    {
        if (!ChefChoice.Select(chef, action, out var style))
            return false;
        _styles[chef.OwnerClientId] = style;
        return true;
    }

    public static bool Begin(ChefController chef)
    {
        if (!chef || !chef.IsServer || !chef.IsSpawned || Duel.Contains(chef) || Duel.Stunned(chef) ||
            Gamble.Contains(chef))
            return false;
        var style = Style(chef.OwnerClientId);
        if (style == ChefStyle.Shepherd)
        {
            if (!Shepherd.Begin(chef))
                return false;
            Stealth.Break(chef);
            return true;
        }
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
        if (!_cooldown.Ready(now, !chef.IsHoldingItem))
            return false;
        switch (style)
        {
            case ChefStyle.Hunter:
                if (!Hunt.Begin(chef))
                    return false;
                break;
            default:
                return false;
        }
        Stealth.Break(chef);
        _cooldown.Spend(now);
        if (style == ChefStyle.Hunter)
            _cooldown.Reduce(now, HuntRules.CooldownReduction(_cooldown.Duration, Hunt.Tier));
        return true;
    }

    public static bool Tick()
    {
        bool changed = Cloak.Tick();
        changed |= Shepherd.Tick();
        changed |= Hunt.Tick();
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
                frame.GunRecallUntil = Gunslinger.RecallUntil;
            if (frame.Style is not (ChefStyle.Cloak or ChefStyle.Shepherd))
            {
                frame.Wait = _cooldown.Remaining(player.NetworkManager.ServerTime.Time);
                frame.Cooldown = _cooldown.Duration;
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
