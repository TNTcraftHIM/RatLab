using HarmonyLib;

namespace RatLab.Advanced;

[HarmonyPatch(typeof(ChefController), "FixedUpdate")]
internal static class ChefMovement
{
    [HarmonyPrefix]
    private static void Before(ChefController __instance, out (float Walk, float Crouch)? __state)
    {
        __state = null;
        var chef = __instance;
        if (!chef.IsOwner || !chef.IsSpawned)
            return;
        int boost;
        if (LocalView.TryGetState(chef, out var state) && state.Cloak != CloakPhase.None &&
            state.CloakActor == chef.NetworkObjectId)
        {
            var phase = CloakRules.AtTime(state.Cloak, chef.NetworkManager.ServerTime.Time - state.CloakAt);
            boost = CloakRules.SpeedPercent(phase);
        }
        else
            boost = chef.IsHoldingItem ? LocalView.CarryBoost(chef) : Hunt.Boost(chef);
        if (boost == 0)
            return;
        __state = (chef.Acceleration, chef.CrouchAcceleration);
        chef.Acceleration *= 1f + boost * .01f;
        chef.CrouchAcceleration *= 1f + boost * .01f;
    }

    [HarmonyPostfix]
    private static void After(ChefController __instance, (float Walk, float Crouch)? __state)
    {
        if (__state.HasValue)
            (__instance.Acceleration, __instance.CrouchAcceleration) = __state.Value;
        StrongRush.Move(__instance);
    }
}
