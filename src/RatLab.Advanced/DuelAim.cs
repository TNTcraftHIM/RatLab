using RatLab.API;
using UnityEngine;

namespace RatLab.Advanced;

/// <summary>枪手的准星够得着谁，决斗弹打中了没有。两种线只差粗细，规则见 BeamRules。</summary>
internal static class DuelAim
{
    private const float Range = 100f;
    private const float MinFacing = .7f;
    private static readonly int Walls = LayerMask.GetMask("Default", "DontPush", "Cage", "SmellovisionHighlight");
    // 遍历候选时还会发射线复核遮挡，两次查询不能共用同一块缓冲。
    private static RaycastHit[] _hits = new RaycastHit[128];
    private static RaycastHit[] _candidates = new RaycastHit[_hits.Length];

    internal static bool TryView(ChefController chef, out DuelRequest request)
    {
        request = default;
        var rig = GameCamera.instance;
        if (!GameManager.instance || !rig || rig.InFreeModeOrEndOfGame || !rig.Cam || !rig.Cam.isActiveAndEnabled ||
            !chef || !chef.IsSpawned || !chef.IsOwner || !chef.IsControlled || chef.IsBotVar.Value ||
            GameManager.instance.GetControlledPlayerController() != chef)
            return false;

        // 用实际镜头位置，近裁面之前的薄墙也必须挡住准星。
        request = View(rig.Cam.transform.position, rig.Cam.ViewportPointToRay(new Vector3(.5f, .5f, 0f)).direction);
        return request.Valid;
    }

    internal static DuelRequest View(Vector3 eye, Vector3 aim) =>
        new() { X = eye.x, Y = eye.y, Z = eye.z, Dx = aim.x, Dy = aim.y, Dz = aim.z };

    // 准星这一刻够得着谁。平时的圈和按下的那一下问的是同一处，套着谁就是拉谁。视点不能用时返回假。
    internal static bool TrySelect(ChefController chef, out RatController rat, out Vector3 end)
    {
        rat = null;
        end = default;
        if (!TryView(chef, out var view) || !Duel.CanChallenge(chef) ||
            !Ray(chef, view, out var origin, out var direction))
            return false;
        rat = Select(origin, direction, chef, out end);
        return true;
    }

    // 按下的那一刻当场收紧或冒烟。返回真时才向房主请求决斗。
    internal static bool TryRequest(ChefController chef, out RatController rat)
    {
        if (!TrySelect(chef, out rat, out var end))
            return false;
        DuelMark.Fire(chef, end, rat);
        return rat;
    }

    internal static RatController Resolve(ChefController chef, DuelRequest request)
    {
        if (request.Shot != 0 || !chef || !chef.IsServer || Round.ControlledPlayer(chef.OwnerClientId) != chef ||
            !Duel.CanChallenge(chef) || !Ray(chef, request, out var origin, out var direction))
            return null;

        // 只复核厨师射中的那只，不改拉准星下的另一只。
        foreach (var rat in GameManager.instance.RatControllers)
        {
            if (!rat || rat.NetworkObjectId != request.Target)
                continue;
            if (!Eligible(rat, chef))
                return null;
            // 放宽半径也会改变掩体边缘的取样点。先按原范围复核，避免错过同一道缝。
            float body = ExileAim.BodyRadius();
            return Reaches(origin, direction, chef, BeamRules.Radius(body), rat, out _) ||
                Reaches(origin, direction, chef, BeamRules.HostReach(body), rat, out _) ? rat : null;
        }
        return null;
    }

    // 准星正中的鼠优先。正中那只不合格时，不越过它改抓后面的。
    private static RatController Select(Vector3 origin, Vector3 direction, ChefController chef, out Vector3 end)
    {
        var direct = Hit(origin, direction, chef, out end);
        if (direct)
            return Eligible(direct, chef) ? direct : null;
        var rat = Touched(origin, direction, chef, BeamRules.Radius(ExileAim.BodyRadius()), null, out var edge);
        if (rat)
            end = edge;
        return rat;
    }

    // 这根线够不够得着这只鼠。够不着时 point 是线停下的地方。
    internal static bool Reaches(Vector3 origin, Vector3 direction, ChefController chef, float radius,
        RatController rat, out Vector3 point)
    {
        if (Hit(origin, direction, chef, out point) == rat)
            return true;
        if (!Touched(origin, direction, chef, radius, rat, out var edge))
            return false;
        point = edge;
        return true;
    }

    // 找身体露在外面的部分沾到这根线的鼠。only 不为空时只认这一只。
    private static RatController Touched(Vector3 origin, Vector3 direction, ChefController chef, float radius,
        RatController only, out Vector3 point)
    {
        point = default;
        direction = direction.normalized;
        int count = HitQuery.Cast(origin, direction, ref _candidates, Range,
            PrefabManager.instance.GunPrefab.ShootMask, QueryTriggerInteraction.Collide, radius);

        RatController selected = null;
        (int Offset, int Depth, ulong Id) best = default;
        for (int i = 0; i < count; i++)
        {
            var collider = _candidates[i].collider;
            if (!collider.CompareTag("GunHitbox"))
                continue;
            var rat = collider.GetComponentInParent<RatController>();
            if (only ? rat != only : !Eligible(rat, chef))
                continue;

            // 球扫只找候选。按原版胶囊边缘离中线的实际距离判。
            var center = collider.bounds.center;
            var axis = origin + direction * Vector3.Dot(center - origin, direction);
            var edge = collider.ClosestPoint(axis);
            var delta = edge - origin;
            float depth = Vector3.Dot(delta, direction);
            float offset = (delta - direction * depth).magnitude;
            if (depth <= 0 || !BeamRules.Touches(offset, radius))
                continue;

            // 最近边露在外面时保留原来的擦边判定。只有被挡时才采样轮廓。
            var aim = (Vector3.Lerp(edge, center, .01f) - origin).normalized;
            if (edge == axis || Hit(origin, aim, chef, out var seen) != rat)
            {
                if (!FindOpening(origin, direction, chef, collider, rat, edge, radius, out seen))
                    continue;
                delta = seen - origin;
                depth = Vector3.Dot(delta, direction);
                offset = (delta - direction * depth).magnitude;
            }
            if (only)
            {
                point = seen;
                return rat;
            }
            var rank = BeamRules.Rank(offset, depth, rat.NetworkObjectId);
            if (!selected || rank.CompareTo(best) < 0)
            {
                selected = rat;
                best = rank;
                point = seen;
            }
        }
        return selected;
    }

    private static readonly (int X, int Y)[] Cross = { (0, 0), (-1, 0), (1, 0), (0, -1), (0, 1) };

    // 细柱可能只挡住最近边。沿中心和四侧寻找更靠近准星的可见点，不拿遮住的部分排行。
    private static bool FindOpening(Vector3 origin, Vector3 direction, ChefController chef, Collider collider,
        RatController rat, Vector3 edge, float radius, out Vector3 point)
    {
        var bounds = collider.bounds;
        var axis = origin + direction * Vector3.Dot(bounds.center - origin, direction);
        var side = Vector3.Cross(Vector3.up, direction).normalized;
        var up = Vector3.Cross(direction, side);
        float best = float.PositiveInfinity;
        point = default;
        foreach (var (x, y) in Cross)
        {
            var target = bounds.center + (side * x + up * y) * bounds.extents.magnitude;
            var rim = collider.ClosestPoint(axis + Vector3.ClampMagnitude(target - axis, radius));
            if (rim == edge)
                continue;
            // 先试遮挡边和轮廓的中点。中点也被挡住时再试轮廓本身。
            var mid = Vector3.Lerp(edge, rim, .5f);
            if (Hit(origin, (mid - origin).normalized, chef, out var seen) != rat &&
                Hit(origin, (Vector3.Lerp(rim, bounds.center, .01f) - origin).normalized, chef, out seen) != rat)
                continue;
            var delta = seen - origin;
            float depth = Vector3.Dot(delta, direction);
            float offset = (delta - direction * depth).magnitude;
            if (depth > 0 && offset < best && BeamRules.Touches(offset, radius))
            {
                best = offset;
                point = seen;
            }
        }
        return best < float.PositiveInfinity;
    }

    internal static bool Eligible(RatController rat, ChefController chef, bool tube = false)
    {
        if (!rat || !rat.CharacterController || !rat.CharacterController.enabled || !RatStatus.CanLocate(rat, tube) ||
            rat.OwnerClientId == chef.OwnerClientId || rat.ControllingClientIdVar.Value == RatStatus.Parked ||
            Shepherd.IsMole(Plugin.Seat(rat)) || Puppet.IsActor(rat) || rat == Projection.Body)
            return false;
        return chef.IsServer ? Round.ControlledPlayer(rat.OwnerClientId) == rat :
            GameManager.instance.GetControlledPlayerControllerForClient(rat.OwnerClientId) == rat;
    }

    // 客机厨师的视角由本人提供。允许镜头平滑和网络插值引起的小幅偏差，不修正瞄准方向。
    internal static bool Ray(ChefController chef, DuelRequest request, out Vector3 origin, out Vector3 direction)
    {
        origin = new Vector3(request.X, request.Y, request.Z);
        direction = new Vector3(request.Dx, request.Dy, request.Dz);
        if (!request.Valid || !chef || !chef.IsSpawned || chef.IsBotVar.Value || !chef.CharacterController ||
            !chef.CharacterController.enabled || !chef.CameraPositionTransform)
            return false;
        var eye = chef.CameraPositionTransform;
        var body = chef.CharacterController;
        // 客机的身体和相机独立同步。转身后房主可能已收到新镜头，身体朝向仍是上一枪的。
        var facing = chef.IsOwner ? body.transform.forward : eye.forward;
        facing.y = 0;
        var flat = new Vector3(direction.x, 0, direction.z);
        return Vector3.Dot(facing.normalized, flat.normalized) >= MinFacing &&
            ValidView(body, eye, origin, direction, 1f);
    }

    // 传来的视线必须接近当前同步的眼位和朝向。鼠的拾物距离比厨师的镜头容差更短。
    internal static bool ValidView(CharacterController body, Transform eye, Vector3 origin, Vector3 direction, float tolerance)
    {
        if (!((origin - eye.position).sqrMagnitude <= tolerance * tolerance &&
            Vector3.Dot(eye.forward, direction) >= MinFacing))
            return false;

        // 收包可能在下一次物理步之前。同步视觉层的鼠身胶囊，也拒绝角色传送后尚未跟上的旧视点。
        Physics.SyncTransforms();
        var bounds = body.bounds;
        return Vector3.Distance(bounds.center, origin) <= bounds.extents.y + tolerance &&
            !Physics.CheckSphere(origin, .01f, Walls, QueryTriggerInteraction.Ignore) &&
            !Physics.Linecast(bounds.center, origin, Walls, QueryTriggerInteraction.Ignore) &&
            !Physics.Linecast(eye.position, origin, Walls, QueryTriggerInteraction.Ignore);
    }

    internal static RatController Hit(Vector3 origin, Vector3 direction, ChefController chef, out Vector3 point)
    {
        point = origin + direction * Range;
        // GunHitbox 是鼠身上的触发胶囊。抓取球、角色移动碰撞和交互触发器都不算命中。
        int count = HitQuery.Cast(origin, direction, ref _hits, Range,
            PrefabManager.instance.GunPrefab.ShootMask | Walls, QueryTriggerInteraction.Collide);
        RatController target = null;
        float nearest = float.PositiveInfinity;
        for (int i = 0; i < count; i++)
        {
            var hit = _hits[i];
            if (hit.distance > nearest)
                continue;
            var collider = hit.collider;
            var rat = collider.GetComponentInParent<RatController>();
            if (rat)
            {
                if (!collider.CompareTag("GunHitbox") || hit.distance == nearest)
                    continue;
            }
            else if (collider.isTrigger || collider.GetComponentInParent<ChefController>() == chef)
                continue;
            nearest = hit.distance;
            point = hit.point;
            target = rat;
        }
        if (!target || Physics.Linecast(chef.CameraPositionTransform.position, point, Walls, QueryTriggerInteraction.Ignore))
            return null;
        var hiding = target.HideInObjectHelper;
        return hiding && hiding.IsInObject && !hiding.VisibleToCamera(origin) ? null : target;
    }
}
