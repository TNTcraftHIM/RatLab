using RatLab.API;
using UnityEngine;

namespace RatLab.Advanced;

/// <summary>复用假人作为唯一落点，房主决定能否返回，厨师本人执行原版传送。</summary>
internal static class Recall
{
    private static ulong _actor;
    private static double _until;

    public static float Windup => Tuning.Current.RecallWindupTenths / 10f;
    public static float Recovery => Tuning.Current.RecallRecoveryTenths / 10f;
    public static bool Pending(ulong actor) => _until > 0 && _actor == actor;
    public static float Left(ulong actor, double now) => Pending(actor) ? Mathf.Max(0, (float)(_until - now)) : 0;

    public static void Reset() => _until = 0;

    public static bool Begin(ChefController chef)
    {
        double now = chef.NetworkManager.ServerTime.Time;
        if (_until > 0 || chef.IsHoldingItem || !chef.IsServer ||
            FieldEffects.ScarecrowLeft(chef.NetworkObjectId, now) <= 0)
            return false;

        Capture.BlockGrabs(chef, Windup);
        Session.Emit(new Cast { Kind = EffectKind.RecallStart, Actor = chef.NetworkObjectId, Start = now + Windup });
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
        if (safe)
            Capture.BlockGrabs(chef, Recovery);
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
            _actor = cast.Actor;
            _until = cast.Start;
            return;
        }
        if (!Pending(cast.Actor) || cast.Start != _until)
            return;

        Reset();
        FieldEffects.RemoveDecoy(cast.Actor);
        if (GameManager.instance.GetControlledPlayerController() is not ChefController chef ||
            !chef.IsOwner || !chef.IsSpawned || chef.NetworkObjectId != cast.Actor)
            return;
        if (cast.Kind == EffectKind.RecallBlocked || chef.IsHoldingItem)
        {
            NativeHud.Say(Words.Events["recall.cancel"]);
            return;
        }
        chef.TeleportTo(new Vector3(cast.X, cast.Y, cast.Z), chef.CharacterController.transform.rotation);
    }
}
