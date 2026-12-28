using System.Collections.Generic;

namespace RatLab.Advanced;

/// <summary>单厨主技能的入口与冷却。流派各自决定何时命中、向谁反馈。</summary>
internal static class ChefSkills
{
    private static ChefCooldown _cooldown;
    private static byte _carryBoost;
    private static Dictionary<ulong, ChefStyle> _styles;

    private static ChefStyle Style(ulong id) => _styles.TryGetValue(id, out var style) ? style : ChefStyle.None;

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
        _styles = null;
        _carryBoost = 0;
        _cooldown = null;
        Cloak.Reset();
        Shepherd.Reset();
        Hunt.Reset();
        Bowling.Reset();
        Listening.Reset();
        Sentry.Reset();
    }

    internal static void Offer(ChefController chef, int rats, System.Func<int, int> pick, System.Func<ChefStyle, bool> enabled) =>
        ChefChoice.Prepare(chef, Style(chef.OwnerClientId), rats, pick, enabled);

    internal static bool Choose(ChefController chef, byte action)
    {
        if (!ChefChoice.Select(chef, action, out var style))
            return false;
        _styles[chef.OwnerClientId] = style;
        return true;
    }

    public static bool Begin(ChefController chef)
    {
        if (!chef || !chef.IsServer || !chef.IsSpawned || ChefStun.Active(chef))
            return false;
        ChefChoice.Lock();
        var style = Style(chef.OwnerClientId);
        if (style is ChefStyle.Shepherd or ChefStyle.Bowler)
        {
            if (!(style == ChefStyle.Shepherd ? Shepherd.Begin(chef) : Bowling.Begin(chef)))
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
        _cooldown.Spend(now);
        return true;
    }

    public static bool Tick()
    {
        bool changed = Cloak.Tick();
        changed |= Listening.Resolve();
        changed |= Sentry.Tick();
        changed |= Recall.Tick();
        changed |= Bowling.Tick();
        changed |= Shepherd.Tick();
        changed |= Hunt.Tick();
        return changed;
    }

    public static void Write(PlayerController player, ref Frame frame)
    {
        if (player is ChefController)
        {
            frame.Style = Style(player.OwnerClientId);
            frame.CarryBoost = _carryBoost;
            if (frame.Style is not (ChefStyle.Cloak or ChefStyle.Shepherd or ChefStyle.Bowler))
            {
                frame.Wait = _cooldown.Remaining(player.NetworkManager.ServerTime.Time);
                frame.Cooldown = _cooldown.Duration +
                    (frame.Style == ChefStyle.Listen && Listening.Repeated ? Listen.ExtraCooldown : 0);
            }
        }
        Hunt.Write(ref frame);
        Shepherd.Write(player, ref frame);
        Cloak.Write(ref frame);
        Listening.Write(player, ref frame);
        Sentry.Write(player, ref frame);
    }
}
