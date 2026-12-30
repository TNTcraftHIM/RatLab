using UnityEngine;

namespace RatLab.Advanced;

/// <summary>房主只移动替身。原版 ChefBot 的 NavAgent 属于真身，导航网格也未反映餐厅重排。</summary>
internal sealed class Patrol
{
    // 停在原版机器人的交互半径以内，给下一次视线采样留出余量。
    private readonly float _stopDistance;
    private const float StepSeconds = .05f;
    private readonly Transform _anchor;
    private readonly Vector3 _lift, _bottom, _top;
    private readonly float _radius;
    private Vector3 _heading, _lastSeen, _next;
    private float _memory, _steerIn, _stepLeft;
    private bool _clear, _blocked;

    public Patrol(ChefController chef, Transform anchor)
    {
        _anchor = anchor;
        _heading = anchor.forward;
        _stopDistance = chef.Bot.InteractDistance * .9f;
        var body = chef.CharacterController;
        var bounds = body.bounds;
        _lift = Vector3.up * (body.transform.position.y - bounds.min.y);
        _radius = Mathf.Max(bounds.extents.x, bounds.extents.z) * .95f;
        _bottom = Vector3.up * (_radius + .05f);
        _top = Vector3.up * Mathf.Max(_bottom.y, bounds.size.y - _radius);
    }

    public void Tick(Vector3? target, float deltaTime)
    {
        if (!_anchor || !(_radius > 0 && deltaTime > 0))
            return;
        if (target.HasValue)
        {
            if (_memory <= 0)
                _steerIn = 0;
            _lastSeen = target.Value;
            _memory = .3f;
        }
        else
            _memory -= deltaTime;

        // 长帧只走一小步，断视后只短暂沿最后一次看到的位置追近。
        float dt = Mathf.Min(StepSeconds, deltaTime);
        var foot = _anchor.position - _lift;
        var desired = _heading;
        float speed = Tuning.Current.PatrolSpeedTenths / 10f;
        float room = float.PositiveInfinity;
        if (_memory > 0)
        {
            var delta = _lastSeen - foot;
            delta.y = 0;
            float distance = delta.magnitude;
            if (distance < .001f)
                return;
            desired = delta / distance;
            speed = Tuning.Current.PatrolChaseTenths / 10f;
            room = distance - _stopDistance;
        }

        _steerIn -= dt;
        if (room <= 0)
        {
            _heading = desired;
            _steerIn = 0;
        }
        else if (_steerIn <= 0)
        {
            _clear = ChooseHeading(foot, desired);
            _steerIn = .2f;
            _stepLeft = 0;
            _blocked = false;
        }

        _anchor.rotation = Quaternion.RotateTowards(_anchor.rotation, Quaternion.LookRotation(_heading), 210f * dt);
        if (room <= 0 || !_clear || _blocked || Vector3.Dot(_anchor.forward, _heading) < .97f)
            return;
        // 只沿验过的短段插值。高帧率下复用最多 0.05 秒，转向立即重查。
        float travel = Mathf.Min(speed * dt, room);
        if (_stepLeft < travel)
        {
            _stepLeft = Mathf.Min(speed * StepSeconds, room);
            if (!CanWalk(foot, _heading, _stepLeft, out _next))
            {
                _blocked = true;
                return;
            }
        }
        _anchor.position = Vector3.Lerp(foot, _next, travel / _stepLeft) + _lift;
        _stepLeft -= travel;
    }

    private bool ChooseHeading(Vector3 foot, Vector3 desired)
    {
        // 直行、左右各 45°、90°、135°，最后掉头。短步刚受阻就跳过原方向。
        for (int i = _blocked ? 1 : 0; i < 8; i++)
        {
            int yaw = ((i + 1) / 2) * (i % 2 == 0 ? -45 : 45);
            var direction = Quaternion.Euler(0, yaw, 0) * desired;
            if (!CanWalk(foot, direction, .5f, out _))
                continue;
            _heading = direction;
            return true;
        }
        return false;
    }

    private bool CanWalk(Vector3 foot, Vector3 direction, float distance, out Vector3 next)
    {
        next = foot + direction * distance;
        if (!FieldEffects.Floor(next, out var floor) || Mathf.Abs(floor.point.y - foot.y) > .1f ||
            floor.collider.attachedRigidbody)
            return false;
        next = floor.point;
        return !Physics.CapsuleCast(foot + _bottom, foot + _top, _radius, direction, distance,
                FieldEffects.Walls, QueryTriggerInteraction.Ignore) &&
            !Physics.CheckCapsule(next + _bottom, next + _top, _radius, FieldEffects.Walls, QueryTriggerInteraction.Ignore);
    }
}
