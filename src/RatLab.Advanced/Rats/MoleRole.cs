using RatLab.API;
using Unity.Netcode;

namespace RatLab.Advanced;

/// <summary>内鬼：只由牧羊人中途策反指派，按镜头报点，共享内鬼席位的报点冷却。</summary>
internal sealed class MoleRole : RoleLogic
{
    internal static readonly TextTable Text = new(typeof(MoleRole), "mole");

    [BuiltInRole]
    internal static RoleInfo Info => new("mole", Text)
    {
        Side = RoleSide.Rats,
        Recruited = true,
        OwnCooldown = true,
        AllowWhile = Situation.Busy,
        BlockWhile = Situation.Tunnel | Situation.Covered,
        Logic = () => new MoleRole(),
        View = () => new MoleRoleView(),
        Received = MoleEyes.Receive
    };

    protected override void OnStart()
    {
        Shepherd.Attach(this);
        if (Player is { } player)
            SyncWait(player.NetworkManager.ServerTime.Time);
    }

    // 报点需要本机相机的第三人称绕身与视野参数，由画面读取镜头后交给房主核对。
    protected override bool OnUse(in RoleUse use) => false;

    protected override void OnEnd() => Shepherd.Detach(this);

    internal void SyncWait(double now) => Wait = Shepherd.ReportWait(now);
    internal void ReportHungry() => Refuse("mole.hungry");
    internal void ReportEyes(double until) => SignalAll(MoleEyes.Report, until);
}

internal sealed class MoleRoleView : RoleView
{
    protected override bool OnPress(ref NetworkObject target)
    {
        if (Wait > 0f)
            NativeHud.Denied();
        else if (Rat is { } rat && MoleVision.TryRead(rat, out var view))
            Session.RequestReport(view);
        return false;
    }

    private bool Hungry => Rat is { } rat && !Shepherd.CanFundReport(rat);
    private bool Ready => Wait <= 0f && !Hungry;

    protected override string Blocked() => Wait <= 0f && Hungry ? "mole.hungry" : null;

    protected override string Hint() => Ready ? "mole.cost" : null;

    protected override string Status() => Ready ? MoleRole.Text["mole.action"] : null;
}
