using System.Collections.Generic;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.Advanced;

/// <summary>只记住原身体。幽灵的生成、移动、拿放和交互全部由游戏处理。</summary>
[HarmonyPatch]
internal static class Projection
{
    private const ulong Parked = 999; // 游戏交出控制权时写入的值
    internal const float Reach = .75f;

    public static RatController Body { get; private set; }
    public static bool Active => Body;
    public static GhostController Spirit => Body && GameManager.instance
        ? GameManager.instance.GetControlledPlayerControllerForClient(Body.OwnerClientId) as GhostController : null;

    public static bool TryLeave(RatController rat)
    {
        // Jobs 已核对职业、控制权、笼子、抱持、容器和管道。
        if (Body || rat.HeldObject)
            return false;

        // 客机的交互候选只在本机更新。房主从机关上核对谁正在长按读条。
        foreach (var action in Object.FindObjectsByType<Interactable>(FindObjectsSortMode.None))
            if (action.IsTimingVar.Value && action.InteractionType == InteractionType.Status_RequireInteraction &&
                action.InteractingPlayer == rat)
                return false;

        ulong owner = rat.OwnerClientId;
        GameManager.instance.CreateGhostRatServerRpc(owner, owner, rat.CharacterController.transform.position);
        Body = rat;
        return true;
    }

    public static bool TryReturn(ulong owner)
    {
        if (!Body || Body.OwnerClientId != owner || Body.IsHeldByChef ||
            Body.RatStateVar.Value == RatController.RatState.Dead)
            return false;
        var ghost = Spirit;
        if (!ghost || Vector3.Distance(ghost.CharacterController.transform.position,
                Body.CharacterController.transform.position) > Reach || !ClearPath(ghost, Body))
            return false;

        End(false);
        return true;
    }

    internal static bool ClearPath(GhostController ghost, RatController body) =>
        !Physics.Linecast(ghost.CharacterController.transform.position, body.CharacterController.transform.position,
            out var hit, body.VisibilityCheckMask, QueryTriggerInteraction.Ignore)
        || hit.collider.GetComponentInParent<PlayerController>()
        || (body.IsInCage() && hit.collider.GetComponentInParent<TrapRatInteractable>());

    public static void End(bool expired)
    {
        var rat = Body;
        var ghost = Spirit;
        Body = null;
        if (!rat || !rat.IsSpawned || rat.RatStateVar.Value == RatController.RatState.Dead ||
            !ghost || !ghost.IsSpawned || rat.NetworkManager.ShutdownInProgress)
            return;

        // 玩家已经在幽灵里。时间耗尽只杀死身体，留下原幽灵和它拿着的物品。
        if (expired)
        {
            rat.KillMeServerRpc();
            return;
        }

        // 同帧争抢时幽灵的手部引用可能滞后，归位只能放下仍由它持有的物品。
        var item = ghost.HeldObject;
        if (item && item.HeldBy == ghost)
            item.Drop(ghost);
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
            rat.OwnerClientId == ghost.OwnerClientId && rat.RatStateVar.Value != RatController.RatState.Dead);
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
        !Body || (reference.TryGet(out GhostController ghost) && ghost != Spirit);

    // 身体死亡三秒后会再请求幽灵。期间名单可能变化，按实际控制关系判断。
    [HarmonyPrefix, HarmonyPatch(typeof(GameManager), nameof(GameManager.CreateGhostRatServerRpc))]
    private static bool Spawn(GameManager __instance, ulong ownerClientId, ulong controllingClientId) =>
        controllingClientId != Parked || !__instance.GetControlledPlayerControllerForClient(ownerClientId);
}
