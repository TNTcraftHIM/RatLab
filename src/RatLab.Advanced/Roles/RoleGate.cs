using RatLab.API;

namespace RatLab.Advanced;

// 哪些情形下按不出技能。房主核对按键和本人的技能条都查这里，两边不会对不上。
internal static class RoleGate
{
    private const Situation Rats = Situation.Held | Situation.Caged | Situation.Trapped | Situation.Ghost | Situation.Busy;
    private const Situation Chef = Situation.Carrying;

    // 只管第一次按下去的那一刻，生效以后看 Breaks。Away 声明了也不放开。
    internal static Situation Blocks(Role role) =>
        ((role.Side == RoleSide.Chef ? Chef : Rats) & ~role.AllowWhile) | role.BlockWhile | Situation.Away;

    // 被抱着也能放的职业，那时按一下先试技能，没放成才当作拉扯。拉扯跟着按键请求走，原版嘲讽不再算一次。
    internal static bool TakesTug(Role role) => !role.Passive && (role.AllowWhile & Situation.Held) != 0;

    // 生效期间遇到就收招。踩中鼠夹、进碗、读条和厨师抱起鼠都不收。
    internal static Situation Breaks(Role role) => (Situation.Held | Situation.Caged) & ~role.AllowWhile;
}
