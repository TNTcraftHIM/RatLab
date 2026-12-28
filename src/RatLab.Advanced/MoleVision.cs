using UnityEngine;

namespace RatLab.Advanced;

/// <summary>房主从自己同步到的身体位置还原相机，检查原版可见点与遮挡。</summary>
internal readonly struct MoleVision
{
    private static readonly RaycastHit[] Hits = new RaycastHit[16];
    private readonly Vector3 _eye;
    private readonly Quaternion _inverse;
    private readonly float _near, _far, _height, _aspect;

    private MoleVision(Vector3 eye, Quaternion rotation, Camera camera, MoleView view)
    {
        _eye = eye;
        _inverse = Quaternion.Inverse(rotation);
        _near = camera.nearClipPlane;
        _far = camera.farClipPlane;
        _height = view.HalfHeight;
        _aspect = view.Aspect;
    }

    internal static bool TryRead(RatController rat, out MoleView view)
    {
        view = default;
        var rig = GameCamera.instance;
        if (!rig || !rig.Cam || rig.InFreeModeOrEndOfGame)
            return false;
        var camera = rig.Cam;
        var angle = camera.transform.eulerAngles;
        view = new MoleView
        {
            Actor = rat.NetworkObjectId,
            Yaw = angle.y,
            Pitch = angle.x > 180f ? angle.x - 360f : angle.x,
            Distance = rat.InFirstPersonVar.Value ? 0f :
                Vector3.Distance(rat.AllVisuals.position, camera.transform.position),
            Fov = camera.fieldOfView,
            Aspect = camera.aspect
        };
        return view.Valid;
    }

    internal static bool TryCreate(RatController rat, MoleView view, out MoleVision sight)
    {
        sight = default;
        var rig = GameCamera.instance;
        if (!rig || !rig.Cam)
            return false;
        bool first = rat.InFirstPersonVar.Value;
        float limit = first ? Mathf.Max(rig.FirstPersonRatFov, rig.FirstPersonSprintingRatFov) : rig.RatFov;
        // 镜头跟随有平滑和轻微震动。超出允许范围的请求不结算。
        if (!view.Matches(rat.NetworkObjectId, first, rig.FollowDistance + .5f, limit + .01f))
            return false;

        var rotation = Quaternion.Euler(view.Pitch, view.Yaw, 0f);
        var eye = first ? rat.FirstPersonCameraPosition.position :
            rat.AllVisuals.position - rotation * new Vector3(0f, 0f, view.Distance);
        if (!first && !Clear(rat.CharacterController.bounds.center, eye, rat.VisibilityCheckMask))
            return false;
        sight = new MoleVision(eye, rotation, rig.Cam, view);
        return true;
    }

    internal bool Seen(RatController target)
    {
        // 只报实际移动的活鼠，套上的身体、离体本体和尸体不另报点。
        if (target == Projection.Body || !RatStatus.CanLocate(target) || !RatStatus.CurrentBody(target))
            return false;
        var hiding = target.HideInObjectHelper;
        if (hiding != null && hiding.IsInObject && !hiding.VisibleToCamera(_eye))
            return false;
        foreach (var point in target.VisibilityCheckPoints)
        {
            if (!point)
                continue;
            var local = _inverse * (point.position - _eye);
            if (MoleView.OnScreen(local.x, local.y, local.z, _near, _far, _height, _aspect) &&
                Clear(point.position, _eye, target.VisibilityCheckMask))
                return true;
        }
        return false;
    }

    // 忽略玩家自身的碰撞体，仍检查同一条射线上的墙。命中缓冲区满时无法确认路径畅通。
    private static bool Clear(Vector3 start, Vector3 end, int mask)
    {
        var path = end - start;
        int count = Physics.RaycastNonAlloc(start, path, Hits, path.magnitude, mask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
            if (!Hits[i].collider.GetComponentInParent<PlayerController>())
                return false;
        return count < Hits.Length;
    }
}
