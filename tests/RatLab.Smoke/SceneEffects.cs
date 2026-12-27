using UnityEngine;

namespace RatLab.Advanced;

// Only the boundaries are simulated. Cooldowns and actor checks run in the real Jobs code.
internal static class ScoutVision
{
    public static void Show() => UiProbe.ScoutVision = true;
    public static void Hide() => UiProbe.ScoutVision = false;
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
