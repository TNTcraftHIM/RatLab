using System.Collections;
using System.Linq;
using HarmonyLib;
using RatLab.Advanced;
using RatLab.API;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    private const string OrdersRoom = "RatLab · Orders";
    private static readonly Key[] OrderKeys = { Key.W, Key.S, Key.A, Key.D };
    private static readonly Vector2[] OrderAxes = { Vector2.up, Vector2.down, Vector2.left, Vector2.right };
    private static readonly (int Count, float Seconds)[] MemorySets = { (3, 2f), (5, 2f), (7, 2.35f) };
    private static readonly (int Count, float Seconds)[] TempoSets = { (4, 1.25f), (6, .9f), (8, .65f) };

    // 只模拟下一帧的键沿和随后按住的状态。同帧重复读取一致，G、R 和答题均走练习房原入口。
    [HarmonyPatch]
    private static class OrderInput
    {
        private static Key _key;
        private static int _first = -1, _last = -1;
        internal static float At;

        [HarmonyPrepare]
        private static bool Prepare() => Room.HasArg("-ratlab-verify") &&
            Room.EntryTrial is ChefTrial.Orders or ChefTrial.Exile;

        [HarmonyPostfix, HarmonyPatch(typeof(InputController), nameof(InputController.GetKeyDown))]
        private static void Down(Key key, ref bool __result) => __result = key == _key && Time.frameCount == _first;

        [HarmonyPostfix, HarmonyPatch(typeof(InputController), nameof(InputController.GetKey))]
        private static void Held(Key key, ref bool __result) =>
            __result = key == _key && Time.frameCount >= _first && Time.frameCount <= _last;

        internal static void Press(Key key)
        {
            _key = key;
            _first = Time.frameCount + 1;
            _last = int.MaxValue;
        }

        internal static void Release() => _last = Time.frameCount;

        internal static IEnumerator Tap(Key key)
        {
            Press(key);
            yield return null;
            At = Time.time;
            Release();
            yield return Delay(.16f);
        }
    }

    // 从实际画布读取方向。回忆时，已答和未答的格子都不能保留箭头或键名。
    private static int[] ReadOrderBoard(OrdersRound game, string stage = null)
    {
        var root = GameCanvas.instance.GetScreen<GameScreen>().transform.Find("RatLab Orders") as RectTransform;
        if (!OrdersView.Visible || !root || !root.gameObject.activeInHierarchy || root.localScale.x <= 0)
            return null;
        if (root.Find("Group")?.GetComponent<TextMeshProUGUI>()?.text !=
            NativeHud.Text.Format("orders.card-group", game.Group, OrdersRound.Groups))
            return null;
        if (stage != null && root.Find("Stage")?.GetComponent<TextMeshProUGUI>()?.text != NativeHud.Text[stage])
            return null;
        var seen = new int[game.Count];
        float right = root.rect.xMin;
        for (int i = 0; i < OrdersRound.MaxCount; i++)
        {
            var slot = root.Find("Step " + (i + 1)) as RectTransform;
            if (!slot || slot.gameObject.activeInHierarchy != (i < game.Count))
                return null;
            if (i >= game.Count)
                continue;
            // 加长后的整行都应落在纸条内，不能把末格画到纸外或压到上一格上。
            float left = slot.localPosition.x + slot.rect.xMin * slot.localScale.x;
            if (left < right || slot.rect.width <= 0 || slot.localScale.x <= 0)
                return null;
            right = left + slot.rect.width * slot.localScale.x;
            if (right > root.rect.xMax)
                return null;
            var arrow = slot.Find("Arrow");
            var key = slot.Find("Key")?.GetComponent<TextMeshProUGUI>();
            var mark = slot.Find("Mark")?.GetComponent<TextMeshProUGUI>();
            var check = slot.Find("Check");
            bool visible = game.Showing || !game.Memory && !game.Retrying && i == game.Index;
            if (!arrow || !key || !mark || !check || key.text == NativeHud.Unbound ||
                (mark.text == "X") != (game.Retrying && i == game.Index) ||
                check.gameObject.activeInHierarchy != (i < game.Index) ||
                arrow.gameObject.activeInHierarchy != visible || string.IsNullOrWhiteSpace(key.text) == visible)
                return null;
            seen[i] = -1;
            if (visible)
            {
                Vector2 axis = arrow.localRotation * Vector3.up;
                seen[i] = System.Array.FindIndex(OrderAxes, d => Vector2.Dot(d, axis) > .999f);
                if (seen[i] < 0 || seen[i] != game.Sequence[i] || !key.isActiveAndEnabled)
                    return null;
            }
        }
        return seen;
    }

    private static IEnumerator WaitOrderCard(OrdersRound game)
    {
        bool retry = game.Retrying;
        float expected = retry ? game.Memory ? .8f : .95f : MemorySets[game.Group - 1].Seconds;
        float left = game.Deadline - OrdersLab.Now;
        float began = Time.time;
        while (OrdersLab.Running && (retry ? game.Retrying : game.Showing) && Time.time - began < expected + .5f)
            yield return null;
        float elapsed = Time.time - began;
        Check($"orders group {game.Group} {(retry ? "retry" : "preview")} ends in {elapsed:F3}s of {left:F3}s left",
            OrdersLab.Running && !(retry ? game.Retrying : game.Showing) && left > 0 && left <= expected + .01f &&
            elapsed >= left - .02f && elapsed <= left + Time.deltaTime + .03f);
        yield return null; // 切换状态的下一帧才能读到 LateUpdate 刷新的画布。
    }

    private static bool OrderCost(OrdersRound game, int errors) =>
        OrdersLab.Running && game.Errors == errors && !OrdersLab.Rat.CanControlCharacter() &&
        Mathf.Abs(OrdersLab.Rat.HungerAmountVar.Value - (.65f - .20f * errors)) < .001f &&
        HubLabel("Goal") == Room.Lessons.Format(game.Memory ? "orders.memory" : "orders.tempo", errors, 3);

    private static IEnumerator OrderMistake(OrdersRound game, RatController rat)
    {
        var seen = ReadOrderBoard(game, "orders.card-watch");
        Check("orders shows all three opening directions", game.Showing && seen != null && seen.Length == 3 &&
            Mathf.Approximately(game.Window, MemorySets[0].Seconds));
        if (!game.Showing || seen == null || seen.Length != 3)
            yield break;
        TrialSnapshot("orders-show");
        OrderInput.Press(OrderKeys[seen[0]]);
        yield return WaitOrderCard(game);
        yield return Delay(.25f);
        OrderInput.Release();
        yield return Delay(.16f);
        Check("orders hides arrows and key labels, ignoring a key held across the reveal",
            !game.Showing && game.Index == 0 && game.Errors == 0 && ReadOrderBoard(game, "orders.card-recall") != null);
        TrialSnapshot("orders-hidden");

        // 摇杆连续多帧给出同一方向。验证只记一次，且给原版运动同样的输入也不会走出场地。
        var start = TrialFeet(rat);
        InputController.instance.SchemeOverride = ControlScheme.Controller;
        DrillInput.Move = OrderAxes[seen[0]];
        yield return Delay(.42f);
        DrillInput.Move = Vector2.zero;
        InputController.instance.SchemeOverride = ControlScheme.KeyboardMouse;
        yield return Delay(.16f);
        Check("orders sustained direction advances once without moving the rat", game.Index == 1 &&
            game.Errors == 0 && !rat.CanControlCharacter() && LayoutDrills.Flat(TrialFeet(rat) - start).magnitude < .02f &&
            ReadOrderBoard(game) != null);
        yield return OrderInput.Tap(OrderKeys[(seen[1] + 1) % 4]);
        Check("orders wrong second key costs 20 points and retries without revealing the answer",
            game.Retrying && !game.Late && game.Index == 1 && OrderCost(game, 1) &&
            Mathf.Approximately(game.Window, .8f) && ReadOrderBoard(game, "orders.card-replay") != null);
        TrialSnapshot("orders-wrong");
        yield return WaitOrderCard(game);
        Check("orders replays the same group without charging again", OrderCost(game, 1) && game.Showing && game.Index == 0 &&
            game.Group == 1 && ReadOrderBoard(game)?.SequenceEqual(seen) == true);
    }

    // 跟按第三键输错，应只退到第二键。若在第二键出错，整组重来也可能误通过。
    private static IEnumerator WrongTempoKey(OrdersRound game, int current)
    {
        int errors = game.Errors;
        int first = game.Sequence[0];
        yield return OrderInput.Tap(OrderKeys[(current + 1) % 4]);
        bool paused = game.Retrying && !game.Late && game.Index == 2 && OrderCost(game, errors + 1) &&
            Mathf.Approximately(game.Window, .95f) && ReadOrderBoard(game, "orders.card-back") != null;
        Check("orders wrong third key marks the mistake and announces a one-step rollback", paused);
        if (!paused)
            yield break;
        yield return WaitOrderCard(game);
        Check("orders wrong key costs 20 points once and goes back one slot", OrderCost(game, errors + 1) &&
            game.Group == 1 && game.Index == 1 &&
            game.Sequence[0] == first && ReadOrderBoard(game, "orders.card-follow")?[1] >= 0);
    }

    // 故意漏掉第二拍。从第一键被读取的帧实测超时，不改时钟或直接调用规则。
    private static IEnumerator MissTempoBeat(OrdersRound game, float expected)
    {
        var board = ReadOrderBoard(game, "orders.card-follow");
        if (board == null || board[1] < 0)
        {
            Check($"orders group {game.Group} shows the second cue", false);
            yield break;
        }
        int errors = game.Errors;
        float began = OrderInput.At;
        if (game.Group == 1)
            TrialSnapshot("orders-tempo");
        if (game.Group == 3)
            TrialSnapshot("orders-tempo-8");
        while (OrdersLab.Running && !game.Retrying && Time.time - began < expected + .5f)
            yield return null;
        float seconds = Time.time - began;
        bool late = game.Late && game.Errors == errors + 1 && game.Index == 1 &&
            seconds >= expected - .02f && seconds <= expected + Time.deltaTime + .03f;
        Check($"orders group {game.Group} second cue expires after {seconds:F3}s, expected {expected:F2}s", late);
        if (!late || errors == 2)
            yield break;
        yield return null;
        Check("orders late cue costs 20 points and pauses without disclosing a direction", OrderCost(game, errors + 1) &&
            Mathf.Approximately(game.Window, .95f) && ReadOrderBoard(game, "orders.card-late") != null);
        yield return WaitOrderCard(game);
        Check($"orders group {game.Group} missed beat retries the same cue without rolling back",
            OrderCost(game, errors + 1) && !game.Retrying && game.Index == 1 &&
            ReadOrderBoard(game, "orders.card-follow")?[1] == board[1]);
    }

    private static IEnumerator PlayOrders(OrdersRound game, bool missEachGroup = false)
    {
        var sets = game.Memory ? MemorySets : TempoSets;
        for (int group = 1; group <= sets.Length; group++)
        {
            var (count, seconds) = sets[group - 1];
            var seen = ReadOrderBoard(game, game.Memory ? "orders.card-watch" : "orders.card-follow");
            bool ready = OrdersLab.Running && game.Group == group && game.Count == count && game.Index == 0 &&
                game.Showing == game.Memory && !game.Retrying && Mathf.Approximately(game.Window, seconds) && seen != null;
            Check($"orders group {group} fits {count} slots, memory={game.Memory} window={seconds:F2}s", ready);
            if (!ready)
                yield break;
            if (game.Memory)
            {
                if (group == 3)
                    TrialSnapshot("orders-show-7");
                yield return WaitOrderCard(game);
                bool hidden = !game.Showing && game.Index == 0 && ReadOrderBoard(game, "orders.card-recall") != null;
                Check($"orders group {group} hides all {count} directions and key labels before recall", hidden);
                if (!hidden)
                    yield break;
                if (group == 3)
                    TrialSnapshot("orders-hidden-7");
            }
            bool triedWrongKey = false;
            int i = 0;
            while (i < seen.Length)
            {
                var board = ReadOrderBoard(game);
                if (board == null || game.Showing || game.Retrying || game.Index != i ||
                    !game.Memory && !Mathf.Approximately(game.Window, seconds))
                {
                    Check($"orders group {group} slot {i + 1} displays the expected cues", false);
                    yield break;
                }
                if (!game.Memory && !missEachGroup && group == 1 && i == 2 && !triedWrongKey)
                {
                    int before = _failed;
                    yield return WrongTempoKey(game, board[i]);
                    if (_failed != before)
                        yield break;
                    triedWrongKey = true;
                    // 错键会重抽未完成部分。退回后按新画布继续，不沿用出错前的方向。
                    i--;
                    continue;
                }
                int errors = game.Errors;
                var key = OrderKeys[game.Memory ? seen[i] : board[i]];
                yield return OrderInput.Tap(key);
                bool advanced = game.Errors == errors && (i + 1 < seen.Length ? game.Index == i + 1 :
                    group == sets.Length ? game.Won : game.Group == group + 1 && game.Index == 0);
                Check($"orders {group}.{i + 1} {key} advances once", advanced);
                if (!advanced)
                    yield break;
                // 通关局最后一组漏拍，另开一局逐组漏拍，第三次应直接回场。
                if (!game.Memory && i == 0 && (missEachGroup || group == 3))
                {
                    yield return MissTempoBeat(game, seconds);
                    if (missEachGroup && group == 3)
                        yield break;
                }
                i++;
            }
        }
    }

    private static IEnumerator CheckOrders()
    {
        var rat = Exercises.Mice[0];
        var input = InputController.instance;
        var scheme = input.SchemeOverride;
        var move = DrillInput.Move;
        var screen = GameCanvas.instance.GetScreen<GameScreen>();
        bool Ready(bool memory) => OrdersLab.Running && Room.Trial == ChefTrial.Orders && OrdersLab.Rat == rat &&
            OrdersLab.Game.Memory == memory && OrdersLab.Game.Group == 1 && OrdersLab.Game.Errors == 0 &&
            OrdersLab.Remaining is > 28.5f and <= 30f && Mathf.Abs(rat.HungerAmountVar.Value - .65f) < .001f &&
            GameObject.Find(OrdersRoom) && VisualAnchor(GameObject.Find(AnchorName)) && TrialGhosts() == 0 &&
            !rat.CanControlCharacter() && rat.CharacterController.isGrounded && OrdersView.Visible;
        bool Returned(GameObject shadow, Vector3 home, string result, int errors, int hunger)
        {
            var goal = screen.transform.Find("Room practice/Goal")?.GetComponent<TextMeshProUGUI>();
            return !shadow && !OrdersLab.Running && OrdersLab.Won == (result == "orders.win") &&
                OrdersLab.Game?.Errors == errors && !OrdersView.Visible && !GameObject.Find(OrdersRoom) &&
                ReturnedFromExile(rat, home, hunger / 100f) && goal && goal.isActiveAndEnabled &&
                goal.text == Room.Lessons.Format(result, hunger);
        }
        try
        {
            input.SchemeOverride = ControlScheme.KeyboardMouse;
            DrillInput.Move = Vector2.zero;
            Room.Trace("Orders simulated keyboard and movement, " +
                $"Move={string.Join(",", input.PlayerInput.actions["Move"].bindings.Select(b => b.effectivePath))}");
            var previous = GameObject.Find(AnchorName);
            Check("orders enters memory with a live restaurant anchor", previous && OrdersLab.Running &&
                OrdersLab.Game.Memory && rat.IsControlled && GameManager.instance.GetControlledPlayerController() == rat);
            // 普通练习默认就是第一人称。模拟一次切换，避免只检查到开课时的预设。
            rat.InFirstPersonVar.Value = false;
            yield return null;
            Check("orders keeps the native first-person camera while the card owns movement",
                rat.InFirstPersonVar.Value && rat.InFirstPerson() && !rat.CanControlCharacter());
            int round = Round.Id;
            yield return OrderInput.Tap(Key.R);
            bool ready = !previous && Round.Id == round + 1 && Ready(true);
            Check("orders R replaces the live anchor and restarts memory with 65% hunger", ready);
            if (!ready)
                yield break;
            foreach (bool memory in new[] { true, false })
            {
                if (!memory)
                {
                    yield return OrderInput.Tap(Key.G);
                    bool tempo = Ready(false);
                    Check("orders G starts the paced version", tempo);
                    if (!tempo)
                        yield break;
                }
                var game = OrdersLab.Game;
                var shadow = GameObject.Find(AnchorName);
                var home = OrdersLab.Origin;
                if (memory)
                    yield return OrderMistake(game, rat);
                yield return PlayOrders(game);
                yield return Delay(.25f);
                int hunger = memory ? 45 : 25;
                Check($"orders memory={memory} win keeps {hunger}% hunger and clears the shadow",
                    Returned(shadow, home, "orders.win", memory ? 1 : 2, hunger));
            }
            if (OrdersLab.Won)
                TrialSnapshot("orders-win");
            yield return OrderInput.Tap(Key.R);
            bool retry = Ready(false);
            Check("orders R after a win preserves the paced mode and restarts its clock", retry);
            if (!retry)
                yield break;
            var tempoShadow = GameObject.Find(AnchorName);
            var tempoHome = OrdersLab.Origin;
            yield return PlayOrders(OrdersLab.Game, missEachGroup: true);
            yield return Delay(.25f);
            Check("orders third missed beat returns early at 5% hunger", OrdersLab.Remaining > 0f &&
                Returned(tempoShadow, tempoHome, "orders.fail", 3, 5));
            TrialSnapshot("orders-fail");

            yield return OrderInput.Tap(Key.G);
            bool memoryReady = Ready(true);
            Check("orders G after three misses resets memory to 65% and zero errors", memoryReady);
            if (!memoryReady)
                yield break;
            var memoryShadow = GameObject.Find(AnchorName);
            var memoryHome = OrdersLab.Origin;
            var recall = OrdersLab.Game;
            for (int error = 1; error <= 3; error++)
            {
                var board = ReadOrderBoard(recall, "orders.card-watch");
                if (board == null || board[0] < 0)
                {
                    Check("orders memory shows the first direction before a deliberate miss", false);
                    yield break;
                }
                yield return WaitOrderCard(recall);
                yield return OrderInput.Tap(OrderKeys[(board[0] + 1) % 4]);
                if (error == 3)
                    break;
                Check($"orders memory mistake {error} charges once", recall.Retrying && OrderCost(recall, error));
                yield return WaitOrderCard(recall);
            }
            yield return Delay(.25f);
            Check("orders third wrong memory key returns early at 5% hunger", OrdersLab.Remaining > 0f &&
                Returned(memoryShadow, memoryHome, "orders.fail", 3, 5));

            // 记单回忆没有单拍倒计时，可实际等到总时限，验证总超时只扣一次。
            float started = Time.time;
            yield return OrderInput.Tap(Key.R);
            bool timeoutReady = Ready(true);
            Check("orders R after three mistakes restores the full clock and 65% hunger", timeoutReady);
            if (!timeoutReady)
                yield break;
            var last = GameObject.Find(AnchorName);
            var origin = OrdersLab.Origin;
            while (OrdersLab.Running && Time.time - started < 31f)
                yield return null;
            float elapsed = Time.time - started;
            yield return Delay(.25f);
            Check($"orders timeout after {elapsed:F3}s charges once and returns alive at 45% hunger",
                elapsed is >= 29.9f and < 31f && OrdersLab.Remaining == 0f &&
                Returned(last, origin, "orders.timeout", 1, 45));
            if (OrdersLab.Remaining == 0f)
                TrialSnapshot("orders-timeout");
            for (int i = 0; i < OrderAxes.Length; i++)
            {
                var start = TrialFeet(rat);
                var view = GameCamera.instance.transform;
                var axis = LayoutDrills.Flat(view.forward * OrderAxes[i].y + view.right * OrderAxes[i].x).normalized;
                OrderInput.Press(OrderKeys[i]);
                DrillInput.Move = OrderAxes[i];
                float until = Time.time + .6f;
                while (Time.time < until && Vector3.Dot(TrialFeet(rat) - start, axis) < .09f)
                    yield return null;
                OrderInput.Release();
                DrillInput.Move = Vector2.zero;
                Check($"orders return restores movement along {OrderKeys[i]}", rat.CanControlCharacter() &&
                    Vector3.Dot(TrialFeet(rat) - start, axis) > .06f && !OrdersLab.Running);
                yield return Delay(.32f);
            }
            // 数字键不再选课。专项自检不打开 H 菜单，切课时直接走菜单使用的课程入口。
            yield return OrderInput.Tap(Key.R);
            var active = GameObject.Find(AnchorName);
            Check("orders R after timeout returns to the first memory set", Ready(true));
            round = Round.Id;
            yield return OrderInput.Tap(Key.Digit1);
            Check("orders ignores the former course shortcut", Round.Id == round && active && OrdersLab.Running &&
                Room.Trial == ChefTrial.Orders && OrdersView.Visible);
            Room.Select(Course.Sprint);
            yield return null;
            Check("changing course exits the live trial", !active && Room.Trial == ChefTrial.None &&
                Room.Current == Course.Sprint && OrdersLab.Game == null && !OrdersView.Visible && rat.CanControlCharacter());
        }
        finally
        {
            OrderInput.Release();
            DrillInput.Move = move;
            input.SchemeOverride = scheme;
            if (Room.Trial != ChefTrial.None || Room.Current != Course.Sprint)
                Room.Select(Course.Sprint);
        }
        yield return Delay(.35f);
        Check("orders leaves ordinary practice and keyboard control intact", Room.Trial == ChefTrial.None &&
            Exercises.CurrentJob == Job.Trickster && OrdersLab.Game == null && !OrdersView.Visible && !GameObject.Find(OrdersRoom) &&
            !GameObject.Find(AnchorName) && TrialGhosts() == 0 && rat.CanControlCharacter() && rat.HungerAmountVar.Value == 1f);
    }
}
