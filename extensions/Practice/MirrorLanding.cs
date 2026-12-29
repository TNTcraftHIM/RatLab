using RatLab.Advanced;
using UnityEngine;

namespace RatLab.Practice;

internal static class MirrorLanding
{
    private static readonly int Walls = LayerMask.GetMask("Default", "DontPush", "Cage");
    private static readonly Collider[] Nearby = new Collider[64];
    private static readonly RaycastHit[] Hits = new RaycastHit[32];

    // 假鼠按自己的跑动轨迹避障。换位还要从真人脚下沿直线重验，不能隔墙、隔层或跨过缺口。
    internal static bool Try(RatController rat, Vector3 expected, out Vector3 from, out Vector3 to)
    {
        from = to = default;
        Physics.SyncTransforms();
        var capsule = rat.CharacterController;
        var bounds = capsule.bounds;
        if (!capsule.isGrounded || !rat.IsGroundedVar.Value ||
            !FieldEffects.Floor(capsule.transform.position, out var start) ||
            !FieldEffects.Floor(expected, out var end) || start.collider.attachedRigidbody || end.collider.attachedRigidbody ||
            Mathf.Abs(start.point.y - bounds.min.y) > capsule.skinWidth + .02f ||
            Mathf.Abs(end.point.y - expected.y) > .01f || Mathf.Abs(end.point.y - start.point.y) > .05f ||
            !FieldEffects.Path(start.point, end.point, out var traced) || Mathf.Abs(traced.y - end.point.y) > .01f)
            return false;

        // 用真身世界包围盒重建胶囊，保留脚底与地面之间的间隙。目标处有人或出现低矮新障碍也不能穿入。
        var delta = end.point - start.point;
        float radius = Mathf.Max(bounds.extents.x, bounds.extents.z);
        if (!(radius > 0 && delta.magnitude > 2 * radius))
            return false;
        var axis = Vector3.up * Mathf.Max(0, bounds.extents.y - radius);
        var bottom = bounds.center - axis;
        var top = bounds.center + axis;
        bool Blocks(Collider hit) => hit != capsule && !hit.transform.IsChildOf(rat.transform) &&
            ((Walls & (1 << hit.gameObject.layer)) != 0 || hit is CharacterController ||
            !Physics.GetIgnoreLayerCollision(capsule.gameObject.layer, hit.gameObject.layer));

        int count = Physics.CapsuleCastNonAlloc(bottom, top, radius, delta.normalized, Hits, delta.magnitude,
            ~0, QueryTriggerInteraction.Ignore);
        if (count == Hits.Length)
            return false;
        for (int i = 0; i < count; i++)
            if (Blocks(Hits[i].collider))
                return false;
        count = Physics.OverlapCapsuleNonAlloc(bottom + delta, top + delta, radius, Nearby, ~0, QueryTriggerInteraction.Ignore);
        if (count == Nearby.Length)
            return false;
        for (int i = 0; i < count; i++)
            if (Blocks(Nearby[i]))
                return false;

        // 原版以包围盒检查笼子、传送管和危险区，包含普通沿途扫掠会忽略的触发器。
        count = Physics.OverlapBoxNonAlloc(bounds.center + delta, bounds.extents, Nearby,
            Quaternion.identity, ~0, QueryTriggerInteraction.Collide);
        if (count == Nearby.Length)
            return false;
        for (int i = 0; i < count; i++)
            if (Nearby[i].TryGetComponent<DeathZone>(out _) || Nearby[i].TryGetComponent<TrapRatInteractable>(out _) ||
                Nearby[i].GetComponentInParent<TeleportTube>())
                return false;
        from = start.point;
        to = end.point;
        return true;
    }
}
