using System;
using System.Collections.Generic;
using UnityEngine;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    // Drop the fighter during pulse three. Only the native interaction changes the grip.
    private static IEnumerable<Func<bool>> DropDuringPull(RatPickupInteractable grip)
    {
        if (!Host)
            _watched = null;
        float heading = ChefBody.eulerAngles.y;
        yield return Gate("early-drop-ready");
        if (Fighter)
            _f = Time.frameCount + 1;
        if (Host)
        {
            float Turn() => _latestSign * Mathf.DeltaAngle(heading, ChefBody.eulerAngles.y);
            yield return Until("third pull turning the chef", () => _issued == 3 && _played == 3 && Turn() > 1f, 3);
            Require("turning chef can deliberately let go", Held && !_dropped && !_lostControl &&
                grip.CanBeInteractedBy(_chef) && _chef.CanControlCharacter());
            float start = Turn();
            Vector3 from = Body(_chef);
            _watched = null;
            grip.StartInteract(_chef);
            float immediate = Turn();
            Require("native mid-pulse release takes effect", !_chef.HeldRat && !_actor.IsHeldByChef);
            yield return Delay(.65f);
            float drift = Vector3.ProjectOnPlane(Body(_chef) - from, Vector3.up).magnitude;
            float retainedEye = _latestSign * Mathf.DeltaAngle(heading, CameraYaw);
            Log($"earlyDrop turn={start:F3} immediate={immediate:F3} retained={Turn():F3} eye={retainedEye:F3} drift={drift:F5} control={_chef.CanControlCharacter()}");
            Require("release stops side force and preserves partial turn", start is > 1 and < 9.5f &&
                drift < .012f && Mathf.Abs(start - immediate) < .1f && Mathf.Abs(start - Turn()) < .2f &&
                Mathf.Abs(start - retainedEye) < .45f && _chef.CanControlCharacter() && grip.CanBeInteractedBy(_chef));
        }
        yield return Until("third pull released", () => !_chef.HeldRat && !_actor.IsHeldByChef && Receipt(3) &&
            (!Fighter || Struggle == 0 && _taunts == 6), 4);
        yield return Gate("early-drop-visible");
    }
}
