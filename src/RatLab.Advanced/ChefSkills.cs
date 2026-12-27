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
        Listening.Reset();
        Hunt.Reset();
    }

    public static bool Begin(ChefController chef)
    {
        if (!chef || !chef.IsServer || !chef.IsSpawned)
            return false;
        var style = Style(chef.OwnerClientId);
        if (style == ChefStyle.Scarecrow && FieldEffects.DecoyFor(chef.NetworkObjectId))
            return Recall.Begin(chef);

        double now = chef.NetworkManager.ServerTime.Time;
        if (!_cooldown.Ready(now, !chef.IsHoldingItem))
            return false;
        switch (style)
        {
            case ChefStyle.Listen:
                if (!Listening.Begin(chef))
                    return false;
                break;
            case ChefStyle.Scarecrow:
                FieldEffects.Scarecrow(chef);
                break;
            case ChefStyle.Hunt:
                if (!Hunt.Begin(chef))
                    return false;
                break;
            case ChefStyle.Dash:
                if (!Dash.Begin(chef))
                    return false;
                break;
            case ChefStyle.Ticket:
                if (!Ticket.Begin(chef))
                    return false;
                break;
            default:
                return false;
        }
        Stealth.Break(chef);
        if (style != ChefStyle.Hunt || Hunt.Locked)
            _cooldown.Spend(now);
        return true;
    }

    public static bool Tick()
    {
        bool changed = Hunt.Tick();
        if (changed && Hunt.Locked)
            _cooldown.Spend(GameManager.instance.NetworkManager.ServerTime.Time);
        changed |= Listening.Resolve();
        changed |= Recall.Tick();
        changed |= Ticket.Tick();
        return changed;
    }

    public static void Write(PlayerController player, ref Frame frame)
    {
        if (player is ChefController)
        {
            frame.Style = Style(player.OwnerClientId);
            frame.CarryBoost = _carryBoost;
            frame.Wait = _cooldown.Remaining(player.NetworkManager.ServerTime.Time);
            frame.Cooldown = _cooldown.Duration;
        }
        Hunt.Write(player, ref frame);
        Listening.Write(player, ref frame);
    }
}
