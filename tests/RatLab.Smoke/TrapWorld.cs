using System.Runtime.CompilerServices;
using UnityEngine;

public class RatReviveInteractable : Interactable
{
    public RatController Target;
    public int Revives;
    public override InteractionType InteractionType => InteractionType.Status_RequireInteraction;
    public override float InteractionTime => 1;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public override bool CanBeInteractedBy(PlayerController po) =>
        po is RatController && po != Target && Target.RatStateVar.Value == RatController.RatState.Stunned;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public override string GetText(PlayerController po) => "Revive";
    [MethodImpl(MethodImplOptions.NoInlining)]
    public override string GetStatusBarText() => "Reviving";
    [MethodImpl(MethodImplOptions.NoInlining)]
    public override void CompleteStatusInteraction(PlayerController po)
    {
        Revives++;
        Target.RatStateVar.Value = RatController.RatState.Normal;
        base.CompleteStatusInteraction(po);
    }
}

public class Placeable : Interactable
{
    public Mousetrap Trap;
    public int Placements;
    public bool TryGetComponent<T>(out T value) where T : class => (value = Trap as T) != null;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public override bool CanBeInteractedBy(PlayerController po) => po is ChefController && Trap.Pickup.HeldBy == po;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public override string GetText(PlayerController po) => "Place";
    [MethodImpl(MethodImplOptions.NoInlining)]
    public override void CompleteInstantInteraction(PlayerController po)
    {
        Trap.Pickup.Drop(po);
        Placements++;
    }
}

public class Mousetrap : Behaviour
{
    public readonly V<bool> HasTriggeredVar = new();
    public readonly PickUpInteractable Pickup = new();
    public readonly Placeable Placeable;
    public BoxCollider CheckCollider = new();
    public Transform VisiblityCheckPoint;
    public int CheckLayerMask = 1, Resets;
    public PlayerController PlacedBy;
    private RatController _contact;
    public Mousetrap() => Placeable = new Placeable { Trap = this };

    // The original checks a free, armed trap before stunning the contacted rat. Null models a loose item.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private bool IsHittingAnything(out RatController rc)
    {
        rc = _contact;
        return true;
    }
    public void Hit(RatController rat)
    {
        _contact = rat;
        if (!IsOwner || HasTriggeredVar.Value || Pickup.HeldBy || !IsHittingAnything(out var rc))
            return;
        HasTriggeredVar.Value = true;
        GameManager.instance.ShowAlertClientRpc(transform.position);
        if (rc && !rc.EnteredObject)
            rc.RatStateVar.Value = RatController.RatState.Stunned;
    }
    public void ResetTrapClientRpc() => Resets++;
}
