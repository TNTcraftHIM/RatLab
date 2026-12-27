using System.Collections.Generic;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.Advanced;

/// <summary>离体时绑定原身体和本次生成的幽灵。归位恢复控制，借尸沿用原版复活的创建方式。</summary>
[HarmonyPatch]
internal static class Projection
{
    private const ulong Parked = 999; // 游戏交出控制权时写入的值
    internal const float Reach = .75f;
    private static readonly RaycastHit[] PathHits = new RaycastHit[16];
    private static GhostController _spirit;

    public static RatController Body { get; private set; }
    public static bool Active => Body;
    public static GhostController Spirit
    {
        get
        {
            var game = GameManager.instance;
            if (!game || !Body || !Body.IsSpawned || !_spirit || !_spirit.IsSpawned ||
                Body.ControllingClientIdVar.Value != Parked || _spirit.OwnerClientId != Body.OwnerClientId)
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

        // 客机的交互候选只在本机更新。房主从机关上核对谁正在长按读条。
        foreach (var action in Object.FindObjectsByType<Interactable>(FindObjectsSortMode.None))
            if (action.IsTimingVar.Value && action.InteractionType == InteractionType.Status_RequireInteraction &&
                action.InteractingPlayer == rat)
                return false;

        ulong owner = rat.OwnerClientId;
        var game = GameManager.instance;
        game.CreateGhostRatServerRpc(owner, owner, rat.CharacterController.transform.position);
        if (game.GetControlledPlayerControllerForClient(owner) is not GhostController ghost || !ghost ||
            !ghost.IsSpawned || ghost.OwnerClientId != owner)
            return false;
        Body = rat;
        _spirit = ghost;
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

        if (target == Body)
            End(false);
        else
            Inhabit(ghost, target);
        return true;
    }

    internal static RatController VesselFor(GhostController ghost)
    {
        var body = ghost ? BodyOf(ghost) : null;
        var target = Destination(ghost, body);
        return target != body ? target : null;
    }

    private static RatController Destination(GhostController ghost, RatController body)
    {
        if (!ghost || !ghost.IsSpawned || !body || !body.IsSpawned || body.RatStateVar.Value == RatController.RatState.Dead ||
            body.ControllingClientIdVar.Value != Parked || ghost.OwnerClientId != body.OwnerClientId ||
            ghost.ControllingClientIdVar.Value != body.OwnerClientId)
            return null;

        var point = ghost.CharacterController.transform.position;
        if (!body.IsHeldByChef && Vector3.Distance(point, body.CharacterController.transform.position) <= Reach &&
            ClearPath(ghost, body))
            return body;

        // 同一按键优先回本体。多具尸体按距离选择，等距时用网络编号消除遍历顺序的影响。
        RatController nearest = null;
        float best = Reach * Reach;
        var game = GameManager.instance;
        foreach (var rat in game.RatControllers)
        {
            if (!rat || rat == body || !rat.IsSpawned || rat.RatStateVar.Value != RatController.RatState.Dead)
                continue;
            float distance = (rat.CharacterController.transform.position - point).sqrMagnitude;
            if (!(distance <= best) || (nearest && distance == best && rat.NetworkObjectId > nearest.NetworkObjectId))
                continue;

            // 正式局须等原主交出控制。单机练习的无人陪练沿用原版初始控制码。
            ulong control = rat.ControllingClientIdVar.Value;
            if (!(game.InTestModeVar.Value && control == 1200) && (control != Parked || rat.OwnerClientId == body.OwnerClientId))
                continue;
            if (rat.IsHeldByChef || rat.EnteredObject || rat.TeleporterFadeProgress > .05f ||
                rat.GetCurrentTeleport() || rat.GetCurrentDeathZone() || !ClearPath(ghost, rat))
                continue;
            nearest = rat;
            best = distance;
        }
        return nearest;
    }

    private static void Inhabit(GhostController ghost, RatController vessel)
    {
        var previous = Body;
        ulong owner = previous.OwnerClientId;
        var next = Object.Instantiate(PrefabManager.instance.RatObject);
        next.transform.position = vessel.CharacterController.transform.position;
        var rat = next.GetComponent<RatController>();
        rat.HungerAmountVar.Value = previous.HungerAmountVar.Value;

        // 先交出控制再创建新鼠。旧身体的死亡状态由拥有者通过原版 RPC 写入，保持停放。
        Body = null;
        _spirit = null;
        ReleaseItem(ghost);
        ReleaseItem(vessel);
        ghost.ControllingClientIdVar.Value = Parked;
        previous.KillMeServerRpc();
        vessel.NetworkObject.Despawn();
        ghost.NetworkObject.Despawn();
        rat.ControllingClientIdVar.Value = owner;
        next.SpawnWithOwnership(owner, destroyWithScene: true);
    }

    private static void ReleaseItem(PlayerController player)
    {
        var item = player.HeldObject;
        if (item && item.HeldBy == player)
            item.Drop(player);
    }

    internal static bool ClearPath(GhostController ghost, RatController body)
    {
        // 跳过玩家时仍要核对后面的墙。缓冲区满时无法确认路径畅通。
        var start = ghost.CharacterController.transform.position;
        var path = body.CharacterController.transform.position - start;
        int count = Physics.RaycastNonAlloc(start, path, PathHits, path.magnitude,
            body.VisibilityCheckMask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            var hit = PathHits[i].collider;
            if (!hit.GetComponentInParent<PlayerController>() &&
                !(hit.GetComponentInParent<TrapRatInteractable>() && body.IsInCage()))
                return false;
        }
        return count < PathHits.Length;
    }

    public static void End(bool expired)
    {
        var rat = Body;
        var ghost = Spirit;
        Body = null;
        _spirit = null;
        if (!ghost || !rat.IsServer || rat.RatStateVar.Value == RatController.RatState.Dead)
            return;

        // 玩家已经在幽灵里。时间耗尽只杀死身体，留下原幽灵和它拿着的物品。
        if (expired)
        {
            rat.KillMeServerRpc();
            return;
        }

        // 同帧争抢时幽灵的手部引用可能滞后，归位只能放下仍由它持有的物品。
        ReleaseItem(ghost);
        ghost.ControllingClientIdVar.Value = Parked;
        rat.ControllingClientIdVar.Value = rat.OwnerClientId;
        ghost.NetworkObject.Despawn();
    }

    internal static RatController BodyOf(GhostController ghost)
    {
        if (ghost.IsServer)
            return ghost == Spirit ? Body : null;
        // 客机可从原版同步的角色找到自己的活鼠，无需另一条消息。
        return GameManager.instance.RatControllers.Find(rat => rat && rat.IsSpawned &&
            rat.OwnerClientId == ghost.OwnerClientId && rat.ControllingClientIdVar.Value == Parked &&
            rat.RatStateVar.Value != RatController.RatState.Dead);
    }

    // 只改动画自己的倒地判断，沿用原版的姿势、眼睛和尾巴。抓捕、计分仍读取真实鼠状态。
    [HarmonyTranspiler, HarmonyPatch(typeof(RatAnimation), "LateUpdate")]
    private static IEnumerable<CodeInstruction> DeathPose(IEnumerable<CodeInstruction> instructions) =>
        Transpilers.MethodReplacer(instructions,
            AccessTools.Method(typeof(RatController), nameof(RatController.IsStunnedOrDead)),
            AccessTools.Method(typeof(Projection), nameof(LooksDead)));

    internal static bool IsBody(RatController rat) =>
        rat.IsSpawned && rat.ControllingClientIdVar.Value == Parked &&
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
    private static bool Revive(NetworkBehaviourReference reference) =>
        reference.TryGet(out GhostController ghost) && ghost && ghost.IsSpawned &&
        ghost.ControllingClientIdVar.Value != Parked && ghost != Spirit;

    // 身体死亡三秒后会再请求幽灵。期间名单可能变化，按实际控制关系判断。
    [HarmonyPrefix, HarmonyPatch(typeof(GameManager), nameof(GameManager.CreateGhostRatServerRpc))]
    private static bool Spawn(GameManager __instance, ulong ownerClientId, ulong controllingClientId) =>
        controllingClientId != Parked || !__instance.GetControlledPlayerControllerForClient(ownerClientId);
}
