using System.Collections.Generic;
using RatLab.API;

namespace RatLab.Advanced;

// 每个可能持有首死技能的席位只登记一次，复活或用掉资格后不再登记。
internal sealed class FirstLife
{
    private static readonly List<FirstLife> Lives = new();
    private ulong _owner;
    private object _client;
    private RatController _dying;
    private GhostController _ghost;
    private ulong _ghostId;
    private Job _skill;

    private bool Connected => GameManager.instance.NetworkManager.ConnectedClients.TryGetValue(_owner, out var client) &&
        ReferenceEquals(_client, client);

    internal static void Track(ulong owner)
    {
        if (GameManager.instance.NetworkManager.ConnectedClients.TryGetValue(owner, out var client))
            Lives.Add(new FirstLife { _owner = owner, _client = client });
    }

    internal static void Reset() => Lives.Clear();

    private static FirstLife Find(ulong owner)
    {
        foreach (var life in Lives)
            if (life._owner == owner)
                return life;
        return null;
    }

    internal static void Consume(ulong owner) => Lives.Remove(Find(owner));

    // 离体结束后仍有同一具幽灵。等远端原身确实死亡，不能把主动归位或弃身算进来。
    internal static void Dying(RatController rat, GhostController ghost)
    {
        var life = Find(rat.OwnerClientId);
        if (life == null || life._skill != Job.None)
            return;
        life._dying = rat;
        life._ghost = ghost;
        life._ghostId = ghost.NetworkObjectId;
    }

    // 在百变轮换前记录死亡时的技能。原版等死亡动画结束才创建幽灵。
    internal static bool CheckDeath()
    {
        bool changed = false;
        for (int i = Lives.Count - 1; i >= 0; i--)
        {
            var life = Lives[i];
            if (life._skill != Job.None && life._ghost is not null)
                continue;
            if (!life.Connected)
            {
                Lives.RemoveAt(i);
                continue;
            }
            var player = Round.ControlledPlayer(life._owner);
            if (life._skill == Job.None)
            {
                var rat = life._dying ?? player as RatController;
                if (!rat || !rat.IsSpawned || rat.OwnerClientId != life._owner ||
                    rat.RatStateVar.Value != RatController.RatState.Dead)
                    continue;
                life._skill = life._dying is null ? Jobs.Assigned(life._owner) : Job.Medium;
                if (life._skill is not (Job.Medium or Job.Tarot))
                {
                    Lives.RemoveAt(i);
                    continue;
                }
                life._dying = null;
            }
            if (player is not GhostController ghost || !ghost || !ghost.IsSpawned || ghost == Projection.Spirit)
                continue;
            if (life._ghost is not null && (life._ghost != ghost || life._ghostId != ghost.NetworkObjectId))
            {
                Lives.RemoveAt(i);
                continue;
            }
            life._ghost = ghost;
            life._ghostId = ghost.NetworkObjectId;
            changed = true;
        }
        return changed;
    }

    internal static Job Skill(GhostController ghost)
    {
        if (!ghost || !ghost.IsServer || !ghost.IsSpawned || !Plugin.Active ||
            ghost.ControllingClientIdVar.Value != ghost.OwnerClientId || Shepherd.IsMole(ghost.OwnerClientId))
            return Job.Ghost;
        var life = Find(ghost.OwnerClientId);
        return life != null && life._skill != Job.None && life._ghost == ghost && life._ghostId == ghost.NetworkObjectId &&
            life.Connected && Round.ControlledPlayer(life._owner) == ghost ? life._skill : Job.Ghost;
    }
}
