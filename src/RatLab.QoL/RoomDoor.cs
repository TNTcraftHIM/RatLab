using System.Collections.Generic;
using HarmonyLib;
using RatLab.API;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.QoL;

[HarmonyPatch(typeof(BigRotatingDoorInteractable), "__rpc_handler_1837078540")]
internal static class RoomDoor
{
    private static readonly List<Collider> Parts = new();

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
        float angle = door.OpenAmountVar.Value;
        var open = Quaternion.Euler(0f, 0f, angle);
        if (Quaternion.Angle(leaf.localRotation, open) >= 1f)
            return false;

        foreach (var chef in game.ChefControllers)
            if (chef && !chef.IsBotVar.Value && Round.ControlledPlayer(chef.OwnerClientId) == chef && InDoorway(door, angle, chef))
                return false;
        return true;
    }

    private static bool InDoorway(BigRotatingDoorInteractable door, float angle, ChefController chef)
    {
        // 原餐厅 door_inside 的原点在门槛中心，局部 Y 沿门宽，X 垂直门面。门轴在一侧门柱的半高处。
        var leaf = door.transform;
        var frame = leaf.parent;
        var hinge = leaf.position - frame.position;
        float pivot = Vector3.Dot(hinge, frame.up);
        var body = chef.CharacterController.bounds;
        var offset = body.center - frame.position;
        if (Mathf.Abs(offset.y - hinge.y) > body.extents.y + hinge.y)
            return false;

        float across = Vector3.Dot(offset, frame.up);
        float depth = Vector3.Dot(offset, frame.right);
        float radius = body.extents.x;
        if (InSwing(pivot, angle, across, depth, radius))
            return true;
        bool betweenPosts = Mathf.Abs(across) <= Mathf.Abs(pivot);
        if (Mathf.Abs(depth) <= radius)
            return betweenPosts;
        float reach = chef.MaxGrabDistance;
        if (Mathf.Abs(depth) > reach)
            return false;
        if (betweenPosts && TouchesClosedDoor(door, chef.CharacterController, body, depth, across - pivot))
            return true;

        // ChefController.FixedUpdate 同步每步位移。忽略停步后的衰减余量。
        var step = chef.SyncedVelocity.Value;
        float forward = Vector3.Dot(step, frame.right);
        if (depth * forward >= 0f || Mathf.Abs(forward) < chef.CharacterController.minMoveDistance)
            return false;

        // 斜进时人可能还在门柱外。按行进方向量到门面交点的水平距离，避免沿墙远远经过也挡住关门。
        float shift = -depth / forward * Vector3.Dot(step, frame.up);
        return Mathf.Abs(across + shift) <= Mathf.Abs(pivot) && depth * depth + shift * shift <= reach * reach;
    }

    private static bool TouchesClosedDoor(BigRotatingDoorInteractable door, CharacterController controller,
        Bounds body, float depth, float along)
    {
        // 厨师顶住关着的门再松开走路键，开稳时还没迈步。把胶囊轴随门扇转到当前姿态，查门板和把手。
        var leaf = door.transform;
        var probe = leaf.position + leaf.right * depth + leaf.up * along;
        float radius = body.extents.x;
        // 原版 Move 留出皮肤宽度，不足最小步长的间隙无法继续贴近。
        float contact = radius + controller.skinWidth + controller.minMoveDistance;
        door.GetComponentsInChildren(false, Parts);
        bool touching = false;
        foreach (var part in Parts)
        {
            if (!part.enabled || part.isTrigger)
                continue;
            // 原门板是非凸网格，不能直接调用 Collider.ClosestPoint。
            var box = part.bounds;
            probe.y = Mathf.Clamp(box.center.y, body.min.y + radius, body.max.y - radius);
            if ((box.ClosestPoint(probe) - probe).sqrMagnitude <= contact * contact)
            {
                touching = true;
                break;
            }
        }
        Parts.Clear();
        return touching;
    }

    private static bool InSwing(float pivot, float angle, float across, float depth, float radius)
    {
        // 门扇绕局部 Z 轴转动。门轴在负 Y 一侧时，负角向正 X 开；换门轴或换开门方向都会反过来。
        if (depth * pivot * angle <= 0f)
            return false;

        // 以门轴为圆心，关门时门板扫过的半径是两倍半门宽。肩膀离开外弧后才让幽灵关门。
        float along = pivot < 0f ? across - pivot : pivot - across;
        float reach = 2f * Mathf.Abs(pivot) + radius;
        return depth * depth + along * along <= reach * reach &&
            Mathf.Atan2(Mathf.Abs(depth), along) * Mathf.Rad2Deg <= Mathf.Abs(angle);
    }
}
