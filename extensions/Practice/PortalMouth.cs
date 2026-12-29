using RatLab.Advanced;
using UnityEngine;

namespace RatLab.Practice;

internal readonly struct PortalMouth
{
    internal const float Depth = .26f;
    private static readonly int Walls = LayerMask.GetMask("Default", "DontPush", "Cage");
    private static readonly Collider[] Nearby = new Collider[64];

    // 原版 corner_90_degrees_with_rathole (1)、(3)。以房间这侧的墙面为准，背后的原生碎石不动。
    internal static readonly PortalMouth[] Pair =
    {
        new(new Vector3(-6.40f, 0, 2.80f), Vector3.forward),
        new(new Vector3(2.20f, 0, 2.60f), Vector3.left)
    };

    internal readonly Vector3 Wall, Forward, Plane;
    private readonly Vector3 _right;

    private PortalMouth(Vector3 wall, Vector3 forward)
    {
        Wall = wall;
        Forward = forward;
        _right = Vector3.Cross(Vector3.up, forward);
        // 原生第一人称握点在眼前约 25 厘米。过线时，叼的东西刚好来到洞口。
        Plane = wall - forward * Depth;
    }

    internal static bool Ready()
    {
        Physics.SyncTransforms();
        foreach (var mouth in Pair)
            if (!Ground(mouth.Plane, out _) || !Ground(mouth.Plane - mouth.Forward * .48f, out _))
                return false;
        return true;
    }

    internal bool Crossed(Vector3 before, Vector3 after, out Vector2 offset)
    {
        offset = default;
        float start = Vector3.Dot(before - Plane, Forward);
        float end = Vector3.Dot(after - Plane, Forward);
        if (start >= 0 || end < 0 || (after - before).sqrMagnitude > .25f * .25f)
            return false;

        // 用交点裁剪门宽，避免斜着擦过、从上方跳过或从背面接近时触发。
        var cross = Vector3.Lerp(before, after, -start / (end - start)) - Plane;
        if (cross.y is < .055f or > .16f || Mathf.Abs(Vector3.Dot(cross, _right)) > .1174f)
            return false;
        offset = new Vector2(Vector3.Dot(after - Plane, _right), end);
        return true;
    }

    // 洞宽约 .235，鼠径 .20。只在净空内保留横移，余步完整带到出口正面。
    // 下一次只有再次朝洞内过线才触发。无需冷却，停在出口不会弹回，立刻倒走仍可返回。
    internal Vector3 Exit(Vector2 offset) =>
        Plane - Forward * (.065f + offset.y) - _right * Mathf.Clamp(offset.x, -.012f, .012f);

    private static bool Ground(Vector3 point, out RaycastHit ground) =>
        FieldEffects.Floor(point, out ground) && !ground.collider.attachedRigidbody &&
        Mathf.Abs(ground.point.y - point.y) < .02f;

    internal static bool Landing(RatController rat, Vector3 point, Quaternion turn, out Vector3 target)
    {
        target = default;
        Physics.SyncTransforms();
        if (!Ground(point, out var floor))
            return false;
        var cc = rat.CharacterController;
        var bounds = cc.bounds;
        var extents = bounds.extents;
        float radius = Mathf.Max(extents.x, extents.z);
        if (!(radius > 0f))
            return false;

        // 同一块地面，保留鼠身实际高度。胶囊只让开脚底接触面，不缩半径挤过家具。
        var foot = floor.point + Vector3.up * .003f;
        var bottom = foot + Vector3.up * radius;
        var top = foot + Vector3.up * Mathf.Max(radius, 2 * extents.y - radius);
        int count = Physics.OverlapCapsuleNonAlloc(bottom, top, radius, Nearby, ~0, QueryTriggerInteraction.Collide);
        if (count == Nearby.Length)
            return false;
        for (int i = 0; i < count; ++i)
        {
            var hit = Nearby[i];
            if (hit.transform.IsChildOf(rat.transform))
                continue;
            if (hit.GetComponentInParent<DeathZone>() || hit.GetComponentInParent<TeleportTube>() ||
                hit.GetComponentInParent<TrapRatInteractable>() || hit is CharacterController)
                return false;
            if (!hit.isTrigger && ((Walls & (1 << hit.gameObject.layer)) != 0 ||
                !Physics.GetIgnoreLayerCollision(cc.gameObject.layer, hit.gameObject.layer)))
                return false;
        }

        target = foot + Vector3.up * (cc.transform.position.y - bounds.min.y);
        var item = rat.HeldObject;
        if (!item)
            return true;
        if (item.HeldBy != rat)
            return false;

        // 按 TeleportTo 复位后的眼位和新朝向预验握点，尤其是倒着回洞时伸在身后的物件。
        var eye = target + rat.TargetFirstPersonCameraPosition.position - cc.transform.position;
        var grip = turn * (rat.GetItemPosition() - rat.FirstPersonCameraPosition.position);
        if (item.HoldPosition)
            grip -= turn * item.transform.TransformVector(item.HoldPosition.localPosition);
        return !Physics.CheckCapsule(target, eye + grip + item.holdOffset,
            Mathf.Min(.05f, item.HoldRadius), Walls, QueryTriggerInteraction.Ignore);
    }
}
