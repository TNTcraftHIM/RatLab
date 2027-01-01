using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    // West kitchen door. Report world-space millimetres from its actual sill, positive X into the kitchen.
    private static Vector3 DoorFrame => _door.transform.parent.position;
    private static Vector3 DoorOffset => _chef.CharacterController.bounds.center - DoorFrame;
    private static int DoorDepth => Mathf.RoundToInt(DoorOffset.x * 1000);
    private static int DoorAcross => Mathf.RoundToInt(DoorOffset.z * 1000);
    private static Vector3 DoorFlat(Vector3 offset) => new(offset.x, 0, offset.z);

    private static IEnumerable<Func<bool>> StageGhost(string key, bool open)
    {
        // Stay within the native .30 m reach. The closed position is near the hinge so the small
        // swing remains reachable. On the open side stand behind the panel and above the handle.
        var at = _door.transform.position + Vector3.up * .32f + (open
            ? new Vector3(key == "carry" ? .56f : -.56f, 0, -.205f)
            : new Vector3(-.185f, 0, .165f));
        if (_ghost.IsOwner)
        {
            _ghost.TeleportTo(at, Quaternion.LookRotation(open ? Vector3.forward : Vector3.right));
            Physics.SyncTransforms();
            GameCamera.instance.HardsetPosition();
        }
        yield return Until(key + " ghost beside the door", () =>
            Vector3.Distance(_ghost.CharacterController.transform.position, at) < .08f, 5);
        yield return SeatGate(key + (open ? "-ghost-open" : "-ghost-closed"));
    }

    private static Vector3 DoorSill => DoorFrame + Vector3.forward * .05f;

    private static IEnumerable<Func<bool>> StageDoor(string key)
    {
        // ReorderWalk's west lane going out. Coming back in, the diagonal from (-7.383, -3.61)
        // clears the north jamb with the stock .40 m capsule. Keep the right hand facing along
        // the lane and strafe toward its centre. DispatchCarry places the pickup .94 m ahead.
        bool carry = key == "carry";
        var start = carry ? DoorFrame + new Vector3(-1.40f, 0, .39f) : new Vector3(-5.05f, 0, -3.95f);
        var heading = carry ? Vector3.right : Vector3.left;
        var pickup = start + heading * .94f;
        if (Cook)
        {
            _chef.TeleportTo(ChefFloor(start), Quaternion.LookRotation(heading));
            _chef.CameraPositionTransform.localEulerAngles = Vector3.zero;
        }
        if (carry && Partner)
            _shell.TeleportTo(Floor(pickup, .125f), Quaternion.LookRotation(-heading));
        Physics.SyncTransforms();
        GameCamera.instance.HardsetPosition();
        foreach (var step in StageGhost(key, false))
            yield return step;
        yield return Until(key + " west door approach replicated", () =>
            DoorFlat(_chef.CharacterController.bounds.center - start).magnitude < .10f &&
            (!Cook || _chef.CharacterController.isGrounded) &&
            (!carry || DoorFlat(_shell.CharacterController.transform.position - pickup).magnitude < .12f), 8);
        yield return SeatGate(key + "-motion-ready");
    }

    // As in CardsPhysical, a 24 Hz render frame can cover several native movement steps.
    private static Action _doorStep;
    private void FixedUpdate()
    {
        if (!_stopped)
            _doorStep?.Invoke();
    }

    // The three native transforms differed by up to 4 mm in the two west-door rounds.
    // Allow that on both readings plus a millimetre of rounding on each.
    private const float ContactTolerance = .01f;
    private static bool DoorStill
    {
        get
        {
            var step = DoorFlat(_chef.SyncedVelocity.Value);
            return Move == Vector2.zero && step.magnitude < _chef.CharacterController.minMoveDistance &&
                Mathf.RoundToInt(step.x * 1000) == 0 && Mathf.RoundToInt(step.z * 1000) == 0;
        }
    }

    private sealed class DoorHit : MonoBehaviour
    {
        internal float Push;

        private void OnControllerColliderHit(ControllerColliderHit hit)
        {
            if (Move.y > 0 && hit.normal.x > 0 && hit.collider.GetComponentInParent<BigRotatingDoorInteractable>() == _door)
                Push = -_chef.Velocity.x;
        }
    }

    private static IEnumerable<Func<bool>> PressClosedDoor(string key)
    {
        var body = _chef.CharacterController;
        int push = 0, moved = 0;
        if (Cook)
        {
            var contact = body.gameObject.AddComponent<DoorHit>();
            var previous = body.bounds.center;
            try
            {
                Move = Vector2.up;
                _doorStep = () =>
                {
                    var current = body.bounds.center;
                    float travel = DoorFlat(current - previous).magnitude;
                    if (contact.Push > body.minMoveDistance && travel < body.minMoveDistance)
                    {
                        push = Mathf.RoundToInt(contact.Push * 1000);
                        moved = Mathf.RoundToInt(travel * 1000);
                        Move = Vector2.zero;
                    }
                    previous = current;
                    contact.Push = 0;
                };
                yield return Until("chef pushing against the closed leaf", () => push > 0, 5);
            }
            finally
            {
                _doorStep = null;
                Move = Vector2.zero;
                UnityEngine.Object.Destroy(contact);
            }
            yield return Until("chef released the walking axis", () =>
                DoorStill && DoorFlat(_chef.Velocity).magnitude < body.minMoveDistance, 5);
        }

        string gate = key + "-contact";
        yield return SeatGate(gate, Cook ? $"{DoorDepth}|{DoorAcross}" : "-");
        var at = Roles.Select(r => SeatData(r, gate)).Single(p => p != "-").Split('|');
        var owner = new Vector3(int.Parse(at[0], CultureInfo.InvariantCulture), 0, int.Parse(at[1], CultureInfo.InvariantCulture)) / 1000;
        yield return Until("replicated contact and idle axes", () =>
            DoorStill && DoorFlat(DoorOffset - owner).magnitude <= ContactTolerance, 5);
        Require(key + " closed door contact at rest", AtTarget(2) && AngleError < 1000 && CorrectHands && DoorStill);
        if (Cook)
        {
            // Non-convex MeshCollider. Raycast the actual panel at the capsule centre height.
            var panel = _door.GetComponent<MeshCollider>();
            Require("closed panel in front of the chef", panel.Raycast(new Ray(body.bounds.center, Vector3.left),
                out var hit, _chef.MaxGrabDistance));
            int radius = Mathf.RoundToInt(body.bounds.extents.x * 1000);
            int skin = Mathf.RoundToInt(body.skinWidth * 1000);
            int face = Mathf.RoundToInt((hit.point.x - DoorFrame.x) * 1000);
            int gap = DoorDepth - radius - face;
            int min = Mathf.RoundToInt(body.minMoveDistance * 1000);
            Log($"doorContact r={_seatRound} door={DoorId} depth={DoorDepth} across={DoorAcross} radius={radius} " +
                $"skin={skin} face={face} gap={gap} push={push} moved={moved} min={min} " +
                $"sync={Mathf.RoundToInt(ContactTolerance * 1000)} still={DoorStill}");
            Require("capsule against the panel", body.isGrounded && _chef.CanControlCharacter() &&
                Mathf.Abs(gap) <= skin + min);
        }
        yield return SeatGate(gate + "-visible");
    }

    private static IEnumerable<Func<bool>> BackFromDoor(string key)
    {
        // Restore the original approach (933 mm) before the moving-approach challenge.
        if (Cook)
        {
            Move = Vector2.down;
            yield return Until("backing away from the open door", () => DoorDepth >= 933, 5);
            Move = Vector2.zero;
        }
        yield return Until("replicated step back", () => DoorDepth >= 850 && DoorStill, 5);
        Require(key + " stepped back at rest", _door.IsFullyOpen && CorrectHands && DoorStill);
        yield return SeatGate(key + "-back");
    }

    private static IEnumerable<Func<bool>> WalkDoor(string key, bool exit)
    {
        string leg = key + (exit ? "-walk-out" : "-walk-in");
        var body = _chef.CharacterController;
        int side = key == "carry" ? 1 : -1;
        float width = 2 * Mathf.Abs(_door.transform.position.z - DoorFrame.z);
        float clear = width + body.bounds.extents.x;
        // One full leaf plus the chef's radius is 1.60 m here. Aim .20 m farther so even
        // the .15 m replication tolerance leaves the entire capsule clear on every peer.
        var goal = DoorSill;
        if (exit)
            goal.x += side * (clear + .20f);
        bool AtGoal() => DoorFlat(goal - body.bounds.center).magnitude < .15f && (!exit || side * DoorOffset.x > clear);
        yield return SeatGate(leg);
        if (Cook)
        {
            var previous = body.bounds.center;
            body.transform.rotation = Quaternion.LookRotation(Vector3.right * side);
            _chef.CameraPositionTransform.localEulerAngles = Vector3.zero;
            Physics.SyncTransforms();
            GameCamera.instance.HardsetPosition();
            bool swing = key == "swing";
            int steps = 0, zone = 0, stopped = 0, peakStep = 0;
            float peak = 0, farthest = 0, reverse = 0;
            float peakTime = 0, peakAngle = 0, peakTarget = 0;
            var peakFrom = previous;
            var peakTo = previous;
            float sill = DoorFrame.x;
            bool done = false;
            try
            {
                _doorStep = () =>
                {
                    if (done)
                        return;
                    var current = body.bounds.center;
                    float distance = Vector3.Distance(current, previous);
                    if (distance > peak)
                    {
                        peak = distance;
                        if (swing)
                        {
                            peakStep = steps;
                            peakTime = Now;
                            peakFrom = previous;
                            peakTo = current;
                            peakAngle = Mathf.DeltaAngle(0, _door.transform.localEulerAngles.z);
                            peakTarget = TargetAngle;
                        }
                    }
                    // Measure the step just driven by the previous axis. For the uninterrupted westbound
                    // run, count only forward input from the sill to one leaf width beyond it.
                    float depth = sill - previous.x;
                    if (swing && Move.y > 0 && depth >= 0 && depth < width)
                    {
                        zone++;
                        if (Mathf.Abs(current.x - previous.x) < body.minMoveDistance)
                            stopped++;
                        farthest = Mathf.Max(farthest, depth);
                        reverse = Mathf.Max(reverse, farthest - (sill - current.x));
                    }
                    previous = current;
                    var delta = DoorFlat(goal - current);
                    var speed = DoorFlat(_chef.Velocity);
                    // A closing leaf caused a .475 m step. Finish this run before judging continuity
                    // so we can distinguish a shove from a chef pinned inside the frame.
                    done = !_chef.CanControlCharacter() || (!swing && peak > .17f) ||
                        (delta.magnitude < .075f && speed.magnitude < .009f && body.isGrounded);
                    // Coast on alternate approach ticks so the ghost can react before the capsule
                    // reaches the sill. Apply the stock drag estimate from CardsPhysical to stop.
                    if (done || (!exit && steps % 2 != 0))
                        Move = Vector2.zero;
                    else
                    {
                        var move = delta - speed * (_chef.Drag / Mathf.Max(.01f, 1 - _chef.Drag));
                        var heading = move.normalized;
                        Move = move.magnitude < .03f ? Vector2.zero :
                            new Vector2(Vector3.Dot(heading, body.transform.right), Vector3.Dot(heading, body.transform.forward));
                    }
                    steps++;
                };
                // Release the axis and report the measurements even when the door pins the chef.
                float deadline = Now + 6;
                yield return Until(leg + " under chef input", () => done || Now >= deadline);
            }
            finally
            {
                _doorStep = null;
                Move = Vector2.zero;
            }
            yield return Delay(.10f);
            int reverseMm = Mathf.RoundToInt(reverse * 1000);
            if (swing)
            {
                Log($"swingPeak r={_seatRound} from={peakFrom:F4} to={peakTo:F4} step={peakStep} at={peakTime:F3} " +
                    $"distance={peak:F4} angle={peakAngle:F2} target={peakTarget:F2} end={body.bounds.center:F4}");
                Log($"doorSwingWalk r={_seatRound} steps={steps} zone={zone} stopped={stopped} " +
                    $"reverseMm={reverseMm} peakMm={Mathf.RoundToInt(peak * 1000)}");
            }
            Require(leg + " continuous native movement", done && steps > 1 && peak <= .17f &&
                (!swing || zone > 0 && stopped == 0 && reverseMm == 0) &&
                body.isGrounded && _chef.CanControlCharacter() && AtGoal());
        }
        yield return SeatGate(leg + "-stopped");
        yield return Until(leg + " replicated", AtGoal, 5);
        yield return SeatGate(leg + "-visible");
    }
}
