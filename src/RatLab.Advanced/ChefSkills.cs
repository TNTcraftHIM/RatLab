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
        Shepherd.Reset();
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

    public static bool Tick() => Cloak.Prune();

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
            frame.Wait = _cooldown.Remaining(player.NetworkManager.ServerTime.Time);
            frame.Cooldown = _cooldown.Duration;
        }
        Hunt.Write(ref frame);
        Shepherd.Write(player, ref frame);
        Cloak.Write(ref frame);
        // 监听提示仍沿用原来的 Cue 帧，判定本身由 EchoChef.OnTick 驱动。
        Listening.Write(player, ref frame);
        Sentry.Write(player, ref frame);
    }
}
