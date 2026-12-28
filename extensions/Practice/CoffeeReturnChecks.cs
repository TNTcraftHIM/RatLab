using System.Collections;
using System.Linq;
using RatLab.Advanced;
using RatLab.API;
using TMPro;
using UnityEngine;
using Trial = RatLab.Practice.CoffeeReturnLesson;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    internal static void EnableCoffeeScoring() => TestingGoalLock = true;

    private static IEnumerator CheckCoffeeReturn()
    {
        var game = GameManager.instance;
        var rat = Exercises.Mice[0];
        var screen = GameCanvas.instance.GetScreen<GameScreen>();
        bool finished = false;
        var move = DrillInput.Move;
        int Score() => game.ScoreDatas[0].GetValue(ScoreDataField_Rat.GoalsCompleted);
        int Stars() => game.RestaurantRatingVar.Value;
        bool Prompt(Interactable item) => item && rat.PossibleInteractables.Contains(item) &&
            screen.InteractElements.Any(e => e && e.isActiveAndEnabled && e.Enable &&
                e.InteractText.text == item.GetText(rat) &&
                e.ControlText.text == InputController.instance.GetActionDisplayString(item.InteractionKey));
        bool Message(string text) => screen.GameMessageParent.GetComponentsInChildren<GameMessageElement>()
            .Any(row => row && row.MessageText.text == text);
        bool Page(bool done)
        {
            var page = screen.PlanParent.GetComponentsInChildren<PlanElement>().SingleOrDefault(p => p.MyGoal == GameGoal.SleepingPill);
            return page && page.GoalText.text.Contains(PlanElement.GetGoalText(GameGoal.SleepingPill)) &&
                page.GoalText.text.Contains("<s>") == done && screen.TodoText.text == screen.GetGoalsText() &&
                game.GoalCompleted(GameGoal.SleepingPill) == done;
        }
        IEnumerator Aim()
        {
            foreach (var wait in LayoutDrills.Aim(rat, Trial.Machine, Vector3.back))
                yield return wait;
            yield return Delay(.15f);
            Room.Trace($"COFFEE RETURN held={rat.HeldObject?.ItemId} eye={rat.FirstPersonCameraPosition.position:F3} " +
                $"prompt={Prompt(Trial.Machine)} choices={string.Join(",", rat.PossibleInteractables.Select(x => x.GetType().Name))}");
        }
        try
        {
            if (_failed != 0)
                yield break;
            DrillInput.Move = Vector2.zero;
            Check("coffee lesson starts with one controlled healthy mouse", Trial.Begin() && Round.Active &&
                !game.InTestModeVar.Value && rat.IsControlled && game.ScoreDatas.Count == 1 && !game.ScoreDatas[0].IsChefData);
            if (_failed != 0)
                yield break;
            yield return Delay(.55f);
            var coffee = Trial.Machine;
            var bottle = Trial.Bottle;
            var pill = Trial.Pill;
            var drink = bottle.GetComponent<DrinkRatPoisonInteractable>();
            var bottleId = bottle.NetworkObjectId;
            int baseline = Score();
            Check("coffee uses the original goal, original bottle and original pill", !coffee.IsCompleted && Stars() == 3 &&
                bottle.HeldBy == rat && rat.HeldObject == bottle && bottle.UsesLeftVar.Value == 1 &&
                pill && pill.IsSpawned && !pill.HeldBy && drink && Page(false));
            yield return Aim();
            Check("aiming at coffee offers pour, not drink", Prompt(coffee) && coffee.GetText(rat) == Trial.Pour &&
                !rat.PossibleInteractables.Contains(drink));
            if (_failed != 0)
                yield break;
            Snapshot("coffee-return-before");
            rat.FirstPersonCameraPosition.rotation = Quaternion.LookRotation(Vector3.forward + Vector3.up * .3f);
            GameCamera.instance.HardsetPosition();
            yield return Delay(.3f);
            Check("turning away offers the native drink binding with a poison warning", !Prompt(coffee) &&
                Prompt(drink) && drink.GetText(rat) == Trial.Drink);
            if (_failed != 0)
                yield break;
            coffee.StartInteract(rat);
            Check("unfocused request leaves both bottle and coffee untouched", !coffee.IsCompleted && bottle.UsesLeftVar.Value == 1);
            Snapshot("coffee-return-drink");
            drink.StartInteract(rat);
            yield return Delay(.32f);
            var warning = screen.transform.Find("Skill feedback/Feedback")?.GetComponent<TextMeshProUGUI>();
            Check("drinking still poisons, warns and spends one dose without scoring", rat.IsPoisoned &&
                bottle.UsesLeftVar.Value == 0 && !drink.CanBeInteractedBy(rat) && !coffee.CanBeInteractedBy(rat) &&
                warning && warning.isActiveAndEnabled && warning.text == Trial.Wrong && !coffee.IsCompleted && Score() == baseline);
            Snapshot("coffee-return-wrong");
            if (_failed != 0)
                yield break;
            Check("reset restores the same full bottle and clears poisoning", Trial.Begin() && !rat.IsPoisoned &&
                Trial.Bottle == bottle && bottle.UsesLeftVar.Value == 1 && bottle.NetworkObjectId == bottleId);
            yield return Delay(.35f);
            yield return Aim();
            Check("native pour prompt returns", Prompt(coffee));
            if (_failed != 0)
                yield break;
            coffee.StartInteract(rat);
            coffee.StartInteract(rat);
            LayoutInput.Book = true;
            yield return Delay(.55f);
            Check("one delivery, one native completion message, one star and one rat credit",
                Trial.ServedBottle && coffee.IsCompleted && coffee.CompletedBy == rat && Stars() == 2 &&
                Score() == baseline + 1 && Message(Trial.CoffeeTitle(rat.UserNameVar.Value.ToString())) && Page(true) &&
                !warning.isActiveAndEnabled);
            Check("empty bottle remains held, cannot be served or drunk, pill stays live", !rat.IsPoisoned &&
                bottle.IsSpawned && bottle.NetworkObjectId == bottleId && rat.HeldObject == bottle && bottle.HeldBy == rat &&
                bottle.UsesLeftVar.Value == 0 && !coffee.CanBeInteractedBy(rat) && !drink.CanBeInteractedBy(rat) &&
                !bottle.LiquidRenderer.gameObject.activeSelf && pill.IsSpawned);
            Snapshot("coffee-return-done");
            if (_failed != 0)
                yield break;
            LayoutInput.Book = false;
            bool released = Trial.DropAtTrap();
            Check("the very same bottle drops before contact", released && Trial.Trap &&
                !Trial.Trap.HasTriggeredVar.Value && !bottle.HeldBy && !rat.HeldObject && bottle.IsOwner && bottle.LastHeldBy == rat);
            if (_failed != 0)
                yield break;
            var trap = Trial.Trap;
            var deadline = Time.realtimeSinceStartup + 2.5f;
            while (!trap.HasTriggeredVar.Value && Time.realtimeSinceStartup < deadline)
                yield return null;
            Room.Trace($"COFFEE RETURN bottle={bottle.transform.position:F3} trigger={trap.CheckCollider.bounds.center:F3} " +
                $"hit={trap.HasTriggeredVar.Value} score={Score()}");
            Check("the native trap trips once with no rat injury or extra task credit", trap.HasTriggeredVar.Value &&
                bottle.IsSpawned && bottle.NetworkObjectId == bottleId && Stars() == 2 && Score() == baseline + 1 &&
                Exercises.Mice.All(r => !r.IsStunnedOrDead() && !r.IsPoisoned));
            yield return Delay(.35f);
            Check("empty bottle released without a stale hand prompt", !warning.isActiveAndEnabled && !rat.HeldObject);
            Snapshot("coffee-return-trap");
            Check("T switches to the original pill after a retry", Trial.Begin() && Trial.Equip(pill));
            yield return Delay(.42f);
            yield return Aim();
            Check("original target, prompt and restored trap", !trap.HasTriggeredVar.Value && Page(false) &&
                !Trial.ServedBottle && !coffee.IsCompleted && Prompt(coffee) && coffee.GetText(rat) != Trial.Pour &&
                rat.HeldObject == pill && pill.HeldBy == rat && bottle.UsesLeftVar.Value == 1);
            if (_failed != 0)
                yield break;
            Snapshot("coffee-return-pill");
            coffee.StartInteract(rat);
            yield return Delay(.55f);
            string title = "gamegoal_SleepingPill_completed".Translate(LocParam.Create("name", rat.UserNameVar.Value.ToString()));
            Check("vanilla pill dispatch removes only the pill and receives its own credit and message", !Trial.ServedBottle &&
                coffee.IsCompleted && coffee.CompletedBy == rat && Stars() == 2 && Score() == baseline + 2 &&
                Message(title) && !rat.HeldObject && !pill.IsSpawned && bottle.IsSpawned && Page(true));
            Check("R can restart after consuming the unique pill", Trial.Begin() && Trial.Pill == pill && pill.IsSpawned &&
                !pill.HeldBy && rat.HeldObject == bottle && Trial.Equip(pill) && rat.HeldObject == pill);
            yield return Delay(.4f);
            Check("retries do not manufacture extra quest objects or phantom points", Page(false) && Score() == baseline + 2 &&
                Stars() == 3 && Object.FindObjectsByType<SleepingPill>(FindObjectsSortMode.None).Length == 1 &&
                Object.FindObjectsByType<CoffeeMachineInteractable>(FindObjectsSortMode.None).Length == 1);
            finished = true;
        }
        finally
        {
            LayoutInput.Book = false;
            DrillInput.Move = move;
            if (!finished && _failed == 0)
                Check("coffee return interrupted", false);
            Room.Trace($"COFFEE RETURN CHECKS COMPLETE failures={_failed}");
            Application.Quit();
        }
    }
}
