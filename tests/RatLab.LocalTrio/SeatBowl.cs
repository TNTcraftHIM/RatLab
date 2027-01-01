using System.Globalization;
using System.Linq;
using Unity.Netcode.Components;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    // The same kitchen floor used by the six-decoy practice drill. Only stage existing network objects.
    private static readonly Vector3 BowlFloor = new(-2.13f, 0, .19f);

    private static string PlacePropBowl()
    {
        var bowl = Object.FindObjectsByType<RatEnterable>(FindObjectsSortMode.None)
            .Where(b => b && b.IsSpawned && b.IsOwner && b.isActiveAndEnabled && b.CanBeInteractedBy(_shell) &&
                !b.EnteredBy && b.TryGetComponent<PickUpInteractable>(out var item) && item.ItemId == "bowl" &&
                item.isActiveAndEnabled && item.CanBeInteractedBy(_chef) && b.TryGetComponent<Rigidbody>(out _) &&
                b.TryGetComponent<NetworkTransform>(out var sync) && sync.IsSpawned && sync.CanCommitToTransform)
            .OrderBy(b => b.NetworkObjectId).FirstOrDefault();
        Require("original empty bowl available to both roles", bowl);
        var body = bowl.GetComponent<Rigidbody>();
        var box = bowl.GetComponentInChildren<BoxCollider>();
        Require("the original bowl has a solid box", box && box.enabled && !box.isTrigger && box.attachedRigidbody == body);
        var bounds = box.bounds;
        var target = Floor(BowlFloor + Vector3.forward * .27f, .01f);
        var position = body.position + (target - new Vector3(bounds.center.x, bounds.min.y, bounds.center.z));
        if (!body.isKinematic)
            body.linearVelocity = body.angularVelocity = Vector3.zero;
        body.position = position;
        bowl.GetComponent<NetworkTransform>().Teleport(position, body.rotation, bowl.transform.localScale);
        Physics.SyncTransforms();
        return bowl.NetworkObjectId.ToString(CultureInfo.InvariantCulture);
    }

    private static bool UnderBowl(RatEnterable bowl) => bowl && bowl.IsSpawned && bowl.EnteredBy == _shell &&
        _shell.EnteredObject == bowl && bowl.OwnerClientId == _shell.OwnerClientId && !_shell.IsHeldByChef &&
        !_shell.HeldObject && !_shell.AllVisuals.gameObject.activeInHierarchy && !_shell.IsStunnedOrDead() &&
        _shell.IsSpawned && _shell.OwnerClientId == _shell.ControllingClientIdVar.Value &&
        Game.GetControlledPlayerControllerForClient(_shell.OwnerClientId) == _shell && Game.RatControllers.Count == 2;
}
