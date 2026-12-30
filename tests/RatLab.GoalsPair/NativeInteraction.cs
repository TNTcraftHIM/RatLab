using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    // Same stock ledges as Practice. Set only the starting feet and aim; let native physics and targeting run.
    private static IEnumerable<Func<bool>> Stand(Vector3 feet, Vector3 face)
    {
        if (IsChef)
            yield break;
        Rat.InFirstPersonVar.Value = true;
        Rat.TeleportTo(feet + Vector3.up * .125f, Quaternion.LookRotation(face));
        yield return Delay(.45f);
        var body = Rat.CharacterController;
        Log($"STANCE feet={body.bounds.min:F4} eye={Rat.FirstPersonCameraPosition.position:F4} ground={body.isGrounded}");
        Require(Rat.InFirstPerson() && Rat.CanControlCharacter() && body.isGrounded &&
            Vector3.ProjectOnPlane(body.bounds.center - feet, Vector3.up).magnitude < .15f &&
            Mathf.Abs(body.bounds.min.y - feet.y) < .045f, "native grounded camera");
    }

    private static Interactable FirstTarget(Vector3 direction)
    {
        var eye = Rat.FirstPersonCameraPosition;
        var hit = Physics.RaycastAll(eye.position, direction, Rat.MaxInteractDistance)
            .OrderBy(h => h.distance).Select(h => h.collider).FirstOrDefault(c =>
                // The native rat also skips its held item. Aim still requires the actual selection and HUD row.
                (!RelightScenario || !HoldsLighter || c.GetComponentInParent<PickUpInteractable>() != _lighter) &&
                !c.GetComponentInParent<RatController>() && (!c.isTrigger || c.GetComponentInParent<Interactable>()));
        return hit ? hit.GetComponentInParent<Interactable>() : null;
    }

    private static IEnumerable<Func<bool>> Aim(Interactable target)
    {
        if (IsChef)
            yield break;
        var eye = Rat.FirstPersonCameraPosition;
        string binding = InputController.instance.GetActionDisplayString(target.InteractionKey);
        // GameScreen.GetTextForInteractionKey adds this prefix to held actions, even in Chinese.
        string key = target.InteractionType == InteractionType.Status_RequireInteraction ? "Hold " + binding : binding;
        int rays = 0, candidates = 0;
        bool wire = target is CutCableInteractable;
        float[] heights = wire ? new[] { .09f, .12f, .16f, .20f, .24f, .07f, .27f, .30f, .33f, .38f, .5f, .63f, .80f, .93f } :
            new[] { .5f, .25f, .75f, .12f, .88f };
        float[] sides = wire ? new[] { .78f, .84f, .71f, -.93f, .65f, .50f, .35f, .2f, 0, -.2f, -.35f, -.50f, -.65f, -.75f, -.83f } :
            new[] { 0f, -.5f, .5f, -.8f, .8f };
        foreach (var shape in target.GetComponentsInChildren<Collider>().Where(c => c.enabled))
        {
            var b = shape.bounds;
            foreach (float y in heights)
                foreach (float z in sides)
                {
                    var point = b.center + Vector3.up * (b.size.y * (y - .5f)) + Vector3.forward * (b.extents.z * z);
                    var direction = point - eye.position;
                    if (direction.sqrMagnitude < .00001f || FirstTarget(direction.normalized) != target)
                        continue;
                    var rotation = Quaternion.LookRotation(direction);
                    var local = eye.parent ? Quaternion.Inverse(eye.parent.rotation) * rotation : rotation;
                    float pitch = local.eulerAngles.x;
                    var camera = GameCamera.instance;
                    float clamped = GameCamera.ClampAngle(pitch, camera.ChefAngleMin, camera.ChefAngleMax);
                    if (Mathf.Abs(Mathf.DeltaAngle(pitch, clamped)) > .1f)
                        continue;
                    rays++;
                    eye.rotation = rotation;
                    yield return Delay(.05f);
                    if (!Rat.PossibleInteractables.Contains(target) || FirstTarget(eye.forward) != target)
                        continue;
                    candidates++;
                    var label = target.GetText(Rat);
                    var prompt = Screen.InteractElements.FirstOrDefault(e => e && e.isActiveAndEnabled &&
                        e.Enable && e.InteractText.text == label && e.ControlText.text == key);
                    if (!prompt)
                        continue;
                    UnityEngine.Canvas.ForceUpdateCanvases();
                    Require(Rat.CanControlCharacter() && Rat.InFirstPerson() && target.CanBeInteractedBy(Rat) &&
                        !string.IsNullOrEmpty(binding) && !string.IsNullOrEmpty(label) && !prompt.InteractText.isTextTruncated,
                        "physical selection and complete native prompt");
                    Log($"AIM station={target.GetType().Name} eye={eye.position:F4} key={key} label={DumpText(label)}");
                    yield break;
                }
        }
        string shown = string.Join("|", Screen.InteractElements.Where(e => e && e.isActiveAndEnabled && e.Enable)
            .Select(e => e.ControlText.text + ":" + e.InteractText.text));
        throw new InvalidOperationException($"No native aim {target.name} eye={eye.position:F4} target={target.transform.position:F4} " +
            $"rays={rays} selected={candidates} expected={key}:{target.GetText(Rat)} displayed={shown} " +
            $"candidates={string.Join(",", Rat.PossibleInteractables.Select(a => a.name))}");
    }

    private static IEnumerable<Func<bool>> PushBottle(bool enhanced)
    {
        int grade = enhanced ? (int)(Epoch % 3) : -1;
        float stock = GameDifficultySettings.Current.PushBottleTime;
        float duration = _bottle.InteractionTime;
        string label = _bottle.GetText(Rat), bar = _bottle.GetStatusBarText();
        Require((!enhanced || grade == _round) && stock > 0 && Mathf.Abs(duration - stock * (1 + Mathf.Max(0, grade) * .25f)) < .001f &&
            !_bottle.IsTimingVar.Value && _bottle.FillAmountVar.Value == 0 && !_bottle.ResetOnStart &&
            (enhanced ? label == "推酒瓶 · " + new[] { "常速", "稍慢", "很慢" }[grade] && bar == label + " · 松手可接力" :
                label == "interact_push_bottle".Translate() && bar == "label_pushing_bottle".Translate()), "bottle duration and labels");
        foreach (var wait in MatchNative("bottle", $"grade={grade} stockMs={Ms(stock)} durationMs={Ms(duration)} text={label} bar={bar}"))
            yield return wait;
        if (!enhanced)
            yield break;
        foreach (var wait in Stand(new Vector3(2.45f, 2.2125f, -7.952f), Vector3.right).Concat(Aim(_bottle)))
            yield return wait;
        yield return Gate("push");
        if (!IsChef)
            Use(_bottle, Rat);
        yield return Until("bottle started by rat", () => _bottle.IsTimingVar.Value && _bottle.InteractingPlayer == Rat &&
            _bottle.FillAmountVar.Value > 0, 5);
        float from = _bottle.FillAmountVar.Value;
        float at = Time.time;
        if (!IsChef)
        {
            yield return Until("partial bottle", () => _bottle.FillAmountVar.Value >= .35f, duration + 2);
            _bottle.StopInteract(Rat);
        }
        yield return Until("bottle released", () => !_bottle.IsTimingVar.Value && _bottle.FillAmountVar.Value > .3f, duration + 3);
        float partial = _bottle.FillAmountVar.Value;
        float elapsed = Time.time - at;
        Log($"PUSH from={Ms(from)} partial={Ms(partial)} elapsedMs={Ms(elapsed)} scaledMs={Ms((partial - from) * duration)}");
        yield return Delay(.32f);
        Require(partial is > .30f and < .90f && partial > from && NativeScore(0) && !_bottle.IsCompleted &&
            Mathf.Abs(_bottle.FillAmountVar.Value - partial) < .001f &&
            (!Host || Mathf.Abs(elapsed - (partial - from) * duration) < .22f), "release preserves measured native progress");
        foreach (var wait in MatchNative("held", $"fill={Ms(partial)}"))
            yield return wait;
        foreach (var wait in Aim(_bottle))
            yield return wait;
        yield return Gate("continue");
        if (!IsChef)
            Use(_bottle, Rat);
        yield return Until("bottle resumed past partial", () => _bottle.IsTimingVar.Value &&
            _bottle.InteractingPlayer == Rat && _bottle.FillAmountVar.Value > partial, 4);
        float resumed = _bottle.FillAmountVar.Value;
        float again = Time.time;
        Require(resumed > partial && resumed < 1 && resumed - partial < .35f, "bottle retains its previous fraction");
        yield return Until("pushed", () => _bottle.WasPushedVar.Value, duration + 5);
        float tail = Time.time - again;
        Log($"PUSH-TIME elapsedMs={Ms(tail)} remainingMs={Ms((1 - resumed) * duration)}");
        Require(!Host || Mathf.Abs(tail - (1 - resumed) * duration) < .22f, "resumed push takes the remaining native time");
        yield return Until("bottle credited", () => NativeScore(1), 5);
        Require(!_bottle.CanBeInteractedBy(Rat) && (!Host || _bottle.CompletedBy == Rat), "bottle owner receives exactly one point");
        Log($"PUSH-END resumed={Ms(resumed)} stars=2 points=1");
    }
}
