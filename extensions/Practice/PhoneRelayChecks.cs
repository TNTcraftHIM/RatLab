using System.Collections;
using System.Linq;
using System.Text.RegularExpressions;
using HarmonyLib;
using RatLab.Advanced;
using RatLab.API;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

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

    // 本课只有一项任务。忽略 TMP 排版标记，所有可见数字都必须来自线索。
    private static string RelayDigits(string text) => Regex.Replace(text ?? "", "<[^>]*>|[^0-9]", "");
    private static string PaperDigits(GameObject paper) =>
        string.Concat(paper.GetComponentsInChildren<TextMeshPro>().Select(t => RelayDigits(t.text)));
    private static string RelayCardText(GameScreen screen) => screen.PlanParent.GetComponentsInChildren<PlanElement>()
        .FirstOrDefault(p => p.MyGoal == GameGoal.PrankCall)?.GoalText.text ?? "";

    private static bool RelayShortList(GameScreen screen)
    {
        var list = screen.TodoText.text;
        return list == screen.GetGoalsText() && list.Contains(PlanElement.GetGoalText(GameGoal.PrankCall, true, true)) &&
            list.Contains(Location.Bar.TranslateEnum()) && !list.Contains(Location.BackOffice.TranslateEnum()) &&
            RelayDigits(list) == "";
    }

    private static IEnumerator OpenRelayCard(GameScreen screen)
    {
        // 截图会拖长下一帧，原生弹簧可能短时越过 1。等书页回到正常尺寸再读。
        bool CardOpen() => Mathf.Abs(screen.TodoList.localScale.x - 1f) < .03f;
        LayoutInput.Book = true;
        float deadline = Time.unscaledTime + 2f;
        do
            yield return null;
        while (!CardOpen() && Time.unscaledTime < deadline);
        Check("the phone task card finishes opening", CardOpen());
    }

    // 从本局电话读完整号码。任务卡和短清单各自核对，不能用新生成的提示代替屏幕上的旧字。
    private static IEnumerator CheckRelayClues(string stage, bool snapshot = false, int tail = 4)
    {
        var screen = GameCanvas.instance.GetScreen<GameScreen>();
        var phone = Object.FindAnyObjectByType<PhoneInteractable>();
        var paper = GameObject.Find("/postit (1)");
        if (!phone || !paper || phone.WantedNumber?.Length != 10)
        {
            Check($"{stage} has a ten-digit phone number and a note", false);
            yield break;
        }
        string prefix = phone.WantedNumber.Substring(0, 10 - tail);
        string clue = Room.Lessons.Format(tail == 2 ? "relay.clue-two" : "relay.clue", prefix, Location.BackOffice.TranslateEnum());
        string bar = Location.Bar.TranslateEnum();
        bool previous = LayoutInput.Book;
        try
        {
            yield return OpenRelayCard(screen);
            string card = RelayCardText(screen);
            string list = screen.TodoText.text;
            string suffix = PaperDigits(paper);
            Check($"{stage} shows {10 - tail} digits and both locations only on Tab, last {tail} on paper",
                PhoneRelay.Hint == clue && RelayDigits(card) == prefix && card.Contains(clue) && card.Contains(bar) &&
                RelayShortList(screen) &&
                suffix.Length == tail && prefix + suffix == phone.WantedNumber &&
                !PlanElement.GetGoalText(GameGoal.PrankCall, preferShort: true).Contains(clue));
            if (_failed != 0)
                Room.Trace($"Phone relay {stage} card={card} list={list} clue={clue} paper={suffix} scale={screen.TodoList.localScale.x}");
            if (snapshot)
                Snapshot(tail == 2 ? "relay-book-two" : "relay-book");
        }
        finally { LayoutInput.Book = previous; }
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
        bool Fresh(int tail = 4) => Round.Active && PhoneRelay.Active && !PhoneRelay.Completed && !Room.ShowSkills &&
            !phone.IsCompleted && !phone.CompletedBy && phone.InputtedCode == "" && !game.GoalCompleted(GameGoal.PrankCall) &&
            mesh.sharedMaterial && mesh.sharedMaterial.name == "postitempty" && phone.WantedNumber.Length == 10 &&
            PhoneRelay.TwoDigits == (tail == 2) && PaperDigits(paper) == phone.WantedNumber.Substring(10 - tail) &&
            RelayDigits(PhoneRelay.Hint) == phone.WantedNumber.Substring(0, 10 - tail) &&
            LayoutGoals().SequenceEqual(new[] { (int)GameGoal.PrankCall });

        Check("phone relay opens with one fresh task and ten native digits", Fresh() &&
            "0123456789".All(d => keys.Any(k => k.Number == d.ToString())));
        yield return CheckRelayClues("first entry");
        if (_failed != 0)
            yield break;
        yield return null;
        var number = phone.WantedNumber;
        var firstEpoch = Session.Epoch;
        Room.Assist(Key.G);
        yield return null;
        Check("G at the note splits the same ten digits eight plus two",
            Fresh(2) && phone.WantedNumber == number && Session.Epoch == firstEpoch && InFrame(mesh));
        Snapshot("relay-paper-two");
        yield return CheckRelayClues("two-digit note", snapshot: true, tail: 2);
        Room.Select(Course.Sprint);
        yield return Delay(.25f);
        var home = new Pose(paper.transform.position, paper.transform.rotation);
        var original = phone.WantedNumber;
        var material = mesh.sharedMaterial;
        var goals = LayoutGoals();
        var position = phone.transform.position;
        Check("phone relay returns the printed paper and phone to the hearth", !PhoneRelay.Active && !PhoneRelay.TwoDigits &&
            material.name.StartsWith("postit_mom", System.StringComparison.Ordinal) && PaperDigits(paper) == "" &&
            GameGoal.PrankCall.GetGoalLocation() == Location.Hearth);
        Room.StartPhoneRelay();
        yield return Delay(.6f);
        try
        {
            Check("office note shows only the last four digits of the bar telephone number", Fresh() &&
                phone.WantedNumber == PhoneNumber.Draw(original, phone.SecretNumber, Session.Epoch) &&
                GameGoal.PrankCall.GetGoalLocation() == Location.Bar && InFrame(mesh) &&
                Vector3.Distance(paper.transform.position, Restaurant.Place(9)) < .5f &&
                Vector3.Distance(phone.transform.position, Restaurant.Place(10)) < .3f);
            Snapshot("relay-paper");
            yield return CheckRelayClues("re-entry", snapshot: true);
            if (_failed != 0)
                yield break;

            // 原巡览的局部可达性检查会预摆鼠。再由正常数字键触发 RPC，不写号码输入或完成状态。
            var key = keys.First(k => k.Number?.Length == 1 && char.IsDigit(k.Number[0]));
            yield return CanReach(2, 2, key, Restaurant.Place(10));
            if (!rat.PossibleInteractables.Contains(key))
                yield break;
            Room.Assist(Key.G);
            Check("G at the telephone cannot reveal extra digits", Fresh());
            RelayAlert.Point = null;
            key.StartInteract(rat);
            yield return Delay(3.4f);
            Room.Assist(Key.G);
            Check("a short pause and G keep the first digit", phone.InputtedCode == key.Number &&
                !PhoneRelay.Completed && !PhoneRelay.TwoDigits);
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
            Room.Assist(Key.G);
            Check("a wrong number alerts at the bar and permits another attempt",
                phone.InputtedCode == "" && !PhoneRelay.Completed && !PhoneRelay.TwoDigits &&
                phone.PhoneStateVar.Value == PhoneInteractable.PhoneState.NumberWrong && RelayAlert.Point is Vector3 point &&
                Near(point, phone.transform.position));
            yield return Dial("01");
            uint epoch = Session.Epoch;
            Check("retry begins with a partial number", phone.InputtedCode == "01");
            Room.Retry();
            yield return Delay(.55f);
            string suffix = PaperDigits(paper);
            yield return OpenRelayCard(screen);
            string prefix = RelayDigits(RelayCardText(screen));
            LayoutInput.Book = false;
            Check("R clears input and the new card and note supply six plus four digits", Fresh() &&
                Session.Epoch != epoch && phone.WantedNumber == PhoneNumber.Draw(original, phone.SecretNumber, Session.Epoch) &&
                prefix.Length == 6 && suffix.Length == 4 && prefix + suffix == phone.WantedNumber &&
                RelayCardText(screen).Contains(PhoneRelay.Hint) && RelayShortList(screen));
            if (_failed != 0)
                yield break;
            IEnumerator Complete(string digits)
            {
                string currentClue = PhoneRelay.Hint;
                Exercises.FocusStation(2);
                yield return Delay(.35f);
                yield return Dial(digits.Substring(0, 9));
                Check("nine digits never connect the call", !PhoneRelay.Completed && phone.InputtedCode == digits.Substring(0, 9));
                yield return Dial(digits.Substring(9));
                yield return OpenRelayCard(screen);
                Check("ten native digits complete and mark only the practice card without scoring",
                    PhoneRelay.Completed && phone.CompletedBy == rat && game.GoalCompleted(GameGoal.PrankCall) &&
                    game.RestaurantRatingVar.Value == stars && !keys.Any(k => k.CanBeInteractedBy(rat)) &&
                    screen.TodoText.text == screen.GetGoalsText() && !screen.TodoText.text.Contains(currentClue) &&
                    screen.PlanParent.GetComponentsInChildren<PlanElement>().Any(p => p.MyGoal == GameGoal.PrankCall &&
                        p.GoalText.text.Contains("<s>") && !p.GoalText.text.Contains(currentClue)));
                LayoutInput.Book = false;
            }
            yield return Complete(prefix + suffix);
            Room.Retry();
            yield return Delay(.45f);
            Check("R after success reopens the same native telephone", Fresh() && keys.All(k => k.CanBeInteractedBy(rat)));
            Room.Assist(Key.G);
            Room.Retry();
            yield return Delay(.45f);
            Check("R keeps the two-digit setting", Fresh(2));
            yield return CheckRelayClues("two-digit retry", tail: 2);
            if (_failed == 0)
                yield return Complete(RelayDigits(RelayCardText(screen)) + PaperDigits(paper));
        }
        finally
        {
            LayoutInput.Book = false;
            Room.Select(Course.Sprint);
        }
        yield return Delay(.35f);
        Check("leaving restores the previous goals, phone, material, number and physical note",
            !PhoneRelay.Active && !PhoneRelay.TwoDigits && Restaurant.Layout == 0 && LayoutGoals().SequenceEqual(goals) &&
            !game.GoalCompleted(GameGoal.PrankCall) && !phone.IsCompleted && phone.WantedNumber == original &&
            phone.InputtedCode == "" && Near(phone.transform.position, position) &&
            Near(paper.transform.position, home.position) && Quaternion.Angle(paper.transform.rotation, home.rotation) < .1f &&
            mesh.sharedMaterial == material && PaperDigits(paper) == "" && Restaurant.ClueText(GameGoal.PrankCall) == "");
    }
}
