using RatLab.API;
using UnityEngine;

namespace RatLab.Advanced;

/// <summary>格斗家：空手爆发，挣脱继续沿用原版拉扯入口。</summary>
internal sealed class Fighter : RoleLogic
{
    internal static readonly TextTable Text = new(typeof(Fighter), "fighter");
    internal static readonly RoleNumber CooldownNumber = new("cooldown", initial: 45, min: 5, max: 120);
    internal static readonly RoleNumber StaminaNumber = new("stamina", initial: 4, min: 1, max: 15);
    internal static readonly RoleNumber EscapeCooldownNumber = new("escape-cooldown", initial: 45, min: 5, max: 120);
    internal static readonly RoleNumber EscapeNumber = new("escape", initial: 8, min: 2, max: 30, step: 2);
    internal static readonly RoleNumber StunNumber = new("stun", initial: 10, min: 5, max: 20, step: 5, scale: 10);

    [BuiltInRole]
    internal static RoleInfo Info => new("fighter", Text)
    {
        Duty = RoleDuty.Vanguard,
        Cooldown = CooldownNumber,
        Duration = StaminaNumber,
        OwnCooldown = true,
        AllowWhile = Situation.Held,
        Numbers = new[]
        {
            EscapeCooldownNumber, EscapeNumber, StunNumber
        },
        Logic = () => new Fighter(),
        View = () => new FighterView()
    };

    protected override bool OnUse(in RoleUse use)
    {
        if (Rat is not { } rat)
            return false;
        if (rat.IsHeldByChef)
        {
            TryHeld(use.Presses);
            return false;
        }
        if (Wait > 0f)
            return false;
        Wait = Cooldown;
        return RatStatus.Free(rat);
    }

    protected override void OnAgain(in RoleUse use)
    {
        if (Rat is { IsHeldByChef: true })
            TryHeld(use.Presses);
    }

    private void TryHeld(int presses)
    {
        if (Rat is not { } rat || !Tug.TryHolder(rat, out var chef) || presses <= 0)
            return;
        if ((presses & 1) != 0)
            Tug.Try(rat);
        if (presses < Number(EscapeNumber) || Time.time < _escapeReadyAt)
            return;
        if (!Capture.TryEscape(rat, Balance.GrabLockSeconds, Balance.ProtectionSeconds))
            return;
        _escapeReadyAt = Time.time + Number(EscapeCooldownNumber);
        ChefStun.Apply(chef, Time.time);
        Session.Emit(new Cast { Kind = EffectKind.FighterStun, Actor = chef.NetworkObjectId,
            Start = chef.NetworkManager.ServerTime.Time }, chef.OwnerClientId);
        Stop();
    }

    private float _escapeReadyAt;
}

internal sealed class FighterView : RoleView
{
    protected override string Status() => Wait > 0f ? null : Fighter.Text["fighter.action"];
    protected override string Hint() => Wait > 0f ? null : "fighter.ready";
    protected override bool Glow() => Active;
}
