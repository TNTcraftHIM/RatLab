using RatLab.API;
using Unity.Netcode;

namespace RatLab.Advanced;

/// <summary>放逐者：在准星处放下光圈，沾到的鼠被带去闯关。落点在 ExileAim，圈和闯关在 Exile。</summary>
internal sealed class Exiler : RoleLogic
{
    internal static readonly TextTable Text = new(typeof(Exiler), "exile");
    // 默认值和范围见 docs/design.md 的可调数值表。圈的大小是直径，按鼠的身宽计。
    private static readonly RoleNumber Time = new("time", initial: 30, min: 25, max: 60),
        Cost = new("cost", initial: 20, min: 0, max: 33),
        Ring = new("ring", initial: 20, min: 10, max: 40, step: 5, scale: 10),
        Stay = new("stay", initial: 5, min: 0, max: 10, scale: 10);

    [BuiltInRole]
    internal static RoleInfo Info => new("exile", Text)
    {
        Side = RoleSide.Chef,
        Numbers = new[] { Time, Cost, Ring, Stay },
        Logic = () => new Exiler(),
        View = () => new ExilerView()
    };

    // 闯关的鼠、看路标的人和预览圈都在别人的电脑上。本局数值开局就发给了全员，都读那一份。
    internal static float Seconds => RoleRuntime.Number(ChefStyle.Exile, Time);
    internal static float MissPercent => RoleRuntime.Number(ChefStyle.Exile, Cost);
    internal static float RingRadius => AimRules.RingRadius(RoleRuntime.Number(ChefStyle.Exile, Ring), ExileAim.BodyRadius());

    // 落圈成功就进冷却，不等结果。
    protected override bool OnUse(in RoleUse use) => Exile.Begin(this, DuelAim.View(use.Eye, use.Aim), Number(Stay));

    protected override void OnTick()
    {
        // 闯关结束要当场告诉全员，那只鼠才能马上回场。
        if (Exile.Tick())
            Plugin.Refresh();
    }

    protected override void OnEnd() => Exile.Reset();

    internal void Pull(RatController rat) => Occupy(rat);
    internal void Return(RatController rat) => Release(rat);

    // 放空或鼠没通关，剩余冷却减半。
    internal void HalveWait() => Wait /= 2;
    internal void Recent() => Refuse("exile.recent");
}

internal sealed class ExilerView : RoleView
{
    private static bool Away => Exile.State.Kind != ExileKind.None;

    // 放不了圈时当场提示，不发请求。
    protected override bool OnPress(ref NetworkObject target)
    {
        if (Away)
            NativeHud.Denied();
        else if (Exile.CanDrop(Chef))
            return true;
        else
            NativeHud.Refused(Exiler.Text["exile.far"]);
        return false;
    }

    // 能放时脚下的预览圈跟着准星走。
    protected override void OnTick() => AimFx.Preview(Wait <= 0f && Exile.Ready(Chef) ? Chef : null);
    protected override void OnEnd() => AimFx.Preview(null);

    protected override string Blocked() => Away ? "exile.active" : null;
    protected override string Hint() => Away ? "exile.active" : Wait > 0f ? null : "exile.aim";
    protected override string Status() => Away || Wait > 0f ? null : Exiler.Text["exile.action"];

    // 自己放逐的那只还没回来时亮成金色。
    protected override bool Glow() => Away && Chef && Exile.State.Chef == Chef.NetworkObjectId &&
        Exile.State.Until > Chef.NetworkManager.ServerTime.Time;
}
