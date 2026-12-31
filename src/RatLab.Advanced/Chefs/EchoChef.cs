using RatLab.API;

namespace RatLab.Advanced;

/// <summary>循声者的 Role API 适配。判定仍复用原来的监听时序和原版声音反馈。</summary>
internal sealed class EchoChef : RoleLogic
{
    internal static readonly TextTable Text = new(typeof(EchoChef), "listen");
    internal static readonly RoleNumber Warning = new("warning", 5, 3, 30, scale: 10);
    internal static readonly RoleNumber Scan = new("scan", 25, 5, 40, scale: 10);
    internal static readonly RoleNumber Follow = new("follow-window", 6, 1, 15);
    internal static readonly RoleNumber Cast = new("cast", 4, 2, 20, scale: 10);
    internal static readonly RoleNumber Root = new("root", 12, 1, 30, scale: 10);
    internal static readonly RoleNumber Marker = new("marker", 15, 5, 100, scale: 10);
    internal static readonly RoleNumber ExtraCooldown = new("extra-cd", 5, 0, 30);

    [BuiltInRole]
    internal static RoleInfo Info => new("listen", Text)
    {
        Side = RoleSide.Chef,
        Duty = RoleDuty.Support,
        AllowWhile = Situation.Busy,
        Numbers = new[] { Warning, Scan, Follow, Cast, Root, Marker, ExtraCooldown },
        Logic = () => new EchoChef(),
        View = () => new EchoChefView()
    };

    protected override void OnStart() => Listening.Configure(
        Number(Warning), Number(Scan), Number(Follow), Number(Cast), Number(Root), Number(Marker), Number(ExtraCooldown));

    protected override bool OnUse(in RoleUse use)
    {
        if (Chef is not { } chef)
            return false;
        double now = chef.NetworkManager.ServerTime.Time;
        if (Listening.Follow(chef, now))
        {
            Left = Listen.FollowWindup + Listen.RootSeconds + Listen.MarkerSeconds;
            Wait = Cooldown + Listen.ExtraCooldown;
            return true;
        }
        if (!Listening.Begin(chef))
            return false;
        Left = Listen.Windup + Listen.ScanSeconds + Listen.FollowWindow + Listen.MarkerSeconds;
        return true;
    }

    protected override void OnAgain(in RoleUse use)
    {
        if (Chef is not { } chef)
            return;
        double now = chef.NetworkManager.ServerTime.Time;
        if (!Listening.Follow(chef, now))
            return;
        Left = Listen.FollowWindup + Listen.RootSeconds + Listen.MarkerSeconds;
        Wait = Cooldown + Listen.ExtraCooldown;
    }

    protected override void OnTick() => Listening.Resolve();

    protected override void OnEnd() => Listening.Reset();
}

internal sealed class EchoChefView : RoleView
{
    protected override string Hint() => Active ? "listen.follow" : Wait > 0 ? null : "listen.ready";
    protected override string Status() => Active ? "listen.active" : null;
}
