using System;
using System.Collections.Generic;
using UnityEngine;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    // A release during the third tap exercises HeldByVar change handling
    // while RushPull is still active. Only the native interaction changes the grip.
    private static IEnumerable<Func<bool>> DropDuringPull(RatPickupInteractable grip)
    {
        if (!Host)
            _watchGrip = false;
        float heading = ChefBody.eulerAngles.y;
        yield return Gate("early-drop-ready");
        if (Strong)
            _f = Time.frameCount + 1;
        if (Host)
        {
            float Turn() => _latestSign * Mathf.DeltaAngle(heading, ChefBody.eulerAngles.y);
            yield return Until("third pull turning the chef", () => _issued == 3 && _played == 3 && Turn() > 1f, 3);
            Require("turning chef can deliberately let go", Held && !_dropped && !_lostControl &&
                grip.CanBeInteractedBy(_chef) && _chef.CanControlCharacter());
            float start = Turn();
            Vector3 from = Body(_chef);
            _watchGrip = false;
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
        yield return Until("third pull reached the released passenger", () => !_chef.HeldRat && !_actor.IsHeldByChef &&
            (!Strong || Power == Reserve(3) && _taunts == 7), 4);
        if (Strong)
            Log($"debit accepted=3 energy={Power} wait={Wait:F3} held=False");
        yield return Gate("early-drop-visible");
        if (Host)
            grip.StartInteract(_chef);
        yield return Until("reacquired after deliberate drop", () => Held && grip.CanDropVar.Value, 4);
        _watchGrip = true;
        Require("native regrab preserves the reserve", Held && !_dropped && Power == (Strong ? Reserve(3) : 0) &&
            (!Host || _issued == 3 && _played == 3 && grip.CanBeInteractedBy(_chef)));
        yield return Gate("early-drop-recovered");
    }
}
