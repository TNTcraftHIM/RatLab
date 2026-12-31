using RatLab.API;

namespace RatLab.Advanced;

/// <summary>
/// 一名老鼠这一局的首次死亡，只在房主那边。放开 <see cref="Situation.Ghost"/> 的职业，死后能放成一次。
/// 换了职业不重新数，所以和每次新建的 <see cref="RoleRun"/> 分开放。
/// </summary>
internal sealed class RoleLife
{
    private int _deaths;
    private bool _dead;
    // 首次死亡时的职业。死后百变鼠照常轮换，机会仍归死时那一个。
    private Role _role;

    // 每帧在换职业之前记一次。dead 是真的死了，离体不算。
    internal void See(bool dead, Role role)
    {
        if (dead && !_dead && ++_deaths == 1)
            _role = role;
        _dead = dead;
    }

    internal bool LastChance(Role role) => _dead && _deaths == 1 && _role == role && (role.AllowWhile & Situation.Ghost) != 0;

    internal void Spend() => _role = null;
}
