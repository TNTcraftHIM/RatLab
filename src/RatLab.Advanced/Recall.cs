using UnityEngine;

namespace RatLab.Advanced;

/// <summary>读条时机器厨师停步。房主复核落点，厨师本人执行原版传送。</summary>
internal static class Recall
{
    private static ulong _actor;
    private static double _until;

    public static float Windup => Tuning.Current.RecallWindupTenths / 10f;
    public static bool Pending(ulong actor) => _until > 0 && _actor == actor;
    public static float Left(ulong actor, double now) => Pending(actor) ? Mathf.Max(0, (float)(_until - now)) : 0;

    public static void Reset() => _until = 0;

    // 萨满在读条中让机器松手时，同一次折返也必须结束。
    internal static void Interrupt(ulong actor)
    {
        if (Pending(actor))
            Session.Emit(new Cast { Kind = EffectKind.RecallBlocked, Actor = actor, Start = _until });
    }

    public static bool Begin(ChefController chef)
    {
        double now = chef.NetworkManager.ServerTime.Time;
        if (_until > 0 || chef.IsHoldingItem || !chef.IsServer ||
            FieldEffects.ScarecrowLeft(chef.NetworkObjectId, now) <= 0)
            return false;

        var anchor = FieldEffects.DecoyFor(chef.NetworkObjectId);
        var point = anchor.position;
        Session.Emit(new Cast
        {
            Kind = EffectKind.RecallStart,
            Actor = chef.NetworkObjectId,
            Start = now + Windup,
            X = point.x,
            Y = point.y,
            Z = point.z,
            Yaw = anchor.eulerAngles.y
        });
        return true;
    }

    public static bool Tick()
    {
        if (_until == 0)
            return false;
        var game = GameManager.instance;
        var chef = Stealth.CurrentChef(game);
        var anchor = FieldEffects.DecoyFor(_actor);
        bool valid = chef && chef.NetworkObjectId == _actor && !chef.IsHoldingItem && anchor;
        if (valid && game.NetworkManager.ServerTime.Time < _until)
            return false;

        Vector3 target = anchor ? anchor.position : Vector3.zero;
        bool safe = valid && FieldEffects.SafeReturn(chef, target);
        Session.Emit(new Cast
        {
            Kind = safe ? EffectKind.RecallLand : EffectKind.RecallBlocked,
            Actor = _actor,
            Start = _until,
            X = target.x,
            Y = target.y,
            Z = target.z
        });
        return true;
    }

    public static void Apply(Cast cast)
    {
        if (cast.Kind == EffectKind.RecallStart)
        {
            // 读条期间不再搜鼠。已扣住的鼠保留到成功交接或原期限结束。
            if (!Sentry.Holding)
                Sentry.Reset();
            _actor = cast.Actor;
            _until = cast.Start;
            return;
        }
        if (!Pending(cast.Actor) || cast.Start != _until)
            return;

        Reset();
        // 先解除读条锁。撤走机器人会清空扣留记录，须先由房主把同一只鼠交给真人。
        bool taken = cast.Kind == EffectKind.RecallLand && Sentry.TakeOnReturn(cast.Actor);
        FieldEffects.RemoveDecoy(cast.Actor);
        if (GameManager.instance.GetControlledPlayerController() is not ChefController chef ||
            !chef.IsOwner || !chef.IsSpawned || chef.NetworkObjectId != cast.Actor)
            return;
        if (cast.Kind == EffectKind.RecallBlocked || (chef.IsHoldingItem && !taken))
        {
            NativeHud.Say(Words.Events["recall.cancel"]);
            return;
        }
        var body = chef.CharacterController.transform;
        var from = body.position;
        var target = new Vector3(cast.X, cast.Y, cast.Z);
        chef.TeleportTo(target, body.rotation);
        WarpFx.Arrived(chef, from, target);
    }
}
