namespace RatLab.Advanced;

internal static partial class TaskBook
{
    private static string TrialText(GameGoal goal, int status, bool completed, bool brief, bool addLocation)
    {
        switch (goal)
        {
            case ServiceTask.Pour:
                return Pour(completed ? MeteredPour.Complete : status, brief);
            case ServiceTask.Sinks:
                return Sinks(completed ? FaucetHold.Seconds << 2 : status, brief);
            case ServiceTask.Doors:
                return (completed ? 9 : status) switch
                {
                    8 => Copy["doors.close"],
                    >= 10 and <= TaskProgress.DoorMax => Copy.Format("doors.hold", (status - 10) / 10f),
                    2 or 3 or 9 => Copy["doors.ready"],
                    1 => Copy["doors.another"],
                    _ => Copy[brief ? "doors.short" : "doors.plan"]
                };
            case ServiceTask.Candles:
                string title = (completed ? 3 : status) switch
                {
                    1 => Copy["candles.long"],
                    2 => Copy["candles.small"],
                    3 => Copy["candles.ready"],
                    _ => Copy[brief ? "candles.short" : "candles.plan"]
                };
                return addLocation ? title + " <size=70%>(" + Location.MainRestaurant.TranslateEnum() + ")</size>" : title;
            default:
                return null;
        }
    }

    private static string Pour(int status, bool brief)
    {
        if (status == MeteredPour.Complete)
            return Copy["pour.ready"];
        if (status == MeteredPour.OverflowCode)
            return Copy["pour.spilled"];
        int taps = ServicePour.OpenCount;
        if (taps == 0 && status == 0)
            return Copy.Format(brief ? "pour.short" : "pour.plan", MeteredPour.MinMarks, MeteredPour.MaxMarks, MeteredPour.Rate);
        if (taps == 0)
            return status < MeteredPour.MinMarks
                ? Copy.Format(brief ? "pour.reopen" : "pour.leak", status, MeteredPour.HoldSeconds, MeteredPour.Rate)
                : Copy.Format("pour.closed", status);
        if (status > MeteredPour.MaxMarks)
            return Copy.Format(brief ? "pour.sip" : "pour.rescue", status, MeteredPour.SipMarks);
        if (brief && status < MeteredPour.MinMarks)
            return Copy.Format("pour.watch", status, taps, MeteredPour.MinMarks, MeteredPour.MaxMarks);
        string next = Copy.Format(status < MeteredPour.MinMarks ? "pour.filling" : "pour.close", status, taps);
        return brief ? next : next + "\n" + Copy.Format("pour.target", MeteredPour.MinMarks, MeteredPour.MaxMarks);
    }

    private static string Sinks(int status, bool brief)
    {
        int seconds = status >> 2;
        string key = seconds >= FaucetHold.Seconds ? "sinks.ready" : (status & 3) switch
        {
            1 => "sinks.restroom",
            2 => "sinks.kitchen",
            3 => "sinks.running",
            _ => brief ? "sinks.short" : "sinks.plan"
        };
        return Copy.Format(key, seconds, FaucetHold.Seconds);
    }
}
