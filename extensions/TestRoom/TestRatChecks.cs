using System;
using System.Collections.Generic;
using System.Linq;
using RatLab.Advanced;
using RatLab.API;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.LowLevel;

namespace RatLab.Practice;

internal static partial class TestRoomChecks
{
    private static IEnumerable<object> CheckRat(string id, bool retry)
    {
        // 由菜单进课或按 R 后，先等本机视角与第一份职业状态就绪。
        yield return new WaitForSeconds(.5f);
        var rat = Exercises.Mice[0];
        var chef = Exercises.Chef;
        var first = Jobs.State(rat);
        if (id == "escape")
        {
            Require(first.Job == Job.Fighter && first.Wait == 0 && first.EscapeLock == 0 &&
                rat.IsControlled && rat.IsHeldByChef && chef.HeldRat == rat, "Brawler starts in the chef's grip");
            var screen = GameCanvas.instance.GetScreen<GameScreen>();
            int required = Fighter.EscapePresses;
            var sample = new WaitForFixedUpdate();
            for (int i = 0; i < required; i++)
            {
                // 在下一次原版 Update 清空提示前，读上帧 LateUpdate 留在实际画布上的长条。
                yield return sample;
                Require(rat.IsHeldByChef && Jobs.State(rat).Struggle == i, $"Brawler keeps the same grip before press {i + 1}");
                int left = required - i;
                string remaining = left == 1 ? NativeHud.Text["escape.last"] : NativeHud.Text.Format("escape.more", left);
                var bar = screen.StatusBar;
                var label = screen.StatusBarText;
                Require(bar.isActiveAndEnabled && bar.transform.parent.localScale.x > .95f &&
                    Mathf.Abs(bar.fillAmount - i / (float)required) < .001f && label.isActiveAndEnabled &&
                    !label.isTextTruncated && label.text == remaining,
                    $"the center bar shows {left} more presses and {i}/{required} progress");
                foreach (var wait in PressRatSkill())
                    yield return wait;
                // 每两次按键拉扯一次，沿用练习房挣脱专项的按键间隔。
                yield return new WaitForSeconds(.13f);
            }
            yield return sample;
            Require(!rat.IsHeldByChef && !chef.HeldRat && ChefStun.Active(chef) &&
                string.IsNullOrEmpty(screen.StatusBarText.text) && screen.StatusBar.fillAmount == 0 &&
                Jobs.EscapeReadyAt(Plugin.Seat(rat)) > rat.NetworkManager.ServerTime.Time &&
                Jobs.State(rat) is { Wait: 0, BoostUntil: 0 }, "escaping stuns the chef and leaves burst ready");
            yield break;
        }
        Require(rat.IsControlled && rat.CanControlCharacter() && !rat.HeldObject && !rat.IsHeldByChef,
            $"{id} starts with a free, controlled rat");
        if (id == "sprint")
        {
            int players = GameManager.instance.RatControllers.Count;
            Require(first.Job == Job.Trickster && first.Wait == 0 && !TrickLesson.Experimental && !RoomChecks.TestDecoysVisible(),
                "Trickster starts without a decoy or experimental mode");
            foreach (var wait in PressRatSkill())
                yield return wait;
            var state = Jobs.State(rat);
            Require(state.Wait > 0 && state.BoostUntil > rat.NetworkManager.ServerTime.Time &&
                RoomChecks.TestDecoysVisible() && GameManager.instance.RatControllers.Count == players,
                "one skill press shows five rat decoys without creating players");
            yield break;
        }
        if (id is "puppetally" or "spirit")
        {
            foreach (var wait in CheckPartnerRat(id))
                yield return wait;
            yield break;
        }
        if (id is "swap" or "tarot")
        {
            foreach (var wait in CheckRandomRat(id))
                yield return wait;
            yield break;
        }
        if (id == "wisp")
        {
            Require(first.Job == Job.Wisp && !QuietStep.On(rat), "Wisp starts ready to walk");
            foreach (var wait in CheckWispFade(rat))
                yield return wait;
            yield break;
        }
        if (id == "thunder")
        {
            var held = chef.HeldRat;
            Require(first.Job == Job.Shaman && first.Wait == 0 && held && held != rat && held.IsHeldByChef &&
                !ChefStun.Active(chef), "Shaman starts with a ready strike and a real teammate in the chef's hands");
            if (retry)
                yield break;

            foreach (var wait in PressRatSkill())
                yield return wait;
            yield return new WaitForSeconds(.2f);
            Require(!held.IsHeldByChef && !chef.HeldRat && ChefStun.Active(chef) &&
                Capture.BlockSecondsLeft(chef.OwnerClientId) > 0 && Jobs.State(rat).Wait > 0,
                "lightning releases the teammate, stuns the chef, blocks regrabbing and spends the skill");
            yield break;
        }
        if (id == "rescue")
        {
            var screen = GameCanvas.instance.GetScreen<GameScreen>();
            int Pins() => screen.AlertMessageElements.Count(pin => pin &&
                pin.Id?.StartsWith("ratlab-goal-", StringComparison.Ordinal) == true);
            Require(first.Job == Job.Scout && first.Wait == 0 && first.Energy > 0 && !LocalView.Scouting(rat) &&
                !ScoutVision.Image && Pins() == 0, "Scout starts with reserve and no lingering markers");
            if (retry)
                yield break;

            Room.Assist(Key.G);
            yield return new WaitForSeconds(.7f);
            Require(Physics.Linecast(GameCamera.instance.Cam.transform.position, chef.CharacterController.transform.position,
                LayerMask.GetMask("Default"), QueryTriggerInteraction.Ignore), "the bookcase blocks direct sight of the chef");
            foreach (var wait in PressRatSkill())
                yield return wait;
            yield return new WaitForSeconds(.38f);
            Require(LocalView.Scouting(rat) && ScoutVision.Image && Pins() == 1,
                "scouting through the bookcase shows the chef and a single objective");
            foreach (var wait in PressRatSkill())
                yield return wait;
            yield return new WaitForSeconds(.2f);
            Require(!LocalView.Scouting(rat) && !ScoutVision.Image && Pins() == 0 && Jobs.State(rat).Energy < first.Energy,
                "stopping the scan removes the silhouette and marker and spends reserve");
            yield break;
        }

        if (id == "flight")
        {
            Require(Room.Current == Course.Flight && first.Job == Job.Glider && !Room.Dive &&
                rat.IsGroundedVar.Value && !Movement.Gliding && !Movement.Climbing && !Movement.NeedsLanding,
                $"Glider starts on the restaurant floor with folded wings, retry={retry}");
            foreach (var wait in CheckGliderFlight(rat, retry))
                yield return wait;
            yield break;
        }

        Require(!Movement.Gliding && !Movement.Climbing && !Movement.NeedsLanding && !Room.Dive &&
            !InputController.instance.PlayerInput.actions["Jump"].IsPressed() && rat.IsGroundedVar.Value,
            "changing lessons during a glide leaves no held jump, flight or landing lock");
        Require(id == "wildcard" && first.Job is not (Job.None or Job.Wildcard) &&
            first.RotationAt > rat.NetworkManager.ServerTime.Time, "Wildcard opens with a drawn skill and a future rotation");
        // 再沿用练习房的单候选抽签，保证本次能检查格斗家的提示，不改职业或冷却。
        int round = Round.Id;
        Room.Select(Course.Wildcard, job => job == Job.Fighter);
        yield return new WaitForSeconds(.5f);
        Require(Round.Id == round + 1 && Room.Ready && !PracticeHub.Open && Jobs.State(rat).Job == Job.Fighter,
            "Wildcard redraws Brawler from a one-role deck");
        foreach (var wait in PressRatSkill())
            yield return wait;
        yield return new WaitForSeconds(.2f);
        Require(Jobs.State(rat).Wait > 0, "the drawn burst is on cooldown before the grab");
        Room.Assist(Key.G);
        yield return new WaitForSeconds(.2f);
        var action = PracticeHud.LessonPanel.Find("Action").GetComponent<TextMeshProUGUI>();
        string escape = PracticeHud.Copy.Prompt("fighter.escape", HudArt.Binding("Taunt"), Fighter.EscapePresses);
        Require(chef.HeldRat == rat && rat.IsHeldByChef && Jobs.State(rat) is { Wait: 0, EscapeLock: 0 } &&
            action.isActiveAndEnabled && !action.isTextTruncated && action.text.Contains(escape),
            "the held Wildcard shows Brawler's escape presses while burst is cooling down");
        Room.Assist(Key.G);
        yield return null;
        Require(Room.Ready && !PracticeHub.Open && !chef.HeldRat && !rat.IsHeldByChef,
            "the Wildcard helper releases the player before the next lesson");
    }

    private static Key RatKey(string action) =>
        InputController.instance.PlayerInput.actions[action].controls.OfType<KeyControl>()
            .First(control => control.device == Keyboard.current).keyCode;

    private static IEnumerable<object> PressRatSkill()
    {
        var keyboard = Keyboard.current;
        var key = RatKey("Taunt");
        try
        {
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(key));
            yield return null;
            Require(keyboard[key].wasPressedThisFrame, "the bound rat skill key was pressed");
        }
        finally
        {
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
        }
        yield return null;
    }

    private static IEnumerable<object> CheckWispFade(RatController rat)
    {
        // 从笼门前向后走，按实际趴下键切静步。与常规练习一样读正式可见度和技能条。
        var keyboard = Keyboard.current;
        var input = InputController.instance;
        var scheme = input.SchemeOverride;
        var prone = input.PlayerInput.actions["Prone"];
        int Slot(string device) => Enumerable.Range(0, prone.bindings.Count).First(i =>
            prone.bindings[i].effectivePath?.StartsWith(device, StringComparison.OrdinalIgnoreCase) == true);
        int keys = Slot("<Keyboard>/"), pad = Slot("<Gamepad>/");
        var saved = prone.bindings[keys];
        var original = RatKey("Prone");
        // 原版 Update 会重排交互行。在下一次 Update 前，读取上次 LateUpdate 留在画布上的实际文字。
        var sample = new WaitForFixedUpdate();
        void Prompt(bool on, int slot)
        {
            var rows = GameCanvas.instance.GetScreen<GameScreen>().InteractElements.Where(row =>
                row && row.Enable && row.isActiveAndEnabled && row.InteractText &&
                (row.InteractText.text == Wisp.Text["wisp.start"] || row.InteractText.text == Wisp.Text["wisp.stop"])).ToArray();
            string binding = prone.GetBindingDisplayString(slot);
            Require(QuietStep.On(rat) == on && rows.Length == 1 && rows[0].InteractText.isActiveAndEnabled &&
                rows[0].InteractText.text == Wisp.Text[on ? "wisp.stop" : "wisp.start"] && !rows[0].InteractText.isTextTruncated &&
                rows[0].ControlText && rows[0].ControlText.isActiveAndEnabled && !rows[0].ControlText.isTextTruncated &&
                !string.IsNullOrWhiteSpace(binding) && rows[0].ControlText.text == binding,
                $"one Wisp action on the interaction list, quiet={on}, binding={binding}");
        }
        float quiet;
        try
        {
            input.SchemeOverride = ControlScheme.KeyboardMouse;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.S));
            yield return new WaitForSeconds(.5f);
            yield return sample;
            Prompt(false, keys);
            float walking = Wisp.Opacity(rat);
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.S, original));
            yield return new WaitForSeconds(.5f);
            yield return sample;
            Prompt(true, keys);
            quiet = Wisp.Opacity(rat);
            Require(QuietStep.On(rat) && rat.SyncedVelocity.Value.magnitude > 0 && quiet < walking,
                "quiet steps make a moving Wisp less visible");

            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            input.SchemeOverride = ControlScheme.Controller;
            yield return new WaitForSeconds(.15f);
            yield return sample;
            Prompt(true, pad);

            input.SchemeOverride = ControlScheme.KeyboardMouse;
            var replacement = original == Key.I ? Key.O : Key.I;
            var binding = saved;
            binding.overridePath = "<Keyboard>/" + replacement.ToString().ToLowerInvariant();
            prone.ApplyBindingOverride(keys, binding);
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(original));
            yield return new WaitForSeconds(.15f);
            yield return sample;
            Prompt(true, keys);
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(replacement));
            yield return new WaitForSeconds(.15f);
            yield return sample;
            Prompt(false, keys);
        }
        finally
        {
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            prone.ApplyBindingOverride(keys, saved);
            input.SchemeOverride = scheme;
        }
        yield return new WaitForSeconds(WispRules.SettleSeconds + 2 * WispRules.FadeSeconds);
        yield return sample;
        Require(RatKey("Prone") == original, "Wisp restored the original Prone binding");
        Prompt(false, input.CurrentSchemeIsController ? pad : keys);
        var meter = GameCanvas.instance.GetScreen<GameScreen>().transform.Find("RatLab Skill/Ability/Time")
            .GetComponent<TextMeshProUGUI>();
        int settled = Mathf.RoundToInt(RoleRuntime.Number(Job.Wisp, Wisp.Resting) / 2);
        Require(Wisp.Opacity(rat) < quiet && meter.isActiveAndEnabled && meter.text == Wisp.Text.Format("wisp.visibility", settled),
            "standing still fades the Wisp further and updates the visibility meter");
    }

    private static IEnumerable<object> CheckGliderFlight(RatController rat, bool retry)
    {
        var keyboard = Keyboard.current;
        var jump = InputController.instance.PlayerInput.actions["Jump"];
        var key = RatKey("Jump");
        var step = new WaitForFixedUpdate();
        var body = rat.CharacterController;
        try
        {
            // 走玩家的 G 空投和本机跳跃绑定，不写角色位置、速度、体力或展翼状态。
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.G));
            yield return null;
            Require(keyboard[Key.G].wasPressedThisFrame && !rat.IsGroundedOrClimbing && !Movement.Gliding &&
                body.transform.position.y > 0, "G drops the Glider into free fall before deployment");
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W, key));
            yield return null;
            for (int i = 0; i < 20 && !Movement.Gliding; i++)
                yield return step;
            Require(jump.IsPressed() && Movement.Gliding && !rat.IsGroundedOrClimbing,
                "holding the bound jump opens the wings after the airborne grace period");
            float start = body.transform.position.x;
            float energy = rat.SprintAmountVar.Value;
            yield return step;
            Require(Movement.Gliding && body.transform.position.x > start && rat.SprintAmountVar.Value < energy,
                "a gliding physics step carries the rat forward and spends stamina");
            // 首趟松键落地。重练时在空中交回菜单，下一课检查清理。
            if (retry)
                yield break;
        }
        finally
        {
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
        }
        yield return null;
        yield return step;
        Require(!jump.IsPressed() && !Movement.Gliding, "releasing jump folds the wings");
        float deadline = Time.realtimeSinceStartup + 5f;
        while (!rat.IsGroundedVar.Value && Time.realtimeSinceStartup < deadline)
            yield return step;
        Require(rat.IsGroundedVar.Value && body.isGrounded && !Movement.Gliding && !Movement.NeedsLanding &&
            rat.CanControlCharacter(), "the Glider lands on the restaurant floor and remains controllable");
    }
}

internal static partial class RoomChecks
{
    internal static bool TestDecoysVisible() =>
        UnityEngine.Object.FindObjectsByType<FieldEffects>(FindObjectsSortMode.None).Any(group =>
            DecoyRoutes(group).All(anchor => anchor &&
                anchor.GetComponentsInChildren<Renderer>().Any(renderer => renderer.enabled)));
}
