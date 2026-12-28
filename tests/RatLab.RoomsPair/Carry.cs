using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    private static Vector3[] _route;
    private static Vector3 _heading, _lastBody;
    private static int _segment, _ticks;
    private static float _travel, _step;
    private static bool _carrying;
    private static Func<Vector3> _aim;
    private static Interactable _target;
    private static string _inputError;
    private static Vector3 Kitchen(float x, float z) => new(40 + x, 1, 35 + z);
    private static int Mm(float distance) => Mathf.RoundToInt(distance * 1000);
    private static PlayerController Driver => IsChef ? Chef : Rat;
    private static Transform Eye => IsChef ? Chef.CameraPositionTransform : Rat.FirstPersonCameraPosition;
    private static bool Gripped => Chef.HeldRat == Rat && Rat.IsHeldByChef &&
        Rat.HeldByVar.Value.TryGet(out ChefController chef, Net) && chef == Chef;

    // Batch mode does not reliably lock the system cursor. Use the game's controller look path only while aiming.
    [HarmonyPostfix, HarmonyPatch(typeof(InputController), nameof(InputController.CurrentSchemeIsController), MethodType.Getter)]
    private static void CaptureController(ref bool __result)
    {
        if (!_stopped && _aim != null)
            __result = true;
    }

    private static Vector2 CaptureLook()
    {
        if (_stopped || _aim == null)
            return Vector2.zero;
        var settings = GameSettings.Current;
        float sensitivity = GameCamera.instance.FirstPersonSensitivity * settings.CurrentCamSettings.Sensitivity;
        bool invert = IsChef ? settings.CurrentCamSettings.InvertY : settings.KeyboardMouseCameraSettings.InvertY;
        var eye = Eye;
        var wanted = Quaternion.LookRotation(_aim() - eye.position).eulerAngles;
        var angles = eye.eulerAngles;
        float yaw = Mathf.DeltaAngle(angles.y, wanted.y);
        float pitch = Mathf.DeltaAngle(angles.x, wanted.x);
        return new Vector2(Mathf.Clamp(yaw, -22, 22), Mathf.Clamp(pitch, -16, 16) * (invert ? 1 : -1)) /
            Mathf.Max(.0001f, sensitivity);
    }

    // LocalPair supplies only the Use key edge. The original camera query must select this exact object first.
    private static bool CaptureUse()
    {
        if (_stopped || !_target)
            return false;
        var player = Driver;
        if (!player.IsOwner || !player.CanControlCharacter() ||
            !player.PossibleInteractables.Contains(_target) || !_target.CanBeInteractedBy(player))
            return false;
        _target = null;
        return true;
    }

    private static IEnumerable<Func<bool>> UseSelected(string name, Interactable target, Func<Vector3> aim)
    {
        Require(target && target.InteractionKey == InteractionKey.Use && Driver.IsOwner && Driver.IsControlled &&
            Driver.CanControlCharacter() && Game.GetControlledPlayerController() == Driver, "controlled input " + name);
        _aim = aim;
        int ticks = 0;
        yield return Until("aim at " + name, () =>
        {
            if (++ticks % 24 == 0)
                Log($"aim={name} eye={Eye.position:F3} direction={Eye.forward:F3} target={aim():F3} choices={Driver.PossibleInteractables.Count}");
            return Vector3.Angle(Eye.forward, aim() - Eye.position) < 4 && Driver.PossibleInteractables.Contains(target);
        }, 10);
        _target = target;
        yield return Until("native Use " + name, () => !_target, 4);
        Log($"INPUT use={name} owner={Driver.OwnerClientId} target={target.NetworkObjectId} ticks={ticks}");
        _aim = null;
    }

    private static void DriveCapture()
    {
        try
        {
            var body = Driver.CharacterController;
            if (!Driver.IsOwner || !Driver.CanControlCharacter() || !Active || !Playing() ||
                (_carrying ? !Gripped : Rat.IsHeldByChef) || Rat.IsStunnedOrDead() || (!IsChef && Rat.IsStuck))
                throw new InvalidOperationException("lost movement control or grip");
            var p = body.bounds.center;
            float step = Vector3.Distance(p, _lastBody);
            float feet = body.bounds.min.y;
            if (step > .18f || feet < .92f || feet > 1.13f)
                throw new InvalidOperationException($"body left floor at {p:F3} step={step:F3} feet={feet:F3}");
            _travel += FlatDistance(p, _lastBody);
            _step = Mathf.Max(_step, step);
            _lastBody = p;
            var delta = Flat(_route[_segment] - p);
            var speed = Flat(IsChef ? Chef.Velocity : Rat.Velocity);
            _walkInput = Vector2.zero;
            if (++_ticks % 100 == 0)
                Log($"leg={_segment} body={p:F3} goal={_route[_segment]:F3} velocity={speed:F3}");
            if (delta.magnitude < .065f && speed.magnitude < .008f && body.isGrounded)
            {
                if (++_segment == _route.Length)
                {
                    _route = null;
                    _aim = null;
                }
                else
                    _heading = Flat(_route[_segment] - _route[_segment - 1]).normalized;
                return;
            }
            if (IsChef && Vector3.Angle(Eye.forward, _heading) > 2)
                return;
            float drag = IsChef ? Chef.Drag : Rat.Movement.Drag;
            var move = delta - speed * (drag / Mathf.Max(.01f, 1 - drag));
            if (move.magnitude < .026f)
                return;
            var view = IsChef ? body.transform : GameCamera.instance.transform;
            _walkInput = new Vector2(Vector3.Dot(move.normalized, Flat(view.right).normalized),
                Vector3.Dot(move.normalized, Flat(view.forward).normalized));
        }
        catch (Exception ex)
        {
            _inputError = ex.ToString();
            _walkInput = Vector2.zero;
            _aim = null;
            _route = null;
        }
    }

    // Every point is reached by game input, including the narrow east-kitchen aisle to the original cage.
    private static Vector3[] Delivery()
    {
        if (Layout == 3)
            return new[] { Kitchen(10.55f, 19), Kitchen(6.62f, 19), Kitchen(6.62f, 21) };
        var path = new List<Vector3> { Kitchen(13, 12.1f) };
        if (Layout == 4)
            path.AddRange(new[] { Kitchen(13, 13), Kitchen(3, 13) });
        else
            path.AddRange(new[] { Kitchen(13, 7), Kitchen(5.5f, 7), Kitchen(5.5f, 8.6f), Kitchen(3, 8.6f) });
        path.AddRange(new[]{ Kitchen(3,17.95f), Kitchen(5.65f,17.95f), Kitchen(5.65f,19), Kitchen(10.5f,19),
            Kitchen(10.5f,17.4f), Kitchen(13,17.4f), Kitchen(13,19.15f), Kitchen(13.73f,19.15f),
            Kitchen(13.73f,22.15f), Kitchen(12.82f,22.15f), Kitchen(12.82f,23.2f) });
        return path.ToArray();
    }

    private static Vector3[] Crossings() => Layout switch
    {
        3 => new[] { Kitchen(8, 19) },
        4 => new[] { Kitchen(8, 13), Kitchen(3, 16), Kitchen(8, 19) },
        _ => new[] { Kitchen(13, 10), Kitchen(8, 7), Kitchen(3, 16), Kitchen(8, 19) }
    };

    private static IEnumerable<Func<bool>> Walk(string id, bool chef, params Vector3[] path)
    {
        bool owner = IsChef == chef, carry = id == "delivery";
        var body = (chef ? (PlayerController)Chef : Rat).CharacterController;
        var gates = carry ? Crossings() : Array.Empty<Vector3>();
        _inputError = null;
        int seen = 0, crosses = 0, follows = 0;
        float observed = 0, largest = 0, peakLag = 0;
        yield return Gate("path-" + id);
        var last = body.transform.position;
        if (owner)
        {
            _lastBody = body.bounds.center;
            _segment = _ticks = 0;
            _travel = _step = 0;
            _carrying = carry || id == "release";
            _heading = Flat(path[0] - last).normalized;
            if (chef)
                _aim = () => Eye.position + _heading;
            _route = path;
        }
        yield return Until("walk " + id, () =>
        {
            if (_inputError != null)
                throw new InvalidOperationException(_inputError);
            var current = body.transform.position;
            seen++;
            float step = FlatDistance(current, last);
            observed += step;
            largest = Mathf.Max(largest, step);
            if (carry)
            {
                if (!Gripped || Game.CurrentGameState.Value != GameState.InGame || Rat.IsInCage())
                    throw new InvalidOperationException("lost grip while crossing a doorway");
                float lag = Vector3.Distance(Rat.CharacterController.transform.position, Chef.RatHoldTransform.position);
                peakLag = Mathf.Max(peakLag, lag);
                if (lag < .65f)
                    follows++;
                if (crosses < gates.Length)
                {
                    var gate = gates[crosses];
                    bool horizontal = gate.x == 48;
                    float start = horizontal ? last.x - gate.x : last.z - gate.z;
                    float end = horizontal ? current.x - gate.x : current.z - gate.z;
                    if ((start < 0) != (end < 0))
                    {
                        var at = Vector3.Lerp(last, current, start / (start - end));
                        if (FlatDistance(at, gate) < .25f)
                            crosses++;
                    }
                }
            }
            last = current;
            return (!owner || _route == null) && FlatDistance(current, path[path.Length - 1]) < .17f;
        }, 70);
        yield return Gate("arrived-" + id);
        Require(seen > 2 && observed > .4f && largest < 1.6f && crosses == gates.Length &&
            (!carry || (follows * 2 >= seen && !Rat.IsStuck && peakLag < 2.5f)) &&
            (!owner || (_ticks >= 5 && _travel > .45f && _step < .18f && body.isGrounded)),
            "continuous movement " + id);
        Log($"PATH id={id} owner={owner} seen={seen} mm={Mm(observed)} max={Mm(largest)} gates={crosses} near={follows} lag={Mm(peakLag)} ticks={(owner ? _ticks : 0)} step={(owner ? Mm(_step) : 0)}");
    }
}
