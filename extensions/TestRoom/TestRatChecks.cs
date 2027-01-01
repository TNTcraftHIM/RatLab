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
        Require(rat.IsControlled && rat.CanControlCharacter() && !rat.HeldObject && !rat.IsHeldByChef,
            $"{id} starts with a free, controlled rat");
        if (id == "thunder")
        {
            var held = chef.HeldRat;
            Require(first.Job == Job.Shaman && first.Wait == 0 && held && held != rat && held.IsHeldByChef &&
                !ChefStun.Active(chef), "Shaman starts with a ready strike and a real teammate in the chef's hands");
            if (retry)
                yield break;

            foreach (var wait in RoomChecks.TestTauntTap())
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
            foreach (var wait in RoomChecks.TestTauntTap())
                yield return wait;
            yield return new WaitForSeconds(.38f);
            Require(LocalView.Scouting(rat) && ScoutVision.Image && Pins() == 1,
                "scouting through the bookcase shows the chef and a single objective");
            foreach (var wait in RoomChecks.TestTauntTap())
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
        foreach (var wait in RoomChecks.TestTauntTap())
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

    private static IEnumerable<object> CheckGliderFlight(RatController rat, bool retry)
    {
        var keyboard = Keyboard.current;
        var jump = InputController.instance.PlayerInput.actions["Jump"];
        var key = jump.controls.OfType<KeyControl>().First(control => control.device == keyboard);
        var step = new WaitForFixedUpdate();
        var body = rat.CharacterController;
        try
        {
            // 走玩家的 G 空投和本机跳跃绑定，不写角色位置、速度、体力或展翼状态。
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.G));
            yield return null;
            Require(keyboard[Key.G].wasPressedThisFrame && !rat.IsGroundedOrClimbing && !Movement.Gliding &&
                body.transform.position.y > 0, "G drops the Glider into free fall before deployment");
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W, key.keyCode));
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
