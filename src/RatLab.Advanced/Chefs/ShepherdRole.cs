using RatLab.API;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.Advanced;

/// <summary>牧羊人：抱住清醒鼠策反或换内鬼，内鬼报点后限时传送到最近的可用报点附近。</summary>
internal sealed class ShepherdRole : RoleLogic
{
    internal static readonly TextTable Text = new(typeof(ShepherdRole), "shepherd");
    // 默认值和范围见 docs/design.md 的可调数值表。
    internal static readonly RoleNumber Swap = new("swap", initial: 30, min: 10, max: 100, scale: 10);
    internal static readonly RoleNumber Boost = new("boost", initial: 25, min: 0, max: 80);

    [BuiltInRole]
    internal static RoleInfo Info => new("shepherd", Text)
    {
        Side = RoleSide.Chef,
        MinRats = 3,
        OwnCooldown = true,
        Numbers = new[] { Swap, Boost },
        AllowWhile = Situation.Carrying,
        Logic = () => new ShepherdRole(),
        View = () => new ShepherdView(),
        Received = ShepherdJump.Play
    };

    // 开局数值发给全员。报点、传送和追击都读这一份。
    internal static float SwapSeconds => RoleRuntime.Number(ChefStyle.Shepherd, Swap);
    internal static int ReportBoost => (int)RoleRuntime.Number(ChefStyle.Shepherd, Boost);

    private double _jumpUntil;

    protected override void OnStart()
    {
        Shepherd.Attach(this);
        SyncJump();
    }

    protected override bool OnUse(in RoleUse use) => Begin();

    protected override void OnAgain(in RoleUse use) => Begin();

    private bool Begin()
    {
        if (Chef is not { } chef)
            return false;
        if (!Shepherd.Begin(chef))
        {
            if (Shepherd.Alone(chef))
                Refuse("shepherd.ally");
            else if (!chef.HeldRat && ShepherdJump.Until(chef) > 0 && !Shepherd.CanFundJump(Shepherd.Recruit))
                Refuse("shepherd.hungry");
            return false;
        }
        SyncJump();
        return true;
    }

    protected override void OnReceive(in RoleSignal signal)
    {
        if (ShepherdJump.Confirm(signal, out var route))
            SignalAll(ShepherdJump.Smoke, route);
    }

    protected override void OnTick()
    {
        bool changed = Shepherd.Tick();
        SyncJump();
        if (changed)
            Plugin.Refresh();
    }

    protected override void OnEnd()
    {
        _jumpUntil = 0;
        Shepherd.Detach(this);
    }

    internal void OpenJump(double until, float seconds)
    {
        _jumpUntil = until;
        Left = seconds;
    }

    internal void CloseJump()
    {
        _jumpUntil = 0;
        if (Active)
            Stop();
    }

    internal void SyncJump()
    {
        if (Chef is not { } chef)
            return;
        double until = ShepherdJump.Until(chef);
        if (until <= 0)
        {
            CloseJump();
            return;
        }
        if (until != _jumpUntil || !Active)
        {
            _jumpUntil = until;
            Left = (float)System.Math.Max(0, until - chef.NetworkManager.ServerTime.Time);
        }
    }
}

internal sealed class ShepherdView : RoleView
{
    private static bool Recruited => Shepherd.Recruited && !Shepherd.CanRecruit;
    private static bool HoldingMole(ChefController chef) => chef.HeldRat && Shepherd.IsMole(Plugin.Seat(chef.HeldRat));

    protected override bool OnPress(ref NetworkObject target)
    {
        if (Chef is { } chef && (Shepherd.CanRecruitHeld(chef) || Shepherd.CanJump(chef)))
            return true;
        NativeHud.Denied();
        return false;
    }

    protected override bool Glow() => false;

    protected override string Hint() =>
        Active && NativeHud.ShepherdCueKey == "shepherd.callout-ready" ? "shepherd.jump-cost" : null;

    protected override float? Fill()
    {
        if (Chef is not { } chef)
            return null;
        if (Shepherd.CanRecruitHeld(chef) || !Recruited)
            return 1f;
        return !HoldingMole(chef) && Active ? Mathf.Clamp(Left / Number(ShepherdRole.Swap), 0f, 1f) : 0f;
    }

    protected override string Blocked()
    {
        if (Chef is not { } chef || Shepherd.CanRecruitHeld(chef))
            return null;
        if (!Recruited)
            return Shepherd.Recruited && Shepherd.CanRecruit ? "shepherd.vacant" : "";
        if (HoldingMole(chef))
            return "shepherd.release";
        if (Active)
            return NativeHud.ShepherdCueKey switch
            {
                "shepherd.callout-ready" => null,
                "shepherd.callout-hungry" => "shepherd.hungry",
                "shepherd.callout-unbound" => "shepherd.ready",
                "shepherd.callout-blocked" => "shepherd.blocked",
                _ => ""
            };
        return "";
    }

    protected override string Status()
    {
        if (Chef is not { } chef)
            return null;
        if (Shepherd.CanRecruitHeld(chef))
            return ShepherdRole.Text[Recruited ? "shepherd.replace-mole" : "shepherd.recruit"];
        if (!Recruited)
            return ShepherdRole.Text["shepherd.empty"];
        if (Active && !HoldingMole(chef))
        {
            float left = Mathf.CeilToInt(Left * 10f) / 10f;
            string cue = NativeHud.ShepherdCueKey;
            if (cue is "shepherd.callout-ready" or "shepherd.callout-hungry" or "shepherd.callout-unbound" or "shepherd.callout-blocked")
                return NativeHud.Text.Format("meter.remaining", left);
            return ShepherdRole.Text.Format(chef.HeldRat ? "shepherd.jump-hands" : "shepherd.jump-busy", left);
        }
        return ShepherdRole.Text["shepherd.used"];
    }
}
