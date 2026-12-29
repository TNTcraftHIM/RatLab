using UnityEngine;

namespace RatLab.Advanced;

internal static class ShepherdLanding
{
    private static readonly Collider[] Hits = new Collider[64];

    internal static bool Try(ChefController chef, Vector3 mark, out Vector3 point)
    {
        point = default;
        if (!chef || !chef.CharacterController || !(mark.sqrMagnitude < float.PositiveInfinity))
            return false;
        var cook = chef.CharacterController;
        // 只有拥有端执行 Move，房主不能用远端厨师的 isGrounded 判断落地。
        if (!cook.enabled || (chef.IsOwner && !cook.isGrounded))
            return false;
        var bounds = cook.bounds;
        var size = bounds.extents;
        var foot = bounds.center - Vector3.up * size.y;
        if (!(size.x > 0 && size.y > 0 && size.z > 0 && size.sqrMagnitude < float.PositiveInfinity &&
            foot.sqrMagnitude < float.PositiveInfinity) || !Ground(foot, out var origin))
            return false;

        // 桌面和桌下都可以报点。落脚高度沿用厨师脚下的地面，保留控制器原点偏移。
        var center = new Vector3(mark.x, origin.y, mark.z);
        var towardChef = origin - center;
        towardChef = towardChef.sqrMagnitude > .0001f ? towardChef.normalized : Vector3.forward;
        float distance = Mathf.Max(2.25f, chef.MaxGrabDistance + .25f);
        // 鼠洞上沿只有 .48 米。低处报点从洞口上方查墙，高处报点从桌面上方查。
        var sight = Vector3.up * Mathf.Clamp(mark.y - center.y + .11f, .6f, 1.45f);
        for (int ring = 0; ring < 2; ring++)
        {
            for (int i = 0; i < 12; i++)
            {
                int yaw = ((i + 1) / 2) * (i % 2 == 0 ? -30 : 30);
                var offset = Quaternion.Euler(0, yaw, 0) * towardChef * (distance + ring * .5f);
                var sample = center + offset;
                if ((sample - origin).sqrMagnitude < .25f ||
                    Physics.Linecast(sample + sight, center + sight, out _, FieldEffects.Walls, QueryTriggerInteraction.Ignore) ||
                    !Ground(sample, out var floor) || !Fits(chef, floor, size))
                    continue;
                point = floor + (cook.transform.position - foot);
                return true;
            }
        }
        return false;
    }

    private static bool Ground(Vector3 foot, out Vector3 point)
    {
        point = default;
        if (!Physics.Raycast(foot + Vector3.up * .08f, Vector3.down, out var hit, .18f,
                FieldEffects.Walls, QueryTriggerInteraction.Ignore) ||
            !(hit.normal.y > .75f) || !hit.collider || hit.collider.attachedRigidbody)
            return false;
        point = hit.point;
        return true;
    }

    private static bool Fits(ChefController chef, Vector3 floor, Vector3 size)
    {
        // 完整胶囊只给脚底接触面留缝，蹲下时也须有站起的空间。
        size.y = Mathf.Max(.9f, size.y);
        float radius = Mathf.Max(size.x, size.z);
        var bottom = floor + Vector3.up * (radius + .002f);
        var top = floor + Vector3.up * Mathf.Max(radius + .002f, 2 * size.y - radius);
        int count = Physics.OverlapCapsuleNonAlloc(bottom, top, radius, Hits, FieldEffects.Walls, QueryTriggerInteraction.Ignore);
        if (count == Hits.Length)
            return false;
        for (int i = 0; i < count; i++)
            if (Hits[i].GetComponentInParent<PlayerController>() != chef)
                return false;

        // 脚下中心有地也可能踩在边缘。四周都要有静止支撑。
        var x = new Vector3(radius, 0, 0);
        var z = Vector3.forward * radius;
        if (!Ground(floor + x, out _) || !Ground(floor - x, out _) ||
            !Ground(floor + z, out _) || !Ground(floor - z, out _))
            return false;

        // 全层检查危险区和传送管的触发器，也避开正占着落点的玩家实体。
        count = Physics.OverlapBoxNonAlloc(floor + Vector3.up * size.y, size, Hits, Quaternion.identity, ~0,
            QueryTriggerInteraction.Collide);
        if (count == Hits.Length)
            return false;
        for (int i = 0; i < count; i++)
        {
            var hit = Hits[i];
            if (hit.GetComponentInParent<DeathZone>() || hit.GetComponentInParent<TeleportTube>() ||
                (!hit.isTrigger && hit.GetComponentInParent<PlayerController>() is { } player && player != chef))
                return false;
        }
        return true;
    }
}
