using HarmonyLib;
using RatLab.API;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.QoL;

[HarmonyPatch(typeof(BigRotatingDoorInteractable), "__rpc_handler_1837078540")]
internal static class RoomDoor
{
    [HarmonyPrefix]
    private static bool Receive(NetworkBehaviour target, __RpcParams rpcParams)
    {
        // 原版把活鼠和幽灵的推门请求标成同一种。房主按发送者当前控制的身体区分。
        var door = (BigRotatingDoorInteractable)target;
        ulong sender = rpcParams.Server.Receive.SenderClientId;
        if (!target.IsServer || !Round.Active || !door.IsFullyOpen || Round.ControlledPlayer(sender) is not GhostController)
            return true;

        // 通灵师离体时仍有活鼠。借尸会移除原主遗体，不能靠找尸体判断死亡。
        var game = GameManager.instance;
        foreach (var rat in game.RatControllers)
            if (rat && rat.IsSpawned && rat.OwnerClientId == sender && rat.RatStateVar.Value != RatController.RatState.Dead)
                return true;

        // 对抗局只有厨师能全开。原版先同步目标角，再逐帧转门，沿用 RushTrio 门扇到位误差 1°。
        var leaf = door.transform;
        var open = Quaternion.Euler(0f, 0f, door.OpenAmountVar.Value);
        if (Quaternion.Angle(leaf.localRotation, open) >= 1f)
            return false;

        foreach (var chef in game.ChefControllers)
            if (chef && !chef.IsBotVar.Value && Round.ControlledPlayer(chef.OwnerClientId) == chef && InDoorway(leaf, chef))
                return false;
        return true;
    }

    private static bool InDoorway(Transform leaf, ChefController chef)
    {
        // 原餐厅 door_inside 的原点在门槛中心，局部 Y 沿门宽，X 垂直门面。门轴在一侧门柱的半高处。
        var frame = leaf.parent;
        var hinge = leaf.position - frame.position;
        float halfWidth = Mathf.Abs(Vector3.Dot(hinge, frame.up));
        var body = chef.CharacterController.bounds;
        var offset = body.center - frame.position;
        float across = Vector3.Dot(offset, frame.up);
        if (Mathf.Abs(across) > halfWidth || Mathf.Abs(offset.y - hinge.y) > body.extents.y + hinge.y)
            return false;

        float depth = Vector3.Dot(offset, frame.right);
        if (Mathf.Abs(depth) <= body.extents.x)
            return true;
        if (Mathf.Abs(depth) > chef.MaxGrabDistance)
            return false;

        // ChefController.FixedUpdate 同步每步位移。忽略停步后的衰减余量，沿当前方向穿过门面时还得在两柱之间。
        var step = chef.SyncedVelocity.Value;
        float forward = Vector3.Dot(step, frame.right);
        if (depth * forward >= 0f || Mathf.Abs(forward) < chef.CharacterController.minMoveDistance)
            return false;
        float steps = -depth / forward;
        return Mathf.Abs(across + steps * Vector3.Dot(step, frame.up)) <= halfWidth;
    }
}
