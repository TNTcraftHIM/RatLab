using System;
using System.Collections.Generic;
using UnityEngine;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    private enum Lane { Doors, Dining, Hatch, West, South }
    private static Lane _lane;
    private static Vector3[] _comboPath;
    private static int _underShelves;

    private static Func<bool> DrivePassage(Lane lane, float seconds, params Vector3[] path)
    {
        var body = Driver.CharacterController;
        _lane = lane;
        _comboPath = path;
        _arrived = false;
        _leg = 1;
        _crossings = _samples = _underShelves = 0;
        _walkError = null;
        _walkInput = Vector2.zero;
        _distance = _peak = _screenCross = 0;
        _previous = body.bounds.center;
        _low = _high = body.bounds.min.y;
        _driving = true;
        return Until($"native {(IsChef ? "chef" : "mouse")} walk {lane}", () =>
            _walkError == null ? !_driving : throw new InvalidOperationException(_walkError), seconds);
    }

    private static IEnumerable<Func<bool>> WalkCombo()
    {
        static Vector3 P(float x, float z) => new(x, 0, z);
        var office = P(-9, -5.55f);
        var storage = P(-3.6f, -16);
        var path = Annex switch
        {
            1 or 6 => new[] { office, P(-9, -9.2f), P(-8.55f, -9.2f), P(-8.55f, -16), storage },
            2 => new[] { office, P(-9, -14), P(-7.5f, -14), P(-7.5f, -16), storage },
            3 => new[] { office, P(-9, -16), storage },
            4 => new[] { office, P(-9, -12.70f), P(-7.85f, -12.70f), P(-7.85f, -16), storage },
            5 => new[] { office, P(-9, -10.55f), P(-10.90f, -10.55f), P(-10.90f, -15.75f),
                P(-9, -15.75f), P(-9, -16), storage },
            _ => throw new InvalidOperationException($"Unknown passage room {Annex}.")
        };
        if (Annex == 3)
        {
            foreach (var (shelf, z) in new[] { (2, -11.02f), (9, -13.42f) })
            {
                var from = new Vector3(-9, .10f, z);
                Require(Physics.Raycast(from, Vector3.up, out var hit, .30f, Physics.DefaultRaycastLayers,
                    QueryTriggerInteraction.Ignore) && hit.transform.root.name == "RatLab · Annex" &&
                    hit.collider.name == $"RatLab · stellingkast ({shelf})" && Mathf.Abs(hit.point.y - .3233f) < .01f,
                    $"sorting room rack {shelf} has a clear mouse-height passage");
            }
        }
        if (!IsChef)
            Rat.TeleportTo(office + Vector3.up * .125f, Quaternion.LookRotation(Vector3.back));
        yield return Until("both see passage starting point", () =>
            FlatDistance(Rat.CharacterController.transform.position, office) < .18f &&
            (IsChef || Rat.CanControlCharacter() && Rat.CharacterController.isGrounded), 12);
        yield return Gate("walk-start");
        if (!IsChef)
        {
            yield return DrivePassage(Lane.Doors, 45, path);
            Require(_arrived && _crossings == 2 && _samples > 300 && _distance > 13.5f &&
                _peak < .16f && _high - _low < .12f, "continuous mouse walk across both doors");
            if (Annex == 3)
            {
                Require(_underShelves == 3, "mouse passed under the two sorting room shelves");
                Log("COMBO_UNDER racks=2");
            }
            Log($"COMBO_WALK gates={_crossings} distance={_distance:F3} steps={_samples} peak={_peak:F4} feet={_low:F4}..{_high:F4}");
        }
        yield return Until("both see storage exit", () => FlatDistance(Rat.CharacterController.transform.position, storage) < .20f, 55);
        Log($"COMBO_END at={Position(Rat.CharacterController.transform.position)}");
        yield return Gate("walk-end");
        if (Annex == 6)
            foreach (var wait in WalkPantry(path))
                yield return wait;
    }

    private static void AdvancePassage()
    {
        var actor = Driver;
        var body = actor.CharacterController;
        if (!actor.IsOwner || !actor.IsControlled || !actor.CanControlCharacter() || actor.IsStuck || Rat.IsStunnedOrDead() ||
            Rat.IsHeldByChef || !Active || !(bool)Rooms("RoomsPlugin", "Released"))
            throw new InvalidOperationException("Lost control during passage walk.");
        var point = body.bounds.center;
        _samples++;
        _distance += FlatDistance(point, _previous);
        _peak = Mathf.Max(_peak, Vector3.Distance(point, _previous));
        _low = Mathf.Min(_low, body.bounds.min.y);
        _high = Mathf.Max(_high, body.bounds.min.y);
        // 原厨房门槛上厨师的脚底可到 0.119 米，保留 0.12 米的全程起伏限制。
        float ceiling = ReorderCase && IsChef ? .14f : .12f;
        if (_peak > .16f || _low < -.06f || _high > ceiling)
            throw new InvalidOperationException($"Lost floor contact {point:F3} {_low:F3}..{_high:F3} step={_peak:F4}");
        if (_lane == Lane.West || _lane == Lane.South)
            TrackReorderCrossing(point);
        if (_lane == Lane.Dining && (_previous.z < 2.39f) != (point.z < 2.39f))
        {
            var cross = Vector3.Lerp(_previous, point, (2.39f - _previous.z) / (point.z - _previous.z));
            Require(_crossings == 0 && point.z > _previous.z && body.isGrounded && body.bounds.max.y < .31f &&
                Mathf.Abs(cross.x - _screenX) < .075f, "controlled mouse crossed the requested dining opening");
            _crossings++;
            _screenCross = cross.x;
        }
        if (_lane == Lane.Hatch && (_previous.x < -6) != (point.x < -6))
        {
            var cross = Vector3.Lerp(_previous, point, (-6 - _previous.x) / (point.x - _previous.x));
            Require(_crossings == 0 && (point.x > _previous.x) == (_comboPath[1].x > -6) &&
                body.isGrounded && body.bounds.max.y < .31f && Mathf.Abs(cross.z + 9.60f) < .075f,
                "controlled mouse crossed the pantry hatch at floor level");
            _crossings++;
            _hatchCross = cross.z;
        }
        if (Annex == 3 && body.isGrounded && body.bounds.max.y < .31f && Mathf.Abs(point.x + 9) < .15f)
        {
            if (Mathf.Abs(point.z + 11.02f) < .1f)
                _underShelves |= 1;
            if (Mathf.Abs(point.z + 13.42f) < .1f)
                _underShelves |= 2;
        }
        if (_previous.z >= -7 && point.z < -7 && Mathf.Abs(point.x + 9) < .22f)
        {
            Require(_crossings == 0, "first crossing at office door");
            _crossings++;
        }
        if (_previous.x < -6 && point.x >= -6 && Mathf.Abs(point.z + 16) < .22f)
        {
            Require(_crossings == 1, "second crossing at storage door");
            _crossings++;
        }
        _previous = point;
        var delta = Flat(_comboPath[_leg] - point);
        var speed = Flat(IsChef ? Chef.Velocity : Rat.Velocity);
        if (delta.magnitude < .08f && speed.magnitude < .012f && body.isGrounded)
        {
            _walkInput = Vector2.zero;
            if (++_leg == _comboPath.Length)
            {
                _arrived = true;
                _driving = false;
            }
            return;
        }
        float drag = IsChef ? Chef.Drag : Rat.Movement.Drag;
        var move = delta - speed * (drag / Mathf.Max(.01f, 1 - drag));
        var heading = move.normalized;
        var view = IsChef ? body.transform : GameCamera.instance.transform;
        _walkInput = move.magnitude < .03f ? Vector2.zero :
            new Vector2(Vector3.Dot(heading, Flat(view.right).normalized), Vector3.Dot(heading, Flat(view.forward).normalized));
    }

    private static IEnumerable<Func<bool>> RingCombo()
    {
        var goal = GameGoal.RingBell;
        var expected = ComboPoint(1);
        int count = GameDifficultySettings.Current.BellRingAmount;
        if (!IsChef)
        {
            // 主表第 68 行的服务铃在厨房 7 号台面，沿用同站的原版练习落脚方向。
            Require(ComboSite(1) == 7 && count > 0, "native bell is on the kitchen counter");
            var stand = expected + Vector3.right * .245f + Vector3.up * .125f;
            Rat.TeleportTo(stand, Quaternion.LookRotation(Vector3.left + Vector3.down * .3f));
            GameCamera.instance.HardsetPosition();
            yield return Delay(.55f);
            Require(Rat.CharacterController.isGrounded && FlatDistance(Rat.CharacterController.transform.position, stand) < .15f &&
                Vector3.Distance(Rat.CharacterController.transform.position, expected) < .44f, "rat beside Advanced bell");
            for (int i = 0; i < count; i++)
            {
                yield return Until("combo bell cooldown", () => _bell.CanBeInteractedBy(Rat), 8);
                _bell.StartInteract(Rat);
                yield return Until("combo native ring count", () => _bell.RingTimesVar.Value == i + 1, 8);
            }
        }
        yield return Until("combo bell scored once", () => Game.GoalCompleted(goal) && _bell.RingTimesVar.Value == count &&
            Points() == 1 && Game.RestaurantRatingVar.Value == 3, 50);
        Require(Vector3.Distance(_bell.transform.position, expected) < .012f && (!Host || _bell.CompletedBy == Rat) &&
            Game.CurrentGameResult.Value == GameResult.None && Game.GoalCountVar.Value == 4 &&
            Game.ChosenGoals.Count == 5 && !Game.GetCurrentGoals().Contains(goal) && Rooms("RoomStations", "Bell") == null,
            "native bell scored once without moving into the shortcut");
        Log($"COMBO_SCORE bell={Position(expected)} rings={count} points=1 remaining=3 cards=5");
    }
}
