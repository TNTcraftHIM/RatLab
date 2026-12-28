using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    private static bool OtherHeld => _chef && _shell && _chef.HeldRat == _shell && _shell.IsHeldByChef &&
        !_actor.IsHeldByChef && _shell.HeldByVar.Value.TryGet(out ChefController holder) && holder == _chef;
    private static int _received, _delayed, _resumed;
    private static double _firstStamp, _wireStamp = -1;
    private static float _wireSign;
    private static object _savedPull;
    private static MethodInfo _apply;
    private static bool _resuming;
    private static double Applied => (double)Read(Advanced("Tug"), "_last");

    // Neither the transport nor the serializer is modified. Temporarily postpone only
    // the second effect on the receiving chef, after its real message has been decoded.
    private static void InstallPostponement(Harmony harmony)
    {
        _apply = AccessTools.Method(Advanced("Tug"), "Apply");
        harmony.Patch(_apply, prefix: new HarmonyMethod(typeof(TrioProbe), nameof(PostponeSecond)));
    }

    private static bool PostponeSecond(object cast)
    {
        if (!Cook || _received != 2 || !IsPull(cast))
            return true;
        if (_resuming)
        {
            _badPacket |= !OtherHeld || !_savedPull.Equals(cast);
            ++_resumed;
            return true;
        }
        _badPacket |= _savedPull != null || !Held || _wireStamp != (double)Read(cast, "Start");
        _savedPull = cast;
        ++_delayed;
        return false;
    }

    private static void GuestEmit(object cast, ulong? recipient)
    {
        if (Read(cast, "Kind").ToString() != "Rush")
            return;
        ulong actor = (ulong)Read(cast, "Actor");
        double stamp = (double)Read(cast, "Start");
        float x = (float)Read(cast, "X"), y = (float)Read(cast, "Y"), z = (float)Read(cast, "Z");
        _balance += (int)x;
        _badPacket |= !IsPull(cast) || !Host || !Held || _chef.OwnerClientId == 0 ||
            recipient != _chef.OwnerClientId || actor != _actor.NetworkObjectId || stamp != Net.ServerTime.Time || Mathf.Abs(_balance) > 2 ||
            stamp < _lastPull + .2 - 1e-9 || x is not (-1 or 1) || y != 0 || z != 0;
        _lastPull = stamp;
        Log($"guestEmit count={++_issued} recipient={recipient} actor={actor} x={x} y={y} z={z} start={stamp:R} held={Held}");
    }

    private static void ReadGuestPull(ulong sender, ulong actor, double stamp, float x, float y, float z)
    {
        _badPacket |= !Cook || Host || sender != 0 || !Held || actor != _actor.NetworkObjectId ||
            x is not (-1 or 1) || y != 0 || z != 0 || stamp < _wireStamp + .2 - 1e-9;
        _wireStamp = stamp;
        _wireSign = x;
        if (++_received == 1)
        {
            _firstStamp = stamp;
            _firstSign = x;
        }
        Log($"guestWire bytes=40 kind=13 phase=4 count={_received} sender={sender} recipient={Net.LocalClientId} actor={actor} x={x} y={y} z={z} start={stamp:R} held={Held}");
    }

    private static void GuestPlay(object cast)
    {
        if (Read(cast, "Kind").ToString() != "Rush")
            return;
        ++_played;
        _badPacket |= !IsPull(cast) || !Cook || Host || !Held || _received != _played ||
            _wireStamp != (double)Read(cast, "Start") || (ulong)Read(cast, "Actor") != _actor.NetworkObjectId ||
            (float)Read(cast, "X") != _wireSign || (float)Read(cast, "Y") != 0 || (float)Read(cast, "Z") != 0;
        Log($"guestPlay count={_played} local={Net.LocalClientId} start={_wireStamp:R}");
    }

    private static bool Receipt(int count) => (!Host || _issued == count && _aimed == (Strong ? 0 : count)) &&
        (!Cook || _received == count && _played == count) &&
        (!Strong || _taunts == count && Power == 100 - 5 * count);

    private static IEnumerable<Func<bool>> Pulse(int count)
    {
        if (Cook)
        {
            _initialFeet = Body(_chef);
            _right = ChefBody.right;
            _baseBody = ChefBody.eulerAngles.y;
            _baseHead = _chef.CameraPositionTransform.eulerAngles.y;
            _basePitch = _chef.CameraPositionTransform.localEulerAngles.x;
            _baseEye = CameraYaw;
        }
        Vector3 start = Body(_chef), right = ChefBody.right, forward = ChefBody.forward;
        _watchGrip = true;
        yield return Gate("guest-pulse-" + count);
        if (Strong)
            _f = Time.frameCount + 1;
        yield return Until("direct guest delivery " + count, () => Receipt(count), 4);
        yield return Gate("guest-billed-" + count);
        yield return Delay(.86f);
        CheckPullMeter("guest-" + count, 1, 100 - PullPrice * count);
        var movement = Body(_chef) - start;
        float side = Vector3.Dot(movement, right), along = Vector3.Dot(movement, forward);
        float retained = Cook ? _wireSign * Mathf.DeltaAngle(_baseEye, CameraYaw) : 0;
        Log($"guestPulse count={count} side={side:F5} y={movement.y:F5} forward={along:F5} energy={Power} wait={Wait:F3} held={Held} retained={retained:F3}");
        Require("guest signed displacement " + count, Held && !_badPacket && !_dropped && !_lostControl &&
            Mathf.Abs(side) is > .34f and < .41f && Mathf.Abs(along) < .065f &&
            Mathf.Abs(movement.y) < .005f && (!Cook || side * _wireSign > .355f && retained is > 9.5f and < 10.5f &&
                Applied == _wireStamp && _maxHeight < .005f && _maxPitch < .2f) &&
            Power == (Strong ? 100 - 5 * count : 0) && Wait == 0);
        if (Cook && count == 1)
        {
            Log($"guestMotion body={_peakBody:F3} head={_peakHead:F3} camera={_peakEye:F3} peak={_maxStep:F6} vertical={_maxHeight:F6} pitch={_maxPitch:F4} steps={_gripSteps}");
            Require("guest first person camera and physical steps", _gripSteps > 6 && _maxStep > 0 &&
                _maxStep <= 3.7f * _fixedDt * _drag + .0005f && _peakFirstHeight < .003f);
        }
        _watchGrip = false;
        yield return Gate("guest-observed-" + count);
        if (count == 1)
            foreach (var wait in CorrectHeading())
                yield return wait;
    }

    private static IEnumerable<Func<bool>> GuestHolder()
    {
        var strongGrip = _actor.GetComponentInChildren<RatPickupInteractable>();
        var otherGrip = _shell.GetComponentInChildren<RatPickupInteractable>();
        Require("non-host chef and two real rats", !Paired && _chef.OwnerClientId != 0 &&
            _chef.IsOwner == Cook && _chef.IsControlled == Cook && !_chef.IsBotVar.Value &&
            (Host ? Strong || Shell : true) && !_chef.HeldRat && !_actor.HeldObject);
        // The meal barrier precedes this empty-hand check. Wait for all three
        // checks before the guest's pickup RPC can change the host's grip.
        yield return Gate("guest-pickup-ready");
        if (Cook)
        {
            _chef.TeleportTo(ChefFloor(Lane + Vector3.right * 1.35f), Quaternion.identity);
            _chef.CameraPositionTransform.localEulerAngles = Vector3.zero;
            Physics.SyncTransforms();
            GameCamera.instance.HardsetPosition();
            Require("guest native pickup", strongGrip.CanBeInteractedBy(_chef));
            strongGrip.StartInteract(_chef);
        }
        yield return Until("guest grip visible", () => Held && strongGrip.CanDropVar.Value);
        yield return Delay(.32f);
        foreach (var wait in Pulse(1))
            yield return wait;

        // Delay just one received effect. Release and swap using the chef's original
        // interactions. A successful test must still be within the normal .4 s lifetime.
        yield return Gate("guest-swap-ready");
        var before = Body(_chef);
        float beforeEye = CameraYaw;
        if (Strong)
            _f = Time.frameCount + 1;
        if (Cook)
        {
            yield return Until("second genuine cast buffered", () => _savedPull != null, 4);
            Require("pending effect was valid while held", Held && _delayed == 1 && _played == 2 &&
                _received == 2 && Applied == _firstStamp && strongGrip.CanBeInteractedBy(_chef));
            strongGrip.StartInteract(_chef);
            yield return Until("guest dropped strongman", () => !_actor.IsHeldByChef && !_chef.HeldRat);
            Require("chef can change passengers", otherGrip.CanBeInteractedBy(_chef));
            otherGrip.StartInteract(_chef);
            yield return Until("different passenger in hand", () => OtherHeld);
            double age = Net.ServerTime.Time - _wireStamp;
            Log($"guestSwap messageActor={_actor.NetworkObjectId} heldActor={_chef.HeldRat.NetworkObjectId} age={age:F6} first={_firstStamp:R} delayed={_wireStamp:R}");
            Require("changed hands during packet lifetime", age is >= -.25 and < .4 && _wireStamp > _firstStamp &&
                OtherHeld && _chef.IsControlled && _chef.IsOwner);
            _resuming = true;
            try
            { _apply.Invoke(null, new[] { _savedPull }); }
            finally { _resuming = false; }
            Require("fresh wrong-passenger cast ignored", _resumed == 1 && Applied == _firstStamp && !_badPacket);
            _savedPull = null;
        }
        yield return Until("second cost and replacement visible", () => OtherHeld && Receipt(2), 4);
        yield return Gate("guest-other-held");
        if (Shell)
            _f = Time.frameCount + 1;
        yield return Until("ordinary rat taunts in hand", () => !Shell || _ordinaryTaunts == 1, 3);
        yield return Gate("guest-ordinary-taunted");
        yield return Delay(.78f);
        float drift = Vector3.Distance(before, Body(_chef));
        float heading = Cook ? Mathf.Abs(Mathf.DeltaAngle(beforeEye, CameraYaw)) : 0;
        Log($"guestQuiet drift={drift:F6} heading={heading:F4} energy={Power} held={OtherHeld} delayed={_delayed} resumed={_resumed}");
        Require("replacement and ordinary taunt cause no motion or extra debit", OtherHeld && !_badPacket &&
            Receipt(2) && Power == (Strong ? 90 : 0) && drift < .012f && heading < .45f &&
            (!Cook || Applied == _firstStamp && otherGrip.CanBeInteractedBy(_chef)));
        yield return Gate("guest-back");
        if (Cook)
        {
            otherGrip.StartInteract(_chef);
            yield return Until("guest hands empty", () => !_chef.HeldRat && !_shell.IsHeldByChef);
            Require("strongman available again", strongGrip.CanBeInteractedBy(_chef));
            strongGrip.StartInteract(_chef);
        }
        yield return Until("strongman reacquired", () => Held && !_shell.IsHeldByChef && strongGrip.CanDropVar.Value);
        yield return Delay(.2f);
        foreach (var wait in Pulse(3))
            yield return wait;
        if (Cook)
            strongGrip.StartInteract(_chef);
        yield return Until("guest released both", () => !_chef.HeldRat && !_actor.IsHeldByChef && !_shell.IsHeldByChef);
        yield return Gate("guest-final");
        Log($"guestRoute issued={_issued} wire={_received} played={_played} delayed={_delayed} resumed={_resumed} aimed={_aimed} native={_taunts} ordinary={_ordinaryTaunts} energy={Power} leaks={_leaks}");
        Require("guest route clean and ownership unchanged", Receipt(3) && !_badPacket && _leaks == 0 && _chefReady == (Host ? 1 : 0) &&
            _issued == (Host ? 3 : 0) && _received == (Cook ? 3 : 0) && _played == _received &&
            _delayed == (Cook ? 1 : 0) && _resumed == _delayed && _savedPull == null &&
            _ordinaryTaunts == (Shell ? 1 : 0) && _taunts == (Strong ? 3 : 0) && _charges == 0 && _tosses == 0 &&
            Owns(_chef) && Owns(_actor) && Owns(_shell) && Epoch == _epoch && Fresh &&
            (Host ? _frames == 0 : _frames > 0) && Power == (Strong ? 85 : 0));
    }
}
