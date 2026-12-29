using System.Collections;
using System.Linq;
using HarmonyLib;
using RatLab.Advanced;
using RatLab.API;
using TMPro;
using UnityEngine;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    // 原版只向厨师显示位置。专项记录报警入口，不能从练习鼠的画面判断是否发出。
    [HarmonyPatch]
    private static class RelayAlert
    {
        internal static Vector3? Point;

        [HarmonyPrepare]
        private static bool Prepare() => Room.HasArg("-ratlab-verify") && Room.HasArg("-ratlab-phone-relay-check");

        [HarmonyPrefix, HarmonyPatch(typeof(GameManager), nameof(GameManager.ShowAlertClientRpc))]
        private static void Alert(Vector3 worldPos)
        {
            if (PhoneRelay.Active)
                Point = worldPos;
        }
    }

    private static IEnumerator CheckPhoneRelay()
    {
        var game = GameManager.instance;
        var screen = GameCanvas.instance.GetScreen<GameScreen>();
        var rat = Exercises.Mice[0];
        var phone = Object.FindAnyObjectByType<PhoneInteractable>();
        var paper = GameObject.Find("/postit (1)");
        if (!Room.LegacyChecks || !Room.Silent || !Round.Active || !game.InTestModeVar.Value ||
            !PhoneRelay.Active || !phone || !paper || !paper.TryGetComponent<MeshRenderer>(out var mesh))
        {
            Check("phone relay starts on the original restaurant equipment in isolated practice", false);
            yield break;
        }
        var keys = phone.GetComponentsInChildren<PhoneButtonInteractable>();
        var stars = game.RestaurantRatingVar.Value;
        string Number() => paper.GetComponentsInChildren<TextMeshPro>()
            .FirstOrDefault(t => t.text?.Length == 10 && t.text.All(char.IsDigit))?.text;
        bool Fresh() => Round.Active && PhoneRelay.Active && !PhoneRelay.Completed && !Room.ShowSkills &&
            !phone.IsCompleted && !phone.CompletedBy && phone.InputtedCode == "" && !game.GoalCompleted(GameGoal.PrankCall) &&
            phone.WantedNumber.Length == 10 && phone.WantedNumber == Number() &&
            PhoneRelay.Hint.Contains(phone.WantedNumber.Substring(0, 6)) &&
            LayoutGoals().SequenceEqual(new[] { (int)GameGoal.PrankCall });

        Check("phone relay opens with one fresh task and ten native digits", Fresh() &&
            "0123456789".All(d => keys.Any(k => k.Number == d.ToString())));
        if (_failed != 0)
            yield break;
        Room.Select(Course.Sprint);
        yield return Delay(.25f);
        var home = new Pose(paper.transform.position, paper.transform.rotation);
        var original = phone.WantedNumber;
        var material = mesh.sharedMaterial;
        var goals = LayoutGoals();
        var position = phone.transform.position;
        Check("phone relay returns the printed paper and phone to the hearth", !PhoneRelay.Active &&
            material.name.StartsWith("postit_mom", System.StringComparison.Ordinal) && Number() == null &&
            GameGoal.PrankCall.GetGoalLocation() == Location.Hearth);
        Room.StartPhoneRelay();
        yield return Delay(.6f);
        try
        {
            Check("bar telephone and visible office note use the current round's number", Fresh() &&
                phone.WantedNumber == PhoneNumber.Draw(original, phone.SecretNumber, Session.Epoch) &&
                GameGoal.PrankCall.GetGoalLocation() == Location.Bar && InFrame(mesh) &&
                Vector3.Distance(paper.transform.position, Restaurant.Place(9)) < .5f &&
                Vector3.Distance(phone.transform.position, Restaurant.Place(10)) < .3f);
            Snapshot("relay-paper");
            LayoutInput.Book = true;
            yield return Delay(.45f);
            string clue = PhoneRelay.Hint;
            Check("Tab and the short list show both locations and the same six digits", clue.Length > 0 &&
                clue.Contains(Restaurant.SiteName(9)) && !clue.Contains(phone.WantedNumber) &&
                screen.TodoText.text == screen.GetGoalsText() && screen.TodoText.text.Contains(clue) &&
                screen.TodoText.text.Contains(Restaurant.SiteName(10)) && screen.TodoList.localScale.x > .5f &&
                screen.PlanParent.GetComponentsInChildren<PlanElement>().Any(p => p.MyGoal == GameGoal.PrankCall &&
                    p.GoalText.text.Contains(clue) && p.GoalText.text.Contains(Restaurant.SiteName(10))) &&
                !PlanElement.GetGoalText(GameGoal.PrankCall, preferShort: true).Contains(clue));
            Snapshot("relay-book");
            LayoutInput.Book = false;
            if (_failed != 0)
                yield break;

            // 原巡览的局部可达性检查会预摆鼠。再由正常数字键触发 RPC，不写号码输入或完成状态。
            var key = keys.First(k => k.Number?.Length == 1 && char.IsDigit(k.Number[0]));
            yield return CanReach(2, 2, key, Restaurant.Place(10));
            if (!rat.PossibleInteractables.Contains(key))
                yield break;
            RelayAlert.Point = null;
            key.StartInteract(rat);
            yield return Delay(3.4f);
            Check("a short pause keeps the first digit", phone.InputtedCode == key.Number && !PhoneRelay.Completed);
            yield return Delay(1f);
            Check("a four-second pause clears input without a full wrong-number alert",
                phone.InputtedCode == "" && !PhoneRelay.Completed && !RelayAlert.Point.HasValue);
            IEnumerator Dial(string digits)
            {
                foreach (char digit in digits)
                {
                    var button = keys.First(k => k.Number == digit.ToString());
                    if (!button.CanBeInteractedBy(rat))
                    {
                        Check("native phone button still accepts the practice rat", false);
                        yield break;
                    }
                    button.StartInteract(rat);
                    yield return null;
                }
                yield return null;
            }
            yield return Dial("0000000000");
            Check("a wrong number alerts at the bar and permits another attempt",
                phone.InputtedCode == "" && !PhoneRelay.Completed && RelayAlert.Point is Vector3 point &&
                Near(point, phone.transform.position));
            yield return Dial("01");
            uint epoch = Session.Epoch;
            Check("retry begins with a partial number", phone.InputtedCode == "01");
            Room.Retry();
            yield return Delay(.55f);
            Check("R clears input and rebuilds the card with exactly one printed number", Fresh() &&
                Session.Epoch != epoch && phone.WantedNumber == PhoneNumber.Draw(original, phone.SecretNumber, Session.Epoch) &&
                screen.TodoText.text.Contains(PhoneRelay.Hint) &&
                paper.GetComponentsInChildren<TextMeshPro>().Count(t => t.text == phone.WantedNumber) == 1);
            if (_failed != 0)
                yield break;
            string paperNumber = Number();
            string currentClue = PhoneRelay.Hint;
            Exercises.FocusStation(2);
            yield return Delay(.35f);
            yield return Dial(paperNumber);
            LayoutInput.Book = true;
            yield return Delay(.35f);
            Check("ten native digits complete and mark only the practice card without scoring",
                PhoneRelay.Completed && phone.CompletedBy == rat && game.GoalCompleted(GameGoal.PrankCall) &&
                game.RestaurantRatingVar.Value == stars && !keys.Any(k => k.CanBeInteractedBy(rat)) &&
                screen.TodoText.text == screen.GetGoalsText() && !screen.TodoText.text.Contains(currentClue) &&
                screen.PlanParent.GetComponentsInChildren<PlanElement>().Any(p => p.MyGoal == GameGoal.PrankCall &&
                    p.GoalText.text.Contains("<s>") && !p.GoalText.text.Contains(currentClue)));
            LayoutInput.Book = false;
            Room.Retry();
            yield return Delay(.45f);
            Check("R after success reopens the same native telephone", Fresh() && keys.All(k => k.CanBeInteractedBy(rat)));
        }
        finally
        {
            LayoutInput.Book = false;
            Room.Select(Course.Sprint);
        }
        yield return Delay(.35f);
        Check("leaving restores the previous goals, phone, material, number and physical note",
            !PhoneRelay.Active && Restaurant.Layout == 0 && LayoutGoals().SequenceEqual(goals) &&
            !game.GoalCompleted(GameGoal.PrankCall) && !phone.IsCompleted && phone.WantedNumber == original &&
            phone.InputtedCode == "" && Near(phone.transform.position, position) &&
            Near(paper.transform.position, home.position) && Quaternion.Angle(paper.transform.rotation, home.rotation) < .1f &&
            mesh.sharedMaterial == material && Number() == null && Restaurant.ClueText(GameGoal.PrankCall) == "");
    }
}
