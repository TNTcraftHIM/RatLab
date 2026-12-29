using RatLab.Advanced;
using UnityEngine;

namespace RatLab.Practice;

[DefaultExecutionOrder(100)]
internal sealed class DecoyBurstView : MonoBehaviour
{
    private struct Route
    {
        internal Transform Anchor;
        internal Vector3 Ground;
        internal Vector3 Normal;
    }

    internal const float Spacing = .30f;
    private static readonly int Walls = LayerMask.GetMask("Default", "DontPush", "Cage");
    private readonly Route[] _routes = new Route[6];
    private RatController _rat;
    private DecoyBurstPose _pose;
    private float _started, _sourceFloor, _standingHeight;
    internal float Age => Time.time - _started;
    internal int Count { get; private set; }
    internal bool Alive => Count > 0 && Age < DecoyBurst.Seconds && RatStatus.CanLocate(_rat) &&
        !_rat.IsEmoting && _rat.AllVisuals.gameObject.activeInHierarchy;

    internal bool StartRun(RatController rat, Vector3 origin, float yaw)
    {
        _rat = rat;
        _started = Time.time;
        _sourceFloor = origin.y;
        _standingHeight = rat.CharacterController.transform.position.y - origin.y;
        // 真人占第 0 位。用按键时的相机定圆心，后续位移从原生平滑模型起算。
        var center = rat.AllVisuals.position - Quaternion.Euler(0, yaw, 0) * Vector3.forward * Spacing;
        center.y = origin.y;
        transform.position = center;
        for (int i = 0; i < _routes.Length; i++)
        {
            ref var route = ref _routes[i];
            // 真人与各出生点的弦中垂线平分圆心角。镜面固定，横移时会逐个穿过分身。
            float axis = yaw + 180f * (i + 1) / (_routes.Length + 1);
            route.Normal = Quaternion.Euler(0, axis, 0) * Vector3.right;
            // 出生也必须从真人脚底走得通，不能从墙背后的圆心绕过阻挡。
            route.Ground = origin;
        }
        Follow(spawn: true);
        return Count > 0;
    }

    private void Follow(bool spawn)
    {
        var body = _rat.AllVisuals;
        var position = body.position;
        if (_rat.IsGroundedOrClimbing && FieldEffects.Floor(position, out var floor))
            _sourceFloor = floor.point.y;
        // 只镜像水平位移。离地高度随真人跳起或落地，真人跌到下层时假鼠仍不能沉入本层。
        float height = Mathf.Max(_standingHeight, position.y - _sourceFloor);
        var center = transform.position;
        var radius = position - center;
        radius.y = 0;
        var forward = body.forward;
        var up = body.up;
        for (int i = 0; i < _routes.Length; i++)
        {
            ref var route = ref _routes[i];
            if (!spawn && !route.Anchor)
                continue;
            var point = center + Vector3.Reflect(radius, route.Normal);
            var facing = Quaternion.LookRotation(Vector3.Reflect(forward, route.Normal), Vector3.Reflect(up, route.Normal));
            if (Advance(ref route, point, facing, height, i))
                continue;
            if (!route.Anchor)
                continue;
            route.Anchor.gameObject.SetActive(false);
            Destroy(route.Anchor.gameObject);
            route.Anchor = null;
            Count--;
        }
        if (Count > 0)
            _pose.Draw();
    }

    private bool Advance(ref Route route, Vector3 point, Quaternion facing, float height, int index)
    {
        // 跳跃时仍查脚下路径，身体按上一帧到本帧的真实高度扫墙。
        float lift = route.Anchor ? Mathf.Max(0, route.Anchor.position.y - route.Ground.y - FieldEffects.BodyHeight) : 0;
        if (!FieldEffects.Path(route.Ground, point, out var next, lift, Mathf.Max(0, height - FieldEffects.BodyHeight)))
            return false;
        var center = next + Vector3.up * height;
        // 原地转头和侧移时，鼻尖方向与运动方向可能不同。连同前一帧的位置一起复核。
        var nose = center + facing * Vector3.forward * .20f;
        if (Physics.CheckCapsule(center, nose, .06f, Walls, QueryTriggerInteraction.Ignore) ||
            (route.Anchor && Physics.CheckCapsule(route.Anchor.position + route.Anchor.forward * .20f,
                nose, .06f, Walls, QueryTriggerInteraction.Ignore)))
            return false;
        if (!route.Anchor)
        {
            _pose ??= new DecoyBurstPose(transform, _rat);
            route.Anchor = new GameObject("RatLab Rat " + index).transform;
            route.Anchor.SetParent(transform, false);
            _pose.Attach(route.Anchor);
            Count++;
        }
        route.Ground = next;
        route.Anchor.SetPositionAndRotation(center, facing);
        return true;
    }

    private void LateUpdate()
    {
        if (Alive)
            Follow(spawn: false);
        if (!Alive)
            DecoyBurst.Tick();
    }

    internal void Dismiss()
    {
        Count = 0;
        gameObject.SetActive(false);
        Destroy(gameObject);
    }

    private void OnDestroy()
    {
        DecoyBurst.Destroyed(this);
        _pose?.Release();
    }
}
