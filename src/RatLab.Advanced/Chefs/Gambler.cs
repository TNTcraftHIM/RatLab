using RatLab.API;
using Unity.Netcode;

namespace RatLab.Advanced;

/// <summary>赌徒：把附近的一只鼠和自己一起拉进猜碗局。猜碗流程在 <see cref="Gamble"/>。</summary>
internal sealed class Gambler : RoleLogic
{
    internal static readonly TextTable Text = new(typeof(Gambler), "gambler");
    // 默认值和范围见 docs/design.md 的可调数值表。
    private static readonly RoleNumber CooldownOption = new("cooldown", initial: 30, min: 15, max: 120);
    internal static readonly RoleNumber Range = new("range", initial: 6, min: 2, max: 12);
    private static readonly RoleNumber Time = new("time", initial: 6, min: 2, max: 10);

    [BuiltInRole]
    internal static RoleInfo Info => new("gambler", Text)
    {
        Side = RoleSide.Chef,
        Cooldown = CooldownOption,
        Numbers = new[] { Range, Time },
        // 厨师默认只挡 Carrying，读条中也不能突然进猜碗房间。
        BlockWhile = Situation.Busy,
        Logic = () => new Gambler(),
        View = () => new GamblerView()
    };

    // 旁人的暂离牌要按本局猜碗时限画倒计时圈，每台电脑都读那一份。
    internal static float Seconds => RoleRuntime.Number(ChefStyle.Gambler, Time);
    internal static float CooldownSeconds => RoleRuntime.Number(ChefStyle.Gambler, CooldownOption);

    protected override bool OnUse(in RoleUse use) =>
        Gamble.Start(this, (int)Number(Range), (int)Number(Time));

    protected override void OnTick()
    {
        // 结束时马上刷新全员状态，不等多半拍的定时同步。
        if (!Gamble.Idle && Gamble.Tick(Chef.NetworkManager.ServerTime.Time))
            Plugin.Refresh();
    }

    protected override void OnEnd() => Gamble.Reset();

    internal void Nobody() => Refuse("gambler.nobody");
    internal void Pull(PlayerController player) => Occupy(player);
    internal void Return(PlayerController player) => Release(player);
}

internal sealed class GamblerView : RoleView
{
    protected override bool OnPress(ref NetworkObject target)
    {
        if (Gamble.CanUse(Chef))
            return true;
        NativeHud.Denied();
        return false;
    }

    protected override string Status() => Wait > 0f ? null : Gambler.Text["gambler.action"];
    protected override string Hint() => Wait > 0f ? null : "gambler.ready";
}
