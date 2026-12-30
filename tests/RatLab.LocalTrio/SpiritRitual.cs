using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Unity.Netcode;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    private static Pentagram _ritual;
    private static WaxineInteractable[] _waxines;

    private static bool RitualLit(int count) =>
        _ritual && _ritual.IsSpawned && _ritual.isActiveAndEnabled && _waxines.Length == 5 &&
        _waxines.All(c => c && c.IsSpawned && c.isActiveAndEnabled && c.pentagram == _ritual &&
            c.InteractionKey == InteractionKey.Use2 && c.FireTransform &&
            Vector3.Distance(c.transform.position, _ritual.transform.position) < .8f &&
            (c.FireTransform.localScale == (c.IsOnVar.Value ? Vector3.one : Vector3.zero))) &&
        _waxines.Count(c => c.IsOnVar.Value) == count;

    // Borrow a real lighter. Only the actor's owner positions the mouse and starts original actions.
    // Never write candle flags, transfer ownership manually or call the game's revive RPC directly.
    private static IEnumerable<Func<bool>> LightRitual()
    {
        _ritual = Object.FindObjectsByType<Pentagram>(FindObjectsSortMode.None).Single(p => p.IsSpawned);
        _waxines = _ritual.GetComponentsInChildren<WaxineInteractable>().OrderBy(c => c.transform.position.x)
            .ThenBy(c => c.transform.position.z).ToArray();
        string choice = "-";
        if (Host)
        {
            var source = Object.FindObjectsByType<PickUpInteractable>(FindObjectsSortMode.None)
                .Where(i => i && i.IsSpawned && i.IsOwner && i.isActiveAndEnabled && i.HoldableByRat &&
                    i.ItemId == "lighter" && !i.HeldBy && i.CanBeInteractedBy(_actor))
                .OrderByDescending(i => i.transform.position.y).ThenBy(i => i.NetworkObjectId).First();
            choice = source.NetworkObjectId.ToString(CultureInfo.InvariantCulture);
        }
        yield return Gate("ritual-source", choice);
        ulong id = ulong.Parse(Data("host", "ritual-source"), CultureInfo.InvariantCulture);
        var spawned = Net.SpawnManager.SpawnedObjects;
        yield return Until("native lighter and five unlit candles", () => spawned.ContainsKey(id) && RitualLit(0));
        var lighter = spawned[id].GetComponent<PickUpInteractable>();
        ulong owner = _actor.OwnerClientId;
        string keys = $"altar={_ritual.NetworkObjectId} lighter={id} actor={_actor.NetworkObjectId} owner={owner}";
        Require("medium has empty hands before lighting the original ritual", Fresh && Epoch == _epoch && !_badPacket &&
            _ritual.UsesLeftVar.Value == 3 && RitualLit(0) && _waxines.Distinct().Count() == 5 &&
            lighter && lighter.IsSpawned && lighter.ItemId == "lighter" && lighter.HoldableByRat &&
            !lighter.HeldBy && lighter.OwnerClientId == NetworkManager.ServerClientId &&
            !_actor.HeldObject && !_shell.HeldObject && !_chef.IsHoldingItem && !Game.InTestModeVar.Value &&
            _waxines.All(c => !c.CanBeInteractedBy(_actor)) && (!Pilot || Job == "Medium"));
        Log($"ritual step=light stage=ready {keys} lit=0 uses={_ritual.UsesLeftVar.Value}");
        yield return Gate("ritual-ready", keys);
        Require("same altar and lighter on every peer", Roles.All(r => Data(r, "ritual-ready") == keys));
        if (Pilot)
        {
            var point = lighter.transform.position;
            _actor.TeleportTo(point + Vector3.left * .16f + Vector3.up * .02f, Quaternion.LookRotation(Vector3.right));
            Physics.SyncTransforms();
            Require("controlled medium can pick up the stock lighter within native reach",
                _actor.IsControlled && _actor.CanControlCharacter() && lighter.CanBeInteractedBy(_actor) &&
                Vector3.Distance(point, _actor.CharacterController.transform.position) <= _actor.MaxInteractDistance);
            lighter.StartInteract(_actor);
        }
        yield return Until("native lighter in the medium's hands", () => StockHold(_actor, lighter));
        yield return Gate("ritual-held");
        for (int i = 0; i < _waxines.Length; i++)
        {
            var wick = _waxines[i];
            if (Pilot)
            {
                var point = wick.GetComponentInChildren<Collider>().bounds.center;
                var direction = Vector3.ProjectOnPlane(_ritual.transform.position - point, Vector3.up).normalized;
                var place = point + direction * .17f;
                place.y = _ritual.transform.position.y + .14f;
                _actor.TeleportTo(place, Quaternion.LookRotation(point - place));
                _actor.FirstPersonCameraPosition.LookAt(point);
                Physics.SyncTransforms();
                Require("native secondary action lights only the current wick " + i,
                    StockHold(_actor, lighter) && _actor.CanControlCharacter() &&
                    !wick.IsOnVar.Value && wick.CanBeInteractedBy(_actor) &&
                    Vector3.Distance(point, place) <= _actor.MaxInteractDistance);
                wick.StartInteract(_actor);
            }
            int count = i + 1;
            yield return Until("one more live ritual flame " + count, () => RitualLit(count) && StockHold(_actor, lighter), 4);
            Require("ritual charge unchanged while lighting " + count, _ritual.UsesLeftVar.Value == 3 &&
                _waxines.All(c => !c.IsOnVar.Value || !c.CanBeInteractedBy(_actor)));
            yield return Gate("ritual-lit-" + count);
        }
        if (Pilot)
            lighter.Drop(_actor);
        yield return Until("lighter released by original holder", () => !lighter.HeldBy && !_actor.HeldObject &&
            lighter.OwnerClientId == NetworkManager.ServerClientId);
        Require("fully lit ritual has all three uses and no held items", RitualLit(5) && _ritual.UsesLeftVar.Value == 3 &&
            !_shell.HeldObject && !_chef.IsHoldingItem && !_ritual.CanBeInteractedBy(_actor));
        Log($"ritual step=light stage=done {keys} lit=5 uses={_ritual.UsesLeftVar.Value} released=True");
        yield return Gate("ritual-done");
    }

    private static IEnumerable<Func<bool>> ReviveRitual(string step, GhostController ghost)
    {
        int uses = step switch
        {
            "normal" => 3,
            "donor" => 2,
            "spent" => 1,
            _ => throw new ArgumentOutOfRangeException(nameof(step))
        };
        var corpse = step == "spent" ? _actor : _shell;
        ulong owner = ghost.OwnerClientId, id = ghost.NetworkObjectId;
        string keys = $"altar={_ritual.NetworkObjectId} ghost={id} owner={owner}";
        bool localGhost = ghost.IsOwner;
        bool OriginalGhost() => ghost && ghost.IsSpawned && ghost.OwnerClientId == owner &&
            ghost.ControllingClientIdVar.Value == owner && !ghost.HeldObject &&
            Game.GetControlledPlayerControllerForClient(owner) == ghost;
        Require("only the current owner's free ghost uses this ritual " + step,
            Fresh && Epoch == _epoch && !_badPacket && RitualLit(5) && _ritual.UsesLeftVar.Value == uses &&
            corpse && corpse.IsSpawned && corpse.RatStateVar.Value == RatController.RatState.Dead &&
            corpse.NetworkObjectId != id && corpse.OwnerClientId == owner && OriginalGhost() &&
            _ritual.CanBeInteractedBy(ghost) && _ritual.InteractionKey == InteractionKey.Use);
        var prior = Net.SpawnManager.SpawnedObjects.Keys.ToHashSet();
        if (localGhost)
        {
            var point = _ritual.transform.position;
            var view = point + Vector3.back * .16f + Vector3.up * .15f;
            ghost.TeleportTo(view, Quaternion.LookRotation(point - view));
            Physics.SyncTransforms();
            Require("ghost ready within native altar reach " + step, ghost.IsControlled && ghost.CanControlCharacter() &&
                OriginalGhost() && Vector3.Distance(ghost.CharacterController.transform.position, point) <= ghost.MaxInteractDistance);
        }
        yield return Until("same ghost at the lit ritual " + step, () => OriginalGhost() &&
            Vector3.Distance(ghost.CharacterController.transform.position, _ritual.transform.position) < .35f);
        Log($"ritual step={step} stage=before {keys} lit=5 uses={_ritual.UsesLeftVar.Value}");
        yield return Gate("ritual-before-" + step, keys);
        Require("all peers identify the same remaining charge and ghost " + step,
            Roles.All(r => Data(r, "ritual-before-" + step) == keys) && OriginalGhost() &&
            _ritual.UsesLeftVar.Value == uses && _ritual.CanBeInteractedBy(ghost));
        // A local owner's instant interaction can retire the ghost before a slower witness reads it.
        yield return Gate("ritual-use-" + step);
        if (localGhost)
            _ritual.StartInteract(ghost);
        yield return Until("original ritual revived a new body " + step, () =>
            _ritual.UsesLeftVar.Value == uses - 1 && !Net.SpawnManager.SpawnedObjects.ContainsKey(id) &&
            Game.GetControlledPlayerControllerForClient(owner) is RatController rat && rat && rat.IsSpawned &&
            rat != corpse && !prior.Contains(rat.NetworkObjectId) && rat.OwnerClientId == owner &&
            rat.ControllingClientIdVar.Value == owner && !rat.IsStunnedOrDead() && !rat.HeldObject &&
            !rat.IsHeldByChef && !rat.EnteredObject);
        var current = (RatController)Game.GetControlledPlayerControllerForClient(owner);
        Require("one ritual charge creates one live original body " + step,
            RitualLit(5) && _ritual.UsesLeftVar.Value == uses - 1 && (!ghost || !ghost.IsSpawned) &&
            current.IsOwner == localGhost && current.IsControlled == localGhost && !current.HeldObject &&
            Game.RatControllers.Count(r => r && r.IsSpawned && r.OwnerClientId == owner &&
                r.RatStateVar.Value != RatController.RatState.Dead) == 1 &&
            corpse && corpse.IsSpawned && corpse.RatStateVar.Value == RatController.RatState.Dead);
        string record = $"ritual step={step} stage=after {keys} lit=5 uses={_ritual.UsesLeftVar.Value} rat={current.NetworkObjectId} released=True";
        Log(record);
        yield return Gate("ritual-after-" + step, record);
        Require("same fresh body and use count on all peers " + step,
            Roles.All(r => Data(r, "ritual-after-" + step) == record) && _ritual.UsesLeftVar.Value == uses - 1);
    }
}
