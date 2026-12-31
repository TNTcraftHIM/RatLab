using RatLab.API;
using UnityEngine;

namespace RatLab.Advanced;

/// <summary>决斗和放逐起手可选准星旁的鼠。开枪只认屏幕中心射线。</summary>
internal static class DuelAim
{
    private const float Range = 100f;
    private const float MinFacing = .7f;
    private const float AssistRadius = .22f;
    internal static readonly float AssistSlope = Mathf.Tan(2f * Mathf.Deg2Rad);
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
        var eye = rig.Cam.transform.position;
        var aim = rig.Cam.ViewportPointToRay(new Vector3(.5f, .5f, 0f)).direction;
        request = new DuelRequest { X = eye.x, Y = eye.y, Z = eye.z, Dx = aim.x, Dy = aim.y, Dz = aim.z };
        return request.Valid;
    }

    internal static bool TryRequest(ChefController chef, out DuelRequest request)
    {
        request = default;
        if (!TryView(chef, out var view) || !Duel.CanChallenge(chef) ||
            !Ray(chef, view, out var origin, out var direction))
            return false;
        var rat = Select(origin, direction, chef);
        if (!rat)
            return false;
        view.Target = rat.NetworkObjectId;
        request = view;
        return true;
    }

    internal static RatController Resolve(ChefController chef, DuelRequest request)
    {
        if (request.Shot != 0 || !chef || !chef.IsServer || Round.ControlledPlayer(chef.OwnerClientId) != chef ||
            !Duel.CanChallenge(chef) || !Ray(chef, request, out var origin, out var direction))
            return null;

        // 两次判定之间可能有另一只鼠跑过。原目标失效时不改拉准星下的新目标。
        var rat = Select(origin, direction, chef);
        return rat && rat.NetworkObjectId == request.Target ? rat : null;
    }

    internal static RatController Select(Vector3 origin, Vector3 direction, ChefController chef)
    {
        // 正中前排鼠时，即使它不合格也不能越过它改抓另一只。
        var direct = Trace(origin, direction, chef, out _, out bool complete);
        if (!complete)
            return null;
        if (direct)
            return Eligible(direct, chef) ? direct : null;

        direction = direction.normalized;
        int count = HitQuery.Cast(origin, direction, ref _candidates, Range,
            PrefabManager.instance.GunPrefab.ShootMask, QueryTriggerInteraction.Collide, radius: AssistRadius);

        RatController selected = null;
        (int Angle, int Depth, ulong Id) best = default;
        for (int i = 0; i < count; i++)
        {
            var collider = _candidates[i].collider;
            if (!collider.CompareTag("GunHitbox"))
                continue;
            var rat = collider.GetComponentInParent<RatController>();
            if (!Eligible(rat, chef))
                continue;

            // 球扫只找候选。按原版胶囊边缘到准星的偏离限制角度和实际距离。
            var center = collider.bounds.center;
            var axis = origin + direction * Vector3.Dot(center - origin, direction);
            var edge = collider.ClosestPoint(axis);
            var delta = edge - origin;
            float depth = Vector3.Dot(delta, direction);
            float offset = (delta - direction * depth).magnitude;
            if (edge == axis || depth <= 0 || offset > AssistRadius || offset > depth * AssistSlope)
                continue;

            // 稍向内取点，避免相切时漏检。墙、藏身处、前排鼠都由同一条真实射线复核。
            var aim = (Vector3.Lerp(edge, center, .01f) - origin).normalized;
            var visible = Trace(origin, aim, chef, out _, out complete);
            if (!complete)
                return null;
            if (visible != rat)
                continue;

            // 消除左右对称时的浮点尾差，再按远近、身体编号打破平局，与物理返回顺序无关。
            var rank = ((int)(offset / depth * 100000f + .5f), (int)(depth * 1000f + .5f), rat.NetworkObjectId);
            if (!selected || rank.CompareTo(best) < 0)
            {
                selected = rat;
                best = rank;
            }
        }
        return selected;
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

    internal static RatController Hit(Vector3 origin, Vector3 direction, ChefController chef, out Vector3 point) =>
        Trace(origin, direction, chef, out point, out _);

    private static RatController Trace(Vector3 origin, Vector3 direction, ChefController chef,
        out Vector3 point, out bool complete)
    {
        complete = false;
        point = origin + direction * Range;
        var gun = PrefabManager.instance ? PrefabManager.instance.GunPrefab : null;
        if (!gun)
            return null;
        // GunHitbox 是鼠身上的触发胶囊。抓取球、角色移动碰撞和交互触发器都不算命中。
        int count = HitQuery.Cast(origin, direction, ref _hits, Range, gun.ShootMask | Walls,
            QueryTriggerInteraction.Collide);
        complete = true;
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
