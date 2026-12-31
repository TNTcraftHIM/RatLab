using RatLab.API;

namespace RatLab.Advanced;

/// <summary>萨满：落雷让厨师松手，厨师空手也进冷却。</summary>
internal sealed class Shaman : RoleLogic
{
    internal static readonly TextTable Text = new(typeof(Shaman), "shaman");
    internal const byte Result = 1;
    // 默认值和范围见 docs/design.md 的可调数值表。
    private static readonly RoleNumber Stun = new("stun", initial: 10, min: 0, max: 20, step: 5, scale: 10);

    [BuiltInRole]
    internal static RoleInfo Info => new("shaman", Text)
    {
        Duty = RoleDuty.Support,
        Cooldown = new RoleNumber("cooldown", initial: 90, min: 10, max: 180),
        Numbers = new[] { Stun },
        AllowWhile = Situation.Busy,
        Logic = () => new Shaman(),
        View = () => new ShamanView(),
        Received = ShamanView.Receive
    };

    // 厨师那台电脑也要按本局数值停住自己。
    internal static float StunSeconds => RoleRuntime.Number(Job.Shaman, Stun);

    protected override bool OnUse(in RoleUse use)
    {
        if (!Powers.TryThunder(Rat, out var outcome))
            return false;
        SignalSelf(Result, outcome);
        return true;
    }
}

internal sealed class ShamanView : RoleView
{
    // 放完落雷后无论厨师有没有东西，都在左下向萨满报告本次结果。
    internal static void Receive(RoleSignal signal)
    {
        if (signal.Code != Shaman.Result)
            return;
        string text = signal.Read<ThunderOutcome>().Describe(key => Shaman.Text[key], (key, count) => Shaman.Text.Format(key, count));
        NativeHud.Say(text, HudCueRules.ReadSeconds(text, 2f));
    }

    // 冷却时都不写，技能条照常倒数。
    protected override string Status() => Wait > 0f ? null : Shaman.Text["shaman.action"];
    protected override string Hint() => Wait > 0f ? null : "shaman.ready";
}
