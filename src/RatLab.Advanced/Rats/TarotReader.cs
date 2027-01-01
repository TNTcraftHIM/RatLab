using RatLab.API;
using Unity.Netcode;

namespace RatLab.Advanced;

/// <summary>塔罗师：给自己或准星下的队友抽一张牌。首次死亡后可按本局冷却反复抽牌自救。牌效都在 <see cref="Tarot"/>。</summary>
internal sealed class TarotReader : RoleLogic, IGhostCooldown
{
    [BuiltInRole]
    internal static RoleInfo Info => new("tarot", Words.Cards)
    {
        Duty = RoleDuty.Support,
        // 默认值和范围见 docs/design.md 的可调数值表。
        Cooldown = new RoleNumber("cooldown", initial: 30, min: 10, max: 120),
        AllowWhile = Situation.Caged | Situation.Ghost,
        // 在碗下或洞口抽，要挪动身体的牌会被剔掉，等于挑牌。
        BlockWhile = Situation.Tunnel | Situation.Covered | Situation.Carrying,
        Logic = () => new TarotReader(),
        View = () => new TarotView()
    };

    protected override bool OnUse(in RoleUse use) => Player is GhostController ghost ? Tarot.LastDraw(ghost) :
        // 自抽也要明确选中自己。准星指着不能抽的鼠时没有目标，不能改成给自己抽。
        use.Target && Tarot.Draw(Rat, use.Target.NetworkObjectId);
}

internal sealed class TarotView : RoleView
{
    private bool LastDraw => Player is GhostController;
    private RatController _target;

    protected override NetworkObject Target()
    {
        _target = Rat ? Tarot.Aim(Rat) : null;
        return _target ? _target.NetworkObject : null;
    }

    protected override string Blocked() => LastDraw || _target ? null : "";

    // 冷却时都不写，技能条照常倒数。
    protected override string Status() => Wait > 0f ? null :
        Words.Cards[LastDraw ? "tarot.last-action" : _target == Rat ? "tarot.action" : "tarot.ally-action"];

    protected override string Hint() => Wait > 0f ? null :
        LastDraw ? "tarot.last" : !_target || _target == Rat ? null : "tarot.ally";
}
