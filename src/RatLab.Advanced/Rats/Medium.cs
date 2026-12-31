using RatLab.API;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.Advanced;

/// <summary>通灵师：离开本体游荡，回到本体或附近鼠尸才算归位。时间用完后，等本体真正死亡才保留一次还魂。</summary>
internal sealed class Medium : RoleLogic
{
    internal static readonly TextTable Text = new(typeof(Medium), "medium");
    internal static readonly RoleReserve Reserve = new(
        seconds: new RoleNumber("reserve", initial: 16, min: 4, max: 30),
        minStart: 4, minSpend: 3,
        rest: new RoleNumber("rest", initial: 0, min: 0, max: 60),
        refill: new RoleNumber("refill", initial: 3, min: 1, max: 20));
    private float _switchUntil;

    [BuiltInRole]
    internal static RoleInfo Info => new("medium", Text)
    {
        Duty = RoleDuty.Support,
        Reserve = Reserve,
        AllowWhile = Situation.Caged | Situation.Ghost,
        BlockWhile = Situation.Tunnel | Situation.Covered | Situation.Carrying,
        Logic = () => new Medium(),
        View = () => new MediumView()
    };

    protected override bool OnUse(in RoleUse use)
    {
        if (Time.time < _switchUntil)
            return false;
        if (Player is GhostController ghost)
        {
            bool revived = Projection.TryRevive(ghost.OwnerClientId);
            if (revived)
                _switchUntil = Time.time + .3f;
            return revived;
        }

        var rat = Rat;
        if (!rat || !Projection.TryLeave(rat))
            return false;
        Occupy(rat);
        _switchUntil = Time.time + .3f;
        return true;
    }

    protected override void OnAgain(in RoleUse use)
    {
        if (Time.time < _switchUntil || Player is not GhostController ghost)
            return;
        var body = Projection.Body;
        if (body && Projection.TryReturn(ghost.OwnerClientId))
        {
            Release(body);
            _switchUntil = Time.time + .3f;
            Stop();
        }
    }

    protected override void OnTick()
    {
        if (Player is not GhostController ghost)
            return;
        var body = Projection.BodyOf(ghost);
        if (!Projection.Spirit || (body && body.RatStateVar.Value == RatController.RatState.Dead))
        {
            Stop();
            return;
        }
    }

    protected override void OnStop() => End(Left <= 0f);
    protected override void OnEnd()
    {
        ScoutVision.Hide();
        End(Left <= 0f);
    }

    private void End(bool expired)
    {
        var body = Projection.Body;
        if (!body)
            return;
        Projection.End(expired);
        Release(body);
    }
}

internal sealed class MediumView : RoleView
{
    protected override NetworkObject Target()
    {
        if (Player is not GhostController ghost)
            return null;
        var body = Projection.BodyOf(ghost);
        return body ? body.NetworkObject : Projection.VesselFor(ghost)?.NetworkObject;
    }

    protected override void OnTick()
    {
        if (Player is not GhostController ghost)
        {
            ScoutVision.Hide();
            return;
        }
        var body = Projection.BodyOf(ghost);
        ScoutVision.Show(body, ghost);
    }

    protected override string Hint()
    {
        if (Player is not GhostController ghost)
            return Wait > 0f ? null : Rat ? "medium.use" : null;

        var body = Projection.BodyOf(ghost);
        if (body)
        {
            float distance = Vector3.Distance(ghost.CharacterController.transform.position,
                body.CharacterController.transform.position);
            if (body.IsHeldByChef)
                return "medium.held";
            if (distance > RatStatus.Reach)
                return "medium.far";
            if (!RatStatus.ClearPath(ghost, body))
                return "medium.blocked";
            if (body.IsInCage())
                return "medium.caged";
            return "medium.return";
        }

        return Projection.VesselFor(ghost) ? "medium.corpse" : "medium.lost";
    }

    protected override string Status() => Wait > 0f ? null :
        Active ? null : Player is GhostController ? Medium.Text["medium.last-action"] : Medium.Text["medium.action"];
}
