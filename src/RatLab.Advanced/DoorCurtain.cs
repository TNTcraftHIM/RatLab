using System.Collections.Generic;
using RatLab.API;
using UnityEngine;

namespace RatLab.Advanced;

// 只给有前厅绕路的厨房东门和北门挂帘。门扇、留缝任务和开关门请求仍归原版。
internal static class DoorCurtain
{
    private static readonly Dictionary<PlayerController, DoorCurtainRules.Passage> Passages = new();
    private static readonly int Walls = LayerMask.GetMask("Default", "DontPush", "Cage", "SmellovisionHighlight");
    private static readonly Collider[] Hinges = new Collider[16];
    private static ChefController _chef;
    private static BigRotatingDoorInteractable _leaf;

    // 0 无，1/2 等待东/北门过人，3/4 已落帘。两阶段都用服务器截止时刻。
    internal static byte Door { get; private set; }
    internal static double Until { get; private set; }

    // 两个固定门框的局部 X 跨门，Z 为法线。门扇绕 +X 端转动，不能取当前门板中心。
    internal static bool Geometry(byte door, out Vector3 center, out Quaternion rotation, out Vector3 size)
    {
        bool east = door is 1 or 3;
        size = new Vector3(DoorCurtainRules.Width, DoorCurtainRules.Height, DoorCurtainRules.Thickness);
        center = east ? new Vector3(2, size.y / 2, -4) : new Vector3(-3, size.y / 2, 3);
        rotation = east ? Quaternion.Euler(0, 90, 0) : Quaternion.identity;
        return door is >= 1 and <= 4;
    }

    internal static BigRotatingDoorInteractable Leaf(byte door)
    {
        if (!Geometry(door, out var center, out var rotation, out var size))
            return null;
        var hinge = center + rotation * new Vector3(size.x / 2, 0, 0);
        int count = Physics.OverlapBoxNonAlloc(hinge, new Vector3(.12f, .12f, .12f), Hinges,
            Quaternion.identity, Walls, QueryTriggerInteraction.Ignore);
        BigRotatingDoorInteractable found = null;
        for (int i = 0; i < count; i++)
        {
            var leaf = Hinges[i].GetComponentInParent<BigRotatingDoorInteractable>();
            Hinges[i] = null;
            if (leaf && leaf.isActiveAndEnabled && leaf.IsSpawned && leaf.CanBeInteractedBy(null) &&
                (leaf.transform.position - hinge).sqrMagnitude < .12f * .12f)
                found = leaf;
        }
        return found;
    }

    internal static bool CanUse(ChefController chef) => Target(chef) != 0;
    internal static byte Target(ChefController chef) => Select(chef, out _);

    // 沿用原版 Placeable 的三米距离。房主和预览都用厨师的同步眼位，不能拿房主本人的镜头选门。
    private static byte Select(ChefController chef, out BigRotatingDoorInteractable leaf)
    {
        leaf = null;
        if (Door != 0 || !chef || !chef.IsSpawned || chef.IsBotVar.Value || chef.IsHoldingItem ||
            !chef.CharacterController || !chef.CharacterController.enabled || !chef.CameraPositionTransform ||
            !GameManager.instance || GameManager.instance.CurrentLevel.Id != LevelId.Restaurant)
            return 0;

        var eye = chef.CameraPositionTransform;
        for (byte door = 1; door <= 2; door++)
        {
            Geometry(door, out var center, out var rotation, out var size);
            var inverse = Quaternion.Inverse(rotation);
            var local = inverse * (eye.position - center);
            var aim = inverse * eye.forward;
            if (Mathf.Abs(aim.z) < .001f)
                continue;
            float reach = -local.z / aim.z;
            var point = local + aim * reach;
            if (!(reach is > 0 and <= 3 && Mathf.Abs(point.x) <= size.x / 2 + .1f &&
                Mathf.Abs(point.y) <= size.y / 2 + .1f))
                continue;

            var body = chef.CharacterController.bounds;
            if (Vector3.Distance(body.center, eye.position) > body.extents.y + 1f ||
                Physics.CheckSphere(eye.position, .01f, Walls, QueryTriggerInteraction.Ignore) ||
                Physics.Linecast(body.center, eye.position, Walls, QueryTriggerInteraction.Ignore))
                return 0;
            leaf = Leaf(door);
            if (!leaf)
                return 0;
            // 门开着时准星可指着空门洞。关着时门板本身和同一座门框也算命中。
            if (Physics.Linecast(eye.position, eye.position + eye.forward * reach, out var hit, Walls,
                QueryTriggerInteraction.Ignore) && hit.collider.GetComponentInParent<BigRotatingDoorInteractable>() != leaf &&
                !SameFrame(hit.collider.transform, leaf.transform))
                return 0;
            return door;
        }
        return 0;
    }

    private static bool SameFrame(Transform part, Transform leaf)
    {
        var frame = leaf.parent ? leaf.parent.parent : null;
        if (!frame)
            return false;
        for (; part; part = part.parent)
            if (part == frame)
                return true;
        return false;
    }

    private static bool Current(ChefController chef) => chef && chef.IsServer && chef.IsSpawned &&
        !chef.IsBotVar.Value && Round.ControlledPlayer(Plugin.Seat(chef)) == chef;

    internal static bool Start(ChefController chef, double now)
    {
        if (!Current(chef) || Door != 0)
            return false;
        Physics.SyncTransforms();
        byte door = Select(chef, out var leaf);
        if (door == 0)
            return false;
        _leaf = leaf;
        _chef = chef;
        Door = door;
        Until = now + Tuning.Current.CurtainWindow;
        Crossed();
        return true;
    }

    internal static bool Tick(double now)
    {
        if (Door == 0)
            return false;
        if (now >= Until || !Current(_chef) || !_leaf || !_leaf.IsSpawned || !_leaf.isActiveAndEnabled ||
            !_leaf.CanBeInteractedBy(null))
        {
            Reset();
            return true;
        }
        if (Door > 2 || !Crossed())
            return false;
        // 只判第一次完整过门。同伴紧跟着挤在门中会耗掉这一帘，不能等他们离开再补落。
        if (Occupied(Door))
            Reset();
        else
        {
            Door += 2;
            Until = now + Tuning.Current.CurtainSeconds;
            Passages.Clear();
        }
        return true;
    }

    private static bool Crossed()
    {
        Geometry(Door, out var center, out var rotation, out _);
        var inverse = Quaternion.Inverse(rotation);
        foreach (var actor in GameManager.instance.AllPlayerControllers)
        {
            if (!actor)
                continue;
            if (!actor.IsSpawned || !actor.CharacterController || !actor.CharacterController.enabled)
            {
                Passages.Remove(actor);
                continue;
            }
            var bounds = actor.CharacterController.bounds;
            var point = inverse * (bounds.center - center);
            // 先缩到门口再检查原生管道和笼内状态。被抱着的鼠只随厨师，替身只随本体。
            if (Mathf.Abs(point.z) > 1.5f || Mathf.Abs(point.x) > 1f ||
                (actor != _chef && (actor is not RatController rat || rat == Projection.Body ||
                    !RatStatus.CurrentBody(rat) || !RatStatus.CanLocate(rat))))
            {
                Passages.Remove(actor);
                continue;
            }
            // 厨师倒退过门时手里的鼠会晚一步，等整组到了同一侧才算通过。
            if (actor == _chef && _chef.HeldRat is RatController held && held && held.CharacterController)
            {
                int side = DoorCurtainRules.Side(point.z, bounds.extents.x);
                var carried = held.CharacterController.bounds;
                float depth = (inverse * (carried.center - center)).z;
                if (side != 0 && side != DoorCurtainRules.Side(depth, carried.extents.x))
                    continue;
            }
            Passages.TryGetValue(actor, out var passage);
            if (passage.Sample(point.x, point.y, point.z, bounds.extents.x, bounds.extents.y))
                return true;
            Passages[actor] = passage;
        }
        return false;
    }

    // 各端在启用碰撞前都要核对实际胶囊。眩晕等状态不会触发，但占着门就不能落帘。
    internal static bool Occupied(byte door)
    {
        if (!GameManager.instance || !Geometry(door, out var center, out var rotation, out _))
            return true;
        // 同步本帧刚到的远端身体，避免用上一物理步的空门判定启用碰撞。
        Physics.SyncTransforms();
        var inverse = Quaternion.Inverse(rotation);
        foreach (var actor in GameManager.instance.AllPlayerControllers)
        {
            if (!actor || !actor.IsSpawned || actor is GhostController ||
                !actor.CharacterController || !actor.CharacterController.enabled)
                continue;
            var bounds = actor.CharacterController.bounds;
            var point = inverse * (bounds.center - center);
            if (DoorCurtainRules.Occupied(point.x, point.y, point.z, bounds.extents.x, bounds.extents.y))
                return true;
        }
        return false;
    }

    internal static void Reset()
    {
        _leaf = null;
        _chef = null;
        Door = 0;
        Until = 0;
        Passages.Clear();
    }
}
