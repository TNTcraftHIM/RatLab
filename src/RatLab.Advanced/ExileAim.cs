using UnityEngine;

namespace RatLab.Advanced;

/// <summary>放逐者把圈放在准星的落点。圈是一根竖直的柱子，家具挡不住它，墙挡得住。</summary>
internal static class ExileAim
{
    // 法线朝上超过 60° 的面才放得住圈。别的面把圈落到它跟前的地上，先让开 5 厘米免得落进墙里。
    private const float UpFacing = .5f, WallGap = .05f;
    private static readonly int Walls = LayerMask.GetMask("Default", "DontPush", "Cage", "SmellovisionHighlight");
    private static RaycastHit[] _hits = new RaycastHit[64];

    internal static float Radius(CharacterController body)
    {
        var scale = body.transform.lossyScale;
        return body.radius * Mathf.Max(scale.x, scale.z);
    }

    // 圈按场上鼠的身宽画。所有鼠共用一个预制体，取到一只就够。
    internal static float BodyRadius()
    {
        foreach (var rat in GameManager.instance.RatControllers)
            if (rat && rat.CharacterController)
                return Radius(rat.CharacterController);
        return 0f;
    }

    // 预览不能替厨师看见他看不见的鼠。披着物品的傀儡师不算，幽影要显形到能看清才算。
    internal static bool Seen(ChefController chef, RatController rat) =>
        !Puppet.IsPropActor(rat) && (!LocalView.TryGetState(chef, out var state) || Wisp.Target(state) != rat ||
            Wisp.Opacity(rat) >= AimRules.SeenOpacity);

    // 准星压在鼠身上取它脚下，压在朝上的面取命中的点，压在墙上取墙根。12 米内什么都没有就放不了。
    internal static bool Spot(ChefController chef, Vector3 origin, Vector3 direction, bool preview, out Vector3 spot)
    {
        spot = default;
        int count = HitQuery.Cast(origin, direction, ref _hits, AimRules.SpotRange,
            PrefabManager.instance.GunPrefab.ShootMask | Walls, QueryTriggerInteraction.Collide);
        RaycastHit first = default;
        RatController target = null;
        float nearest = float.PositiveInfinity;
        for (int i = 0; i < count; i++)
        {
            var hit = _hits[i];
            if (hit.distance >= nearest)
                continue;
            var collider = hit.collider;
            var rat = collider.GetComponentInParent<RatController>();
            if (rat ? !collider.CompareTag("GunHitbox") || !rat.CharacterController || (preview && !Seen(chef, rat)) :
                collider.isTrigger || collider.GetComponentInParent<ChefController>() == chef)
                continue;
            nearest = hit.distance;
            first = hit;
            target = rat;
        }
        if (float.IsPositiveInfinity(nearest))
            return false;
        if (target)
        {
            var bounds = target.CharacterController.bounds;
            spot = new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
            return true;
        }
        if (first.normal.y >= UpFacing)
        {
            spot = first.point;
            return true;
        }
        if (!Physics.Raycast(first.point + first.normal * WallGap, Vector3.down, out var ground, AimRules.SpotRange,
            Walls, QueryTriggerInteraction.Ignore))
            return false;
        spot = ground.point;
        return true;
    }

    // 带走圈里离圆心最近的一只。隔着墙的不算，刚钻进洞口的算。
    // recent 表示圈里有一只只因刚被放逐过才没带走。
    internal static RatController Pick(ChefController chef, Vector3 spot, ulong? last, out bool recent)
    {
        recent = false;
        Physics.SyncTransforms();
        bool others = false;
        foreach (var rat in GameManager.instance.RatControllers)
            others |= rat && Plugin.Seat(rat) != last && DuelAim.Eligible(rat, chef, tube: true);
        float ring = Exiler.RingRadius;
        RatController picked = null;
        (int Offset, ulong Id) best = default;
        foreach (var rat in GameManager.instance.RatControllers)
        {
            if (!rat || !rat.CharacterController)
                continue;
            var bounds = rat.CharacterController.bounds;
            var centre = bounds.center;
            if (!AimRules.Touches(centre.x - spot.x, bounds.min.y - spot.y, centre.z - spot.z, ring,
                    Radius(rat.CharacterController)) || !DuelAim.Eligible(rat, chef, tube: true) ||
                Physics.Linecast(new Vector3(spot.x, centre.y, spot.z), centre, Walls, QueryTriggerInteraction.Ignore) ||
                !ExileGuard.CanEnter(chef, rat))
                continue;
            if (!AimRules.MayBanish(last, Plugin.Seat(rat), others))
            {
                recent = true;
                continue;
            }
            var rank = AimRules.RingRank(centre.x - spot.x, centre.z - spot.z, rat.NetworkObjectId);
            if (!picked || rank.CompareTo(best) < 0)
            {
                picked = rat;
                best = rank;
            }
        }
        return picked;
    }
}
