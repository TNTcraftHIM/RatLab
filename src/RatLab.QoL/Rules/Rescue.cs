using System;

namespace RatLab.QoL;

internal static class Rescue
{
    public static float Duration(float original, int alive, int trapped)
    {
        if (original <= 1f || trapped < 2 || trapped * 2 < alive || trapped >= alive)
            return original;
        return Math.Max(1f, original * 0.75f);
    }
}
