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
    private bool _lost;
    // 首次死亡时的职业。死后百变鼠照常轮换，机会仍归死时那一个。
    private Role _role;
    // 认准开局的连接和首死后的第一具幽灵。换了连接或换了幽灵，旧机会作废。
    private object _client;
    private GhostController _ghost;
    private ulong _ghostId;

    internal RoleLife(object client = null) => _client = client;

    // 每帧在换职业之前记一次。dead 是真的死了，离体不算。
    internal void See(bool dead, Role role, GhostController ghost = null, object client = null)
    {
        SeeClient(client);
        if (!dead)
        {
            if (_ghost is not null)
                Spend();
            _dead = false;
            return;
        }
        if (!_dead && ++_deaths == 1 && !_lost)
            _role = role;
        _dead = true;
        if (_deaths != 1 || _lost)
            return;
        if (ghost)
        {
            if (_ghost is null)
            {
                _ghost = ghost;
                _ghostId = ghost.NetworkObjectId;
            }
            else if (!ReferenceEquals(_ghost, ghost) || _ghostId != ghost.NetworkObjectId)
                Spend();
        }
        else if (_ghost is not null)
            Spend();
    }

    internal void SeeClient(object client)
    {
        if (client != null)
        {
            if (_client == null)
                _client = client;
            else if (!ReferenceEquals(_client, client))
                Spend();
        }
        else if (_client != null)
            Spend();
    }

    internal bool LastChance(Role role) => !_lost && _dead && _deaths == 1 && _role == role &&
        (role.AllowWhile & Situation.Ghost) != 0;

    internal void Spend()
    {
        _lost = true;
        _role = null;
    }
}
