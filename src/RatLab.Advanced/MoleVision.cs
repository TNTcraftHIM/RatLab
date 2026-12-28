using UnityEngine;

namespace RatLab.Advanced;

/// <summary>报点由房主还原鼠眼，牧羊人高亮直接读本机相机。两者共用原版可见点和遮挡检查。</summary>
internal readonly struct MoleVision
{
    private static readonly RaycastHit[] Hits = new RaycastHit[16];
    private static readonly int Scenery = LayerMask.GetMask("Default", "DontPush", "Cage",
        "SmellovisionHighlight", "Item", "ItemNoHighlight");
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

    // 本地专用。房主核对在线名单，客机查游戏同步的当前控制身体，不能依赖房主专用的连接表。
    internal static RatController VisibleMole(ChefController chef, in Frame frame, out bool reveal)
    {
        reveal = false;
        var game = GameManager.instance;
        var rig = GameCamera.instance;
        if (!game || !rig || rig.InFreeModeOrEndOfGame || !rig.Cam || !rig.Cam.isActiveAndEnabled ||
            !chef || !chef.IsSpawned || !chef.IsOwner || !chef.IsControlled || game.GetControlledPlayerController() != chef ||
            frame.Actor != chef.NetworkObjectId || frame.Phase != Phase.Match || frame.Job != Job.Chef ||
            frame.Style != ChefStyle.Shepherd || frame.MoleOwnerPlusOne == 0 || frame.Cue == Cue.MoleDown)
            return null;

        ulong owner = frame.MoleOwnerPlusOne - 1;
        var actor = game.IsHost ? API.Round.ControlledPlayer(owner) : game.GetControlledPlayerControllerForClient(owner);
        if (actor is not RatController rat || !rat || !rat.IsSpawned || Plugin.Seat(rat) != owner ||
            !Shepherd.IsMole(owner) || rat.RatStateVar.Value == RatController.RatState.Dead ||
            rat.EnteredObject || rat.GetCurrentTeleport() || rat == Projection.Body || Puppet.IsShell(rat))
            return null;

        // 截止时间只来自牧羊人的个人帧。每帧按服务器时钟复核，不能因延迟收包续时。
        if (ShepherdSwap.Revealing(chef, frame.BoostUntil))
        {
            reveal = true;
            return rat;
        }

        var camera = rig.Cam;
        var sight = new MoleVision(camera.transform.position, camera.transform.rotation, camera,
            new MoleView { Fov = camera.fieldOfView, Aspect = camera.aspect });
        return sight.Visible(rat, rat.VisibilityCheckMask | Scenery) ? rat : null;
    }

    // 只报实际移动的活鼠，套上的身体、离体本体和尸体不另报点。
    internal bool Seen(RatController target) =>
        target != Projection.Body && RatStatus.CanLocate(target) && RatStatus.CurrentBody(target) &&
        Visible(target, target.VisibilityCheckMask);

    private bool Visible(RatController target, int mask)
    {
        var hiding = target.HideInObjectHelper;
        if (hiding != null && hiding.IsInObject && !hiding.VisibleToCamera(_eye))
            return false;
        foreach (var point in target.VisibilityCheckPoints)
        {
            if (!point)
                continue;
            var local = _inverse * (point.position - _eye);
            if (MoleView.OnScreen(local.x, local.y, local.z, _near, _far, _height, _aspect) &&
                Clear(point.position, _eye, mask))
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
