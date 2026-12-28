using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using HarmonyLib;
using UnityEngine;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    // Both players keep a different Practice.room before every round. Only the guest decoder is observed.
    private static readonly string[] PlayerMapNames = { "ScreenedHatch", "SplitDining" };
    private static string _wireHash, _localHash;
    private static int _wireCount, _wireCode;
    private static bool _tableJump, _jumpSent, _airborne;
    private static readonly Vector3 SpawnCell = new(39, 1, 49.8f);
    private static readonly Vector3 EastCell = new(53.4f, 1, 49.8f);
    private static readonly Vector3 BellCell = new(53.4f, 1, 53.4f);
    private static readonly Vector3 TablePoint = new(53.4f, 1.5102f, 54.18f);

    private static string MapHash(byte[] bytes)
    {
        using var sha = SHA256.Create();
        return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "");
    }

    private static void InstallPlayerMapProbe()
    {
        if (Host)
            return;
        var decode = AccessTools.Method(_rooms.GetType("RatLab.Rooms.RoomTemplates", true), "TryHostBytes");
        new Harmony("test.rooms17.offline").Patch(decode, postfix:
            new HarmonyMethod(AccessTools.Method(typeof(TrioProbe), nameof(ObservePlayerMap))));
    }

    private static void ObservePlayerMap(int __0, byte[] __1, bool __result)
    {
        ++_wireCount;
        _wireCode = __0;
        _wireHash = __result ? MapHash(__1) : null;
    }

    private static void PreparePlayerMap()
    {
        int local = Host ? _round - 1 : 2 - _round;
        _wireCount = _wireCode = 0;
        _wireHash = null;
        WriteGuestFixture(GuestInput(PlayerMapNames[local]));
        _localHash = MapHash(File.ReadAllBytes(GuestPath));
        Log($"PLAYER LOCAL file={PlayerMapNames[local]} sha256={_localHash}");
    }

    private static void VerifyPlayerBytes(int code)
    {
        if (Host)
        {
            Require(!File.Exists(GuestPath), "host removed its file before scene load");
            return;
        }
        Require(_wireCount == 1 && _wireCode == code && _wireHash != null && _wireHash != _localHash &&
            _localHash == MapHash(File.ReadAllBytes(GuestPath)), "guest decoded one foreign layout and kept its own file");
        Log($"PLAYER MEMORY code={code} decoded={_wireCount} sha256={_wireHash}");
    }

    private static void CheckPlayerFile()
    {
        Require(_wireCount == 1 && _localHash == MapHash(File.ReadAllBytes(GuestPath)), "guest file unchanged after return");
        Log($"PLAYER RETAINED sha256={_localHash}");
        ArchiveGuestFixture();
    }

    [HarmonyPostfix, HarmonyPatch(typeof(InputController), nameof(InputController.GetJumpStarted))]
    private static void PlayerJump(ref bool __result)
    {
        if (_tableJump && _driving && !_stopped)
        {
            __result = _jumpSent = true;
            _tableJump = false;
        }
    }

    // ScreenedHatch. A2 -> E2 via the B2-C2 door, turn north through E2-E1, then jump.
    private static void TickPlayerMap()
    {
        var rat = Rat;
        var cc = rat.CharacterController;
        var current = cc.bounds.center;
        _peak = Mathf.Max(_peak, Vector3.Distance(current, _previous));
        _low = Mathf.Min(_low, cc.bounds.min.y);
        _high = Mathf.Max(_high, cc.bounds.min.y);
        _distance += FlatDistance(current, _previous);
        _previous = current;
        _samples++;
        if (!rat.IsOwner || !rat.IsControlled || !rat.CanControlCharacter() || rat.IsStuck ||
            rat.IsStunnedOrDead() || rat.IsHeldByChef || rat.GetCurrentTeleport() || !Active ||
            !(bool)Rooms("RoomsPlugin", "Released") || _peak > .18f || _low < .94f || _high > 2.6f ||
            (!_jumpSent && _high > 1.12f))
            throw new InvalidOperationException($"Interrupted player walk at {current:F3} leg={_leg} peak={_peak:F3}");
        var target = _leg == 0 ? EastCell : _leg == 1 ? BellCell : TablePoint;
        var delta = Flat(target - current);
        var velocity = Flat(rat.Velocity);
        if (_leg == 2)
        {
            if (!_jumpSent && cc.isGrounded && current.z > BellCell.z + .10f)
                _tableJump = true;
            if (_jumpSent && !cc.isGrounded)
                _airborne = true;
            if (_airborne && cc.isGrounded && Mathf.Abs(cc.bounds.min.y - target.y) > .06f)
                throw new InvalidOperationException($"Missed the table at {current:F3}");
        }
        if (delta.magnitude < .055f && velocity.magnitude < .012f && cc.isGrounded && (_leg < 2 || _airborne))
        {
            _walkInput = Vector2.zero;
            if (++_leg == 3)
            {
                _arrived = true;
                _driving = false;
            }
            return;
        }
        float drag = rat.Movement.Drag;
        var move = delta - velocity * (cc.isGrounded ? drag / Mathf.Max(.01f, 1 - drag) : 3f);
        var view = GameCamera.instance.transform;
        _walkInput = move.magnitude < .03f ? Vector2.zero :
            new Vector2(Vector3.Dot(move.normalized, Flat(view.right).normalized),
                Vector3.Dot(move.normalized, Flat(view.forward).normalized));
    }

    private static IEnumerable<Func<bool>> WalkPlayerMap()
    {
        var rat = Rat;
        var cc = rat.CharacterController;
        yield return Until("rat at A2 nest", () => FlatDistance(cc.transform.position, SpawnCell) < .55f &&
            (IsChef || cc.isGrounded && rat.CanControlCharacter()), 8);
        _arrived = _driving = _jumpSent = _airborne = _tableJump = false;
        _walkError = null;
        _peak = _distance = 0;
        _leg = _samples = 0;
        _walkInput = Vector2.zero;
        yield return Gate("player-start");
        if (!IsChef)
        {
            _previous = cc.bounds.center;
            _low = _high = cc.bounds.min.y;
            _driving = true;
        }
        var last = cc.transform.position;
        int seen = 0, doors = 0;
        float largest = 0;
        yield return Until("walk A2 to E1 and jump onto bell table", () =>
        {
            if (_walkError != null)
                throw new InvalidOperationException(_walkError);
            var p = cc.transform.position;
            largest = Mathf.Max(largest, FlatDistance(p, last));
            if (Mathf.Abs(p.x - 44.4f) < .55f && Mathf.Abs(p.z - 49.8f) < .65f)
                doors |= 1;
            if (Mathf.Abs(p.z - 51.6f) < .55f && Mathf.Abs(p.x - 53.4f) < .65f)
                doors |= 2;
            seen++;
            last = p;
            return (IsChef || _arrived) && FlatDistance(p, TablePoint) < .15f;
        }, 40);
        Require(doors == 3 && seen > 30 && largest < 1.5f && Points() == 0 && _bell.RingTimesVar.Value == 0,
            "both doors and no premature bell");
        Log($"PLAYER TRACK owner={!IsChef} seen={seen} doors={doors} maxMm={Mathf.RoundToInt(largest * 1000)}");
        if (!IsChef)
        {
            yield return Delay(.25f);
            Require(_leg == 3 && _airborne && _jumpSent && _samples > 450 && _distance is > 18f and < 20.5f &&
                _high > 1.55f && _peak <= .18f && cc.isGrounded && Mathf.Abs(cc.bounds.min.y - TablePoint.y) < .055f &&
                FlatDistance(cc.bounds.center, TablePoint) < .09f, "walk and jump to the real bell table");
            var eye = rat.FirstPersonCameraPosition;
            foreach (var shape in _bell.GetComponentsInChildren<Collider>().Where(c => c.enabled))
            {
                eye.rotation = Quaternion.LookRotation(shape.bounds.center - eye.position);
                GameCamera.instance.HardsetPosition();
                yield return Delay(.2f);
                if (rat.PossibleInteractables.Contains(_bell))
                    break;
            }
            Require(rat.PossibleInteractables.Contains(_bell) && _bell.CanBeInteractedBy(rat),
                "native bell available from the walked landing");
            Log($"PLAYER WALK steps={_samples} distanceMm={Mathf.RoundToInt(_distance * 1000)} " +
                $"peakMm={Mathf.RoundToInt(_peak * 1000)} floorMm={Mathf.RoundToInt(cc.bounds.min.y * 1000)} jump=True selected=True");
        }
        yield return Gate("player-bell");
    }
}
