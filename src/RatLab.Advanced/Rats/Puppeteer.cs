using RatLab.API;
using Unity.Netcode;

namespace RatLab.Advanced;

/// <summary>傀儡师：披上物品或队友的外形。物品不能互动，替身被抓时触发脱身加速。</summary>
internal sealed class Puppeteer : RoleLogic
{
    internal static readonly TextTable Text = new(typeof(Puppeteer), "puppeteer");
    internal static readonly RoleNumber Cost = new("cost", initial: 5, min: 1, max: 30);
    internal static readonly RoleNumber Drain = new("drain", initial: 10, min: 1, max: 50, scale: 10);
    private RatController _occupied;

    [BuiltInRole]
    internal static RoleInfo Info => new("puppeteer", Text)
    {
        Duty = RoleDuty.Vanguard,
        MinRats = 2,
        Cooldown = new RoleNumber("cooldown", initial: 20, min: 5, max: 120),
        Numbers = new[] { Cost, Drain },
        BlockWhile = Situation.Tunnel | Situation.Covered | Situation.Carrying,
        Logic = () => new Puppeteer(),
        View = () => new PuppeteerView()
    };

    protected override bool OnUse(in RoleUse use)
    {
        if (!use.Target || !Puppet.TryStart(Rat, use.Target, use.Eye, use.Aim))
            return false;
        if (Puppet.Shell is { } shell)
        {
            Occupy(shell);
            _occupied = shell;
        }
        Left = float.PositiveInfinity;
        return true;
    }

    // 起手带目标，揭开不带目标。迟到或重复的起手请求不能解除已有伪装。
    protected override void OnAgain(in RoleUse use)
    {
        if (!use.Target)
            Stop();
    }

    protected override void OnTick()
    {
        if (!Puppet.IsActor(Rat) && !Puppet.IsPropActor(Rat))
            Stop();
    }

    // 被抓走替身时原版已经给了脱身加速，这里只收回外形，不能清掉它。
    protected override void OnStop()
    {
        if (_occupied)
        {
            Release(_occupied);
            _occupied = null;
        }
        Puppet.Uncover();
    }

    protected override void OnEnd() => Puppet.Release();
}

internal sealed class PuppeteerView : RoleView
{
    private bool _worn;

    private bool Prop => Rat && Puppet.IsPropActor(Rat);
    private bool Worn => Prop || (Rat && Puppet.IsActor(Rat));

    protected override NetworkObject Target() => Rat ? Puppet.PreviewObject(Rat) : null;

    protected override bool OnPress(ref NetworkObject target)
    {
        if (Worn)
        {
            target = null;
            return true;
        }
        if (!Rat || !target || !Puppet.CanPay(Rat.HungerAmountVar.Value))
            return false;
        // 客机发包后还未拿到原物，同帧先拦住原版拾取和表情。房主同步进 WearProp 后由 ShowProp 清理。
        if (!Rat.IsServer && (target.GetComponent<PickUpInteractable>() ?? target.GetComponentInChildren<PickUpInteractable>()))
            PropInteraction.Changed(Rat);
        return true;
    }

    protected override void OnTick()
    {
        bool worn = Worn;
        if (worn && !_worn && Prop && GameCanvas.instance && GameCanvas.instance.GetScreen<GameScreen>() is { } screen)
            PropHint.ClearPrevious(screen);
        if (_worn && !worn && Rat && Rat.HungerAmountVar.Value <= 0f)
            NativeHud.Announce(Puppeteer.Text["puppeteer.exhausted"], urgent: true);
        _worn = worn;
    }

    protected override string Blocked() => !Rat || Worn ? null :
        !Puppet.CanPay(Rat.HungerAmountVar.Value) ? "puppeteer.hungry" :
        !Puppet.PreviewTarget(Rat, out _) ? "puppeteer.aim" : null;

    protected override string Hint()
    {
        if (!Rat)
            return null;
        if (Worn)
            return Rat.EnteredObject is RatEnterable bowl && bowl && bowl.EnteredBy == Rat ? "puppeteer.bowl" :
                Prop ? "puppeteer.item-active" : Puppet.Shell.RatStateVar.Value switch
                {
                    RatController.RatState.Dead => "puppeteer.corpse-active",
                    RatController.RatState.Stunned => "puppeteer.stunned-active",
                    _ => "puppeteer.ally-active"
                };
        if (Wait > 0f)
            return null;
        return !Puppet.PreviewTarget(Rat, out bool prop) ? "puppeteer.aim" : prop ? "puppeteer.item-ready" : "puppeteer.ready";
    }

    protected override string Status()
    {
        if (Worn)
            return Puppeteer.Text[Prop ? "puppeteer.drop-item" : "puppeteer.drop"];
        if (Wait > 0f || !Rat || !Puppet.CanPay(Rat.HungerAmountVar.Value))
            return null;
        return Puppeteer.Text[!Puppet.PreviewTarget(Rat, out bool prop) ? "puppeteer.no-target" : prop ? "puppeteer.wear-item" : "puppeteer.action"];
    }

    // 平时和披着时都画饱食度，发动和维持都靠它。冷却时照常倒数。
    protected override float? Fill() => Rat && (Worn || Wait <= 0f) ? Rat.HungerAmountVar.Value : null;

    // 披着伪装，或脱身加速还在（来自状态帧 BoostUntil，主客机一致）时都亮成金色。
    protected override bool Glow() => Worn || Active;
}
