using UnityEngine;

namespace RatLab.Advanced;

internal static class Springboard
{
    private static readonly int Walls = LayerMask.GetMask("Default", "DontPush", "Cage");
    private static SpringRules _rules;
    private static RatController _source;
    private static Vector3 _origin, _pose;

    // 架板、维持和借跳都要在笼外，借跳按跳板技能判断，与借跳者的职业无关。
    private static bool Grounded(RatController rat) =>
        rat && rat.IsSpawned && rat.IsGroundedVar.Value &&
        rat.MovementStateVar.Value == RatController.RatMovementState.Normal &&
        rat.ControllingClientIdVar.Value == rat.OwnerClientId &&
        rat.TeleporterFadeProgress <= .05f && !rat.IsStunnedOrDead() && RatStatus.Free(rat) &&
        !RatStatus.CageBlocks(rat, Job.Spring);

    public static bool CanStart(RatController rat)
    {
        if (!Grounded(rat) || rat.HeldObject)
            return false;
        var speed = rat.SyncedVelocity.Value;
        return speed.x * speed.x + speed.z * speed.z <= .25f;
    }

    public static bool Begin(RatController rat)
    {
        if (!CanStart(rat) || !rat.IsServer)
            return false;
        var point = rat.CharacterController.transform.position;
        Session.Emit(new Cast
        {
            Kind = EffectKind.Springboard,
            Actor = rat.NetworkObjectId,
            Start = rat.NetworkManager.ServerTime.Time,
            X = point.x,
            Y = point.y,
            Z = point.z
        });
        return true;
    }

    public static void Apply(Cast cast)
    {
        if (cast.Yaw == -1)
        {
            if (_rules.End(cast.Actor, cast.Start))
                _source = null;
            return;
        }
        var game = GameManager.instance;
        if (cast.Yaw != 0 || !_rules.Begin(cast.Actor, cast.Start, game.NetworkManager.ServerTime.Time))
            return;
        _source = game.RatControllers.Find(r => r && r.IsSpawned && r.NetworkObjectId == cast.Actor);
        if (!_source)
        {
            _rules.End(cast.Actor, cast.Start);
            return;
        }
        _origin = new Vector3(cast.X, cast.Y, cast.Z);
        // 和原版嘲讽一样只压低模型。停止写入后由 UpdateAnim 自然回弹。
        _pose = Vector3.Scale(_source.BodyTransform.localScale, new Vector3(1.18f, .45f, 1.18f));
    }

    public static void Reset()
    {
        _source = null;
        _rules = default;
    }

    public static void Cancel()
    {
        if (!_rules.Open)
            return;
        Session.Emit(new Cast
        {
            Kind = EffectKind.Springboard,
            Actor = _rules.Actor,
            Start = _rules.Start,
            Yaw = -1
        });
    }

    private static bool Holding() => Grounded(_source) && !_source.HeldObject &&
        _source.NetworkObjectId == _rules.Actor &&
        SpringRules.Anchored((_source.CharacterController.transform.position - _origin).sqrMagnitude);

    public static void Tick()
    {
        if (!_rules.Open)
            return;
        var game = GameManager.instance;
        double now = game.NetworkManager.ServerTime.Time;
        if (now < _rules.Start)
            return;
        if (_rules.Left(now) == 0)
        {
            _rules.End(_rules.Actor, _rules.Start);
            _source = null;
        }
        else if (Holding())
            _source.BodyTransform.localScale = _pose;
        else if (game.IsHost)
            Cancel();
    }

    public static float Left(RatController rat) =>
        rat && rat == _source && Holding() ? _rules.Left(rat.NetworkManager.ServerTime.Time) : 0;

    public static bool CanJump(RatController rat)
    {
        if (!_rules.Open || !rat || !rat.IsOwner || !rat.IsControlled ||
            !_rules.Available(rat.NetworkObjectId, rat.NetworkManager.ServerTime.Time) ||
            !rat.CanControlCharacter() || !Grounded(rat) || !Holding())
            return false;
        var from = _source.CharacterController.bounds.center;
        var to = rat.CharacterController.bounds.center;
        var delta = to - from;
        return SpringRules.Near(delta.x, delta.y, delta.z) &&
            !Physics.Linecast(from, to, Walls, QueryTriggerInteraction.Ignore);
    }

    public static void Jump(RatController rat, bool pressed)
    {
        // FixedUpdate 在接地时先清 hasJumped，再处理按下沿。只补这一跳的竖直增量，
        // 让原版继续处理同一步松键、重力、撞顶、落地和摔伤。
        if (pressed && _rules.Open && _rules.TryJump(rat.NetworkObjectId, rat.NetworkManager.ServerTime.Time,
            pressed, CanJump(rat)))
            rat.Velocity.y += rat.Movement.JumpStrength * SpringRules.ExtraJump;
    }
}
