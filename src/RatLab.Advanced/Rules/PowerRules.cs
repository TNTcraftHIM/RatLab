namespace RatLab.Advanced;

internal static class PowerRules
{
    public const double StormSeconds = 4d;

    public static bool InStorm(double now, double until) =>
        until > 0 && now < until && now + StormSeconds >= until;

    public static bool TaskAlarm(string id) =>
        id is "beer_tap" or "bell" or "gasleak" or "ring" or "reservedsign";
}
