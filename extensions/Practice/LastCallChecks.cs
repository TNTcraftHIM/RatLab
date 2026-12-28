using System.Collections;
using System.Linq;
using RatLab.API;
using UnityEngine;
using Trial = RatLab.Practice.LastCallLesson;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    private static IEnumerator CheckLastCall()
    {
        var game = GameManager.instance;
        var rat = Exercises.Mice[0];
        var chef = Exercises.Chef;
        var screen = GameCanvas.instance.GetScreen<GameScreen>();
        var movement = DrillInput.Move;
        bool finished = false;
        int Score() => game.ScoreDatas[0].GetValue(ScoreDataField_Rat.GoalsCompleted);
        bool Page(bool done)
        {
            var page = screen.PlanParent.GetComponentsInChildren<PlanElement>().SingleOrDefault(p => p.MyGoal == Trial.Goal);
            return page && page.GoalText.text.Contains(PlanElement.GetGoalText(Trial.Goal)) &&
                page.GoalText.text.Contains("<s>") == done && game.GoalCompleted(Trial.Goal) == done;
        }
        bool Prompt(Interactable target, PlayerController actor) => target && target.CanBeInteractedBy(actor) &&
            actor.PossibleInteractables.Contains(target) && screen.InteractElements.Any(e => e && e.isActiveAndEnabled &&
                e.Enable && e.InteractText.text == target.GetText(actor) &&
                e.ControlText.text == InputController.instance.GetActionDisplayString(target.InteractionKey));
        IEnumerator Aim(Interactable target, bool assist = true)
        {
            if (assist)
                Trial.Focus();
            yield return Delay(.25f);
            if (assist && !LayoutDrills.Selected(rat, target))
            {
                foreach (var wait in LayoutDrills.Aim(rat, target, Vector3.right))
                    yield return wait;
                yield return Delay(.1f);
            }
            Room.Trace($"LAST CALL aim={target.GetType().Name} eye={rat.FirstPersonCameraPosition.position:F3} " +
                $"feet={rat.CharacterController.bounds.min.y:F3} reach={rat.MaxInteractDistance:F3} " +
                $"forward={rat.FirstPersonCameraPosition.forward:F3} eligible={Prompt(target, rat)} " +
                $"choices={string.Join(",", rat.PossibleInteractables.Select(x => x.GetType().Name))}");
        }
        try
        {
            if (_failed != 0)
                yield break;
            DrillInput.Move = Vector2.zero;
            Check("last call starts with one controlled rat in an isolated scoring round", Trial.Begin() &&
                Round.Active && Trial.Active && !game.InTestModeVar.Value && rat.IsControlled &&
                game.ScoreDatas.Count == 1 && !game.ScoreDatas[0].IsChefData);
            if (_failed != 0)
                yield break;
            var beer = Trial.Beer;
            var tap = Trial.Tap;
            var stream = Trial.Stream;
            int baseline = Score();
            var sources = Object.FindObjectsByType<AlcoholInteractable>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            var puddle = sources.FirstOrDefault(x => !x.GetComponentInParent<BeerTapInteractable>());
            yield return Aim(tap);
            Check("one original task and three original taps, no initial or puddle credit",
                Object.FindObjectsByType<BeerTapGoal>(FindObjectsSortMode.None).Length == 1 &&
                beer.GetComponentsInChildren<BeerTapInteractable>().Length == 3 && !beer.IsCompleted &&
                !tap.IsOpenVar.Value && stream.GetComponentInParent<BeerTapInteractable>() == tap && puddle &&
                !Trial.Open(stream) && !Trial.Open(puddle) && beer.TimeOpenAmount == 0 &&
                game.RestaurantRatingVar.Value == 3 && Page(false) && Score() == baseline);
            Check("native tap interaction is available from the bar", Prompt(tap, rat) && LayoutDrills.Selected(rat, tap));
            if (_failed != 0)
                yield break;
            Snapshot("last-call-start");
            tap.StartInteract(rat);
            yield return Delay(.25f);
            yield return Aim(stream);
            Check("aiming down selects the native drink action on the running tap", tap.IsOpenVar.Value &&
                beer.TimeOpenAmount > 0 && beer.CompletedBy == rat && Trial.Open(stream) && Prompt(stream, rat) &&
                LayoutDrills.Selected(rat, stream) && !rat.PossibleInteractables.Contains(tap));
            if (_failed != 0)
                yield break;
            float before = beer.TimeOpenAmount;
            stream.StartInteract(rat);
            Check("an early drink gives normal drunkenness only", Mathf.Abs(rat.DrunkAmountVar.Value - .2f) < .0001f &&
                beer.TimeOpenAmount == before && Score() == baseline);
            Trial.SwitchSide();
            yield return Delay(.65f);
            var ratPoint = rat.CharacterController.bounds.center;
            Room.Trace($"LAST CALL chef eye={chef.CameraPositionTransform.position:F3} " +
                $"forward={chef.CameraPositionTransform.forward:F3} reach={chef.MaxGrabDistance:F2} " +
                $"rat={ratPoint:F3} feet={rat.CharacterController.bounds.min.y:F3} " +
                $"choices={string.Join(",", chef.PossibleInteractables.Select(x => x.GetType().Name))}");
            Check("the parked mouse stays on the tray outside the native pickup ray",
                rat.CharacterController.isGrounded && Mathf.Abs(rat.CharacterController.bounds.min.y - 1.441f) < .035f &&
                Mathf.Abs(ratPoint.z - stream.transform.position.z) > .38f &&
                !chef.PossibleInteractables.Any(x => x is RatPickupInteractable));
            Check("the chef has a real close-tap prompt and cannot drink", chef.IsControlled && Prompt(tap, chef) &&
                !stream.CanBeInteractedBy(chef));
            if (_failed != 0)
                yield break;
            Snapshot("last-call-chef");
            tap.StartInteract(chef);
            before = beer.TimeOpenAmount;
            yield return Delay(.35f);
            Check("closing stops the stream without erasing accumulated progress", !tap.IsOpenVar.Value &&
                !Trial.Open(stream) && beer.TimeOpenAmount == before && before > 0 && Score() == baseline);
            Trial.SwitchSide();
            yield return Delay(.35f);
            Room.Trace($"LAST CALL return eye={rat.FirstPersonCameraPosition.position:F3} " +
                $"feet={rat.CharacterController.bounds.min.y:F3} " +
                $"choices={string.Join(",", rat.PossibleInteractables.Select(x => x.GetType().Name))}");
            Check("switching back returns the same mouse to the closed tap with its previous progress and intoxication",
                rat.IsControlled && !chef.IsControlled && LayoutDrills.Selected(rat, tap) && Prompt(tap, rat) &&
                beer.TimeOpenAmount == before && Mathf.Abs(rat.DrunkAmountVar.Value - .2f) < .0001f);
            if (_failed != 0)
                yield break;
            tap.StartInteract(rat);
            yield return Delay(.25f);
            yield return Aim(stream);
            Check("the same mouse can reopen and select the original stream", beer.TimeOpenAmount > before &&
                beer.CompletedBy == rat && Trial.Open(stream) && LayoutDrills.Selected(rat, stream) && Prompt(stream, rat));
            if (_failed != 0)
                yield break;
            before = beer.TimeOpenAmount;
            stream.StartInteract(rat);
            Check("drinking again after the chef closes the tap uses the same native drink action",
                Mathf.Abs(rat.DrunkAmountVar.Value - .4f) < .0001f && beer.TimeOpenAmount == before && Score() == baseline);
            Check("retry clears intoxication and progress without recreating the tap", Trial.Begin() &&
                Trial.Beer == beer && Trial.Tap == tap && rat.IsControlled && rat.DrunkAmountVar.Value == 0 &&
                beer.TimeOpenAmount == 0 && !beer.CompletedBy && !beer.IsCompleted);
            if (_failed != 0)
                yield break;
            yield return Aim(tap, assist: false);
            Check("the original opening prompt returns", Prompt(tap, rat) && LayoutDrills.Selected(rat, tap) &&
                rat.CharacterController.isGrounded && Mathf.Abs(rat.CharacterController.bounds.min.y - 1.441f) < .035f);
            if (_failed != 0)
                yield break;
            tap.StartInteract(rat);
            yield return Delay(.25f);
            yield return Aim(stream);
            // 只开一个酒头，等真实流量。全程不写任务进度、完成标志或醉意。
            float limit = Trial.Limit;
            float end = Time.realtimeSinceStartup + limit + 20;
            while (beer.TimeOpenAmount < .8f * limit - 2f && Time.realtimeSinceStartup < end)
                yield return null;
            Check("one live tap can reach the tail with normal accumulation", beer.TimeOpenAmount >= .8f * limit - 2f &&
                beer.TimeOpenAmount < .8f * limit && !beer.IsCompleted && Prompt(stream, rat));
            if (_failed != 0)
                yield break;
            for (int i = 0; i < 4; i++)
            {
                before = beer.TimeOpenAmount;
                stream.StartInteract(rat);
                Check($"pre-tail drink {i + 1} does not advance the task", beer.TimeOpenAmount == before &&
                    Mathf.Abs(rat.DrunkAmountVar.Value - (i + 1) * .2f) < .0001f);
                yield return null;
            }
            while (beer.TimeOpenAmount < .8f * limit && Time.realtimeSinceStartup < end)
                yield return null;
            yield return Delay(.12f);
            Check("the plan and native drink prompt show the tail without a premature star",
                beer.TimeOpenAmount >= .8f * limit && stream.GetText(rat) == Trial.DrinkHint &&
                Prompt(stream, rat) && Score() == baseline && game.RestaurantRatingVar.Value == 3 &&
                screen.TodoText.text.Contains("%") && !beer.IsCompleted);
            if (_failed != 0)
                yield break;
            Snapshot("last-call-tail");
            before = beer.TimeOpenAmount;
            stream.StartInteract(rat);
            float after = beer.TimeOpenAmount;
            Room.Trace($"LAST CALL accepted before={before:F4} after={after:F4} limit={limit:F1} " +
                $"drunk={rat.DrunkAmountVar.Value:F3} owner={beer.CompletedBy?.OwnerClientId}");
            Check("one genuine fifth sip buys exactly two tap seconds", Mathf.Abs(after - before - 2f) < .0001f &&
                Mathf.Abs(rat.DrunkAmountVar.Value - 1f) < .0001f && !beer.IsCompleted && Score() == baseline);
            yield return Delay(.12f);
            before = beer.TimeOpenAmount;
            bool full = stream.GetText(rat) == Trial.FullHint && Prompt(stream, rat);
            stream.StartInteract(rat);
            Check("a full rat still drinks but can add no extra progress",
                full && rat.DrunkAmountVar.Value > 1f && beer.TimeOpenAmount == before);
            if (_failed != 0)
                yield break;
            while (!game.GoalCompleted(Trial.Goal) && Time.realtimeSinceStartup < end)
                yield return null;
            yield return Delay(.35f);
            string title = "gamegoal_EmptyBeerTaps_completed".Translate(LocParam.Create("name", rat.UserNameVar.Value.ToString()));
            Check("native task completion gives one message, one star and one credit to the opener", beer.IsCompleted &&
                beer.CompletedBy == rat && game.RestaurantRatingVar.Value == 2 && Score() == baseline + 1 && Page(true) &&
                screen.GameMessageParent.GetComponentsInChildren<GameMessageElement>().Count(row => row && row.MessageText.text == title) == 1);
            LayoutInput.Book = true;
            yield return Delay(.35f);
            Snapshot("last-call-done");
            LayoutInput.Book = false;
            yield return Delay(.25f);
            Check("no repeated star, score or extra tap after settlement", !Trial.Open(stream) &&
                game.RestaurantRatingVar.Value == 2 && Score() == baseline + 1 && game.GetCurrentGoals().Count == 2);
            Check("a second retry leaves the same single native task available",
                Trial.Begin() && Trial.Beer == beer && !beer.IsCompleted && game.RestaurantRatingVar.Value == 3 &&
                !game.GoalCompleted(Trial.Goal) && Score() == baseline + 1 && beer.TimeOpenAmount == 0);
            yield return Aim(tap, assist: false);
            Check("a completed round also restarts on the tray without a focus key",
                Prompt(tap, rat) && LayoutDrills.Selected(rat, tap) && rat.CharacterController.isGrounded &&
                Mathf.Abs(rat.CharacterController.bounds.min.y - 1.441f) < .035f && Score() == baseline + 1);
            finished = true;
        }
        finally
        {
            LayoutInput.Book = false;
            DrillInput.Move = movement;
            if (!finished && _failed == 0)
                Check("last call interrupted", false);
            Room.Trace($"LAST CALL CHECKS COMPLETE failures={_failed}");
            Application.Quit();
        }
    }
}
