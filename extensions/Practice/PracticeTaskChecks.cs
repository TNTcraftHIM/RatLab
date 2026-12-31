using System.Collections;
using System.Linq;
using RatLab.Advanced;
using RatLab.API;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    private static IEnumerator HubTasks()
    {
        var game = GameManager.instance;
        var rat = Exercises.Mice[0];
        bool Closed() => !Plugin.PuzzleVariants && Plugin.Features == TaskFeatures.None &&
            !VariantLesson.Active && !PhoneRelay.Active;

        // 巡览中按 Y 或直接请求专项自检课，都不应换课或改动任务书。
        yield return HubSelect("layout");
        int round = Round.Id;
        int[] cards = LayoutGoals();
        yield return HubKey(Key.Y);
        Check("Y leaves the restaurant tour and task cards unchanged", Round.Id == round && Closed() &&
            PracticeCatalog.Current?.Id == "layout" && cards.SequenceEqual(LayoutGoals()));
        foreach (var feature in new[] { TaskFeatures.Notes, TaskFeatures.Cables, TaskFeatures.Bottle })
        {
            Room.Select(Course.Layout, variant: feature);
            yield return null;
            Check($"an old {feature} request cannot change the task set", Closed() && Round.Id == round &&
                PracticeCatalog.Current?.Id == "layout" && cards.SequenceEqual(LayoutGoals()));
        }
        Room.Select(Course.Doors);
        Check("the doors check cannot replace the tour", Closed() && Round.Id == round &&
            PracticeCatalog.Current?.Id == "layout" && cards.SequenceEqual(LayoutGoals()));
        yield return HubSelect("phone-relay");
        yield return HubOpen();
        Check("the phone relay stays a direct choice beside the ring on task page two",
            HubFocused("phone-relay") && PracticeHub.Parent == -1 && PracticeHub.Page == 1 &&
            PracticeHub.Index == 6 && PracticeHub.Pages == 2 && !HubButton("Lesson2"));
        yield return HubClick("Resume");
        int relayRound = Round.Id;
        Vector3 start = rat.CharacterController.transform.position;
        int[] relayCards = { (int)GameGoal.PrankCall };
        bool RelayReady() => PhoneRelay.Active && !PhoneRelay.Completed && !Room.ShowSkills &&
            PracticeCatalog.Current?.Id == "phone-relay" && relayCards.SequenceEqual(LayoutGoals());
        Check("phone relay opens with only the revealed phone card", RelayReady() && !PhoneRelay.TwoDigits && rat.CanControlCharacter());
        uint relayEpoch = Session.Epoch;
        yield return HubKey(Key.G);
        yield return HubKey(Key.T);
        Check("G changes only the tail length and T cannot jump to a tour station",
            RelayReady() && PhoneRelay.TwoDigits && Session.Epoch == relayEpoch && Round.Id == relayRound &&
            Vector3.ProjectOnPlane(rat.CharacterController.transform.position - start, Vector3.up).magnitude < .2f);
        yield return HubKey(Key.R);
        Check("R restarts phone relay without returning to the tour", RelayReady() && PhoneRelay.TwoDigits && Round.Id == relayRound + 1);
        yield return HubKey(Key.G);
        Check("G switches back to four digits in the same call", RelayReady() && !PhoneRelay.TwoDigits && Round.Id == relayRound + 1);
        yield return HubSelect("computer");
        Check("switching lessons restores the restaurant task cards", Closed() && cards.SequenceEqual(LayoutGoals()));
        var pc = Exercises.PracticeComputer;
        Check("computer practice opens the original addition puzzles", Closed() && pc && pc.IsSpawned &&
            !pc.IsBeingHackedVar.Value && pc.Puzzles.Count > 0 &&
            pc.Puzzles.All(p => p.GetText() == $"{p.InputA}+{p.InputB} = ?" && p.Result == p.InputA + p.InputB));
        yield return HubSelect("twinovens");
        yield return new WaitForSecondsRealtime(.55f);
        var ovens = Object.FindObjectsByType<MicrowaveTimerInteractable>(FindObjectsSortMode.None)
            .OrderByDescending(o => o.transform.position.z).ToArray();
        Check("two real oven timers begin idle", Closed() && ovens.Length == 2 && TwinOvens.Ready &&
            !TwinOvens.Won && TwinOvens.Running == 0 && rat.CanControlCharacter());
        for (int i = 0; i < ovens.Length && i < 2; i++)
        {
            var oven = ovens[i];
            bool aimed = rat.PossibleInteractables.Contains(oven) && oven.CanBeInteractedBy(rat);
            if (aimed)
                oven.StartInteract(rat);
            yield return new WaitForSecondsRealtime(.35f);
            Check($"oven {i + 1} selected at the real dial, only two running together win", aimed &&
                oven.IsOnVar.Value && !oven.MicrowaveDoor.IsOpenVar.Value && TwinOvens.Running == i + 1 &&
                TwinOvens.Won == (i == 1));
            if (i == 0)
            {
                yield return HubTool(1);
                yield return new WaitForSecondsRealtime(.6f);
            }
        }
        HubSnapshot("ovens");
        yield return HubTool(0);
        yield return new WaitForSecondsRealtime(.35f);
        Check("retry resets both original clocks", !TwinOvens.Won && TwinOvens.Running == 0 &&
            ovens.All(o => o && o.IsSpawned && !o.IsOnVar.Value));

        var original = LayoutGoals();
        int rating = game.RestaurantRatingVar.Value;
        var bowls = Object.FindObjectsByType<ClogToiletInteractable>(FindObjectsSortMode.None);
        yield return HubSelect("toilets");
        yield return new WaitForSecondsRealtime(.4f);
        bool Progress(int men, int women) => BonusOvens.ToiletStatus == TaskProgress.ToiletCode(men, women) &&
            game.RestaurantRatingVar.Value == rating && !rat.HeldObject;
        Check("both original toilets are ready for practice", TestingBonus && Closed() && Progress(0, 0) &&
            bowls.Length == 2 && bowls[0].IsMaleToilet != bowls[1].IsMaleToilet && BonusOvens.CanDrop && !PrepCounter.Root);
        for (int side = 0; side < 2 && BonusOvens.CanDrop; side++)
        {
            if (side == 1)
                yield return HubTool(1);
            for (int number = 1; number <= 4 && BonusOvens.CanDrop; number++)
            {
                yield return HubTool(2);
                yield return new WaitForSecondsRealtime(.22f);
                var paper = rat.HeldObject;
                bool held = paper && paper.IsSpawned && paper.ItemId == "paper" && paper.HeldBy == rat;
                if (held)
                    yield return HubTool(2);
                int men = side == 0 ? number : 4;
                int women = side == 0 ? 0 : number;
                float limit = Time.unscaledTime + 1.5f;
                while (!Progress(men, women) && Time.unscaledTime < limit)
                    yield return null;
                bool success = held && (!paper || !paper.IsSpawned) && Progress(men, women);
                Check($"paper settles and counts exactly once, men {men}, women {women}", success);
                if (!success)
                    break;
            }
        }
        Check("only four drops in each toilet complete the pair", Progress(4, 4) && !BonusOvens.CanDrop &&
            bowls.All(b => b && !b.IsCompleted && b.ClogAmountVar.Value == 0));
        HubSnapshot("toilets");
        yield return HubTool(0);
        Check("mouse retry reopens both toilets", Progress(0, 0) && BonusOvens.CanDrop);
        yield return HubTool(2);
        var extra = rat.HeldObject;
        Check("the fresh toilet lesson has a live paper ball to return", extra && extra.IsSpawned && extra.HeldBy == rat);
        yield return HubSelect("sprint");
        Check("changing lesson returns the cards and clears held paper and practice state", Closed() &&
            !TestingBonus && game.InTestModeVar.Value && !rat.HeldObject && (!extra || !extra.IsSpawned) &&
            !BonusOvens.CanDrop && BonusOvens.ToiletStatus == 0 && original.SequenceEqual(LayoutGoals()) &&
            game.RestaurantRatingVar.Value == rating && !TestingGoalLock && GoalLock.Until == 0 && Plugin.GoalLockSeconds == 0);
    }
}
