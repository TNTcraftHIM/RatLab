using System.Collections;
using System.Linq;
using RatLab.Advanced;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    private static bool CareAction() => GameCanvas.instance.GetScreen<GameScreen>().InteractElements.Any(row =>
        row && row.isActiveAndEnabled && row.Enable && row.InteractText && row.InteractText.text == Room.Lessons["trap.care-action"]);

    private static string CareMeter()
    {
        var root = GameCanvas.instance.GetScreen<GameScreen>().transform.Find("RatLab Skill/Injury");
        var text = root ? root.GetComponent<TextMeshProUGUI>() : null;
        return text && text.isActiveAndEnabled ? text.text : "";
    }

    // Read both pieces of the live canvas, independently of the string cached by CareHint.
    private static bool CareHud(float progress)
    {
        var rows = GameCanvas.instance.GetScreen<GameScreen>().InteractElements.Where(row =>
            row && row.isActiveAndEnabled && row.Enable && row.InteractText &&
            row.InteractText.text == Room.Lessons["trap.care-action"]).ToArray();
        var binding = HudArt.Binding("Interact_Use_2");
        string label = Room.Lessons.Format("trap.care-hold", binding);
        int percent = Mathf.Clamp(Mathf.FloorToInt(progress * 100), 0, 99);
        string expected = progress == 0 ? Room.Lessons["trap.care-ready"] :
            Room.Lessons.Format("trap.care-progress", percent);
        var actual = CareMeter();
        Room.Trace($"Care HUD key={binding} native={string.Join("/", rows.Select(r => r.ControlText?.text))} " +
            $"meter={actual} expected={expected} progress={progress:F4}");
        return rows.Length == 1 && rows[0].ControlText && rows[0].ControlText.text == label &&
            rows[0].ControlText.isActiveAndEnabled && rows[0].InteractText.isActiveAndEnabled &&
            !rows[0].ControlText.isTextTruncated && !rows[0].InteractText.isTextTruncated &&
            binding == "Q" && actual == expected;
    }

    private static bool CareCleared(RatController rat) => !SelfCare.Active && TrapSnare.CareProgress(rat) == 0 &&
        !CareCheck.Done(rat) && !TrapSnare.UntrapDone(rat) && CareLabel("Prompt/Action") == "" &&
        CareLabel("Result") == "" && !CareAction();

    private static IEnumerator CheckUntrapCue(RatController helper, RatController rat, RatReviveInteractable help, bool miss)
    {
        int calls = TrapProbe.Calls, cries = TrapProbe.UntrapCries, care = TrapProbe.CareCries, score = TrapScore();
        var screen = GameCanvas.instance.GetScreen<GameScreen>();
        var alerts = screen.AlertMessageElements.Where(p => p && p.isActiveAndEnabled).ToArray();
        bool Disarming() => help.IsTimingVar.Value && help.InteractingPlayer == helper && help.InteractionTime == 4 &&
            CaughtTrap.Target == rat && TrapSnare.UntrapTarget(help) == rat && !TrapSnare.TreatmentTarget(help) &&
            TrapView.Attached(rat) && TrapSnare.CareProgress(rat) == 0 && !CareCheck.Done(rat);
        string cue = CareLabel("Prompt/Action");
        Check("four-second disarming gets its own C prompt, separate from treatment", Disarming() &&
            Keyboard.current.eKey.isPressed && !TrapSnare.UntrapDone(rat) && help.FillAmountVar.Value >= .4f &&
            CareLabel("Prompt/Keycap/Key") == "C" && (cue == Room.Lessons["bottle.wait"] || cue == Room.Lessons["bottle.tap"]));
        float before = help.FillAmountVar.Value, start = Time.time;
        if (!miss)
        {
            while (Disarming() && Time.time - start < .8f && CareLabel("Prompt/Action") != Room.Lessons["bottle.tap"])
                yield return null;
            Check("the helper presses C in the green zone while holding E", Disarming() &&
                CareLabel("Prompt/Action") == Room.Lessons["bottle.tap"] && Keyboard.current.eKey.isPressed);
            yield return TrapKeys(Key.E, Key.C);
            yield return TrapKeys(Key.E);
        }
        while (Disarming() && Time.time - start < 1.25f && CareLabel("Result") == "")
            yield return null;
        yield return Delay(.08f);
        int extra = miss ? 1 : 0;
        Room.Trace($"Disarm miss={miss} stunned={rat.IsStunnedOrDead()} fill={before:F3}->{help.FillAmountVar.Value:F3} " +
            $"untrap={TrapSnare.UntrapDone(rat)} care={CareCheck.Done(rat)} cries={TrapProbe.UntrapCries - cries}");
        Check("the disarm outcome neither stops the native timer nor spends treatment", Disarming() &&
            TrapSnare.UntrapDone(rat) && TrapView.UntrapDone(rat) && !TrapView.CueDone(rat) &&
            Keyboard.current.eKey.isPressed && CareLabel("Result") == Room.Lessons[miss ? "heal.miss" : "heal.hit"] &&
            Mathf.Abs(help.FillAmountVar.Value - before - (Time.time - start) / 4) < .035f &&
            TrapProbe.Calls == calls + extra && TrapProbe.UntrapCries == cries + extra && TrapProbe.CareCries == care &&
            TrapProbe.Played == TrapProbe.Calls && !TrapProbe.InvalidCry && TrapScore() == score &&
            !screen.AlertMessageElements.Any(p => p && p.isActiveAndEnabled && !alerts.Contains(p)));
    }

    private static IEnumerator CheckInterruptedUntrap(RatController helper, RatController rat, RatReviveInteractable help)
    {
        yield return TrapKeys(Key.E);
        yield return Delay(2);
        yield return CheckUntrapCue(helper, rat, help, miss: false);
        yield return TrapKeys();
        yield return Delay(.25f);
        Check("letting go after the disarm cue leaves the trap and only its own answer", !help.IsTimingVar.Value &&
            CaughtTrap.Target == rat && TrapSnare.UntrapDone(rat) && !CareCheck.Done(rat) &&
            TrapSnare.CareProgress(rat) == 0 && CareLabel("Prompt/Action") == "" && CareLabel("Result") == "");
    }

    private static IEnumerator CheckNoCareOnBite(RatController rat)
    {
        var item = Object.Instantiate(PrefabManager.instance.CheeseTrianglePrefab, rat.GetItemPosition(), Quaternion.identity);
        item.NetworkObject.Spawn(destroyWithScene: true);
        int calls = TrapProbe.Calls;
        try
        {
            item.StartInteract(rat);
            yield return Delay(.2f);
            var food = item.GetComponent<RatEatable>();
            Check("injured rat can eat an original triangle and has no bandage action while carrying it",
                item.HeldBy == rat && rat.HeldObject == item && food && !food.InstantlyEat &&
                rat.PossibleInteractables.Contains(food) && !CareAction() && CareMeter() == Room.Lessons["trap.care-drop"]);
            if (!food)
                yield break;
            var mouse = new MouseState { position = Mouse.current.position.ReadValue() };
            InputSystem.QueueStateEvent(Mouse.current, mouse.WithButton(MouseButton.Right));
            float began = Time.time, peak = 0;
            bool prompt = false;
            while (Time.time - began < 1.2f)
            {
                yield return null;
                if (food && food.IsTimingVar.Value && food.InteractingPlayer == rat)
                    peak = Mathf.Max(peak, food.FillAmountVar.Value);
                prompt |= CareLabel("Prompt/Action") != "" || CareLabel("Result") != "" ||
                    SelfCare.Active || CareCheck.Done(rat) || TrapSnare.UntrapDone(rat);
            }
            InputSystem.QueueStateEvent(Mouse.current, mouse.WithButton(MouseButton.Right, false));
            yield return Delay(.15f);
            Check($"eating past the trigger point ({peak:P1}) never starts a timing check", peak is > .5f and < 1f &&
                !prompt && food && !food.IsTimingVar.Value && TrapSnare.CareProgress(rat) == 0 &&
                TrapView.Attached(rat) && TrapProbe.Calls == calls);
        }
        finally
        {
            if (item && item.IsSpawned)
            {
                if (item.HeldBy == rat)
                    item.Drop(rat);
                item.NetworkObject.Despawn();
            }
        }
        yield return Delay(.25f);
    }

    // No new trap or timing check is injected here. A short native stun starts each independent wound.
    private static IEnumerator CheckCareHandoffs(RatController rat, RatController helper, RatReviveInteractable help)
    {
        float Progress() => TrapSnare.CareProgress(rat);
        bool Saved(float value) => Mathf.Abs(Progress() - value) < .001f && TrapView.Attached(rat) &&
            TrapSnare.CareProgress(helper) == 0 && !CareCheck.Done(helper);
        // 房主在 Update 治愈时就会清除这次判定，画布和 SelfCare 到 LateUpdate 才收起。
        // 治愈帧仍要查旧题是否重新出现，只有伤势尚在时才要求保留已作答标记。
        bool Repeated() => CareLabel("Prompt/Action") != "" || (TrapView.Attached(rat) && !CareCheck.Done(rat));
        IEnumerator StartWound()
        {
            Room.Select(Course.Traps);
            yield return Delay(.55f);
            Exercises.TrapT();
            rat.StunServerRpc(.4f);
            yield return Delay(.15f);
            Check("a new stun has no prior treatment or bandage action", rat.IsControlled && rat.IsStunnedOrDead() &&
                TrapView.Attached(rat) && HoldCleared() && CareCleared(rat));
            yield return Delay(.85f);
            yield return new WaitForFixedUpdate();
            Check("the new wound starts ready at zero after waking", !rat.IsStunnedOrDead() && Saved(0) && CareHud(0));
        }

        // Finish the first timing check before passing half of the work to another pair of hands.
        yield return StartWound();
        int cries = TrapProbe.CareCries;
        yield return TrapKeys(Key.Q);
        float began = Time.time;
        while (Time.time - began < 4.65f && CareLabel("Prompt/Action") != Room.Lessons["bottle.tap"])
            yield return null;
        Check("self treatment reaches green at half a wound", SelfCare.Active && Keyboard.current.qKey.isPressed &&
            CareLabel("Prompt/Keycap/Key") == "C" && Progress() is >= .48f and < .55f && !CareCheck.Done(rat));
        yield return TrapKeys(Key.Q, Key.C);
        yield return TrapKeys();
        yield return Delay(.2f);
        yield return new WaitForFixedUpdate();
        float half = Progress();
        Check($"Q saved {half:P1} with the single timing check settled", half is >= .49f and < .56f &&
            !SelfCare.Active && CareCheck.Done(rat) && TrapProbe.CareCries == cries && CareHud(half));
        Snapshot("trap-care-half");
        Exercises.TrapT();
        yield return Delay(.4f);
        Check("only the helper's original treatment action remains on handoff", helper.IsControlled &&
            helper.PossibleInteractables.Contains(help) && help.CanBeInteractedBy(helper) && !CareAction() &&
            !help.IsTimingVar.Value && Saved(half) && SelfCare.Progress == 0 && CareCheck.Done(rat));
        yield return TrapKeys(Key.E);
        began = Time.time;
        yield return Delay(.3f);
        Check("E starts at the patient's saved half, without a second timing check", help.IsTimingVar.Value &&
            help.InteractingPlayer == helper && help.InteractionTime == 4 && CareCheck.Done(rat) &&
            Mathf.Abs(help.FillAmountVar.Value - half - (Time.time - began) / 4) < .035f &&
            Mathf.Abs(help.FillAmountVar.Value - Progress()) < .025f);
        bool repeated = false;
        while (help.IsTimingVar.Value && Time.time - began < 4.5f)
        {
            repeated |= Repeated();
            yield return null;
        }
        float elapsed = Time.time - began;
        yield return TrapKeys();
        yield return Delay(.18f);
        Check($"after four seconds of Q the helper finishes in {elapsed:F3}s", !repeated && !help.IsTimingVar.Value &&
            Mathf.Abs(elapsed - 4 * (1 - half)) < .18f && TrapProbe.CareCries == cries &&
            !TrapView.Attached(rat) && TrapSnare.Remaining(rat) == 0 && CareCleared(rat));

        // Change hands while the timing window is open. Its elapsed time must survive the change in rate.
        yield return StartWound();
        Exercises.TrapT();
        yield return Delay(.4f);
        int calls = TrapProbe.Calls;
        int score = TrapScore();
        var screen = GameCanvas.instance.GetScreen<GameScreen>();
        var alerts = screen.AlertMessageElements.Where(p => p && p.isActiveAndEnabled).ToArray();
        yield return TrapKeys(Key.E);
        began = Time.time;
        while (Time.time - began < 2.3f && Progress() < .5f)
            yield return null;
        Check("the teammate can pause an open timing window", help.IsTimingVar.Value &&
            help.InteractingPlayer == helper && Keyboard.current.eKey.isPressed && !CareCheck.Done(rat) &&
            CareLabel("Prompt/Action") == Room.Lessons["bottle.wait"] && CareLabel("Prompt/Keycap/Key") == "C");
        yield return TrapKeys();
        yield return Delay(.15f);
        half = Progress();
        Exercises.TrapT();
        Exercises.TrapT();
        yield return Delay(.6f);
        yield return new WaitForFixedUpdate();
        Check($"the patient inherits the helper's {half:P1} and a paused timing window", rat.IsControlled &&
            half is >= .49f and < .56f && !help.IsTimingVar.Value && Saved(half) && !CareCheck.Done(rat) &&
            CareLabel("Prompt/Action") == "" && TrapProbe.Calls == calls && CareHud(half));
        yield return TrapKeys(Key.Q);
        began = Time.time;
        while (Time.time - began < 1.55f && !CareCheck.Done(rat))
            yield return null;
        float miss = Time.time - began;
        yield return Delay(.08f);
        Check($"same window expires {miss:F3}s into Q, with only a pain cry at the patient", SelfCare.Active &&
            miss is > .52f and < 1.04f && CareCheck.Done(rat) && CareLabel("Result") == Room.Lessons["heal.miss"] &&
            Mathf.Abs(Progress() - half - (Time.time - began) / 8) < .025f &&
            TrapProbe.Calls == calls + 1 && TrapProbe.CareCries == cries + 1 && TrapProbe.Played == TrapProbe.Calls &&
            !TrapProbe.InvalidCry && TrapScore() == score &&
            !screen.AlertMessageElements.Any(p => p && p.isActiveAndEnabled && !alerts.Contains(p)));

        // A second stun interrupts this Q hold. It is still the same wound and cannot reroll the check.
        float kept = Progress();
        rat.StunServerRpc(.45f);
        yield return TrapKeys();
        yield return Delay(.12f);
        Check("another stun hides Q but keeps the same wound", rat.IsStunnedOrDead() && !SelfCare.Active &&
            !CareAction() && Saved(kept) && CareCheck.Done(rat));
        yield return Delay(.95f);
        yield return new WaitForFixedUpdate();
        Check("natural wake restores the unfinished bar", !rat.IsStunnedOrDead() && Saved(kept) &&
            CareCheck.Done(rat) && CareHud(kept));
        yield return TrapKeys(Key.Q);
        began = Time.time;
        yield return Delay(.2f);
        repeated = false;
        int healedFrame = -1;
        while (SelfCare.Active && Time.time - began < 5)
        {
            repeated |= Repeated();
            if (!TrapView.Attached(rat) && healedFrame < 0)
                healedFrame = Time.frameCount;
            yield return null;
        }
        elapsed = Time.time - began;
        int stoppedFrame = Time.frameCount;
        yield return TrapKeys();
        yield return Delay(.2f);
        Room.Trace($"Care resume saved={kept:F4} elapsed={elapsed:F3} expected={8 * (1 - kept):F3} " +
            $"healedFrame={healedFrame} stoppedFrame={stoppedFrame} repeated={repeated} " +
            $"pain={TrapProbe.CareCries - cries}/{TrapProbe.Calls - calls} cleared={CareCleared(rat)}");
        Check($"the patient completes only the remaining {elapsed:F3}s of Q", !repeated &&
            Mathf.Abs(elapsed - 8 * (1 - kept)) < .18f && TrapProbe.Calls == calls + 1 &&
            TrapProbe.CareCries == cries + 1 && !TrapView.Attached(rat) && TrapSnare.Remaining(rat) == 0 && CareCleared(rat));

        // Retry with a live Q timer. The new drill must not retain an old input, meter or timing window.
        yield return StartWound();
        yield return CheckNoCareOnBite(rat);
        yield return TrapKeys(Key.Q);
        yield return Delay(.5f);
        yield return new WaitForFixedUpdate();
        Check("retry begins mid-bandage", SelfCare.Active && Progress() > .04f && CareHud(Progress()));
        Room.Retry();
        yield return TrapKeys();
        yield return Delay(.5f);
        Check("retry clears the patient's progress, prompt and native timer", Exercises.Chef.IsControlled &&
            CareCleared(rat) && !TrapView.Attached(rat) && TrapSnare.Remaining(rat) == 0 && !help.IsTimingVar.Value &&
            screen.StatusBarText.text != Room.Lessons["trap.self-care"]);
    }
}
