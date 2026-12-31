using RatLab.API;

namespace RatLab.Advanced;

/// <summary>赌徒把一只附近的鼠和厨师一起拉进猜碗局。猜碗流程仍复用原版交互和旧裁决。</summary>
internal sealed class Gambler : RoleLogic
{
    internal static readonly TextTable Text = new(typeof(Gambler), "gambler");
    internal static readonly RoleNumber CooldownNumber = new("cooldown", initial: 30, min: 15, max: 120);
    internal static readonly RoleNumber RangeNumber = new("range", initial: 6, min: 2, max: 12);
    internal static readonly RoleNumber TimeNumber = new("time", initial: 6, min: 2, max: 10);

    [BuiltInRole]
    internal static RoleInfo Info => new("gambler", Text)
    {
        Side = RoleSide.Chef,
        Cooldown = CooldownNumber,
        Numbers = new[]
        {
            RangeNumber,
            TimeNumber
        },
        BlockWhile = Situation.Busy,
        Logic = () => new Gambler(),
        View = () => new GamblerView()
    };

    protected override bool OnUse(in RoleUse use) =>
        Player is ChefController chef && Gamble.Start(chef, chef.NetworkManager.ServerTime.Time,
            (int)Number(RangeNumber), (int)Number(TimeNumber));
}

internal sealed class GamblerView : RoleView
{
    protected override string Status() => Wait > 0f ? null : Gambler.Text["gambler.action"];
    protected override string Hint() => Wait > 0f ? null : "gambler.ready";
}
