using System;
using System.Collections.Generic;
using System.Linq;

namespace RatLab.Advanced;

internal sealed class RotationDeck
{
    private readonly Job[] _pool;
    private readonly Func<int, int> _pick;
    private Job _current = Job.None;

    public RotationDeck(IEnumerable<Job> roster, Func<Job, bool> enabled, Func<int, int> pick)
    {
        enabled ??= JobDraw.EnabledByDefault;
        var rats = roster.Where(job => job is not (Job.Chef or Job.Ghost)).ToArray();
        _pool = JobDraw.Roles.Where(job => job != Job.Wildcard && enabled(job))
            .Where(job => rats.Length > 1 || !JobDraw.NeedsTeammate(job))
            .Where(job => JobDraw.CanRepeat(job) || !rats.Contains(job))
            .ToArray();
        _pick = pick;
    }

    public Job Next()
    {
        if (_pool.Length == 0)
            return Job.None;

        // 抽走新技能，放回上一项。空档从第二次起才参与，当前项永远不在池中。
        int index = _pool.Length == 1 ? 0 : _pick(_pool.Length);
        (_current, _pool[index]) = (_pool[index], _current);
        return _current;
    }
}
