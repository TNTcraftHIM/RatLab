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
    public Mousetrap() => Placeable = new Placeable { Trap = this };

    // In stock play the first rigidbody ends the search, even when it is food or a held item.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private bool IsHittingAnything(out RatController rc)
    {
        rc = null;
        foreach (var hit in Physics.Pressure)
        {
            if (hit.isTrigger || hit.CompareTag("NotReallyRat"))
                continue;
            rc = hit.GetComponentInParent<RatController>();
            if (rc)
                return true;
            if (hit.attachedRigidbody)
                return hit.GetComponentInParent<PickUpInteractable>() is { } item && !item.HeldBy;
        }
        return false;
    }
    public void Hit(RatController rat) => Press(new Collider { Parent = rat });
    public void Press(params Collider[] contacts)
    {
        var previous = Physics.Pressure;
        Physics.Pressure = contacts;
        try
        {
            if (!IsOwner || HasTriggeredVar.Value || Pickup.HeldBy || !IsHittingAnything(out var rc))
                return;
            HasTriggeredVar.Value = true;
            GameManager.instance.ShowAlertClientRpc(transform.position);
            if (rc && !rc.EnteredObject)
                rc.RatStateVar.Value = RatController.RatState.Stunned;
        }
        finally
        {
            Physics.Pressure = previous;
        }
    }
    public void ResetTrapClientRpc() => Resets++;
}
