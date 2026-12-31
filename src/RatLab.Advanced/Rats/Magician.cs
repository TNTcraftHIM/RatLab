using RatLab.API;

namespace RatLab.Advanced;

/// <summary>魔术师：和随机队友交换位置，也交换被抱着的状态。</summary>
internal sealed class Magician : RoleLogic
{
    internal static readonly TextTable Text = new(typeof(Magician), "magician");
    // 成功后扣发起者的饱食度，百分点。默认值和范围见 docs/design.md 的可调数值表。
    internal static readonly RoleNumber Cost = new("cost", initial: 15, min: 0, max: 60);

    [BuiltInRole]
    internal static RoleInfo Info => new("magician", Text)
    {
        Duty = RoleDuty.Support,
        // 至少要有一名队友可换。
        MinRats = 2,
        Cooldown = new RoleNumber("cooldown", initial: 20, min: 5, max: 120),
        Numbers = new[] { Cost },
        // 被抱着时先试换位，换不了这一下才算挣扎。
        AllowWhile = Situation.Held | Situation.Caged | Situation.Busy,
        BlockWhile = Situation.Tunnel | Situation.Covered,
        Logic = () => new Magician(),
        View = () => new MagicianView()
    };

    protected override bool OnUse(in RoleUse use) => Swap.Try(Rat, Number(Cost) / 100f);
}

internal sealed class MagicianView : RoleView
{
    private float Share => Number(Magician.Cost) / 100f;

    protected override string Blocked() => !Rat ? null :
        Rat.IsHeldByChef ? Swap.CanSwapHeld(Rat, Share) ? null : "magician.blocked" :
        !Swap.Free(Rat) ? "magician.blocked" :
        SwapRules.CanPay(Rat.HungerAmountVar.Value, Share) ? null : "magician.hungry";

    protected override string Hint() => Wait > 0f || !Rat ? null :
        Rat.IsHeldByChef ? "magician.held" : Rat.IsInCage() ? "magician.caged" : "magician.ready";

    protected override string Status() => Wait > 0f ? null : Magician.Text["magician.action"];
}
