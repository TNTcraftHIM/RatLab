using System.Collections;
using System.Linq;
using HarmonyLib;
using RatLab.Advanced;
using RatLab.API;
using TMPro;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    internal static bool TestingGoalLock { get; private set; }

    // 任务锁定和牧羊人自检都要让出教学区，才能核对原版短清单。
    [HarmonyPatch]
    private static class LessonOverlay
    {
        internal static bool Hidden;

        [HarmonyPrepare]
        private static bool Prepare() => Room.HasArg("-ratlab-verify");

        [HarmonyPrefix, HarmonyPatch(typeof(PracticeHud), nameof(PracticeHud.Draw))]
        private static bool DrawLesson() => !Hidden;
    }

    // 只在锁定自检暂存一次原版确认请求。单机没有实际网络延迟。
    [HarmonyPatch]
    private static class GoalInputs
    {
        internal static bool HoldSubmit;
        internal static NetworkBehaviourReference? Pending;

        [HarmonyPrepare]
        private static bool Prepare() => Room.HasArg("-ratlab-verify") && Room.HasArg("-ratlab-goal-lock-check");

        [HarmonyPrefix, HarmonyPatch(typeof(Computer), nameof(Computer.SubmitAnswerServerRpc))]
        private static bool DeferAnswer(NetworkBehaviourReference playerRef)
        {
            if (!TestingGoalLock || !HoldSubmit)
                return true;
            HoldSubmit = false;
            Pending = playerRef;
            return false;
        }
    }

    // 只在独立进程跑。最后一星交给原版 EndGame，不能在其他课程之间插入。
    private static IEnumerator GoalLockChecks()
    {
        var game = GameManager.instance;
        bool finished = false;
        try
        {
            if (_failed != 0 || !Round.Active || !Room.HasArg("-ratlab-verify") || !Room.HasArg("-ratlab-goal-lock-check"))
                yield break;

            const int seconds = 15;
            const GameGoal a = GameGoal.RingBell, b = GameGoal.OverflowSinkKitchen;
            const GameGoal c = GameGoal.HackComputer, d = GameGoal.PrankCall;
            var screen = GameCanvas.instance.GetScreen<GameScreen>();
            var rat = Exercises.Mice[0];
            var bell = Object.FindAnyObjectByType<BellInteractable>();
            var sink = Object.FindObjectsByType<SinkOverflow>(FindObjectsSortMode.None).Single(s => s.GameGoal == b);
            var tap = sink.GetComponentInChildren<OpenFaucetInteractable>();
            var pc = Object.FindAnyObjectByType<Computer>();
            var keys = pc.GetComponentsInChildren<NumpadInteractable>();
            var enter = pc.GetComponentsInChildren<ComputerSpecialKeyInteractable>()
                .Single(key => key.SpecialKey == ComputerSpecialKey.Submit);
            double Now() => game.NetworkManager.ServerTime.Time;
            int Stars() => game.RestaurantRatingVar.Value;
            int Score() => game.ScoreDatas[0].GetValue(ScoreDataField_Rat.GoalsCompleted);

            // 原版测试标记会让所有任务可见。陪练生成后才关，仍只在 LocalOnly 单人房。
            TestingGoalLock = LayoutInput.Book = true;
            game.InTestModeVar.Value = false;
            Plugin.GoalLockSeconds = seconds;
            game.GoalCountVar.Value = game.RestaurantRatingVar.Value = 3;
            game.ChosenGoals.Clear();
            foreach (var goal in new[] { a, b, c, d })
                game.ChosenGoals.Add((int)goal);
            screen.UpdateTodo();
            yield return Delay(.5f);

            var pages = screen.PlanParent.GetComponentsInChildren<PlanElement>().ToDictionary(page => page.MyGoal);
            bool Shown(GameGoal goal) => pages[goal].GoalText.isActiveAndEnabled &&
                pages[goal].GoalText.text.Contains(PlanElement.GetGoalText(goal));
            bool Hidden(GameGoal goal) => pages[goal].GoalText.text.Contains("???");
            bool Pair(GameGoal first, GameGoal second) =>
                game.GetCurrentGoals().SequenceEqual(new[] { first, second }) &&
                screen.TodoList.localScale.x > .5f && Shown(first) && Shown(second) &&
                screen.TodoText.text == screen.GetGoalsText();

            Check("goal lock starts in a local versus round with a rat score row", Round.Active &&
                game.GameModeVar.Value == GameMode.Versus && rat.IsControlled &&
                game.ScoreDatas.Count == 1 && game.ScoreDatas[0].ClientId == rat.OwnerClientId &&
                !game.ScoreDatas[0].IsChefData && Score() == 0 && Stars() == 3 && GoalLock.Until == 0);
            Check("Tab reveals A/B only, computer unavailable", Pair(a, b) && Hidden(c) && Hidden(d) &&
                !keys[0].CanBeInteractedBy(rat));
            if (_failed != 0)
                yield break;

            int rings = GameDifficultySettings.Current.BellRingAmount;
            float timeout = Time.realtimeSinceStartup + rings + 4;
            for (int i = 0; i < rings; i++)
            {
                while (!bell.CanBeInteractedBy(rat) && Time.realtimeSinceStartup < timeout)
                    yield return null;
                if (!bell.CanBeInteractedBy(rat))
                {
                    Check("bell ready for native ring " + (i + 1), false);
                    yield break;
                }
                if (i == rings - 1)
                {
                    tap.StartInteract(rat);
                    yield return Delay(.25f);
                    Check("B fills before the last ring of A", sink.IsOpenVar.Value &&
                        sink.FillAmountVar.Value is > 0 and < 1 && GoalLock.Until == 0 && Stars() == 3);
                }
                bell.StartInteract(rat);
            }
            yield return null;
            double firstEnd = GoalLock.Until;
            float water = sink.FillAmountVar.Value;
            Room.Trace($"Goal lock A rings={bell.RingTimesVar.Value} stars={Stars()} score={Score()} now={Now():F3} until={firstEnd:F3} water={water:F6}");
            Check("native bell completion costs one star and starts the lock", bell.CompletedBy == rat &&
                game.GoalCompleted(a) && Stars() == 2 && Score() == 1 &&
                System.Math.Abs(firstEnd - Now() - seconds) < .15);
            if (_failed != 0)
                yield break;

            tap.StartInteract(rat);
            keys[0].StartInteract(rat);
            var door = Exercises.Door;
            door.StartInteract(rat);
            yield return Delay(.4f);
            var label = screen.transform.Find("RatLab Goal Lock")?.GetComponent<TextMeshProUGUI>();
            var view = (RectTransform)screen.transform;
            var todo = screen.TodoText;
            var lesson = PracticeHud.LessonPanel;
            var words = new TextTable(typeof(NativeHud), "hud");
            // 按暂停提示的开头查原生消息，避免漏掉仍显示上一秒的副本。
            string pausePrefix = words["goals.lock"].Split('{')[0].TrimEnd();
            bool NoPauseNotice() => !screen.GameMessageParent.GetComponentsInChildren<GameMessageElement>()
                .Any(item => item.MessageText.isActiveAndEnabled && item.MessageText.text.Contains(pausePrefix));
            bool ShowsLock(int left) => label && label.isActiveAndEnabled && !label.raycastTarget &&
                label.fontSizeMax == HudArt.RowSize && label.color == Color.white &&
                label.text == words.Format("goals.lock", left);
            Bounds Box(Transform t) => RectTransformUtility.CalculateRelativeRectTransformBounds(view, t);
            bool LeftBelow(float edge)
            {
                if (!label || !label.isActiveAndEnabled)
                    return false;
                var box = Box(label.transform);
                float inset = box.min.x - view.rect.xMin, gap = edge - box.max.y;
                Room.Trace($"Goal lock '{label.text}' inset={inset:F1} gap={gap:F1} top={view.rect.yMax - box.max.y:F1}");
                return inset >= 0 && inset <= 2 * label.fontSizeMax && gap > 0 && gap < label.fontSizeMax &&
                    box.max.x <= view.rect.xMax && box.min.y >= view.rect.yMin;
            }
            bool BelowList()
            {
                if (!todo.isActiveAndEnabled || todo.text != screen.GetGoalsText())
                    return false;
                // 标题和两项任务可换行。原生文字末尾多一个换行，空行不算任务。
                todo.ForceMeshUpdate();
                var lines = todo.textInfo.lineInfo.Take(todo.textInfo.lineCount)
                    .Where(line => line.visibleCharacterCount > 0).ToArray();
                if (lines.Length < 3)
                    return false;
                var rect = todo.rectTransform;
                var bottom = rect.TransformPoint(rect.rect.xMin, lines[^1].descender, 0);
                return LeftBelow(view.InverseTransformPoint(bottom).y);
            }
            bool InCorner() => !todo.isActiveAndEnabled && lesson && !lesson.gameObject.activeInHierarchy &&
                LeftBelow(view.rect.yMax);
            Check("Tab crosses off A, shows B/C and keeps D hidden", Pair(b, c) && Hidden(d) &&
                pages[a].GoalText.text.Contains("<s>") && !game.GoalIsActive(a) && game.GoalIsActive(c));
            Check("Tab keeps the host countdown in the top left", Jobs.State(rat).GoalLockUntil == firstEnd &&
                ShowsLock(seconds) && InCorner());
            foreach (var item in screen.GameMessageParent.GetComponentsInChildren<GameMessageElement>(true))
                Room.Trace($"Goal popup '{item.MessageText.text}' active={item.MessageText.isActiveAndEnabled} timer={item.Timer:F3} " +
                    $"scale={item.transform.localScale.x:F2} sound={item.PlaySoundOnDestroy}");
            Check("the first star adds no pause popup", NoPauseNotice());
            Check("B faucet and newly revealed C keypad reject input", sink.IsOpenVar.Value &&
                !pc.IsBeingHackedVar.Value && pc.CurrentInputVar.Value.Length == 0);
            Check("unrelated cage door timer still advances", door.InteractingPlayer == rat &&
                door.IsTimingVar.Value && door.FillAmountVar.Value is > 0 and < 1);
            door.StopInteract(rat);
            Check("releasing the door still cancels", !door.IsTimingVar.Value && !door.IsOpenVar.Value);
            Snapshot("goal-lock");

            // 共用同一条真实锁，临时换显示帧，不变更本机控制权、职业或服务端结算。
            var warning = screen.transform.Find("Skill feedback/Feedback")?.GetComponent<TextMeshProUGUI>();
            var plain = Jobs.State(rat);
            plain.Job = Job.None;
            plain.HuntTier = 2;
            plain.HuntUntil = Now() + 5;
            NativeHud.Say(words["listen.miss"]);
            plain.Cue = Cue.Watched;
            plain.CueUntil = Now() + 1;
            NativeHud.Draw(rat, plain, 0);
            var cost = view.Find("RatLab Skill/HuntCost");
            var result = view.Find("RatLab Skill/Result")?.GetComponent<TextMeshProUGUI>();
            Check("personal result, hunt costs, sentry warning and task countdown coexist on the first frame",
                ShowsLock(seconds) && InCorner() && NoPauseNotice() &&
                cost && cost.gameObject.activeInHierarchy && Box(label.transform).min.y > Box(cost).max.y &&
                result && result.isActiveAndEnabled && result.text == words["listen.miss"] &&
                Box(label.transform).min.y > Box(result.transform).max.y &&
                warning && warning.isActiveAndEnabled && warning.text == words["sentry.chasing"] &&
                Box(label.transform).min.y > Box(warning.transform).max.y);
            plain.Cue = Cue.Rooted;
            NativeHud.Draw(rat, plain, 0);
            var echo = view.Find("RatLab Skill/Echo")?.GetComponent<TextMeshProUGUI>();
            Check("being rooted is said once, in the center, with the countdown visible",
                ShowsLock(seconds) && InCorner() && NoPauseNotice() && echo && !echo.isActiveAndEnabled &&
                warning && warning.isActiveAndEnabled && warning.text == words["listen.rooted"]);
            NativeHud.Draw(Exercises.Chef, Jobs.State(Exercises.Chef), 0);
            Check("chef sees the same countdown without a pause popup", ShowsLock(seconds) && InCorner() && NoPauseNotice());
            NativeHud.Draw(rat, Jobs.State(rat), 0);

            // 换边会重置本机界面。先确认倒计时跳秒时右上没有滞留的起始秒数。
            bool Frozen() => sink.FillAmountVar.Value == water && Stars() == 2 && Score() == 1 && GoalLock.Until == firstEnd;
            bool frozen = true, firstTick = false;
            timeout = Time.realtimeSinceStartup + seconds + 3;
            while (Now() < firstEnd && Time.realtimeSinceStartup < timeout)
            {
                frozen &= Frozen();
                if (!firstTick && ShowsLock(seconds - 1))
                {
                    firstTick = true;
                    Check("the first tick leaves no stale pause popup", NoPauseNotice());
                }
                if (ShowsLock(10))
                    break;
                yield return null;
            }
            Check("the countdown reaches 14 then 10 without a second timer", firstTick && ShowsLock(10) && NoPauseNotice());
            if (_failed != 0)
                yield break;
            NativeHud.Hide();
            Check("hiding the HUD also hides the separate countdown", !label.isActiveAndEnabled);

            // 真正松开 Tab，让 GameScreen 恢复短清单，再换边。协程先于 LateUpdate，
            // 取上一帧的服务器时刻核对实际画出的秒数。
            int displayed = 0;
            IEnumerator Settle(float delay)
            {
                yield return Delay(delay);
                displayed = GoalLockRules.DisplaySeconds(firstEnd - Now());
                yield return null;
            }
            bool Viewing(PlayerController actor) => game.GetControlledPlayerController() == actor &&
                Jobs.State(actor).GoalLockUntil == firstEnd && displayed > 0 && ShowsLock(displayed);
            LessonOverlay.Hidden = true;
            LayoutInput.Book = false;
            yield return Settle(.45f);
            Check("releasing Tab places the lock below the last visible task line", Viewing(rat) &&
                screen.TodoList.localScale.x < .5f && !lesson.gameObject.activeInHierarchy && BelowList());
            Snapshot("goal-lock-list");
            frozen &= Frozen();
            Exercises.SwitchSide();
            Room.Refresh();
            yield return Settle(.2f);
            Check("the controlled chef has no task list and keeps the same lock in the top left",
                Viewing(Exercises.Chef) && InCorner());
            Snapshot("goal-lock-chef");
            frozen &= Frozen();
            Exercises.SwitchSide();
            Room.Refresh();
            LessonOverlay.Hidden = false;
            yield return Settle(.2f);
            Check("practice hides the list and leaves its controls clear of the countdown", Viewing(rat) &&
                !todo.isActiveAndEnabled && lesson.gameObject.activeInHierarchy && LeftBelow(Box(lesson).min.y));
            Snapshot("goal-lock-practice");
            frozen &= Frozen();
            LayoutInput.Book = true;
            yield return Settle(.45f);
            Check("reopening Tab restores B/C and the corner countdown", Viewing(rat) && Pair(b, c) && InCorner());
            bool countedDown = false;
            while (Now() < firstEnd && Time.realtimeSinceStartup < timeout)
            {
                frozen &= Frozen();
                countedDown |= ShowsLock(1);
                yield return null;
            }
            yield return Delay(.24f);
            Room.Trace($"Goal lock B water={water:F6}->{sink.FillAmountVar.Value:F6} now={Now():F3} until={GoalLock.Until:F3}");
            Check("B water is frozen for the lock and resumes on expiry", frozen && Now() >= firstEnd &&
                sink.FillAmountVar.Value > water && !sink.IsCompleted && Stars() == 2);
            Check("the countdown reaches 1 and disappears", countedDown &&
                GoalLock.Until == 0 && Jobs.State(rat).GoalLockUntil == 0 && label && !label.isActiveAndEnabled);
            if (_failed != 0)
                yield break;

            // 从原版数字键答到最后一道，保留最后一次确认，用于模拟锁前发出、锁后才到的请求。
            keys[0].StartInteract(rat);
            Check("C keypad starts after expiry", pc.IsBeingHackedVar.Value && pc.Puzzles.Count > 0);
            for (int i = 0; i < pc.Puzzles.Count; i++)
            {
                var puzzle = pc.Puzzles[i];
                string answer = puzzle.Result.ToString();
                foreach (char digit in answer)
                    keys.First(key => key.GetComponentInChildren<TextMeshPro>().text == digit.ToString()).StartInteract(rat);
                Check($"C native answer {i + 1}", pc.CurrentPuzzleIndexVar.Value == i &&
                    pc.CurrentInputVar.Value.ToString() == answer);
                if (_failed != 0)
                    yield break;
                GoalInputs.HoldSubmit = i + 1 == pc.Puzzles.Count;
                enter.StartInteract(rat);
            }
            Check("last Submit pressed before B scores, held at the RPC boundary", GoalInputs.Pending.HasValue &&
                pc.CurrentPuzzleIndexVar.Value == pc.Puzzles.Count - 1);
            if (_failed != 0)
                yield break;

            // 仅缩短余下的蓄水时间。溢出、扣星、记分、下一轮锁定都由游戏更新。
            sink.FillAmountVar.Value = .9999f;
            timeout = Time.realtimeSinceStartup + 3;
            while (Stars() == 2 && Time.realtimeSinceStartup < timeout)
                yield return null;
            double secondEnd = GoalLock.Until;
            Check("B overflows, scores once and starts the next lock", sink.IsCompleted && game.GoalCompleted(b) &&
                Stars() == 1 && Score() == 2 && System.Math.Abs(secondEnd - Now() - seconds) < .15);
            if (_failed != 0)
                yield break;

            enter.StartInteract(rat);
            Check("new submit is blocked in the second lock", pc.CurrentPuzzleIndexVar.Value == pc.Puzzles.Count - 1);
            if (_failed != 0)
                yield break;
            pc.SubmitAnswerServerRpc(GoalInputs.Pending.Value);
            GoalInputs.Pending = null;
            yield return Delay(.35f);
            Room.Trace($"Goal pause again until={secondEnd:R} now={Now():R} label='{label?.text}' " +
                $"popups='{string.Join(" | ", screen.GameMessageParent.GetComponentsInChildren<GameMessageElement>().Select(i => i.MessageText.text))}'");
            Check("the second deadline restarts only the live countdown", ShowsLock(seconds) && NoPauseNotice());
            Check("C/D visible, delayed native answer delivered once", Pair(c, d) && pc.CompletedBy == rat &&
                pc.CurrentPuzzleIndexVar.Value == pc.Puzzles.Count);
            bool pending = !pc.IsCompleted && Now() < secondEnd;
            timeout = Time.realtimeSinceStartup + seconds + 3;
            while (Now() < secondEnd && Time.realtimeSinceStartup < timeout)
            {
                pending &= !pc.IsCompleted && !game.GoalCompleted(c) && Stars() == 1 && Score() == 2 &&
                    game.CurrentGameState.Value == GameState.InGame && GoalLock.Until == secondEnd;
                yield return null;
            }
            while (game.CurrentGameState.Value == GameState.InGame && Time.realtimeSinceStartup < timeout)
                yield return null;
            Room.Trace($"Goal lock C puzzle={pc.CurrentPuzzleIndexVar.Value}/{pc.Puzzles.Count} stars={Stars()} score={Score()} now={Now():F3} until={GoalLock.Until:F3} result={game.CurrentGameResult.Value}");
            Check("computer completion stays pending until expiry", pending && Now() >= secondEnd);
            Check("last star ends the native round once, without another lock", pc.IsCompleted &&
                game.GoalCompleted(c) && !game.GoalCompleted(d) && Stars() == 0 && Score() == 3 &&
                game.CurrentGameState.Value == GameState.GameEnd &&
                game.CurrentGameResult.Value == GameResult.RatsCompletedGoals && GoalLock.Until == 0);
            finished = true;
        }
        finally
        {
            if (!finished && _failed == 0)
                Check("goal lock check interrupted", false);
            if (TestingGoalLock)
            {
                TestingGoalLock = LayoutInput.Book = LessonOverlay.Hidden = false;
                GoalInputs.HoldSubmit = false;
                GoalInputs.Pending = null;
                Plugin.GoalLockSeconds = 0;
                GoalLock.Reset();
                if (game && game.IsSpawned)
                    game.InTestModeVar.Value = true;
            }
            Room.Trace($"GOAL LOCK CHECKS COMPLETE failures={_failed}");
            Application.Quit();
        }
    }
}
