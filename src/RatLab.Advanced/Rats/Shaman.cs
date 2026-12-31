using RatLab.API;

namespace RatLab.Advanced;

/// <summary>萨满：落雷让厨师松手，厨师空手也进冷却。</summary>
internal sealed class Shaman : RoleLogic
{
    internal static readonly TextTable Text = new(typeof(Shaman), "shaman");

    [BuiltInRole]
    internal static RoleInfo Info => new("shaman", Text)
    {
        Duty = RoleDuty.Support,
        // 默认值和范围见 docs/design.md 的可调数值表。
        Cooldown = new RoleNumber("cooldown", initial: 90, min: 10, max: 180),
        AllowWhile = Situation.Busy,
        Logic = () => new Shaman(),
        View = () => new ShamanView()
    };

    protected override bool OnUse(in RoleUse use) => Powers.TryThunder(Rat);
}

internal sealed class ShamanView : RoleView
{
    // 冷却时都不写，技能条照常倒数。
    protected override string Status() => Wait > 0f ? null : Shaman.Text["shaman.action"];
    protected override string Hint() => Wait > 0f ? null : "shaman.ready";
}
