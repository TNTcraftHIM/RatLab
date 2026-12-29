using RatLab.Advanced;
using UnityEngine;

namespace RatLab.Practice;

[DefaultExecutionOrder(100)]
internal sealed class DecoyBurstView : MonoBehaviour
{
    private struct Route
    {
        internal Transform Anchor;
        internal Vector3 Ground, Direction;
    }

    internal const float Spacing = .32f;
    private static readonly int Walls = LayerMask.GetMask("Default", "DontPush", "Cage");
    private readonly Route[] _routes = new Route[6];
    private RatController _rat;
    private DecoyBurstPose _pose;
    private float _started, _height, _step;
    internal float Age => Time.time - _started;
    internal int Count { get; private set; }
    internal bool Alive => Count > 0 && Age < DecoyBurst.Seconds && RatStatus.CanLocate(_rat) &&
        !_rat.IsEmoting && _rat.AllVisuals.gameObject.activeInHierarchy;

    internal bool StartRun(RatController rat, Vector3 origin, float yaw)
    {
        _rat = rat;
        _started = Time.time;
        transform.position = origin;
        _height = rat.CharacterController.transform.position.y - origin.y;
        _step = Vector3.ProjectOnPlane(rat.SyncedVelocity.Value, Vector3.up).magnitude * Time.fixedDeltaTime;
        for (int i = 0; i < _routes.Length; i++)
        {
            ref var route = ref _routes[i];
            route.Direction = Quaternion.Euler(0, yaw + (i + .5f) * 60f, 0) * Vector3.forward;
            if (Advance(ref route, origin, Spacing, i))
                Count++;
        }
        if (Count == 0)
            return false;
        _pose.Speed(NextStep() / Time.fixedDeltaTime);
        _pose.Draw();
        return true;
    }

    // 原版 Move 接受单步位移，按先加速、再限速、最后施加地面阻力的顺序。六条路线只算一次。
    private float NextStep()
    {
        var movement = _rat.Movement;
        return Mathf.Min(movement.MaxSpeed, _step + movement.SprintAcceleration * Time.fixedDeltaTime) * movement.Drag;
    }

    private bool Advance(ref Route route, Vector3 from, float step, int index)
    {
        if (!MirrorGround.Path(from, from + route.Direction * step, out route.Ground) ||
            !MirrorGround.Floor(route.Ground, out var hit))
            return false;
        var forward = Vector3.ProjectOnPlane(route.Direction, hit.normal).normalized;
        var center = route.Ground + Vector3.up * _height;
        // 跑姿鼻尖最远约在身前 0.248 米。沿坡多查到 0.26 米，脚下仍按原范围探地。
        if (Physics.CheckCapsule(center, center + forward * .20f, .06f, Walls, QueryTriggerInteraction.Ignore))
            return false;
        if (!route.Anchor)
        {
            _pose ??= new DecoyBurstPose(transform, _rat);
            route.Anchor = new GameObject("RatLab Rat " + index).transform;
            route.Anchor.SetParent(transform, false);
            _pose.Attach(route.Anchor);
        }
        route.Anchor.SetPositionAndRotation(center, Quaternion.LookRotation(forward, hit.normal));
        return true;
    }

    private void FixedUpdate()
    {
        if (!Alive)
            return;
        _step = NextStep();
        _pose.Speed(_step / Time.fixedDeltaTime);
        for (int i = 0; i < _routes.Length; i++)
        {
            ref var route = ref _routes[i];
            if (!route.Anchor)
                continue;
            if (!Advance(ref route, route.Ground, _step, i))
            {
                route.Anchor.gameObject.SetActive(false);
                Destroy(route.Anchor.gameObject);
                route.Anchor = null;
                Count--;
            }
        }
        if (Count == 0)
            DecoyBurst.Tick();
    }

    private void LateUpdate()
    {
        if (Alive)
            _pose.Draw();
        else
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
