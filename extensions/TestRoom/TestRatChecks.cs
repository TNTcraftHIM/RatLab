using System;
using System.Collections.Generic;
using System.Linq;
using RatLab.Advanced;
using RatLab.API;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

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
}
