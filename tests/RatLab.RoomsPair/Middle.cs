using System;
using System.Collections.Generic;
using UnityEngine;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    private static Vector2 _walkInput;
    private static bool _driving, _arrived;
    private static int _leg, _samples, _crossings;
    private static float _distance, _peak, _low, _high, _crossZ;
    private static Vector3 _previous;
    private static string _walkError;
    private static Vector3 Flat(Vector3 p) => new(p.x, 0, p.z);

    // A fixed tick supplies axes only. RatController moves its own body and writes the ordinary owner transform.
    private void FixedUpdate()
    {
        if (_route != null && !_stopped)
            DriveCapture();
        if (!_stopped && TickOpenKitchenWalk())
            return;
        if (!_stopped && TickGravityParkour())
            return;
        if (!_driving || _stopped)
            return;
        try
        {
            if (PlayerMaps)
            {
                TickPlayerMap();
                return;
            }
            if (Combo || Terrain)
            {
                AdvancePassage();
                return;
            }
            var rat = Rat;
            var body = rat.CharacterController;
            if (!rat.IsOwner || !rat.IsControlled || !rat.CanControlCharacter() || rat.IsStuck ||
                rat.IsStunnedOrDead() || rat.IsHeldByChef || !Active || !(bool)Rooms("BranchRound", "Live"))
                throw new InvalidOperationException("Rat lost control during the kitchen walk.");
            var current = body.bounds.center;
            float step = Vector3.Distance(current, _previous);
            _peak = Mathf.Max(_peak, step);
            _low = Mathf.Min(_low, body.bounds.min.y);
            _high = Mathf.Max(_high, body.bounds.min.y);
            _distance += FlatDistance(current, _previous);
            if (step > .18f || _low < .94f || _high > 1.12f)
                throw new InvalidOperationException($"Non-walking motion at {current:F3}, step={step:F3}, feet={_low:F3}..{_high:F3}.");
            if ((_previous.x < 48) != (current.x < 48))
            {
                var cross = Vector3.Lerp(_previous, current, (48 - _previous.x) / (current.x - _previous.x));
                if (_leg != 1 || current.x <= _previous.x || Mathf.Abs(cross.z - 48) > (Layout == 5 ? .067f : .22f))
                    throw new InvalidOperationException($"Wrong doorway crossing at {cross:F3}.");
                _crossings++;
                _crossZ = cross.z;
            }
            _previous = current;
            _samples++;
            var delta = Flat((_leg == 0 ? West : East) - current);
            var speed = Flat(rat.Velocity);
            if (delta.magnitude < .10f && speed.magnitude < .012f && body.isGrounded)
            {
                _walkInput = Vector2.zero;
                if (_leg == 0)
                    _leg = 1;
                else
                {
                    _arrived = true;
                    _driving = false;
                }
                return;
            }
            float drag = rat.Movement.Drag;
            var move = delta - speed * (drag / Mathf.Max(.01f, 1 - drag));
            var heading = move.normalized;
            var view = GameCamera.instance.transform;
            _walkInput = move.magnitude < .03f ? Vector2.zero :
                new Vector2(Vector3.Dot(heading, Flat(view.right).normalized), Vector3.Dot(heading, Flat(view.forward).normalized));
        }
        catch (Exception error)
        {
            _driving = false;
            _tableJump = false;
            _walkInput = Vector2.zero;
            _walkError = error.ToString();
        }
    }

    private static IEnumerable<Func<bool>> WalkMiddle()
    {
        var body = Rat.CharacterController;
        yield return Until("settled mouse on starting floor", () => FlatDistance(body.transform.position, RatOrigin) < .25f &&
            (IsChef || (Rat.CanControlCharacter() && body.isGrounded)), 12);
        float startX = body.transform.position.x;
        _arrived = _driving = false;
        _samples = _crossings = _leg = 0;
        _walkError = null;
        _walkInput = Vector2.zero;
        _peak = _distance = _crossZ = 0;
        yield return Gate("middle-ready");
        if (!IsChef)
        {
            _previous = body.bounds.center;
            _low = _high = body.bounds.min.y;
            _driving = true;
        }
        var last = body.transform.position;
        int observations = 0, near = 0;
        float largest = 0;
        yield return Until("owner walks west to east through kitchen 5", () =>
        {
            if (_walkError != null)
                throw new InvalidOperationException(_walkError);
            var current = body.transform.position;
            observations++;
            largest = Mathf.Max(largest, FlatDistance(current, last));
            if (Mathf.Abs(current.x - 48) < .60f && Mathf.Abs(current.z - 48) < .28f)
                near++;
            last = current;
            return (IsChef || _arrived) && FlatDistance(current, East) < .18f;
        }, 30);
        Require(observations >= 8 && startX < 43.25f && last.x > 52.8f && near > 0 && largest < 1.5f &&
            Points() == 0 && Game.RestaurantRatingVar.Value == 2, "observed continuous middle crossing before scoring");
        Log($"TRACK owner={!IsChef} startX={Mathf.RoundToInt(startX * 1000)} endX={Mathf.RoundToInt(last.x * 1000)} " +
            $"endZ={Mathf.RoundToInt(last.z * 1000)} seen={observations} near={near} largest={Mathf.RoundToInt(largest * 1000)}");
        if (!IsChef)
        {
            Require(_leg == 1 && _crossings == 1 && _samples >= 56 && _distance is > 11f and < 14f &&
                _peak <= .18f && _walkInput == Vector2.zero && body.isGrounded, "fixed-tick center crossing without position resets");
            Log($"WALK door=5 direction=east crossings={_crossings} z={Mathf.RoundToInt(_crossZ * 1000)} " +
                $"steps={_samples} distance={Mathf.RoundToInt(_distance * 1000)} peak={Mathf.RoundToInt(_peak * 1000)} " +
                $"low={Mathf.RoundToInt(_low * 1000)} high={Mathf.RoundToInt(_high * 1000)}");
        }
        yield return Gate("middle-complete");
    }
}
