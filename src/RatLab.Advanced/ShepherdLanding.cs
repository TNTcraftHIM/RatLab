using UnityEngine;

namespace RatLab.Advanced;

internal static class ShepherdLanding
{
    private static readonly int Walls = LayerMask.GetMask("Default", "DontPush", "Cage");
    private static readonly Collider[] Hits = new Collider[64];

    internal static bool Try(ChefController chef, RatController rat, out Vector3 chefPoint, out Vector3 ratPoint)
    {
        chefPoint = ratPoint = default;
        if (!chef || !rat || !chef.CharacterController || !rat.CharacterController)
            return false;
        var cook = chef.CharacterController;
        var mole = rat.CharacterController;
        // 只有拥有端执行 Move，房主不能用远端厨师的 isGrounded 判断落地。
        if (!cook.enabled || !mole.enabled || !rat.IsGroundedVar.Value || (chef.IsOwner && !cook.isGrounded))
            return false;

        var chefBounds = cook.bounds;
        var ratBounds = mole.bounds;
        if (!Ground(chefBounds, out var chefFloor) || !Ground(ratBounds, out var ratFloor))
            return false;
        var chefSpace = new Capsule(chefBounds, ratFloor);
        var ratSpace = new Capsule(ratBounds, chefFloor);
        if (chefSpace.Overlaps(ratSpace) || !Fits(chefSpace, chef, rat) || !Fits(ratSpace, chef, rat))
            return false;

        // 互换脚下位置。保留各自控制器原点到脚底的偏移，不在障碍另一侧搜索候选点。
        var destination = chefFloor + (mole.transform.position - Foot(ratBounds));
        if (!Swap.Fits(rat, destination))
            return false;
        chefPoint = ratFloor + (cook.transform.position - Foot(chefBounds));
        ratPoint = destination;
        return true;
    }

    private static Vector3 Foot(Bounds bounds) => bounds.center - Vector3.up * bounds.extents.y;

    private static bool Ground(Bounds bounds, out Vector3 point)
    {
        point = default;
        if (!(bounds.extents.x > 0 && bounds.extents.y > 0 && bounds.extents.z > 0) ||
            !(bounds.max.sqrMagnitude < float.PositiveInfinity && bounds.min.sqrMagnitude < float.PositiveInfinity))
            return false;
        var origin = Foot(bounds) + Vector3.up * .08f;
        if (!Physics.Raycast(origin, Vector3.down, out var hit, .18f, Walls, QueryTriggerInteraction.Ignore) ||
            !(hit.normal.y > .75f) || (hit.collider && hit.collider.attachedRigidbody))
            return false;
        point = hit.point;
        return true;
    }

    private readonly struct Capsule
    {
        internal readonly Vector3 Center, Extents, Bottom, Top;
        internal readonly float Radius;

        internal Capsule(Bounds body, Vector3 floor)
        {
            // bounds 已含世界缩放和当前姿态。保留完整半径，只在脚下留出接触面。
            Extents = body.extents;
            Radius = Mathf.Max(Extents.x, Extents.z);
            Center = floor + Vector3.up * Extents.y;
            Bottom = floor + Vector3.up * (Radius + .002f);
            Top = floor + Vector3.up * Mathf.Max(Radius + .002f, 2 * Extents.y - Radius);
        }

        internal bool Overlaps(Capsule other)
        {
            // 两根竖直胶囊轴之间的最短距离，允许不同楼层的玩家上下对齐。
            var delta = Center - other.Center;
            delta.y = Mathf.Max(0, Mathf.Max(Bottom.y - other.Top.y, other.Bottom.y - Top.y));
            float reach = Radius + other.Radius;
            return delta.sqrMagnitude < reach * reach;
        }
    }

    private static bool Fits(Capsule body, ChefController chef, RatController rat)
    {
        int count = Physics.OverlapCapsuleNonAlloc(body.Bottom, body.Top, body.Radius, Hits, Walls, QueryTriggerInteraction.Ignore);
        if (count == Hits.Length)
            return false;
        for (int i = 0; i < count; i++)
        {
            var player = Hits[i].GetComponentInParent<PlayerController>();
            if (player != chef && player != rat)
                return false;
        }

        // 原版死亡区和传送管按控制器包围盒检测，触发器也要计入。
        count = Physics.OverlapBoxNonAlloc(body.Center, body.Extents, Hits, Quaternion.identity, ~0, QueryTriggerInteraction.Collide);
        if (count == Hits.Length)
            return false;
        for (int i = 0; i < count; i++)
            if (Hits[i].TryGetComponent<DeathZone>(out _) || Hits[i].GetComponentInParent<TeleportTube>())
                return false;
        return true;
    }
}
