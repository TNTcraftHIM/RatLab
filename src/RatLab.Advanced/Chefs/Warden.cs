using System.Collections.Generic;
using RatLab.API;

namespace RatLab.Advanced;

/// <summary>守望者：派出机器厨师巡逻，第二次按键折返接手。</summary>
internal sealed class Warden : RoleLogic
{
    private const byte DurationSignal = 1;
    private static readonly Dictionary<ulong, float> Durations = new();
    private static readonly RoleNumber DurationSetting = new("duration", initial: 15, min: 1, max: 20);
    internal static readonly TextTable Text = new(typeof(Warden), "scarecrow");

    internal static float DurationFor(ulong owner) =>
        Durations.TryGetValue(owner, out var duration) ? duration : Balance.ScarecrowSeconds;

    internal static void Receive(RoleSignal signal)
    {
        if (signal.Code == DurationSignal)
            Durations[signal.OwnerId] = signal.Read<float>();
    }

    [BuiltInRole]
    internal static RoleInfo Info => new("scarecrow", Text)
    {
        Side = RoleSide.Chef,
        Duration = DurationSetting,
        Logic = () => new Warden(),
        View = () => new WardenView(),
        Received = Receive
    };

    protected override bool OnUse(in RoleUse use)
    {
        if (Chef is not { } chef)
            return false;
        if (FieldEffects.DecoyFor(chef.NetworkObjectId))
            return Recall.Begin(chef);
        SignalAll(DurationSignal, Number(DurationSetting));
        FieldEffects.Scarecrow(chef);
        return true;
    }

    protected override void OnAgain(in RoleUse use)
    {
        if (Chef is { } chef)
            Recall.Begin(chef);
    }
}

internal sealed class WardenView : RoleView
{
    protected override string Hint() => Wait > 0f ? null : "scarecrow.ready";

    protected override string Status() => Active
        ? Warden.Text.Format("scarecrow.active", Left)
        : Wait > 0f ? Warden.Text.Format("scarecrow.cooldown", Wait) : null;
}
