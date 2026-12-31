using UnityEngine;

namespace RatLab.Advanced;

// Pure selection rules shared by the runtime and the CLR smoke fixture.
internal static class CageMoveRules
{
    private const float ExileReturnClearance = 1.8f;

    internal static bool ExileReturnBlocks(Vector3 site, in ExileState state, double now)
    {
        if (state.Kind == ExileKind.None || !state.Valid || !(now < state.Until))
            return false;
        var returnPoint = new Vector3(state.RatX, state.RatY, state.RatZ);
        return (site - returnPoint).sqrMagnitude < ExileReturnClearance * ExileReturnClearance;
    }
}
