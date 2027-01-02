using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RatLab.Advanced;
using RatLab.API;
using UnityEngine;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    // 只定位到实物旁的支撑面。带打火机时它会遮住中心射线，按原版交互清单判断能否点烛。
    private static IEnumerator RelightStand(RatController rat, Interactable target, bool hidden = false)
    {
        var point = target.transform.position;
        foreach (var side in new[] { Vector3.left, Vector3.back, Vector3.forward, Vector3.right })
        {
            var from = point + side * .235f + Vector3.up * .15f;
            if (!Physics.Raycast(from, Vector3.down, out var floor, .36f, Physics.DefaultRaycastLayers,
                    QueryTriggerInteraction.Ignore) || floor.normal.y < .85f ||
                !LayoutDrills.Supported(rat, floor.point, target.transform))
                continue;
            ReorderPosition(rat, floor.point, -side);
            yield return Delay(.22f);
            var body = rat.CharacterController;
            if (!body.isGrounded || LayoutDrills.Flat(body.bounds.center - floor.point).magnitude > .08f)
                continue;
            if (!hidden && !rat.HeldObject)
            {
                foreach (var wait in LayoutDrills.Aim(rat, target, -side))
                    yield return wait;
            }
            else
            {
                rat.FirstPersonCameraPosition.LookAt(point + Vector3.up * .14f);
                yield return Delay(.16f);
            }
            bool offered = rat.PossibleInteractables.Contains(target);
            if (hidden ? offered || LayoutDrills.FirstHit(rat, rat.FirstPersonCameraPosition.forward)
                    ?.GetComponentInParent<CandleInteractable>() != target : !offered)
                continue;
            Room.Trace($"Relight target={target.NetworkObjectId} at={point:F3} rat={body.bounds.center:F3} " +
                $"held={rat.HeldObject?.NetworkObjectId} offered={offered}");
            Check($"relight reaches {target.name} on its support", rat.CanControlCharacter() && rat.InFirstPerson() &&
                body.isGrounded && Vector3.Distance(body.bounds.center, point) < .5f);
            yield break;
        }
        Check($"relight can aim at {target.name} {target.NetworkObjectId} at {point:F3}", false);
    }

    // 原版每帧重填描边名单。下一步的那件要在里面，同类的其他东西不能跟着描。
    private static bool Outlined(GameGoal goal, RatController rat, Component target)
    {
        var shown = Object.FindAnyObjectByType<SmellovisionUpdater>().CustomPass.HighlightRenderers;
        bool Drawn(Component c) => c.GetComponentsInChildren<Renderer>().Any(shown.Contains);
        return TaskStep.Find(goal, rat) == target && Drawn(target) &&
            Object.FindObjectsByType<CandleInteractable>(FindObjectsSortMode.None).All(c => c == target || !Drawn(c)) &&
            Object.FindObjectsByType<PickUpInteractable>(FindObjectsSortMode.None).All(c => c == target || !Drawn(c));
    }

    // 单独进程。仅借用本机计分开关，不写完成集合、星数或个人分。
    private static IEnumerator CheckRelight()
    {
        const GameGoal goal = ServiceTask.Relight;
        var game = GameManager.instance;
        var rat = Exercises.Mice[0];
        var screen = GameCanvas.instance.GetScreen<GameScreen>();
        var copy = new TextTable(typeof(TaskBook), "tasks");
        var original = LayoutGoals();
        var move = DrillInput.Move;
        bool book = LayoutInput.Book;
        int pause = Plugin.GoalLockSeconds;
        bool started = false, finished = false;
        int need = Relight.Required, finish = 2 * need;
        // 长桌起手，再选别处的桌烛。保留没吹灭的作为对照，点回时不能拿它们交差。
        var lights = Object.FindObjectsByType<CandleInteractable>(FindObjectsSortMode.None)
            .Where(c => c.IsSpawned && c.isActiveAndEnabled && TableCandles.HasCollider(c))
            .OrderByDescending(c => TableCandles.Table(c) == DiningTable.Long)
            .ThenByDescending(c => c.transform.position.z).ToArray();
        var chosen = lights.Take(need).ToArray();
        var others = lights.Skip(need).ToArray();
        var altar = Object.FindObjectsByType<WaxineInteractable>(FindObjectsSortMode.None)
            .Select(c => (Candle: c, Lit: c.IsOnVar.Value)).ToArray();
        var ordinary = Object.FindAnyObjectByType<ExtinguishCandlesGoal>();
        var bell = Object.FindAnyObjectByType<BellInteractable>();
        float lastRing = bell ? bell.LastRingTimeVar.Value : 0;
        var lighters = Object.FindObjectsByType<PickUpInteractable>(FindObjectsSortMode.None)
            .Where(p => p && p.isActiveAndEnabled && p.IsSpawned && p.ItemId == "lighter" && p.HoldableByRat)
            .OrderByDescending(p => p.transform.position.y).ToArray();
        var lighter = lighters.FirstOrDefault(p => !p.HeldBy);
        var home = new Pose(rat.CharacterController.transform.position, rat.FirstPersonCameraPosition.rotation);
        var itemHome = lighter ? new Pose(lighter.transform.position, lighter.transform.rotation) : default;
        var lastHolder = lighter ? lighter.LastHeldBy : null;
        try
        {
            Check("relight requires a fresh isolated three-star test restaurant", Room.LegacyChecks && Room.Silent &&
                Room.HasArg("-ratlab-relight-check") && Isolation.LocalProfile && Round.Active &&
                game.CurrentLevel.Id == LevelId.Restaurant && game.InTestModeVar.Value && !TestingGoalLock &&
                game.GoalCountVar.Value == 3 && game.RestaurantRatingVar.Value == 3 && GoalLock.Until == 0 &&
                Round.ControlledPlayer(rat.OwnerClientId) == rat && !rat.HeldObject && game.ScoreDatas.Count == 1 &&
                !game.ScoreDatas[0].IsChefData && game.ScoreDatas[0].ClientId == rat.OwnerClientId);
            Check($"relight starts with {need} distinct table candles and a usable lighter", chosen.Length == need &&
                chosen.Select(c => c.NetworkObjectId).Distinct().Count() == need && lights.All(c => c.IsOnVar.Value) &&
                others.Length > 0 && altar.Length == 5 && ordinary && ordinary.IsSpawned &&
                ordinary.CandlesExtinguishedVar.Value == 0 && bell && bell.IsSpawned &&
                bell.RingTimesVar.Value == 0 && !bell.CompletedBy && lighter);
            if (_failed != 0)
                yield break;

            started = true;
            DrillInput.Move = Vector2.zero;
            TestingGoalLock = true;
            PrepareSafeNotes();
            game.InTestModeVar.Value = false;
            Plugin.GoalLockSeconds = 3;
            yield return CheckClueHighlights(bell);
            if (_failed != 0)
                yield break;

            var stock = new[] { GameGoal.PlayTape, GameGoal.ChewCables, GameGoal.RingBell, GameGoal.HackComputer };
            void Draw(GameGoal spare)
            {
                PracticeGoals.Replace((int)stock[0], (int)stock[1], (int)stock[2], (int)spare);
                ServiceTask.DrawPractice(game, GoalPool.Relight);
            }
            // 同一帧内暂时关闭所有原打火机的鼠拾取资格，验证无可用打火机时的退路。
            try
            {
                foreach (var item in lighters)
                    item.HoldableByRat = false;
                Draw(stock[3]);
                Check("relight skips the draw without a usable lighter", LayoutGoals().SequenceEqual(stock.Select(g => (int)g)));
            }
            finally
            {
                foreach (var item in lighters)
                    item.HoldableByRat = true;
            }
            Draw(GameGoal.ExtinguishCandles);
            Check("relight respects the original candle goal even in reserve", !game.ChosenGoalsContains(goal) &&
                game.ChosenGoals[3] == (int)GameGoal.ExtinguishCandles);
            Draw(stock[3]);
            var deck = LayoutGoals();
            var targets = AccessTools.FieldRefAccess<GameManager, Dictionary<GameGoal, IGameGoalObject>>(game, "goalToObject");
            Check("relight practice draw replaces only the eligible opening and keeps the spare",
                targets.TryGetValue(goal, out var card) && card is ServiceTask && card.GameGoal == goal &&
                !ServiceTask.Experimental && deck.SequenceEqual(new[] { (int)stock[0], 1008, (int)stock[2], (int)stock[3] }) &&
                !targets.ContainsKey(ServiceTask.Candles) && ReferenceEquals(targets[GameGoal.ExtinguishCandles], ordinary));
            if (_failed != 0)
                yield break;

            // 把刚抽中的卡往后排一位。服务铃由原版扣星，揭晓和暂停都跟着这一星发生。
            (deck[1], deck[2]) = (deck[2], deck[1]);
            LayoutGoals(deck);
            LayoutInput.Book = true;
            yield return Delay(.5f);
            var pages = screen.PlanParent.GetComponentsInChildren<PlanElement>(true);
            var first = chosen[0];
            bool Score(int done) => game.RestaurantRatingVar.Value == 3 - done &&
                game.ScoreDatas[0].GetValue(ScoreDataField_Rat.GoalsCompleted) == done &&
                game.GoalCompleted(goal) == (done == 2) && game.GoalCompleted(GameGoal.RingBell) == (done > 0);
            bool Flames(int step)
            {
                for (int i = 0; i < chosen.Length; i++)
                {
                    bool dark = step > i && step <= need + i;
                    if (chosen[i].IsOnVar.Value == dark)
                        return false;
                }
                return Relight.Status == step && ServiceTask.Progress == step << 4 &&
                    others.All(c => c.IsOnVar.Value) && altar.All(o => o.Candle.IsOnVar.Value == o.Lit) &&
                    ordinary.CandlesExtinguishedVar.Value == 0 && !ordinary.CompletedBy;
            }
            bool Held() => rat.HeldObject == lighter && lighter.HeldBy == rat && lighter.IsSpawned &&
                lighter.OwnerClientId == rat.OwnerClientId && lighter.LastHeldBy == rat;
            Component Nearest() => ServiceTask.FindNearest(goal, first.transform.position);
            bool OnlyCandle(CandleInteractable target) => lights.All(c => Emphasized(c) == (c == target));
            bool Visible(int step)
            {
                bool light = step >= need;
                int count = step % need;
                string text = copy.Format(light ? "relight.light" : "relight.goal", count, need);
                var next = chosen[count];
                return pages[2].GoalText.text.Contains(text) && pages[2].GoalText.text.Contains(Location.MainRestaurant.TranslateEnum()) &&
                    screen.TodoText.text.Contains(text) && screen.TodoText.text == screen.GetGoalsText() &&
                    ServiceTask.FindNearest(goal, next.transform.position) == next;
            }
            Check("relight stays hidden in third place without an action or scout marker",
                pages.Select(p => (int)p.MyGoal).SequenceEqual(deck) && pages[2].GoalText.text.Contains("???") &&
                !screen.TodoText.text.Contains(copy.Format("relight.goal", 0, need)) && !Nearest() &&
                lights.All(c => !c.CanBeInteractedBy(rat)) && Flames(0) && Score(0));
            var player = Object.FindAnyObjectByType<PlayTapeInteractable>();
            var tape = Object.FindAnyObjectByType<HauntedTape>();
            Check("active tape task emphasizes both the player and the loose tape",
                player && tape && Emphasized(player) && Emphasized(tape));
            Check("active bell is emphasized while hidden relight adds no candles or lighters",
                Emphasized(bell) && OnlyCandle(null) && !lighters.Any(Emphasized));
            if (_failed != 0)
                yield break;
            Snapshot("relight-hidden");
            LayoutInput.Book = false;
            yield return RelightStand(rat, first, hidden: true);
            if (_failed != 0)
                yield break;
            // 只用直接请求复现迟到或重复。所有有效步骤都必须从原生准星、提示与按键发起。
            first.ExtinguishServerRpc(new(rat));
            Check("relight rejects a hidden request in physical reach", Flames(0) && Score(0));
            yield return RelightStand(rat, bell);
            if (_failed != 0)
                yield break;
            Snapshot("relight-outline-bell");
            for (int i = 0; i < GameDifficultySettings.Current.BellRingAmount; i++)
            {
                yield return ReorderPress(rat, bell, "relight-bell", .60f);
                if (_failed != 0)
                    yield break;
            }
            double deadline = GoalLock.Until;
            yield return RelightStand(rat, first);
            yield return new WaitForFixedUpdate();
            var hud = new TextTable(typeof(NativeHud), "hud");
            Check("relight is revealed with a paused native interaction", Score(1) && Visible(0) &&
                deadline > game.NetworkManager.ServerTime.Time && screen.InteractElements.Any(e => e && e.Enable &&
                    e.ControlText.text == "" && Enumerable.Range(1, 3).Any(n => e.InteractText.text == hud.Format("goals.lock", n))));
            yield return ReorderTap(first.InteractionKey);
            first.ExtinguishServerRpc(new(rat));
            Check("relight rejects input and a delayed request during the same lock", GoalLock.Until == deadline &&
                Flames(0) && Score(1));
            float timeout = Time.realtimeSinceStartup + 5;
            while (GoalLock.Until > 0 && Time.realtimeSinceStartup < timeout)
                yield return null;
            yield return Delay(.15f);
            Check("relight accepts lit candles across the dining room", GoalLock.Until == 0 &&
                lights.All(c => c.CanBeInteractedBy(rat)));
            Check("completed bell loses emphasis while the tape task stays active",
                !Emphasized(bell) && Emphasized(player) && Emphasized(tape));
            if (_failed != 0)
                yield break;

            for (int step = 1; step <= finish; step++)
            {
                var candle = chosen[(step - 1) % need];
                if (step == need + 1)
                {
                    yield return RelightStand(rat, lighter);
                    if (_failed != 0)
                        yield break;
                    yield return Delay(.3f);
                    Check("relight outlines the lighter once enough candles are dark", Outlined(goal, rat, lighter));
                    var nearestDark = chosen.OrderBy(c =>
                        (c.transform.position - rat.CharacterController.transform.position).sqrMagnitude).First();
                    Check("relight emphasizes the loose lighter and the nearest dark candle together",
                        Emphasized(lighter) && OnlyCandle(nearestDark));
                    Snapshot("relight-outline-lighter");
                    yield return ReorderPress(rat, lighter, "relight-take-lighter");
                    Check("relight only offers the extinguished candles after picking up the lighter",
                        Held() && Flames(need) && Score(1) && chosen.All(c => c.CanBeInteractedBy(rat)) &&
                        others.All(c => !c.CanBeInteractedBy(rat)));
                }
                if (step != 1)
                    yield return RelightStand(rat, candle);
                bool lighting = step > need;
                yield return Delay(.3f);
                Check($"relight step {step} outlines only the candle within reach", Outlined(goal, rat, candle));
                Check($"relight step {step} emphasizes the eligible candle without any unused or held lighter",
                    OnlyCandle(candle) && !lighters.Any(Emphasized));
                Check($"relight step {step} uses the matching native action", (lighting ? Held() : !rat.HeldObject) &&
                    candle.GetText(rat) == (lighting ? "interact_light" : "interact_extinguish").Translate());
                if (_failed != 0)
                    yield break;
                Snapshot("relight-aim-" + step, width: 960, height: 540);
                yield return ReorderPress(rat, candle, "relight-" + step, .3f);
                Room.Trace($"Relight step={step} candle={candle.NetworkObjectId} held={rat.HeldObject?.NetworkObjectId} " +
                    $"packed={ServiceTask.Progress} stars={game.RestaurantRatingVar.Value} card={pages[2].GoalText.text}");
                Check($"relight step {step} changes only its own flame", Flames(step) && Score(step == finish ? 2 : 1) &&
                    (!lighting || Held()) && !candle.CanBeInteractedBy(rat));
                if (_failed != 0)
                    yield break;
                candle.ExtinguishServerRpc(new(rat));
                yield return Delay(.1f);
                Check($"relight step {step} rejects replay with the same hand", Flames(step) && Score(step == finish ? 2 : 1));
                if (step < finish)
                    Check($"relight step {step} refreshes the book, short list and remaining target", Visible(step));
                if (step == need)
                    Check("relight requires the lighter once enough candles are dark",
                        lights.All(c => !c.CanBeInteractedBy(rat)) && !screen.GetAlertWithId(ServiceAlerts.Relight));
                if (step == need || step == finish)
                {
                    LayoutInput.Book = true;
                    yield return Delay(.42f);
                    Snapshot("relight-book-" + step);
                    LayoutInput.Book = false;
                    yield return Delay(.28f);
                }
                if (_failed != 0)
                    yield break;
            }

            Check("relight credits only the last action to the rat, crosses off the page and reveals the spare",
                Score(2) && Relight.Last == rat && card.CompletedBy == rat && !Nearest() &&
                pages[2].GoalText.text.Contains("<s>") && pages[2].GoalText.text.Contains(copy.Format("relight.light", need, need)) &&
                game.GetCurrentGoals().SequenceEqual(new[] { stock[0], stock[3] }) &&
                screen.TodoText.text == screen.GetGoalsText() && screen.GameMessageParent.GetComponentsInChildren<GameMessageElement>()
                    .Count(e => e.MessageText.text == copy.Format("relight.complete", rat.UserNameVar.Value.ToString())) == 1);
            timeout = Time.realtimeSinceStartup + 5;
            while (GoalLock.Until > 0 && Time.realtimeSinceStartup < timeout)
                yield return null;
            chosen[need - 1].ExtinguishServerRpc(new(rat));
            yield return Delay(.25f);
            Check("relight completion survives an unlocked replay", GoalLock.Until == 0 && Held() && Flames(finish) && Score(2));
            Check("completed relight clears candle and lighter emphasis while the tape task remains",
                OnlyCandle(null) && !lighters.Any(Emphasized) && Emphasized(player) && Emphasized(tape));
            finished = true;
        }
        finally
        {
            if (!finished && _failed == 0)
                Check("relight interrupted", false);
            if (started)
            {
                LayoutInput.Book = book;
                DrillInput.Move = move;
                Plugin.GoalLockSeconds = pause;
                GoalLock.Reset();
                ServiceTask.Reset();
                if (game && game.IsSpawned)
                {
                    game.InTestModeVar.Value = true;
                    LayoutGoals(original);
                    if (bell && bell.IsSpawned)
                    {
                        bell.RingTimesVar.Value = 0;
                        bell.LastRingTimeVar.Value = lastRing;
                        bell.CompletedBy = null;
                    }
                    if (lighter && lighter.IsSpawned && lighter.HeldBy == rat)
                    {
                        lighter.Drop(rat);
                        lighter.LastHeldBy = lastHolder;
                        var body = lighter.GetComponent<Rigidbody>();
                        body.position = itemHome.position;
                        body.rotation = itemHome.rotation;
                        body.angularVelocity = Vector3.zero;
                    }
                    if (rat && rat.IsSpawned)
                        rat.TeleportTo(home.position, home.rotation);
                }
                TestingGoalLock = false;
            }
            Room.Trace($"RELIGHT CHECKS COMPLETE failures={_failed}");
            Application.Quit(_failed == 0 ? 0 : 1);
        }
    }
}
