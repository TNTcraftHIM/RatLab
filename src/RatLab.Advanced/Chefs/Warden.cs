using RatLab.API;

namespace RatLab.Advanced;

/// <summary>守望者：派出机器厨师巡逻，第二次按键折返接手。</summary>
internal sealed class Warden : RoleLogic
{
    internal static readonly TextTable Text = new(typeof(Warden), "scarecrow");

    [BuiltInRole]
    internal static RoleInfo Info => new("scarecrow", Text)
    {
        Side = RoleSide.Chef,
        Duration = new RoleNumber("duration", initial: 15, min: 1, max: 20),
        Logic = () => new Warden(),
        View = () => new WardenView()
    };

    protected override bool OnUse(in RoleUse use)
    {
        if (Chef is not { } chef)
            return false;
        if (FieldEffects.DecoyFor(chef.NetworkObjectId))
            return Recall.Begin(chef);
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
