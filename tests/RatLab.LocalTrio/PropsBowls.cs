using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    // The same kitchen floor used by the six-decoy practice drill. Only stage existing network objects.
    private static readonly Vector3 BowlFloor = new(-2.13f, 0, .19f);

    private static bool BowlSceneClear() =>
        !Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .Any(t => t.name == "RatLab Bowl" || t.name.StartsWith("RatLab Rat ", StringComparison.Ordinal));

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

    private static void StagePropPlayers()
    {
        if (Partner)
            _shell.TeleportTo(Floor(BowlFloor, .11f), Quaternion.identity);
        else if (Pilot)
            _actor.TeleportTo(Floor(BowlFloor + Vector3.back * 1.55f, .11f), Quaternion.identity);
        else
            // At 1.10 m horizontally the floor-level bowl is on the edge of the native 2.25 m ray.
            _chef.TeleportTo(ChefFloor(BowlFloor + Vector3.right * .88f), Quaternion.LookRotation(Vector3.left));
        Physics.SyncTransforms();
        GameCamera.instance.HardsetPosition();
    }

    private static bool UnderBowl(RatEnterable bowl) => bowl && bowl.IsSpawned && bowl.EnteredBy == _shell &&
        _shell.EnteredObject == bowl && bowl.OwnerClientId == _shell.OwnerClientId && !_shell.IsHeldByChef &&
        !_shell.HeldObject && !_shell.AllVisuals.gameObject.activeInHierarchy && !_shell.IsStunnedOrDead() &&
        _shell.IsSpawned && _shell.OwnerClientId == _shell.ControllingClientIdVar.Value &&
        Game.GetControlledPlayerControllerForClient(_shell.OwnerClientId) == _shell && Game.RatControllers.Count == 2;

    private static bool Offered(PlayerController player, Interactable action) => action && action.isActiveAndEnabled &&
        action.InteractionKey == InteractionKey.Use && player.PossibleInteractables.Contains(action) &&
        action.CanBeInteractedBy(player) && player.CanControlCharacter();

    // The native chef updates the eye from the head in LateUpdate. Follow the actual collider while
    // the owner changes and require two consecutive native selections before scheduling any input.
    private static Func<bool> AimBowlAction(string stage, Interactable action, Collider target)
    {
        int stable = 0;
        float next = Now;
        AimChef(target.bounds.center);
        return Until(stage, () =>
        {
            var eye = _chef.CameraPositionTransform;
            var point = target.bounds.center;
            bool selected = Offered(_chef, action);
            stable = selected ? stable + 1 : 0;
            if (Now >= next || stable == 2)
            {
                next = Now + .5f;
                float reach = _chef.MaxGrabDistance;
                var ray = new Ray(eye.position, eye.forward);
                float contact = target.Raycast(ray, out var hit, reach + 1) ? hit.distance : -1;
                var hits = Physics.RaycastAll(ray, reach).OrderBy(h => h.distance)
                    .Select(h => $"{h.collider.name}@{h.distance:F3}");
                string choices = string.Join(",", _chef.PossibleInteractables.Select(x => x.GetType().Name));
                Log($"bowlAim r={_seatRound} action={action.GetType().Name} id={action.NetworkObjectId} " +
                    $"eye={eye.position:F3} aim={eye.forward:F3} pitch={eye.localEulerAngles.x:F2}/{GameCamera.instance.ChefAngleMax:F2} " +
                    $"target={point:F3} distance={Vector3.Distance(eye.position, point):F3} contact={contact:F3} reach={reach:F3} " +
                    $"eligible={action.CanBeInteractedBy(_chef)} hits={string.Join(",", hits)} options={choices} stable={stable}");
            }
            if (stable == 2)
                return true;
            AimChef(point);
            return false;
        }, 3);
    }

    private static bool VisibleBowl(MeshRenderer part) => part && part.enabled && !part.forceRenderingOff &&
        part.gameObject.activeInHierarchy && part.shadowCastingMode != ShadowCastingMode.ShadowsOnly &&
        part.sharedMaterial && part.bounds.size.sqrMagnitude > .001f;

    // Check the six rendered meshes independently of the cast count and the gameplay formation code.
    // A second group, a rat model, a disabled replica or six anchors sharing one position must fail.
    private static MeshRenderer[] InspectBowlGroup(RatEnterable bowl, Transform group, RatEnterable[] originals)
    {
        var real = bowl.transform.Find("bowl").GetComponent<MeshRenderer>();
        var source = real.GetComponent<MeshFilter>().sharedMesh;
        var current = Object.FindObjectsByType<RatEnterable>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        Require("one native occupied bowl, same real rat and original set of containers", UnderBowl(bowl) &&
            VisibleBowl(real) && source && source.vertexCount > 0 &&
            current.Length == originals.Length && originals.All(b => b && current.Contains(b)) &&
            current.Count(b => b.IsSpawned && b.EnteredBy) == 1 &&
            !bowl.GetComponent<PickUpInteractable>().HeldBy && !bowl.CanBeInteractedBy(_actor));
        var effect = group.GetComponent(Advanced("FieldEffects"));
        Require("one local bowl effect without pickups, colliders, players or network identities",
            group.gameObject.activeInHierarchy && effect &&
            group.childCount == 6 && group.GetComponentsInChildren<MeshRenderer>(true).Length == 6 &&
            group.GetComponentsInChildren<Component>(true).All(c =>
                c is Transform or MeshFilter or MeshRenderer || c == effect) &&
            Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Count(t => t.name == "RatLab Bowl") == 1);
        var copies = new MeshRenderer[6];
        var centers = new List<Vector3> { real.bounds.center };
        // The rat stays still through both F presses. Measure the native box, not its rotated world AABB.
        // A side of this regular heptagon spans two bowl diameters. The longest chord spans three sides.
        var box = bowl.GetComponentInChildren<BoxCollider>(true);
        var size = Vector3.Scale(box.size, box.transform.lossyScale);
        float diameter = Mathf.Max(Mathf.Abs(size.x), Mathf.Abs(size.y), Mathf.Abs(size.z));
        float radius = diameter / Mathf.Sin(Mathf.PI / 7);
        var forward = Quaternion.Euler(0, _castYaw, 0) * Vector3.forward;
        var origin = _shell.AllVisuals.position;
        var center = origin - radius * forward;
        float height = origin.y - Floor(origin, 0).y;
        Require("the original bowl follows the grounded rat at the measured native scale",
            Mathf.Abs(diameter - .21511815f) < .001f && _shell.IsGroundedOrClimbing &&
            Vector3.Distance(bowl.transform.position, origin + bowl.HoldOffset) < .09f);
        for (int i = 0; i < copies.Length; i++)
        {
            var route = group.Find("RatLab Rat " + i);
            var copy = route ? route.GetComponentInChildren<MeshRenderer>(true) : null;
            Require("visible, separate source mesh and materials for bowl " + i,
                VisibleBowl(copy) && copy.TryGetComponent<MeshFilter>(out var filter) && filter.sharedMesh == source &&
                copy.sharedMaterials.SequenceEqual(real.sharedMaterials) &&
                Vector3.Distance(copy.transform.localScale, real.transform.lossyScale) < .001f &&
                centers.All(p => Vector3.Distance(p, copy.bounds.center) > .08f));
            var turn = Quaternion.AngleAxis(360f * (i + 1) / 7, Vector3.up);
            var expected = Floor(center + turn * (radius * forward), height) + bowl.HoldOffset;
            float positionError = Vector3.Distance(route.position, expected);
            float chord = 2 * radius * Mathf.Sin((i + 1) * Mathf.PI / 7);
            float measured = Vector3.ProjectOnPlane(copy.bounds.center - real.bounds.center, Vector3.up).magnitude;
            Log($"bowlGeometry r={_seatRound} i={i} radius={radius:F5} chord={chord:F5} measured={measured:F5} " +
                $"anchor={route.position:F4} expected={expected:F4} error={positionError:F5}");
            // Only the original renderer follows the separately replicated bowl transform.
            Require("grounded heptagon anchor and rendered chord for bowl " + i,
                positionError < .025f && Mathf.Abs(measured - chord) < .09f);
            centers.Add(copy.bounds.center);
            copies[i] = copy;
        }
        return copies;
    }

    private static IEnumerable<Func<bool>> CheckPropBowls()
    {
        Require("bowl phase starts with empty hands and no previous doubles", BowlSceneClear() && !_chef.IsHoldingItem &&
            !_shell.HeldObject && !_shell.EnteredObject && !_actor.HeldObject && !_actor.EnteredObject && _bowlCasts == 0);
        yield return SeatGate("bowl-source", Host ? PlacePropBowl() : "ok");
        ulong id = ulong.Parse(SeatData("host", "bowl-source"), CultureInfo.InvariantCulture);
        var spawned = Net.SpawnManager.SpawnedObjects;
        yield return Until("host bowl arrived", () => spawned.ContainsKey(id) &&
            Vector3.Distance(spawned[id].transform.position, BowlFloor) < .55f);
        var bowl = spawned[id].GetComponent<RatEnterable>();
        var item = bowl.GetComponent<PickUpInteractable>();
        var grip = _shell.GetComponentInChildren<RatPickupInteractable>(true);
        var originals = Object.FindObjectsByType<RatEnterable>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        string sample = $"r={_seatRound} epoch={_epoch} rat={_shell.NetworkObjectId} bowl={id} chef={_chef.NetworkObjectId}";
        StagePropPlayers();
        yield return SeatGate("bowl-stage");
        yield return Delay(.55f);
        if (Partner)
        {
            _shell.FirstPersonCameraPosition.LookAt(bowl.GetComponentInChildren<BoxCollider>().bounds.center);
            GameCamera.instance.HardsetPosition();
            yield return Until("native E targets the empty bowl", () => Offered(_shell, bowl), 3);
            UseNext();
        }
        yield return Until("both bowl links and container ownership replicated", () => UnderBowl(bowl) &&
            _shell.IsGroundedOrClimbing && Vector3.Distance(bowl.transform.position, _shell.AllVisuals.position + bowl.HoldOffset) < .09f);
        if (Cook)
        {
            yield return Delay(.2f);
            yield return AimBowlAction("chef can lift only the original bowl", item, bowl.GetComponentInChildren<BoxCollider>());
        }
        Require("only the real bowl covers the original body before F", Fresh && Epoch == _epoch &&
            !_badPacket && UnderBowl(bowl) && !_chef.IsHoldingItem && grip && !grip.CanBeInteractedBy(_chef) &&
            originals.Count(b => b && b.IsSpawned && b.EnteredBy) == 1 && !item.HeldBy && _bowlCasts == 0 &&
            BowlSceneClear() && (!Partner || _taunts == 0 && (float)Read(State, "Wait") == 0));
        Log($"BOWL_ARM {sample} entered=True real=1 groups=0 casts={_bowlCasts}");
        yield return SeatGate("bowl-armed");
        if (Partner)
            Taunt();
        yield return Until("first F created a live bowl effect", () => _bowlCasts == 1 && GameObject.Find("RatLab Bowl") &&
            (!Partner || _taunts == 1 && (float)Read(State, "Wait") > 0), 3);
        var group = GameObject.Find("RatLab Bowl").transform;
        var copies = InspectBowlGroup(bowl, group, originals);
        double start = _castStart;
        double boost = (double)Read(State, "BoostUntil");
        bool SingleCast() => Fresh && Epoch == _epoch && !_badPacket && _castBowl == id && _bowlCasts == 1 && _castStart == start;
        Require("first F used the real bowl and started one cooldown", SingleCast() && !grip.CanBeInteractedBy(_chef) &&
            (!Partner || (float)Read(State, "Wait") is > 27 and <= 30 && (float)Read(State, "Cooldown") == 30 &&
                Math.Abs(boost - start - 3) < .05));
        Log($"BOWL_SIX {sample} entered=True real=1 groups=1 meshes={copies.Length} interactive=0 casts={_bowlCasts}");
        yield return SeatGate("bowl-six");
        if (Partner)
        {
            Taunt();
            yield return Until("second F under the same bowl", () => _taunts == 2, 2);
        }
        yield return SeatGate("bowl-retry");
        yield return Delay(.20f);
        Require("retry keeps all six original replicas and the covered body", SingleCast() && group &&
            copies.SequenceEqual(InspectBowlGroup(bowl, group, originals)) && !grip.CanBeInteractedBy(_chef) &&
            (!Partner || (double)Read(State, "BoostUntil") == boost) && (!Cook || Offered(_chef, item)));
        yield return SeatGate("bowl-lift");
        if (Cook)
            UseNext();
        yield return Until("lifting the real bowl frees the rat and retires all six meshes", () =>
            CanHold(_chef, item) && !bowl.EnteredBy && !_shell.EnteredObject && !_shell.IsHeldByChef &&
            _shell.AllVisuals.gameObject.activeInHierarchy && !group && copies.All(c => !c), 3);
        int elapsed = (int)Math.Floor(1000 * (ServerNow - start));
        Require("lift clears the effect before natural expiry without catching the rat",
            SingleCast() && elapsed is >= 0 and < 3000 && BowlSceneClear() && !_chef.HeldRat);
        Log($"BOWL_CLEAR {sample} entered=False cause=Lift meshes=0 casts={_bowlCasts} elapsedMs={elapsed}");
        yield return SeatGate("bowl-clear");
        if (Cook)
        {
            // Turn away before dropping the original so it cannot block the next native pickup ray.
            AimChef(_chef.CameraPositionTransform.position + Vector3.back);
            yield return Delay(.35f);
            item.Drop(_chef);
        }
        yield return Until("the original bowl is unclaimed", () => !item.HeldBy && !_chef.IsHoldingItem &&
            item.OwnerClientId == NetworkManager.ServerClientId);
        yield return SeatGate("bowl-dropped");
        if (Cook)
        {
            yield return AimBowlAction("separate native pickup now targets the real rat", grip, _shell.CharacterController);
            UseNext();
        }
        bool Held() => _chef.HeldRat == _shell && _shell.IsHeldByChef &&
            _shell.HeldByVar.Value.TryGet(out ChefController holder) && holder == _chef;
        yield return Until("same trickster in original chef grip", () => Held() && grip.CanDropVar.Value);
        Require("only the original trickster was caught", SingleCast() && grip.Rat == _shell && !bowl.EnteredBy &&
            !_shell.EnteredObject && !_actor.IsHeldByChef && !item.HeldBy && BowlSceneClear());
        Log($"BOWL_GRAB {sample} held=True meshes=0 casts={_bowlCasts}");
        yield return SeatGate("bowl-held");
        if (Cook)
        {
            Require("the real grip permits release", Held() && grip.CanBeInteractedBy(_chef));
            grip.StartInteract(_chef);
        }
        yield return Until("real mouse released", () => !_chef.HeldRat && !_shell.IsHeldByChef && !_chef.IsHoldingItem);
        Require("bowl phase leaves three free players and no copies", SingleCast() && BowlSceneClear() &&
            !item.HeldBy && !bowl.EnteredBy && !_shell.EnteredObject && !_actor.HeldObject && !_shell.HeldObject &&
            Game.GetControlledPlayerController().CanControlCharacter());
        Log($"BOWL_END {sample} empty=True meshes=0 casts={_bowlCasts}");
        yield return SeatGate("bowl-end");
    }
}
