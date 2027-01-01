using UnityEngine;

namespace RatLab.Advanced;

internal static class InteractionReach
{
    // 代抽和鼠替身按两只鼠实际的水平碰撞半径算。身子之间沿用 5 厘米间隙，待试玩。
    private const float ContactGap = .05f;
    private static RaycastHit[] _hits = new RaycastHit[16];

    internal static float ContactDistance(Bounds first, Bounds second) =>
        first.extents.x + second.extents.x + ContactGap;

    internal static bool Nearby(RatController rat, RatController other)
    {
        var from = rat.CharacterController.bounds;
        var to = other.CharacterController.bounds;
        float reach = ContactDistance(from, to);
        return (to.center - from.center).sqrMagnitude <= reach * reach;
    }

    // 先找准星下第一具鼠身，再由职业判断能否选它。抓取球 GrabSize 很大，擦到它不算瞄中。
    internal static RatController AimedBody(RatController rat, out bool blocked)
    {
        blocked = false;
        var eye = rat.FirstPersonCameraPosition;
        // 做表情时没有准星，第三人称镜头转动也不会更新鼠眼的朝向。
        if (!eye || rat.IsEmoting)
            return null;
        // 原版交互距离只管鼠眼到命中表面。是否贴身还要量两只鼠的中心距。
        int count = HitQuery.Cast(eye.position, eye.forward, ref _hits, rat.MaxInteractDistance,
            PrefabManager.instance.GunPrefab.ShootMask | rat.VisibilityCheckMask, QueryTriggerInteraction.Collide);
        RatController nearest = null;
        float best = float.PositiveInfinity, wall = float.PositiveInfinity;
        for (int i = 0; i < count; i++)
        {
            var hit = _hits[i];
            var collider = hit.collider;
            var other = collider.GetComponentInParent<RatController>();
            if (!other)
            {
                if (!collider.isTrigger && hit.distance < wall)
                    wall = hit.distance;
                continue;
            }
            if (other == rat || !collider.CompareTag("GunHitbox") || hit.distance > best ||
                (hit.distance == best && nearest && other.NetworkObjectId >= nearest.NetworkObjectId))
                continue;
            best = hit.distance;
            nearest = other;
        }
        // 塔罗师没瞄中时自抽，瞄中近处但被挡住的鼠时不能自抽。
        blocked = nearest && best >= wall;
        return nearest;
    }

    // 通灵师自动选附近的身体，沿用 1.0.0 两个控制器原点之间的距离，待试玩。
    internal const float BodySearch = .75f;
    internal const float BodySearchSquared = BodySearch * BodySearch;

    // 原版先选伤鼠。叫醒、拆夹和治疗再查两鼠的位置，沿用 1.0.0 上限，待试玩。
    private const float AssistLimit = .75f;

    internal static bool CanAssist(RatController helper, RatController target) =>
        Vector3.Distance(helper.CharacterController.transform.position, target.CharacterController.transform.position) <=
            Mathf.Max(AssistLimit, helper.MaxInteractDistance + helper.InteractRadius);

    // 厨师操作夹子和任务机关时，从镜头复核到交互点。沿用 1.0.0 的额外余量，待试玩。
    internal const float ChefUseSlack = .2f;
}
