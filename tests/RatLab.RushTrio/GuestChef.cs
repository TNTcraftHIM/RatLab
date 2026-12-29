using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    private static bool OtherHeld => Holding(_shell) && !_actor.IsHeldByChef;
    private static int _delayed, _resumed;
    private static double _firstStamp;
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

    // Hold back the actual second decoded effect, then replace the passenger within its lifetime.
    private static IEnumerable<Func<bool>> GuestSwap(RatPickupInteractable fighterGrip, RatPickupInteractable otherGrip)
    {
        _watched = null;
        yield return Gate("guest-swap-ready");
        var before = Body(_chef);
        float beforeEye = CameraYaw;
        if (Fighter)
            _f = Time.frameCount + 1;
        if (Cook)
        {
            yield return Until("second genuine cast buffered", () => _savedPull != null, 4);
            Require("pending effect was valid while held", Held && _delayed == 1 && _played == 2 &&
                _received == 2 && Applied == _firstStamp && fighterGrip.CanBeInteractedBy(_chef));
            fighterGrip.StartInteract(_chef);
            yield return Until("guest dropped fighter", () => !_actor.IsHeldByChef && !_chef.HeldRat);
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
        yield return Until("replacement visible", () => OtherHeld && Receipt(2) && (!Fighter || _taunts == 4 && Struggle == 0), 4);
        yield return Gate("guest-other-held");
        yield return Delay(.78f);
        float drift = Vector3.Distance(before, Body(_chef));
        float heading = Cook ? Mathf.Abs(Mathf.DeltaAngle(beforeEye, CameraYaw)) : 0;
        Log($"guestQuiet drift={drift:F6} heading={heading:F4} held={OtherHeld} delayed={_delayed} resumed={_resumed}");
        Require("replacement passenger causes no motion", OtherHeld && !_badPacket && Receipt(2) &&
            drift < .012f && heading < .45f && (!Cook || Applied == _firstStamp && otherGrip.CanBeInteractedBy(_chef)) &&
            _delayed == (Cook ? 1 : 0) && _resumed == _delayed && _savedPull == null);
        yield return Gate("guest-swap-checked");
    }
}
