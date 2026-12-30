using HarmonyLib;
using RatLab.API;

namespace RatLab.Advanced;

internal static partial class Projection
{
    // 只跟踪有机会抽到通灵师的那个席位。已绑定的幽灵不能把资格交给下一具幽灵。
    private sealed class FirstLife
    {
        internal ulong Owner;
        internal object Client;
        internal RatController Dying;
        internal GhostController Ghost;
        internal ulong GhostId;
        internal bool Dead;

        internal bool Connected => GameManager.instance.NetworkManager.ConnectedClients.TryGetValue(Owner, out var client) &&
            ReferenceEquals(Client, client);
    }

    private static FirstLife _life;

    internal static void TrackLife(ulong? seat)
    {
        _life = seat is ulong owner && GameManager.instance.NetworkManager.ConnectedClients.TryGetValue(owner, out var client)
            ? new FirstLife { Owner = owner, Client = client } : null;
    }

    // 原版等死亡动画结束才创建幽灵。职业取真实死亡时的那一张，不能等三秒后再看百变牌组。
    internal static bool CheckDeath()
    {
        var life = _life;
        if (life == null || (life.Dead && life.Ghost is not null))
            return false;
        if (!life.Connected)
        {
            _life = null;
            return false;
        }
        var player = Round.ControlledPlayer(life.Owner);
        if (!life.Dead)
        {
            var rat = life.Dying ?? player as RatController;
            if (!rat || !rat.IsSpawned || rat.OwnerClientId != life.Owner ||
                rat.RatStateVar.Value != RatController.RatState.Dead)
                return false;
            if (life.Dying is null && Jobs.Assigned(life.Owner) != Job.Medium)
            {
                _life = null;
                return false;
            }
            life.Dead = true;
            life.Dying = null;
        }
        if (player is not GhostController ghost || !ghost || !ghost.IsSpawned || ghost == Spirit)
            return false;
        if (life.Ghost is not null && (life.Ghost != ghost || life.GhostId != ghost.NetworkObjectId))
        {
            _life = null;
            return false;
        }
        life.Ghost = ghost;
        life.GhostId = ghost.NetworkObjectId;
        return true;
    }

    internal static bool CanReturnAfterDeath(GhostController ghost)
    {
        if (!ghost || !ghost.IsSpawned || ghost.ControllingClientIdVar.Value != ghost.OwnerClientId)
            return false;
        if (!ghost.IsServer)
            return ghost.IsOwner && ghost.IsControlled && LocalView.TryGetActorFrame(ghost, out var state) &&
                state.Job == Job.Medium && state.BoostUntil == 0;
        return _life is { Dead: true } life && life.Ghost == ghost && life.GhostId == ghost.NetworkObjectId &&
            life.Owner == ghost.OwnerClientId && Plugin.Active && life.Connected && Round.ControlledPlayer(life.Owner) == ghost;
    }

    internal static bool TryRevive(ulong owner)
    {
        if (Round.ControlledPlayer(owner) is not GhostController ghost || !ghost || !ghost.IsServer)
            return false;
        var vessel = Destination(ghost, null);
        if (!vessel || !Inhabit(ghost, vessel, null))
            return false;
        _life = null;
        CageHunger.Revived(owner);
        return true;
    }

    // 法阵先创建新鼠再销毁幽灵。同帧的原版控制名单可能仍以刚销毁的幽灵为首项。
    [HarmonyPostfix, HarmonyPatch(typeof(GameManager), nameof(GameManager.ReviveGhostRatServerRpc))]
    private static void Revived(bool __runOriginal, (GhostController Ghost, ulong Owner, int Round, int Uses) __state)
    {
        var (ghost, owner, round, uses) = __state;
        if (!__runOriginal || ghost is null || (ghost && ghost.IsSpawned) || !Plugin.Active || round != Round.Id)
            return;
        foreach (var rat in GameManager.instance.RatControllers)
        {
            if (!rat || !rat.IsSpawned || rat.RatStateVar.Value == RatController.RatState.Dead ||
                rat.OwnerClientId != owner || rat.ControllingClientIdVar.Value != owner)
                continue;
            if (_life?.Owner == owner)
                _life = null;
            CageHunger.Revived(owner);
            RitualUses.Spend(uses);
            return;
        }
    }
}
