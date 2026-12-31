using System.Collections.Generic;
using RatLab.API;

namespace RatLab.Advanced;

/// <summary>格斗家：爆发时冲刺不耗体力；被抱时的挣扎与挣脱沿用 <see cref="Jobs.Pull"/>，爆发与挣脱各自冷却。</summary>
internal sealed class Fighter : RoleLogic
{
    internal static readonly TextTable Text = new(typeof(Fighter), "fighter");
    // 默认值和范围见 docs/design.md 的可调数值表。
    internal static readonly RoleNumber CooldownNumber = new("cooldown", initial: 45, min: 5, max: 120);
    internal static readonly RoleNumber Stamina = new("stamina", initial: 4, min: 1, max: 15);
    internal static readonly RoleNumber Escape = new("escape", initial: 8, min: 2, max: 30, step: 2);
    internal static readonly RoleNumber Stun = new("stun", initial: 10, min: 5, max: 20, step: 5, scale: 10);

    [BuiltInRole]
    internal static RoleInfo Info => new("fighter", Text)
    {
        Duty = RoleDuty.Vanguard,
        Cooldown = CooldownNumber,
        Duration = Stamina,
        Numbers = new[] { Escape, Stun },
        AllowWhile = Situation.Busy,
        BlockWhile = Situation.Tunnel | Situation.Covered,
        Logic = () => new Fighter(),
        View = () => new FighterView()
    };

    // 本局锁定的数值开局就发给了全员，每台电脑都读那一份。
    internal static float CooldownSeconds => RoleRuntime.Number(Job.Fighter, CooldownNumber);
    internal static float StaminaSeconds => RoleRuntime.Number(Job.Fighter, Stamina);
    internal static int EscapePresses => (int)RoleRuntime.Number(Job.Fighter, Escape);
    internal static float StunSeconds => RoleRuntime.Number(Job.Fighter, Stun);

    // 首份状态和数值可能同时抵达。检帧时优先读随包送来的那一份，再读已装好的本局数值。
    internal static int EscapeLimit(IReadOnlyList<RoleValues> incoming)
    {
        var role = RoleRuntime.Of(Job.Fighter);
        if (role == null)
            return 0;
        if (incoming != null)
        {
            for (int i = 0; i < incoming.Count; i++)
                if (incoming[i].Role == role.Key)
                    return (int)new RoleSheet(role, incoming[i].Values).Of(Escape);
            return 0;
        }
        return RoleRuntime.LiveSheet(role) is { } sheet ? (int)sheet.Of(Escape) : 0;
    }

    protected override bool OnUse(in RoleUse use) => Rat is { } rat && RatStatus.Free(rat);
}

internal sealed class FighterView : RoleView
{
    protected override string Status() => Active || Wait > 0f ? null : Fighter.Text["fighter.action"];
    protected override string Hint() => Active ? null : Wait > 0f ? "fighter.shared" : "fighter.ready";
}
