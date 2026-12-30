using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    // Keep the kitchen measurements independent of the gameplay placement code.
    private static readonly Vector3 KitchenCenter = new(128, 1, 112);
    private static readonly Vector3 CookStart = KitchenCenter + Vector3.back * 3.35f;
    private static Vector3 Station(int slot) => KitchenCenter + new Vector3((slot - 2) * 1.16f, 1.05f, .5f);
    private static Vector3 GroundPlane(Vector3 vector) => Vector3.ProjectOnPlane(vector, Vector3.up);
    private static int Millimeters(float value) => Mathf.RoundToInt(value * 1000);
    internal static bool PhysicalMouseInput { get; private set; }

    // Sample every physics step, not each probe Update. A 24 Hz render frame can contain several steps.
    private static Action _approach;
    private void FixedUpdate()
    {
        if (!_stopped)
            _approach?.Invoke();
    }

    private static bool CoveredBy(RatController rat, RatEnterable bowl) =>
        rat && rat.IsSpawned && bowl && bowl.IsSpawned && rat.EnteredObject == bowl && bowl.EnteredBy == rat &&
        bowl.OwnerClientId == rat.OwnerClientId && !rat.HeldObject && !rat.IsHeldByChef && !rat.IsStunnedOrDead() &&
        !rat.AllVisuals.gameObject.activeInHierarchy && !bowl.GetComponent<PickUpInteractable>().HeldBy;

    // Check the originals visible to the participants. In particular the chef must see three matching
    // meshes, without any name, beacon or special material telling them which one contains a rat.
    private static bool UnmarkedTable(RatController rat, RatEnterable[] bowls)
    {
        var screen = Canvas.GetScreen<GameScreen>();
        bool Shown(Transform node) => node && node.gameObject.activeInHierarchy;
        if (Shown(screen.transform.Find("RatLab Bowl Cover")) || Shown(screen.transform.Find("RatLab Gamble/Panel")) ||
            screen.AlertMessageElements.Any(pin => pin && pin.isActiveAndEnabled &&
                (pin.WorldPos - KitchenCenter).sqrMagnitude < 64) ||
            (Cook && ((rat.NameText && rat.NameText.isActiveAndEnabled && !string.IsNullOrEmpty(rat.NameText.text)) ||
                Shown(rat.SpeakingIcon) || Shown(screen.transform.Find("RatLab Bowl/Hint")))))
            return false;
        var parts = bowls.Select(b => b.transform.Find("bowl")?.GetComponent<MeshRenderer>()).ToArray();
        if (!parts.All(p => p && p.enabled && p.gameObject.activeInHierarchy && !p.forceRenderingOff && p.sharedMaterial &&
            p.shadowCastingMode != ShadowCastingMode.ShadowsOnly &&
            p.TryGetComponent<MeshFilter>(out var mesh) && mesh.sharedMesh && mesh.sharedMesh.vertexCount > 0))
            return false;
        var reference = parts[0];
        var camera = GameCamera.instance.Cam;
        return parts.All(p =>
        {
            var view = camera.WorldToViewportPoint(p.bounds.center);
            return p.sharedMaterials.SequenceEqual(reference.sharedMaterials) &&
                p.GetComponent<MeshFilter>().sharedMesh == reference.GetComponent<MeshFilter>().sharedMesh &&
                Vector3.Distance(p.transform.lossyScale, reference.transform.lossyScale) < .001f &&
                (!Cook || view.z > 0 && view.x is > 0 and < 1 && view.y is > 0 and < 1);
        });
    }

    private static bool LevelTable(RatController rat, RatEnterable[] bowls, int answer)
    {
        var kitchen = GameObject.Find("RatLab · Bowl kitchen");
        if (!kitchen || Vector3.Distance(kitchen.transform.position, KitchenCenter) > .002f ||
            Game.ChefControllers.Count != 1 || Game.RatControllers.Count != 2 ||
            Object.FindObjectsByType<GhostController>(FindObjectsSortMode.None).Any(g =>
                g.IsSpawned && Vector3.Distance(g.CharacterController.transform.position, KitchenCenter) < 8) ||
            GroundPlane(_chef.CharacterController.bounds.center - CookStart).magnitude > .10f ||
            !CoveredBy(rat, bowls[answer - 1]) || bowls.Count(b => b.EnteredBy) != 1 ||
            Mathf.Abs(rat.CharacterController.bounds.min.y - Station(answer).y) > .05f ||
            GroundPlane(rat.CharacterController.bounds.center - Station(answer)).magnitude > .08f ||
            !UnmarkedTable(rat, bowls))
            return false;
        var counters = kitchen.GetComponentsInChildren<MeshCollider>();
        for (int i = 0; i < bowls.Length; i++)
        {
            var b = bowls[i];
            var box = b.GetComponentInChildren<BoxCollider>();
            var point = Station(i + 1);
            var item = b.GetComponent<PickUpInteractable>();
            if (!b.IsSpawned || !item || !item.IsSpawned || item.HeldBy || item.ItemId != "bowl" || !item.HoldableByChef ||
                !box || !box.enabled || box.isTrigger || !box.attachedRigidbody ||
                box.attachedRigidbody != b.GetComponent<Rigidbody>() ||
                b.OwnerClientId != (i + 1 == answer ? rat.OwnerClientId : NetworkManager.ServerClientId) ||
                GroundPlane(box.bounds.center - point).magnitude > .03f || Mathf.Abs(box.bounds.min.y - point.y) > .025f ||
                Mathf.Abs(Mathf.Max(box.bounds.size.x, box.bounds.size.z) - .50f) > .01f)
                return false;
            foreach (var offset in new[] { Vector3.zero, Vector3.right, Vector3.left, Vector3.forward, Vector3.back })
            {
                var spot = point + offset * .25f;
                var down = new Ray(spot + Vector3.up * .10f, Vector3.down);
                if (!counters.Any(c => c.enabled && !c.isTrigger && c.Raycast(down, out var hit, .2f) &&
                    hit.normal.y > .99f && Mathf.Abs(hit.point.y - point.y) <= .002f))
                    return false;
            }
        }
        return true;
    }

    private static IEnumerable<Func<bool>> PushOccupiedBowl(RatController rat, RatEnterable occupied)
    {
        var temporary = Keyboard.current == null;
        var keyboard = temporary ? InputSystem.AddDevice<Keyboard>() : Keyboard.current;
        var start = rat.CharacterController.bounds.center;
        var axis = GroundPlane(GameCamera.instance.transform.right).normalized;
        bool pressed = false;
        float until = Now + .5f;
        PhysicalMouseInput = true;
        try
        {
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.D));
            yield return Until("D moved the original rat across the board", () =>
            {
                pressed |= keyboard.dKey.wasPressedThisFrame && InputController.instance.GetMove().x > .5f;
                return Now >= until || Vector3.Dot(rat.CharacterController.bounds.center - start, axis) >= .18f;
            }, 1);
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            yield return Until("native D released", () => !keyboard.dKey.isPressed &&
                InputController.instance.GetMove() == Vector2.zero, .6f);
            Log($"kitchenInput D={pressed} axis={axis:F3} from={start:F3} to={rat.CharacterController.bounds.center:F3}");
            Require("real D moves the same hidden mouse", pressed && rat.IsControlled && rat.CanControlCharacter() &&
                CoveredBy(rat, occupied) && Vector3.Dot(rat.CharacterController.bounds.center - start, axis) > .12f);
        }
        finally
        {
            PhysicalMouseInput = false;
            if (temporary)
                InputSystem.RemoveDevice(keyboard);
        }
    }

    private static IEnumerable<Func<bool>> WalkToBowl(RatController rat, int choice)
    {
        var body = _chef.CharacterController;
        var goal = KitchenCenter + new Vector3((choice - 2) * 1.16f, 0, -.83f);
        var start = body.bounds.center;
        var previous = start;
        float peak = 0;
        int steps = 0;
        bool done = false;
        try
        {
            _approach = () =>
            {
                if (done)
                    return;
                var current = body.bounds.center;
                peak = Mathf.Max(peak, Vector3.Distance(current, previous));
                previous = current;
                var delta = GroundPlane(goal - current);
                var speed = GroundPlane(_chef.Velocity);
                done = !_chef.CanControlCharacter() || steps >= 120 || peak > .17f ||
                    (delta.magnitude < .075f && speed.magnitude < .009f);
                if (done)
                {
                    Move = Vector2.zero;
                    return;
                }
                var move = delta - speed * (_chef.Drag / Mathf.Max(.01f, 1 - _chef.Drag));
                var heading = move.normalized;
                Move = move.magnitude < .03f ? Vector2.zero :
                    new Vector2(Vector3.Dot(heading, body.transform.right), Vector3.Dot(heading, body.transform.forward));
                steps++;
            };
            yield return Until("native approach to the selected bowl", () => done || ServerNow >= HandUntil("Pending"), 3);
        }
        finally
        {
            _approach = null;
            Move = Vector2.zero;
        }
        yield return Delay(.10f);
        float error = GroundPlane(goal - body.bounds.center).magnitude;
        float travel = GroundPlane(body.bounds.center - start).magnitude;
        Log($"kitchenWalk start={start:F3} end={body.bounds.center:F3} goal={goal:F3} peak={peak:F4} steps={steps}");
        Require("chef walked to the chosen bowl without a placement", done && steps is > 0 and <= 120 &&
            travel > 1 && error < .15f && peak <= .17f && body.isGrounded && _chef.CanControlCharacter() &&
            Mathf.Abs(body.bounds.min.y - KitchenCenter.y) < .12f && ServerNow < HandUntil("Pending"));
        Log($"table r={_seatRound} stage=walk target={rat.NetworkObjectId} choice={choice} steps={steps} " +
            $"travelMm={Millimeters(travel)} errorMm={Millimeters(error)} peakMm={Millimeters(peak)}");
    }

    // Only use the real current candidate. The contact must be on the requested interaction's own
    // collider within reach, even when the previous choice was over the rat at the same screen point.
    private static void TableUse(RatController rat, Interactable action, ulong item, int choice, bool grab)
    {
        var eye = _chef.CameraPositionTransform;
        var hits = Physics.RaycastAll(eye.position, eye.forward, _chef.MaxGrabDistance)
            .Where(h => h.collider.GetComponentsInParent<Interactable>().Contains(action)).OrderBy(h => h.distance).ToArray();
        var phase = grab ? "Chasing" : "Pending";
        int left = (int)Math.Ceiling(1000 * (HandUntil(phase) - ServerNow));
        Require(grab ? "separate E reaches the exposed rat before timeout" : "native E reaches the chosen bowl before timeout",
            Fresh && Epoch == _epoch && !_badPacket && Cook && !_chef.IsHoldingItem && Offered(_chef, action) &&
            _chef.PossibleInteractables.Count(a => a && a.InteractionKey == InteractionKey.Use) == 1 &&
            hits.Length > 0 && hits[0].distance is > 0 and <= 2.25f && hits[0].distance <= _chef.MaxGrabDistance &&
            left > 0 && left <= (grab ? 1400 : 8000) && !rat.IsHeldByChef &&
            (grab ? !rat.EnteredObject && action is RatPickupInteractable grip && grip.Rat == rat &&
                SeenHand("Chasing") && HandUntil("Chasing") - HandUntil("Lifting") >= 1.4 - .001 &&
                !Net.SpawnManager.SpawnedObjects.ContainsKey(item) :
                rat.EnteredObject && action.NetworkObjectId == item && !SeenHand("Lifting")));
        string pick = grab ? "" : $"choice={choice} ";
        Log($"table r={_seatRound} stage={(grab ? "grab" : "lift")} target={rat.NetworkObjectId} " +
            $"{pick}item={item} contactMm={Millimeters(hits[0].distance)} key=E leftMs={left}");
        UseNext();
    }

    private static IEnumerable<Func<bool>> PlayPhysicalBowls(RatController target, int answer, bool hit)
    {
        bool playing = Cook || target.IsOwner;
        var occupied = target.EnteredObject;
        var all = Object.FindObjectsByType<RatEnterable>(FindObjectsSortMode.None)
            .Where(b => b.IsSpawned && Vector3.Distance(b.transform.position, Station(2)) < 2f)
            .OrderBy(b => b.transform.position.x).ToArray();
        Require("same three original network bowls and no observer answer", all.Length == 3 && all.Contains(occupied) &&
            (byte)Read(Read(State, "Tuning"), "GambleSeconds") == 8 &&
            CoveredBy(target, occupied) && (playing ? answer is >= 1 and <= 3 && SeenHand("Pending") &&
                _bowlIds != null && _bowlIds.SequenceEqual(all.Select(b => b.NetworkObjectId)) && all[answer - 1] == occupied :
                answer == 0 && _bowlIds == null && !SeenHand("Pending") &&
                !GameObject.Find("RatLab Bowl") && Vector3.Distance(Game.GetControlledPlayerController()
                    .CharacterController.transform.position, KitchenCenter) > 10));
        var ratStart = target.CharacterController.bounds.center;
        var rest = all.Select(b => b.transform.position).ToArray();
        int index = Array.IndexOf(all, occupied);
        yield return Delay(.12f);
        if (playing)
        {
            // If an idle bowl drifts before the mouse's first input, it already gives the answer away.
            bool level = LevelTable(target, all, answer) &&
                all.Select((b, i) => Vector3.Distance(b.transform.position, rest[i])).All(d => d < .01f);
            if (!level)
                foreach (var b in all)
                {
                    var bounds = b.GetComponentInChildren<BoxCollider>().bounds;
                    Log($"kitchenSeat id={b.NetworkObjectId} owner={b.OwnerClientId} bounds={bounds} rat={target.CharacterController.bounds} " +
                        $"cook={_chef.CharacterController.bounds} unmarked={UnmarkedTable(target, all)}");
                }
            Require("three native bowls share one level table without a marked answer", level);
            Log($"table r={_seatRound} stage=seats target={target.NetworkObjectId} ids={string.Join("/", _bowlIds)} " +
                $"owner={occupied.OwnerClientId} ghosts=0");
        }

        Vector3 Run() => GroundPlane(target.CharacterController.bounds.center - ratStart);
        Vector3 Push() => GroundPlane(occupied.transform.position - rest[index]);
        float Drift() => Mathf.Max(Vector3.Distance(all[(index + 1) % 3].transform.position, rest[(index + 1) % 3]),
            Vector3.Distance(all[(index + 2) % 3].transform.position, rest[(index + 2) % 3]));
        yield return CardsGate("physical-seats");
        if (target.IsOwner)
            foreach (var step in PushOccupiedBowl(target, occupied))
                yield return step;
        yield return CardsGate("physical-input");
        yield return Delay(.18f);
        Log($"kitchenMotion rat={Run():F4} bowl={Push():F4} empty={Drift():F5} covered={CoveredBy(target, occupied)}");
        yield return Until("only the occupied bowl moved with its original rat", () =>
            CoveredBy(target, occupied) && Run().magnitude > .12f && Push().magnitude > .12f &&
            (Push() - Run()).magnitude < .04f, 1);
        float empty = Drift(), error = (Push() - Run()).magnitude;
        Require("native rat movement takes only its occupied bowl", CoveredBy(target, occupied) && empty < .01f &&
            Millimeters(Run().magnitude) > 120 && Millimeters(Push().magnitude) > 120 && error < .04f &&
            (!playing || UnmarkedTable(target, all) && ServerNow < HandUntil("Pending")));
        if (playing)
            Log($"table r={_seatRound} stage=push target={target.NetworkObjectId} ratMm={Millimeters(Run().magnitude)} " +
                $"bowlMm={Millimeters(Push().magnitude)} errorMm={Millimeters(error)} emptyMm={Millimeters(empty)} " +
                $"key={(target.IsOwner ? "D" : "-")}");
        yield return CardsGate("physical-pushed");

        // Only the participants have the private ids. The witness can watch the actual handoff without
        // reading the target's private record or receiving a stage notification.
        int choice = !playing ? 0 : hit ? answer : answer % 3 + 1;
        var selected = playing ? all[choice - 1].GetComponent<PickUpInteractable>() : null;
        if (Cook)
        {
            foreach (var step in WalkToBowl(target, choice))
                yield return step;
            yield return AimBowlAction("real bowl targeted by the chef", selected, selected.GetComponentInChildren<BoxCollider>());
            TableUse(target, selected, selected.NetworkObjectId, choice, false);
        }
        yield return Until("original bowl transferred to chef", () =>
        {
            var held = _chef.HeldObject;
            return held && CanHold(_chef, held) && !target.IsHeldByChef && !_chef.HeldRat &&
                all.Any(b => b && b.NetworkObjectId == held.NetworkObjectId && !b.EnteredBy) &&
                (hit ? !target.EnteredObject : CoveredBy(target, occupied));
        }, 5);
        var lifted = _chef.HeldObject;
        ulong liftedId = lifted.NetworkObjectId;
        bool covered = target.EnteredObject;
        Require("chef owns the lifted bowl without a catch", CanHold(_chef, lifted) && !target.IsHeldByChef &&
            !_chef.HeldRat && (!playing || lifted == selected) && (occupied.NetworkObjectId == liftedId) == hit &&
            covered != hit && !lifted.GetComponent<RatEnterable>().EnteredBy);
        if (playing)
            Log($"table r={_seatRound} stage=held target={target.NetworkObjectId} choice={choice} item={liftedId} " +
                $"by={_chef.NetworkObjectId} owner={lifted.OwnerClientId} covered={covered}");

        if (playing)
            yield return Until("both participants observed lifting", () => SeenHand("Lifting"), 1);
        if (hit && Cook)
        {
            yield return Until("chase starts empty-handed after the real bowl was put down", () =>
                SeenHand("Chasing") && !_chef.IsHoldingItem && !target.EnteredObject && !target.IsHeldByChef &&
                target.AllVisuals.gameObject.activeInHierarchy && !Net.SpawnManager.SpawnedObjects.ContainsKey(liftedId), 1);
            var grip = target.GetComponentInChildren<RatPickupInteractable>();
            yield return AimBowlAction("live table rat targeted by a second E", grip, target.CharacterController);
            TableUse(target, grip, liftedId, choice, true);
        }
        if (hit)
            yield return Until("the original exposed rat is held by the real chef", () => target.IsHeldByChef &&
                _chef.HeldRat == target && target.HeldByVar.Value.TryGet(out ChefController cook) && cook == _chef, 2);
        yield return Until("original lifted bowl retired", () => !Net.SpawnManager.SpawnedObjects.ContainsKey(liftedId) &&
            !_chef.HeldObject && !target.EnteredObject && (!playing || SeenHand(hit ? "Hit" : "Miss")), 2);
    }
}
