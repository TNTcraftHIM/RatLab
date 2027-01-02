using System.Collections;
using System.Linq;
using FMODUnity;
using HarmonyLib;
using RatLab.Advanced;
using RatLab.API;
using RatLab.Rooms;
using Unity.Collections;
using UnityEngine;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    // 只数厨师那边会收到几次位置警报，不改原版。
    [HarmonyPatch]
    private static class PaperAlerts
    {
        internal static int Count;

        [HarmonyPrepare]
        private static bool Prepare() => Room.HasArg("-ratlab-paper-check");

        [HarmonyPostfix, HarmonyPatch(typeof(ServiceAlerts), "Alert")]
        private static void Heard(string station) => Count += station == ServiceAlerts.Paper ? 1 : 0;
    }

    // 只给移动和跳跃输入，鼠自己走、自己跳上去，落稳才算。
    private static IEnumerator PaperHop(string step, RatController rat, Vector3 feet)
    {
        var body = rat.CharacterController;
        var tick = new WaitForFixedUpdate();
        rat.FirstPersonCameraPosition.rotation = Quaternion.LookRotation(LayoutDrills.Flat(feet - body.bounds.center));
        yield return Delay(.1f);
        LayoutInput.Jump = true;
        yield return null;
        LayoutInput.Jump = false;
        bool airborne = false, landed = false;
        for (int i = 0; i < 180 && !landed; i++)
        {
            var delta = LayoutDrills.Flat(feet - body.bounds.center);
            var speed = LayoutDrills.Flat(rat.Velocity);
            airborne |= !body.isGrounded;
            landed = airborne && body.isGrounded && delta.magnitude < .06f && speed.magnitude < .004f;
            var move = delta - speed * (rat.Movement.Drag / (1 - rat.Movement.Drag));
            var basis = GameCamera.instance.transform;
            DrillInput.Move = move.magnitude < .02f ? Vector2.zero : new Vector2(
                Vector3.Dot(move.normalized, LayoutDrills.Flat(basis.right).normalized),
                Vector3.Dot(move.normalized, LayoutDrills.Flat(basis.forward).normalized));
            yield return tick;
        }
        DrillInput.Move = Vector2.zero;
        yield return Delay(.2f);
        Room.Trace($"Paper {step} feet={body.bounds.center - Vector3.up * body.bounds.extents.y:F3} wanted={feet:F3}");
        Check($"paper {step} lands by jumping", landed && body.isGrounded && Mathf.Abs(body.bounds.min.y - feet.y) < .08f);
    }

    private static void PaperControl(PlayerController to)
    {
        var from = GameManager.instance.GetControlledPlayerController();
        from.ControllingClientIdVar.Value = RatStatus.Parked;
        to.ControllingClientIdVar.Value = GameManager.instance.NetworkManagerReal.LocalClientId;
        Exercises.SnapView();
    }

    private static int PaperSheets() => Object.FindObjectsByType<PaperSheet>(FindObjectsSortMode.None).Length;

    // 原有垃圾和双厕补纸不计入纸架的在场上限。飞出的纸片另查生命周期。
    private static PickUpInteractable[] DispensedPaper() =>
        Object.FindObjectsByType<PickUpInteractable>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .Where(item => item.IsSpawned && ToiletSupply.IsDispensed(item)).ToArray();

    // 单人房只在抽纸任务揭晓时开放纸架。同一张图换掉抽纸牌，烧纸就只能提示散纸的起点。
    private static IEnumerator CheckPaperHints(int layout)
    {
        var screen = GameCanvas.instance.GetScreen<GameScreen>();
        var saved = LayoutGoals();
        string restroom = Location.RestRoom.TranslateEnum();
        string rackRoom = layout switch
        {
            NativeEastLoop.Layout => NativeEastLoop.Name,
            NativeOpenKitchen.Layout or NativeClosingTime.Layout => AnnexNames.Words["rooms.south-alley"],
            _ => restroom
        };
        string burn = StationWords.Format("napkins.goal", 0, NapkinTask.Required);
        bool Source(string room) => TaskViews(screen, ServiceTask.Napkins, burn,
            Location.MainRestaurant.TranslateEnum(), StationWords.Format("layout.paper", room));
        try
        {
            PracticeGoals.Replace((int)ServiceTask.Napkins, (int)ServiceTask.Paper);
            yield return Delay();
            var rack = GameObject.Find("paper dispenser");
            Check($"layout {layout} both lists name the room containing the dispenser exactly once",
                rack && NativeEastLoop.Area.Contains(rack.transform.position) == (rackRoom != restroom) &&
                TaskViews(screen, ServiceTask.Paper, StationWords.Format("paper.goal", 0, 20), rackRoom));
            Check($"layout {layout} only Tab names the working dispenser room as the paper source",
                PaperTask.CanPull && Source(rackRoom));

            PracticeGoals.Replace((int)ServiceTask.Napkins, (int)ServiceTask.Flour);
            yield return Delay();
            Check($"layout {layout} the loose paper stays in the restroom when the dispenser is off",
                !PaperTask.CanPull && Source(restroom));
            string storage = Location.StorageRoom.TranslateEnum();
            string shelf = layout == NativeDispatch.Layout ? NativeDispatch.Name : Location.Kitchen.TranslateEnum();
            Check($"layout {layout} the sack rooms already include a knife",
                TaskViews(screen, ServiceTask.Flour, StationWords.Format("flour.goal", 0, FlourTask.Required),
                    StationWords.Format("layout.pair", storage, shelf), StationWords.Format("flour.sacks", storage, shelf),
                    Location.Multiple.TranslateEnum()));
            if (layout == 0)
                yield return CheckKitchenHighlights(Exercises.Mice[0]);
        }
        finally { LayoutGoals(saved); }
        yield return null;
    }

    // 原图这时同时揭晓烧纸和割袋。叼起一件材料只应收回它这一类的粗边。
    private static IEnumerator CheckKitchenHighlights(RatController rat)
    {
        var loose = Object.FindObjectsByType<PickUpInteractable>(FindObjectsSortMode.None)
            .Where(p => p.IsSpawned && p.isActiveAndEnabled && p.HoldableByRat && !p.HeldBy).ToArray();
        var knives = loose.Where(p => p.ItemId == "knife").ToArray();
        var paper = loose.Where(p => p.ItemId == "paper" && p.TryGetComponent<Cloggable>(out _)).ToArray();
        var sacks = Enumerable.Range(0, TaskAmounts.Hardest).Select(FlourTask.Sack).Where(s => s).ToArray();
        var candles = Object.FindObjectsByType<CandleInteractable>(FindObjectsSortMode.None)
            .Where(c => c.IsSpawned && c.isActiveAndEnabled && c.IsOnVar.Value && TableCandles.HasCollider(c)).ToArray();
        Check("flour emphasizes every uncut sack",
            FlourTask.Status == 0 && sacks.Length > 1 && sacks.All(Emphasized));
        Check("flour emphasizes every loose knife",
            !rat.HeldObject && knives.Length > 0 && knives.All(Emphasized));
        // 原图只预置一团纸，散物区另按空位生成。逐件核对现场实际可拿的纸团。
        Check("burning paper emphasizes every loose paper ball", paper.Length > 0 && paper.All(Emphasized));
        Check("burning paper emphasizes every lit candle without lighters",
            candles.Length > 1 && candles.All(Emphasized) && !loose.Any(p => p.ItemId == "lighter" && Emphasized(p)));
        Check("scouting still picks the nearest eligible sack and candle",
            sacks.All(s => ServiceTask.FindNearest(ServiceTask.Flour, s.bounds.center) == s) &&
            candles.All(c => ServiceTask.FindNearest(ServiceTask.Napkins, c.transform.position) == c));
        if (_failed != 0)
            yield break;

        var knife = knives[0];
        knife.StartInteract(rat);
        yield return Delay();
        Check("taking a knife leaves all sacks and the other task emphasized but no knives",
            rat.HeldObject == knife && knife.HeldBy == rat && !knives.Any(Emphasized) &&
            sacks.All(Emphasized) && paper.All(Emphasized) && candles.All(Emphasized));
        if (knife.HeldBy == rat)
            knife.Drop(rat);
        yield return Delay();
        Check("dropping the knife restores all knife outlines", !rat.HeldObject && knives.All(Emphasized));
    }

    // 录像带占住首位。纸架可用时，练习指定的抽纸任务应落在第二位。
    private static Interactable PaperRound(GameManager game)
    {
        TestingGoalLock = true;
        game.InTestModeVar.Value = false;
        PracticeGoals.Replace((int)GameGoal.PlayTape, (int)GameGoal.ChewCables, (int)GameGoal.RingBell, (int)GameGoal.HackComputer);
        ServiceTask.DrawPractice(game, GoalPool.Paper);
        var rack = GameObject.Find("paper dispenser");
        Check("paper draw replaces one opening goal and hangs one local prompt on the dispenser", game.ChosenGoals[1] == (int)ServiceTask.Paper &&
            game.ChosenGoals.Count == 4 && rack.GetComponents<PaperDispenser>().Length == 1 && !rack.GetComponent<PaperDispenser>().IsSpawned &&
            !rack.GetComponentInParent<Unity.Netcode.NetworkObject>() && PaperTask.Status == 0);
        return rack.GetComponent<PaperDispenser>();
    }

    // 单独进程，走原版餐厅。两只鼠轮着抽满二十张，返厅再开一局，最后退回大厅。
    private static IEnumerator CheckPaper()
    {
        var game = GameManager.instance;
        var screen = GameCanvas.instance.GetScreen<GameScreen>();
        var copy = new TextTable(typeof(TaskBook), "tasks");
        var (first, second, chef) = (Exercises.Mice[0], Exercises.Mice[1], Exercises.Chef);
        var into = Vector3.left;
        bool Aimed(RatController rat, Interactable rack) => rat.PossibleInteractables.Contains(rack);
        IEnumerator Pull(RatController rat, Interactable rack, int times)
        {
            for (int i = 0; i < times; i++)
            {
                int before = PaperTask.Status;
                yield return ReorderTap(rack.InteractionKey);
                yield return Delay(.55f);
                if (PaperTask.Status != before + 1 || PaperTask.Last != rat)
                    Check($"paper pull {before + 1} by {rat.NetworkObjectId} counts once, got {PaperTask.Status}", false);
            }
        }
        try
        {
            Check("paper starts in the stock three-star restaurant", Isolation.LocalProfile && Restaurant.Layout == 0 &&
                game.RestaurantRatingVar.Value == 3 && game.GoalCountVar.Value == 3 && first.IsControlled);
            yield return CheckPaperHints(0);
            var rack = PaperRound(game);
            if (_failed != 0)
                yield break;
            yield return Delay(.3f);
            Check("paper shows on the short list before anyone pulls", screen.TodoText.text.Contains(copy.Format("paper.goal", 0, 20)));
            Check("paper emphasizes the dispenser alongside the tape without unrelated items",
                Emphasized(rack) && TapeMaterials() &&
                !Object.FindObjectsByType<CandleInteractable>(FindObjectsSortMode.None).Any(Emphasized));
            Check("paper scouting points to the dispenser",
                ServiceTask.FindNearest(ServiceTask.Paper, first.transform.position) == rack);

            // 从地上跳到垃圾桶沿，再跳上掀开的桶盖。
            ReorderPosition(first, new Vector3(7.2f, .003f, -13.32f), into);
            yield return Delay(.5f);
            rack.transform.GetPositionAndRotation(out var at, out _);
            first.FirstPersonCameraPosition.LookAt(at);
            yield return Delay(.2f);
            Check("paper is out of reach from the floor", !Aimed(first, rack));
            yield return PaperHop("bin", first, new Vector3(6.66f, .96f, -13.32f));
            yield return PaperHop("lid", first, new Vector3(6.39f, 1.31f, -13.32f));
            foreach (var wait in LayoutDrills.Aim(first, rack, into))
                yield return wait;
            Check("paper is selected from the bin lid by the stock crosshair", LayoutDrills.Selected(first, rack));
            if (_failed != 0)
                yield break;
            Snapshot("paper-prompt", width: 1600, height: 900);
            RuntimeManager.StudioSystem.getEvent("event:/Interactions/Pickup", out var pickup);
            pickup.getInstanceCount(out int quiet);
            yield return ReorderPress(first, rack, "paper-first", 0);
            pickup.getInstanceCount(out int heard);
            Room.Trace($"Paper sound instances {quiet} -> {heard}, sheets={PaperSheets()}, prompt={copy.Format("paper.pull", 0, 20)}");
            Check("one press pulls one sheet with a sound and tells the chef once", PaperTask.Status == 1 && PaperSheets() == 1 &&
                heard == quiet + 1 && PaperAlerts.Count == 1 && !Aimed(first, rack));
            var dispensed = DispensedPaper();
            Check("the first pull also creates one real, cloggable paper ball", dispensed.Length == 1 &&
                dispensed[0].ItemId == "paper" && dispensed[0].HoldableByRat && dispensed[0].isActiveAndEnabled &&
                dispensed[0].TryGetComponent<Cloggable>(out _) && dispensed[0].TryGetComponent<Collider>(out var hit) && hit.enabled);
            yield return ReorderTap(rack.InteractionKey);
            Check("a second press within half a second does nothing", PaperTask.Status == 1 && PaperAlerts.Count == 1 &&
                DispensedPaper().SequenceEqual(dispensed));
            yield return Delay(.12f);
            Snapshot("paper-sheet", width: 1600, height: 900);
            yield return Delay(1f);
            Check("the sheet is gone and the prompt returns with the new count", PaperSheets() == 0 && Aimed(first, rack) &&
                rack.GetText(first) == copy.Format("paper.pull", 1, 20) && screen.TodoText.text.Contains(copy.Format("paper.goal", 1, 20)));
            yield return Pull(first, rack, 9);
            var full = DispensedPaper();
            Check("ten pulls count and alert even when the paper supply is full", PaperTask.Status == 10 &&
                PaperAlerts.Count == 10 && full.Length == PaperSupply.DispenserLimit);

            // 换成厨师看一眼同一个警报。
            PaperControl(chef);
            yield return Delay(.6f);
            game.ShowAlertWithIdClientRpc(rack.transform.position, new FixedString64Bytes(ServiceAlerts.Paper));
            yield return Delay(.5f);
            var marker = screen.GetAlertWithId(ServiceAlerts.Paper);
            Room.Trace($"Paper chef marker={marker}");
            Check("the chef sees the stock mark at the dispenser and cannot pull", marker && marker.WorldPos == rack.transform.position &&
                !rack.CanBeInteractedBy(chef));
            Snapshot("paper-chef", width: 1600, height: 900);

            // 第二只鼠从桶沿跳上洗手台，接着抽完。
            PaperControl(second);
            yield return Delay(.6f);
            ReorderPosition(second, new Vector3(7.2f, .003f, -13.32f), into);
            yield return Delay(.5f);
            yield return PaperHop("bin again", second, new Vector3(6.66f, .96f, -13.2f));
            yield return PaperHop("sink", second, new Vector3(6.47f, 1.41f, -12.85f));
            foreach (var wait in LayoutDrills.Aim(second, rack, (rack.transform.position - second.CharacterController.bounds.center).normalized))
                yield return wait;
            Check("paper is selected from the sink", Aimed(second, rack));
            if (_failed != 0)
                yield break;
            yield return Pull(second, rack, 9);
            Check("the second rat carries on from ten", PaperTask.Status == 19 && game.RestaurantRatingVar.Value == 3);
            yield return ReorderTap(rack.InteractionKey);
            yield return Delay(.4f);
            Room.Trace($"Paper end status={PaperTask.Status} stars={game.RestaurantRatingVar.Value} alerts={PaperAlerts.Count} " +
                $"credit={ServiceTask.Status(ServiceTask.Paper)} last={PaperTask.Last?.NetworkObjectId} second={second.NetworkObjectId}");
            Check("the twentieth pull takes one star, credits that rat and closes the dispenser", game.GoalCompleted(ServiceTask.Paper) &&
                game.RestaurantRatingVar.Value == 2 && game.ScoreDatas[0].GetValue(ScoreDataField_Rat.GoalsCompleted) == 1 &&
                PaperTask.Last == second && PaperAlerts.Count == 20 && !rack.CanBeInteractedBy(second) &&
                screen.GameMessageParent.GetComponentsInChildren<GameMessageElement>().Any(e =>
                    e.MessageText.text == copy.Format("paper.complete", second.UserNameVar.Value.ToString())));
            LayoutInput.Book = true;
            yield return Delay(.5f);
            Check("the book crosses the task off", screen.PlanParent.GetComponentsInChildren<PlanElement>().Any(page =>
                page.MyGoal == ServiceTask.Paper && page.GoalText.text.Contains("<s>") && page.GoalText.text.Contains("20/20")));
            Snapshot("paper-book", width: 1600, height: 900);
            LayoutInput.Book = false;
            yield return Delay(1f);
            Check("only the paper balls remain after the sheet animation", PaperSheets() == 0 &&
                full.All(item => item && item.IsSpawned) && DispensedPaper().Length == PaperSupply.DispenserLimit);
            if (_failed != 0)
                yield break;

            // 返厅再开一局。旧场景连同旧的提示一起没了，新场景重新挂，次数从零起。
            IEnumerator Leave()
            {
                ServiceTask.Reset();
                game.InTestModeVar.Value = true;
                TestingGoalLock = false;
                game.ReturnToLobby();
                yield return Delay(2f);
            }
            int round = Round.Id;
            yield return Leave();
            float limit = Time.realtimeSinceStartup + 60;
            while ((!Room.Ready || Round.Id == round) && Time.realtimeSinceStartup < limit)
                yield return null;
            yield return Delay(1f);
            Check("a second round loads in a fresh scene", Room.Ready && Round.Id > round && !rack && !first &&
                full.All(item => !item || !item.IsSpawned) && DispensedPaper().Length == 0);
            if (_failed != 0)
                yield break;
            rack = PaperRound(game);
            first = Exercises.Mice[0];
            yield return Delay(.3f);
            ReorderPosition(first, new Vector3(6.39f, 1.31f, -13.32f), into);
            yield return Delay(.5f);
            foreach (var wait in LayoutDrills.Aim(first, rack, into))
                yield return wait;
            yield return ReorderPress(first, rack, "paper-again");
            Check("the second round counts from one and can dispense again", PaperTask.Status == 1 &&
                PaperAlerts.Count == 21 && DispensedPaper().Length == 1);
            var state = game.CurrentGameState;
            yield return Leave();
            Check("back in the lobby without the task", !rack && PaperSheets() == 0 && state.Value != GameState.InGame);
        }
        finally
        {
            Room.Trace($"PAPER CHECKS COMPLETE failures={_failed}");
            Application.Quit(_failed == 0 ? 0 : 1);
        }
    }
}
