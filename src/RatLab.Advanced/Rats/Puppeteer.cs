using RatLab.API;
using Unity.Netcode;

namespace RatLab.Advanced;

/// <summary>傀儡师：披上物品或队友的外形。物品不能互动，替身被抓时触发脱身加速。</summary>
internal sealed class Puppeteer : RoleLogic
{
    internal static readonly TextTable Text = new(typeof(Puppeteer), "puppeteer");
    internal static readonly RoleNumber Cost = new("cost", initial: 5, min: 1, max: 30);
    internal static readonly RoleNumber Drain = new("drain", initial: 10, min: 1, max: 50, scale: 10);
    internal static readonly RoleNumber BoostSeconds = new("boost", initial: 2, min: 1, max: 8);
    internal static readonly RoleNumber BoostPercent = new("boost-speed", initial: 35, min: 0, max: 100);
    private RatController _occupied;

    [BuiltInRole]
    internal static RoleInfo Info => new("puppeteer", Text)
    {
        Duty = RoleDuty.Vanguard,
        MinRats = 2,
        Cooldown = new RoleNumber("cooldown", initial: 20, min: 5, max: 120),
        Numbers = new[] { Cost, Drain, BoostSeconds, BoostPercent },
        AllowWhile = Situation.None,
        BlockWhile = Situation.Tunnel | Situation.Covered | Situation.Carrying,
        Logic = () => new Puppeteer(),
        View = () => new PuppeteerView()
    };

    protected override bool OnUse(in RoleUse use)
    {
        if (!use.Target || !Puppet.TryStart(Rat, use.Target, use.Eye, use.Aim))
            return false;
        var target = use.Target.GetComponent<RatController>() ?? use.Target.GetComponentInChildren<RatController>();
        if (target)
        {
            Occupy(target);
            _occupied = target;
        }
        Left = float.PositiveInfinity;
        return true;
    }

    protected override void OnAgain(in RoleUse use) => Stop();

    protected override void OnTick()
    {
        if (!Puppet.IsActor(Rat) && !Puppet.IsPropActor(Rat))
            Stop();
    }

    protected override void OnStop()
    {
        if (_occupied)
        {
            Release(_occupied);
            _occupied = null;
        }
        Puppet.Release();
    }
}

internal sealed class PuppeteerView : RoleView
{
    protected override NetworkObject Target() => Rat ? Puppet.PreviewObject(Rat) : null;

    protected override string Blocked() => !Rat ? null :
        Puppet.Active && Puppet.IsActor(Rat) || Puppet.IsPropActor(Rat) ? null :
        Puppet.CanPay(Rat.HungerAmountVar.Value) ? null : "puppeteer.hungry";

    protected override string Hint() => !Rat ? null :
        Puppet.Active && Puppet.IsActor(Rat) || Puppet.IsPropActor(Rat) ? "puppeteer.active" :
        Wait > 0f ? null : Target() ? "puppeteer.ready" : "puppeteer.aim";

    protected override string Status() => Puppet.Active && (Puppet.IsActor(Rat) || Puppet.IsPropActor(Rat))
        ? Puppeteer.Text["puppeteer.drop"] : Wait > 0f ? null : Puppeteer.Text["puppeteer.action"];
}
