using RatLab.API;

namespace RatLab.Advanced;

/// <summary>
/// 侦察员：隔墙看厨师和最近的任务。剪影由 <see cref="ScoutVision"/> 画，
/// 真人厨师看见他时亮屏幕边缘的警觉在 <see cref="ScoutAlert"/>，都只看本人的状态帧。
/// </summary>
internal sealed class Scout : RoleLogic
{
    internal static readonly TextTable Text = new(typeof(Scout), "scout");
    // 起手至少要剩这么多，每次也至少扣这么多，连按不能白看。
    internal const float Minimum = 1.5f;
    // 默认值和范围见 docs/design.md 的可调数值表。
    internal static readonly RoleReserve Reserve = new(
        seconds: new RoleNumber("reserve", initial: 4, min: 2, max: 15), minStart: Minimum, minSpend: Minimum,
        rest: new RoleNumber("rest", initial: 6, min: 0, max: 60),
        refill: new RoleNumber("refill", initial: 6, min: 1, max: 20));

    [BuiltInRole]
    internal static RoleInfo Info => new("scout", Text)
    {
        Duty = RoleDuty.Ranger,
        Repeatable = true,
        Reserve = Reserve,
        AllowWhile = Situation.Busy,
        Logic = () => new Scout(),
        View = () => new ScoutView()
    };

    protected override void OnAgain(in RoleUse use) => Stop();
}

internal sealed class ScoutView : RoleView
{
    protected override string Hint() => Active ? "scout.active" : Wait > 0f ? null : "scout.ready";
    protected override string Status() => Wait > 0f ? null : Scout.Text[Active ? "scout.stop" : "scout.action"];
}
