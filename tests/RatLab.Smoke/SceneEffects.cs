using System.Collections.Generic;
using UnityEngine;

namespace RatLab.Advanced;

// Only the boundaries are simulated. Cooldowns and actor checks run in the real Jobs code.
internal static class ScoutVision
{
    public static void Show() => UiProbe.ScoutVision = true;
    public static void Hide() => UiProbe.ScoutVision = false;
}

internal static class Restaurant
{
    public static int Layout { get; private set; }
    public static int Draw(bool goals, bool ritual) => Seating.Draw(goals, ritual, Layout, _ => 0);
    public static void Apply(int layout) => Layout = layout;
    public static void PlaceRing() { }
}

// Drive the real host broadcast. The test replaces only the scene lookup and drawing.
internal static class FieldEffects
{
    static FieldEffects()
    {
        UiProbe.NotifySwap = (actor, recipient) =>
            Session.Emit(new Cast { Kind = EffectKind.Swapped, Actor = actor }, recipient);
        // Only skill drills pin a lineup. Round and network checks use the actual draw.
        UiProbe.AssignDrill = (jobs, styles) =>
        {
            var game = GameManager.instance;
            var rats = new Dictionary<ulong, Job>();
            var chefs = new Dictionary<ulong, ChefStyle>();
            for (int i = 0; i < game.RatControllers.Count; i++)
                rats.Add(game.RatControllers[i].OwnerClientId, (Job)jobs[i]);
            for (int i = 0; i < game.ChefControllers.Count; i++)
                chefs.Add(game.ChefControllers[i].OwnerClientId, (ChefStyle)styles[i]);
            Jobs.Start(rats, chefs, Restaurant.Layout);
        };
    }
    public static void Clear() { }
    public static Transform DecoyFor(ulong actor) => null;
    public static void Scarecrow(ChefController chef) => Emit(chef, EffectKind.Scarecrow);
    public static bool TryDecoy(RatController rat)
    {
        if (!UiProbe.AllowSceneEffect)
            return false;
        Emit(rat, EffectKind.Rat);
        return true;
    }

    private static void Emit(PlayerController owner, EffectKind kind) => Session.Emit(new Cast
    {
        Actor = owner.NetworkObjectId,
        Kind = kind,
        Start = Time.time,
        X = owner.CharacterController.transform.position.x
    });

    public static void Play(Cast cast)
    {
        UiProbe.LastActor = cast.Actor;
        if (cast.Kind == EffectKind.Rat)
            UiProbe.Decoys++;
        if (cast.Kind == EffectKind.Scarecrow)
            UiProbe.Doubles++;
        if (cast.Kind == EffectKind.Swapped)
            UiProbe.SwapNotices++;
    }
}

internal static class Intercept
{
    public static bool Try(RatController rat)
    {
        UiProbe.Intercepts++;
        return UiProbe.AllowSceneEffect;
    }
}

internal static class CageMove
{
    public static float Remaining => Plugin.MovingCage ? 0 : -1;
    public static int LastSite => 0;
    public static void Reset() { }
    public static string Name(int site) => site.ToString();
    public static bool TryMove(ChefController chef)
    {
        UiProbe.Moves++;
        return UiProbe.AllowSceneEffect;
    }
}

internal static class Hunt
{
    public static void Reset() { }
    public static bool Begin(ChefController chef)
    {
        UiProbe.Hunts++;
        return UiProbe.AllowSceneEffect;
    }
    public static bool Tick() => false;
    public static void Write(PlayerController actor, ref Frame frame) { }
}

internal static class Swap
{
    public static bool Try(RatController rat)
    {
        UiProbe.Swaps++;
        return UiProbe.AllowSceneEffect;
    }
}

internal static class Bait
{
    public static void Reset() { }
    public static bool HoldingCheese(ChefController chef) => chef.Cheese;
    public static bool TryPlace(ChefController chef)
    {
        UiProbe.Baits++;
        return chef.Cheese;
    }
    public static bool Tick() => false;
    public static void Write(ref Frame frame) { }
}

internal static class Powers
{
    public static double StormUntil { get; private set; }

    public static void Reset() => StormUntil = 0;

    public static bool TryThunder(RatController rat)
    {
        UiProbe.Thunder++;
        if (!UiProbe.AllowSceneEffect)
            return false;
        StormUntil = rat.NetworkManager.ServerTime.Time + PowerRules.StormSeconds;
        return true;
    }
}

// Replace prefab and scene operations only. Actual timing and cooldowns stay in Jobs.
internal static class Projection
{
    public static RatController Body { get; private set; }
    public static GhostController Spirit { get; private set; }
    public static bool Active => Body;
    public static ulong Owner => Body ? Body.OwnerClientId : 0;
    public static float Distance => Active ? Vector3.Distance(Body.CharacterController.transform.position,
        Spirit.CharacterController.transform.position) : float.PositiveInfinity;
    public static bool CanReturn => Active && !Body.IsHeldByChef && Distance <= .75f;
    internal static bool IsBody(RatController rat) => Body == rat;
    public static bool Borrowed(GhostController ghost) => Active && Spirit == ghost;

    public static bool TryLeave(RatController rat)
    {
        UiProbe.Projections++;
        if (Active || !UiProbe.AllowSceneEffect)
            return false;
        Body = rat;
        Body.ControllingClientIdVar.Value = 999;
        Spirit = new GhostController
        {
            OwnerClientId = Owner,
            NetworkObjectId = Body.NetworkObjectId + 5000,
            ControllingClientIdVar = new(Owner),
            IsOwner = Body.IsOwner
        };
        Spirit.CharacterController.transform.position = Body.CharacterController.transform.position;
        GameManager.instance.Ghosts.Add(Spirit);
        return true;
    }

    public static bool TryReturn(ulong id)
    {
        if (!CanReturn || Owner != id)
            return false;
        End(false);
        return true;
    }

    public static void End(bool lethal)
    {
        if (!Active)
            return;
        if (lethal)
            Body.RatStateVar.Value = RatController.RatState.Dead;
        else
        {
            GameManager.instance.Ghosts.Remove(Spirit);
            Body.ControllingClientIdVar.Value = Owner;
        }
        Body = null;
        Spirit = null;
    }
}
