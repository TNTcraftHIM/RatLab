using System.Collections.Generic;
using HarmonyLib;
using RatLab.API;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.Advanced;

/// <summary>离体时绑定原身体和本次生成的幽灵。归位恢复控制，借尸沿用原版复活的创建方式。</summary>
[HarmonyPatch]
internal static partial class Projection
{
    private static GhostController _spirit;
    private static RatController _clientBody;
    private static RatController _dying;
    private static GhostController _dyingGhost;
    private static ulong _dyingGhostId;

    public static RatController Body { get; private set; }
    public static bool Active => Body;

    internal static bool Busy(ulong seat) => (Body && Plugin.Seat(Body) == seat) ||
        (_dying && _dying.IsSpawned && _dying.RatStateVar.Value != RatController.RatState.Dead &&
         Plugin.Seat(_dying) == seat && Plugin.Online(seat));

    // 离体超时后，原身归远端所有，要等对方真正写回死亡才算死。期间换了幽灵则作废。
    internal static bool WaitingDeath(GhostController ghost, out bool replaced)
    {
        replaced = false;
        if (_dying is null)
            return false;
        if (!_dying || !_dying.IsSpawned || !Plugin.Online(Plugin.Seat(_dying)))
        {
            ClearDying();
            return false;
        }
        if (!ghost || ghost.OwnerClientId != _dying.OwnerClientId)
            return false;
        if (_dying.RatStateVar.Value != RatController.RatState.Dead)
            return true;
        replaced = !ReferenceEquals(ghost, _dyingGhost) || ghost.NetworkObjectId != _dyingGhostId;
        ClearDying();
        return false;
    }

    private static void ClearDying()
    {
        _dying = null;
        _dyingGhost = null;
        _dyingGhostId = 0;
    }
    public static GhostController Spirit
    {
        get
        {
            var game = GameManager.instance;
            if (!game || !Body || !Body.IsSpawned || !_spirit || !_spirit.IsSpawned ||
                Body.ControllingClientIdVar.Value != RatStatus.Parked || _spirit.OwnerClientId != Body.OwnerClientId)
                return null;
            var net = Body.NetworkManager;
            // 重开和断线都可能复用玩家编号，不能按编号收回另一局的幽灵。
            return net && ReferenceEquals(net, NetworkManager.Singleton) && net.IsHost &&
                net.IsConnectedClient && !net.ShutdownInProgress && game.NetworkManager == net && _spirit.NetworkManager == net &&
                game.GetControlledPlayerControllerForClient(Body.OwnerClientId) == _spirit ? _spirit : null;
        }
    }

    public static bool TryLeave(RatController rat)
    {
        // Jobs 已核对职业、控制权、抱持、容器和管道。通灵师可以在笼内离体。
        if (Body || rat.HeldObject)
            return false;

        if (RatStatus.Interacting(rat))
            return false;

        ulong owner = rat.OwnerClientId;
        var game = GameManager.instance;
        game.CreateGhostRatServerRpc(owner, owner, rat.CharacterController.transform.position);
        if (game.GetControlledPlayerControllerForClient(owner) is not GhostController ghost || !ghost ||
            !ghost.IsSpawned || ghost.OwnerClientId != owner)
            return false;
        Body = rat;
        _spirit = ghost;
        if (_dying && _dying.OwnerClientId == owner)
            ClearDying();
        return true;
    }

    public static bool TryReturn(ulong owner)
    {
        if (!Body || !Body.IsServer || Body.OwnerClientId != owner)
            return false;
        var ghost = Spirit;
        var target = Destination(ghost, Body);
        if (!target)
            return false;

        if (target != Body)
            return Inhabit(ghost, target, Body);
        End(false);
        return true;
    }

    internal static RatController VesselFor(GhostController ghost)
    {
        var body = ghost ? BodyOf(ghost) : null;
        var target = Destination(ghost, body);
        return target != body ? target : null;
    }

    private static bool Inhabit(GhostController ghost, RatController vessel, RatController previous)
    {
        ulong owner = ghost.OwnerClientId;
        int round = Round.Id;
        // 只有放下物品会进入原版回调。确认松开且仍是同一对目标，再交出控制。
        if (ghost.HeldObject || vessel.HeldObject)
        {
            if (!ReleaseItem(ghost) || !vessel || !vessel.IsSpawned || !ReleaseItem(vessel))
                return false;
            if (!Plugin.Active || round != Round.Id || !ghost || !vessel || Round.ControlledPlayer(owner) != ghost ||
                (previous is not null && previous != Body) || Destination(ghost, previous) != vessel)
                return false;
        }

        var next = Object.Instantiate(PrefabManager.instance.RatObject);
        next.transform.position = vessel.CharacterController.transform.position;
        var rat = next.GetComponent<RatController>();
        // 主动借尸沿用这一条命的饱食度。死后还魂和法阵一样，使用新鼠的原版初值。
        ghost.ControllingClientIdVar.Value = RatStatus.Parked;
        if (previous)
        {
            rat.HungerAmountVar.Value = previous.HungerAmountVar.Value;
            Body = null;
            _spirit = null;
            previous.KillMeServerRpc();
        }
        vessel.NetworkObject.Despawn();
        ghost.NetworkObject.Despawn();
        rat.ControllingClientIdVar.Value = owner;
        next.SpawnWithOwnership(owner, destroyWithScene: true);
        return Plugin.Active && round == Round.Id && rat && rat.IsSpawned && rat.OwnerClientId == owner &&
            rat.ControllingClientIdVar.Value == owner;
    }

    private static bool ReleaseItem(PlayerController player)
    {
        var item = player.HeldObject;
        if (!item || item.HeldBy != player)
            return true;
        item.Drop(player);
        return !item || item.HeldBy != player;
    }

    public static void End(bool expired)
    {
        var rat = Body;
        var ghost = Spirit;
        Body = null;
        _spirit = null;
        ClearDying();
        if (!ghost || !rat.IsServer)
            return;

        // 玩家已经在幽灵里。远端拥有者写回原身死亡前，不能提前给这具幽灵还魂资格。
        bool dead = rat.RatStateVar.Value == RatController.RatState.Dead;
        if (dead || (expired && Plugin.Active))
        {
            if (!dead)
                rat.KillMeServerRpc();
            if (rat && rat.IsSpawned && rat.RatStateVar.Value != RatController.RatState.Dead)
            {
                _dying = rat;
                _dyingGhost = ghost;
                _dyingGhostId = ghost.NetworkObjectId;
            }
            return;
        }

        // 同帧争抢时幽灵的手部引用可能滞后，归位只能放下仍由它持有的物品。
        ReleaseItem(ghost);
        ghost.ControllingClientIdVar.Value = RatStatus.Parked;
        rat.ControllingClientIdVar.Value = rat.OwnerClientId;
        ghost.NetworkObject.Despawn();
    }

    // 客机不走房主的 End，跟随本机画面一起释放查找缓存。
    internal static void ForgetClientBody() => _clientBody = null;

    internal static RatController BodyOf(GhostController ghost)
    {
        if (ghost.IsServer)
            return ghost == Spirit ? Body : null;
        // 客机每帧画原身，只有同步的身体或控制关系失效时才重查名单。
        if (IsBodyOf(ghost, _clientBody))
            return _clientBody;
        _clientBody = null;
        foreach (var rat in GameManager.instance.RatControllers)
            if (IsBodyOf(ghost, rat))
            {
                _clientBody = rat;
                break;
            }
        return _clientBody;
    }

    // 只改动画自己的倒地判断，沿用原版的姿势、眼睛和尾巴。抓捕、计分仍读取真实鼠状态。
    [HarmonyTranspiler, HarmonyPatch(typeof(RatAnimation), "LateUpdate")]
    private static IEnumerable<CodeInstruction> DeathPose(IEnumerable<CodeInstruction> instructions) =>
        Transpilers.MethodReplacer(instructions,
            AccessTools.Method(typeof(RatController), nameof(RatController.IsStunnedOrDead)),
            AccessTools.Method(typeof(Projection), nameof(LooksDead)));

    internal static bool IsBody(RatController rat) =>
        rat.IsSpawned && rat.ControllingClientIdVar.Value == RatStatus.Parked &&
        (rat.IsServer ? rat == Body : GameManager.instance.GetControlledPlayerControllerForClient(rat.OwnerClientId) is GhostController);

    private static bool LooksDead(RatController rat) =>
        rat.IsStunnedOrDead() || (!rat.IsHeldByChef && IsBody(rat));

    // 法阵会生成新鼠。离体时不提示复活，房主也不为仍有身体的幽灵创建第二只鼠。
    [HarmonyPostfix, HarmonyPatch(typeof(Pentagram), nameof(Pentagram.CanBeInteractedBy))]
    private static void CanRevive(PlayerController po, ref bool __result)
    {
        if (__result && po is GhostController ghost && BodyOf(ghost))
            __result = false;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(GameManager), nameof(GameManager.ReviveGhostRatServerRpc))]
    private static bool Revive(NetworkBehaviourReference reference,
        out (GhostController Ghost, ulong Owner, int Round) __state)
    {
        __state = default;
        if (!reference.TryGet(out GhostController ghost) || !ghost || !ghost.IsSpawned ||
            ghost.ControllingClientIdVar.Value == RatStatus.Parked || ghost == Spirit)
            return false;
        if (ghost.IsServer && Plugin.Active && Round.ControlledPlayer(ghost.OwnerClientId) == ghost)
            __state = (ghost, ghost.OwnerClientId, Round.Id);
        return true;
    }

    // 身体死亡三秒后会再请求幽灵。期间名单可能变化，按实际控制关系判断。
    [HarmonyPrefix, HarmonyPatch(typeof(GameManager), nameof(GameManager.CreateGhostRatServerRpc))]
    private static bool Spawn(GameManager __instance, ulong ownerClientId, ulong controllingClientId)
    {
        return controllingClientId != RatStatus.Parked || !__instance.GetControlledPlayerControllerForClient(ownerClientId);
    }
}
