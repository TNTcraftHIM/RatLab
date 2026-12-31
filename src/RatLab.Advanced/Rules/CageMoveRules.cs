namespace RatLab.Advanced;

// Pure selection rules shared by the runtime and the CLR smoke fixture.
internal static class CageMoveRules
{
    private const float ExileReturnClearance = 1.8f;

    internal static bool ExileReturnBlocks(float x, float y, float z, in ExileState state, double now)
    {
        if (state.Kind == ExileKind.None || !state.Valid || !(now < state.Until))
            return false;
        float dx = x - state.RatX, dy = y - state.RatY, dz = z - state.RatZ;
        return dx * dx + dy * dy + dz * dz < ExileReturnClearance * ExileReturnClearance;
    }
}
