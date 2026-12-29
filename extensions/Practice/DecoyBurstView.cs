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
    private readonly Route[] _routes = new Route[6];
    private RatController _rat;
    private DecoyBurstPose _pose;
    private float _started, _height, _step;
    internal float Age => Time.time - _started;
    internal int Count { get; private set; }
    internal bool Alive => Count > 0 && Age < DecoyBurst.Seconds && _rat && _rat.IsSpawned &&
        !_rat.IsHeldByChef && !_rat.IsInCage() && !_rat.EnteredObject && _rat.AllVisuals.gameObject.activeInHierarchy &&
        _rat.RatStateVar.Value != RatController.RatState.Dead;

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
            if (!MirrorGround.Path(origin, origin + route.Direction * Spacing, out route.Ground))
                continue;
            _pose ??= new DecoyBurstPose(transform, rat);
            route.Anchor = new GameObject("RatLab Rat " + i).transform;
            route.Anchor.SetParent(transform, false);
            _pose.Attach(route.Anchor);
            Place(route);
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

    private void Place(in Route route)
    {
        var up = MirrorGround.Floor(route.Ground, out var hit) ? hit.normal : Vector3.up;
        var facing = Quaternion.LookRotation(Vector3.ProjectOnPlane(route.Direction, up), up);
        route.Anchor.SetPositionAndRotation(route.Ground + Vector3.up * _height, facing);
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
            var goal = route.Ground + route.Direction * _step;
            if (MirrorGround.Path(route.Ground, goal, out route.Ground))
                Place(route);
            else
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
