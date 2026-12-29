using UnityEngine;

namespace RatLab.Advanced;

/// <summary>一组假鼠共用真鼠的动作和离地高度。每条路线独立探地、扫墙、退场。</summary>
internal sealed class DecoyGroup
{
    // 楼梯边缘的平滑模型可能稍落后于碰撞体。起手检查和六路移动都按同一份模型姿态算高度。
    private struct Source
    {
        internal Vector3 Position, Forward, Up;
        internal float Height;
        private float _floor, _standingHeight;

        internal Source(float floor) : this()
        {
            _floor = floor;
            // 消息晚到时真鼠可能已跌向下一层。首次读到站姿前，借用身体扫掠中心的离地高度。
            _standingHeight = FieldEffects.BodyHeight;
        }

        internal bool Read(RatController rat)
        {
            var body = rat.AllVisuals;
            if (!body || !body.gameObject.activeInHierarchy)
                return false;
            Position = body.position;
            Forward = body.forward;
            Up = body.up;
            if (rat.IsGroundedOrClimbing && FieldEffects.Floor(Position, out var floor))
            {
                _floor = floor.point.y;
                _standingHeight = Position.y - _floor;
            }
            Height = Mathf.Max(_standingHeight, Position.y - _floor);
            return true;
        }
    }

    private struct Route
    {
        internal readonly DecoyFormation Formation;
        internal Transform Anchor;
        private Vector3 _ground;

        internal Route(in Cast cast, int index)
        {
            Formation = new DecoyFormation(cast.X, cast.Z, cast.Yaw, cast.Start, index);
            _ground = new Vector3(cast.X, cast.Y, cast.Z);
            Anchor = null;
        }

        private Vector3 Map(Vector3 direction)
        {
            var mapped = Formation.Direction(direction.x, direction.z);
            return new Vector3(mapped.X, direction.y, mapped.Z);
        }

        internal bool Advance(in Source source, out Vector3 center, out Quaternion facing)
        {
            var position = source.Position;
            center = default;
            facing = Quaternion.LookRotation(Map(source.Forward), Map(source.Up));
            // 晚到时先从起手点查到出生位，再从出生位追到当前帧。不能隔墙出生或抄近路越过断面。
            if (!Anchor && (position.x != _ground.x || position.z != _ground.z))
            {
                var born = Formation.Position(_ground.x, _ground.z);
                if (!FieldEffects.Path(_ground, new Vector3(born.X, 0, born.Z), out _ground))
                    return false;
            }
            float lift = Anchor ? Mathf.Max(0, Anchor.position.y - _ground.y - FieldEffects.BodyHeight) : 0;
            var goal = Formation.Position(position.x, position.z);
            if (!FieldEffects.Path(_ground, new Vector3(goal.X, 0, goal.Z), out _ground, lift,
                Mathf.Max(0, source.Height - FieldEffects.BodyHeight)))
                return false;
            center = _ground + Vector3.up * source.Height;
            // 原地转头或侧移时，鼻尖不一定沿身体的移动方向。也扫过上一帧至本帧的鼻尖。
            var nose = center + facing * Vector3.forward * .20f;
            return !Physics.CheckCapsule(center, nose, .06f, FieldEffects.Walls, QueryTriggerInteraction.Ignore) &&
                (!Anchor || !Physics.CheckCapsule(Anchor.position + Anchor.forward * .20f, nose, .06f,
                    FieldEffects.Walls, QueryTriggerInteraction.Ignore));
        }
    }

    private readonly RatController _rat;
    private readonly Route[] _routes = new Route[DecoyFormation.Count];
    private StandIn _pose;
    private Source _source;

    // 至少一处合法就发动。全被挡住时不发送事件，也不支付冷却。
    internal static bool CanStart(RatController rat, in Cast cast)
    {
        var source = new Source(cast.Y);
        if (!source.Read(rat))
            return false;
        for (int i = 0; i < DecoyFormation.Count; i++)
            if (new Route(cast, i).Advance(source, out _, out _))
                return true;
        return false;
    }

    internal DecoyGroup(RatController rat, in Cast cast)
    {
        _rat = rat;
        _source = new Source(cast.Y);
        for (int i = 0; i < _routes.Length; i++)
            _routes[i] = new Route(cast, i);
    }

    internal bool Follow(Transform spawn = null)
    {
        if (!_rat || !_rat.IsSpawned || _rat.IsStunnedOrDead() || !RatStatus.Free(_rat) ||
            RatStatus.CageBlocks(_rat, Job.Trickster) || !_source.Read(_rat))
            return false;
        var anchors = spawn ? new Transform[_routes.Length] : null;
        int count = 0;
        for (int i = 0; i < _routes.Length; i++)
        {
            ref var route = ref _routes[i];
            if (!spawn && !route.Anchor)
                continue;
            if (!route.Advance(_source, out var center, out var facing))
            {
                if (route.Anchor)
                {
                    route.Anchor.gameObject.SetActive(false);
                    Object.Destroy(route.Anchor.gameObject);
                    route.Anchor = null;
                }
                continue;
            }
            if (spawn)
            {
                route.Anchor = new GameObject("RatLab Rat " + i).transform;
                route.Anchor.SetParent(spawn, false);
                anchors[count] = route.Anchor;
            }
            route.Anchor.SetPositionAndRotation(center, facing);
            count++;
        }
        if (count == 0)
            return false;
        if (spawn)
        {
            System.Array.Resize(ref anchors, count);
            _pose = StandIn.Mirrors(anchors, _rat);
            var scale = _rat.AllVisuals.lossyScale;
            foreach (var route in _routes)
                if (route.Anchor && !route.Formation.IsMirror)
                    route.Anchor.localScale = scale;
        }
        else
            _pose.Follow();
        return true;
    }

    internal void Release() => _pose?.Release();
}
