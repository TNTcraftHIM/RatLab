using RatLab.API;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.Advanced;

/// <summary>通灵师：灵魂离体，归位或借尸都结束离体。第一次死后还能借尸还魂一次。离体和借尸在 Projection。</summary>
internal sealed class Medium : RoleLogic
{
    internal static readonly TextTable Text = new(typeof(Medium), "medium");
    internal static readonly RoleReserve Reserve = new(
        seconds: new RoleNumber("reserve", initial: 16, min: 4, max: 30),
        minStart: 4, minSpend: 3,
        rest: new RoleNumber("rest", initial: 0, min: 0, max: 60),
        refill: new RoleNumber("refill", initial: 3, min: 1, max: 20));
    // 离体后短暂防误触归位；归位或借尸换回鼠身后，同帧不再把同一次按键算成重新离体。
    private const float RecallDelay = .3f;
    private float _recallAfter;
    private int _returnedFrame = -1;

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
        if (Player is GhostController ghost)
        {
            if (!Projection.TryRevive(ghost.OwnerClientId))
                return false;
            _returnedFrame = Time.frameCount;
            return true;
        }
        if (_returnedFrame == Time.frameCount)
            return false;

        var rat = Rat;
        if (!rat || !Projection.TryLeave(rat))
            return false;
        Occupy(rat);
        _recallAfter = Time.time + RecallDelay;
        return true;
    }

    protected override void OnAgain(in RoleUse use)
    {
        if (Time.time < _recallAfter || Left <= 0f || Player is not GhostController ghost)
            return;
        var body = Projection.Body;
        if (body && Projection.TryReturn(ghost.OwnerClientId))
        {
            Release(body);
            _returnedFrame = Time.frameCount;
            Stop();
        }
    }

    protected override void OnTick()
    {
        // 灵魂没了，或者原身先死了。
        if (Active && (!Projection.Spirit || Projection.Body.RatStateVar.Value == RatController.RatState.Dead))
            Stop();
    }

    protected override void OnStop() => End(Left <= 0f);
    protected override void OnEnd() => End(false);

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

    // 死后借尸先在本机核对身边有可达的鼠尸，免得无目标时白发请求。离体期间仍交由房主裁决。
    protected override bool OnPress(ref NetworkObject target) =>
        Active || Player is not GhostController ghost || Projection.VesselFor(ghost);

    // 离体时原身是紫色，能借的鼠尸是青绿色。死后只看鼠尸。
    protected override void OnTick()
    {
        if (Player is GhostController ghost)
            ScoutVision.Show(Active ? Projection.BodyOf(ghost) : null, ghost);
        else
            ScoutVision.Hide();
    }

    protected override void OnEnd() => ScoutVision.Hide();

    // 死后身边没有能借的鼠尸，按下去放不成。
    protected override string Blocked() =>
        Player is GhostController ghost && !Active && !Projection.VesselFor(ghost) ? "medium.seek" : null;

    protected override string Hint()
    {
        if (Player is not GhostController ghost)
            return Wait > 0f ? null : "medium.ready";
        // 身边有能借的鼠尸时，按下去先借尸。
        if (Projection.VesselFor(ghost))
            return Active ? "medium.possess" : "medium.rise";
        if (!Active)
            return "medium.seek";
        var body = Projection.BodyOf(ghost);
        if (!body)
            return "medium.lost";
        if (body.IsHeldByChef)
            return "medium.held";
        if (Vector3.Distance(ghost.CharacterController.transform.position, body.CharacterController.transform.position) > RatStatus.Reach)
            return "medium.far";
        if (!RatStatus.ClearPath(ghost, body))
            return "medium.blocked";
        return body.IsInCage() ? "medium.caged" : ghost.HeldObject ? "medium.drop" : "medium.return";
    }

    protected override string Status() => Wait > 0f || Active ? null : Player is GhostController ? Medium.Text["medium.last-action"] : Medium.Text["medium.action"];
}
