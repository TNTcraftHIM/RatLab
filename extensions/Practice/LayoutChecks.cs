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
    internal static bool TestingLayouts { get; private set; }

    private static readonly GameGoal[] WallPair = { GameGoal.TriggerAlarm, GameGoal.ChewCables };

    // 消耗原生道具的测试各用一局，不能复用上一项留下的物品和计分。
    private static IEnumerator CheckStationSection(string section)
    {
        if (!Room.HasArg("-ratlab-verify") || !Room.Silent || !Round.Active ||
            !GameManager.instance.InTestModeVar.Value || GameManager.instance.CurrentLevel.Id != LevelId.Restaurant)
        {
            Check("station checks require an isolated original restaurant", false);
            yield break;
        }
        switch (section)
        {
            case "tv":
                yield return CheckTVStations();
                break;
            case "coffee":
                yield return CheckCoffeeStations();
                break;
            case "safe":
                yield return CheckSafeStations();
                break;
            case "phone":
                Room.Select(Course.Layout);
                yield return Delay(.45f);
                yield return CheckPhoneClue();
                break;
            case "wine":
                Room.Select(Course.Layout);
                yield return Delay(.45f);
                yield return CheckWineStations();
                break;
            case "wiring":
                yield return Room.HasArg("-ratlab-wire-shuffle") ? CheckShuffledWires() : CheckCrossRoomCables();
                break;
            default:
                Check("known station section " + section, false);
                break;
        }
    }

    private static int[] LayoutGoals() => PracticeGoals.Snapshot();

    private static void LayoutGoals(IEnumerable<int> goals) =>
        PracticeGoals.Replace(goals as int[] ?? goals.ToArray());

    private static Vector3 ButtonHome(NewAlarmInteractable alarm) =>
        AccessTools.FieldRefAccess<NewAlarmInteractable, Vector3>(alarm, "buttonStartPos");

    private static bool Near(Vector3 a, Vector3 b) => (a - b).sqrMagnitude < .000009f;

    private static IEnumerator CheckLayouts()
    {
        var game = GameManager.instance;
        var rat = Exercises.Mice[0];
        var screen = GameCanvas.instance.GetScreen<GameScreen>();
        if (!Room.HasArg("-ratlab-verify") || !Room.Silent || !Round.Active || Restaurant.Layout != 0 ||
            !game.InTestModeVar.Value || game.CurrentLevel.Id != LevelId.Restaurant)
        {
            Check("layouts need the original restaurant in an isolated practice room", false);
            yield break;
        }
        // 两厕课刚退出时测试标记已恢复，原生 ElectricalBox.Update 要到下一帧才会重新打开门。
        yield return null;
        var alarm = Object.FindAnyObjectByType<NewAlarmInteractable>();
        var box = Object.FindAnyObjectByType<ElectricalBox>();
        var owners = AccessTools.FieldRefAccess<GameManager, Dictionary<GameGoal, IGameGoalObject>>(game, "goalToObject");
        if (!alarm || !box || !alarm.IsSpawned || !box.IsSpawned || alarm.IsCompleted || box.IsCompleted ||
            alarm.CompletionsVar.Value != 0 || box.CurrentCableIndexVar.Value != 0 ||
            !owners.TryGetValue(alarm.GameGoal, out var a) || !ReferenceEquals(a, alarm) ||
            !owners.TryGetValue(box.GameGoal, out var b) || !ReferenceEquals(b, box))
        {
            Check("native goals registered and untouched", false);
            yield break;
        }
        var alarmHome = new Pose(alarm.transform.position, alarm.transform.rotation);
        var boxHome = new Pose(box.transform.position, box.transform.rotation);
        var button = ButtonHome(alarm);
        var hinge = box.DoorHingeTransform.localRotation;
        int puzzle = box.PuzzleIndexVar.Value;
        var cables = box.GetComponentsInChildren<CutCableInteractable>();
        if (cables.Length != 4 || !cables.All(c => c.IsSpawned && c.isActiveAndEnabled && c.BrokenCable && !c.BrokenCable.activeSelf) ||
            cables.Select(c => c.Cable).Distinct().Count() != 4)
        {
            Check("four distinct native cables ready", false);
            yield break;
        }
        var oldAlarmOwner = alarm.CompletedBy;
        var oldBoxOwner = box.CompletedBy;
        int initialDigit = alarm.SelectedNumberVar.Value;
        float timer = AccessTools.FieldRefAccess<NewAlarmInteractable, float>(alarm, "succesTimer");
        float messageTime = AccessTools.FieldRefAccess<NewAlarmInteractable, float>(alarm, "topTermTimer");
        int messageIndex = AccessTools.FieldRefAccess<NewAlarmInteractable, int>(alarm, "curTopIndex");
        string message = alarm.TopText.text;
        var goals = LayoutGoals();
        var move = DrillInput.Move;
        try
        {
            DrillInput.Move = Vector2.zero;
            Room.Select(Course.Layout);
            yield return Delay(.65f);
            int firstPlan = Restaurant.Layout;
            if (firstPlan == 0)
            {
                Check("first restaurant draw applied", false);
                yield break;
            }
            int altar = Seating.Site(firstPlan, 0);
            var pentagram = Object.FindAnyObjectByType<Pentagram>();
            Check("ritual and all five lights moved together", altar != 1 &&
                Vector3.Distance(pentagram.transform.position, Restaurant.Place(altar)) < .1f &&
                pentagram.GetComponentsInChildren<WaxineInteractable>().Count(x =>
                    Vector3.Distance(x.transform.position, pentagram.transform.position) < .8f) == 5 &&
                pentagram.UsesLeftVar.Value == 3);
            Snapshot("ritual");
            for (int i = 1; i < Seating.Objects; i++)
            {
                Exercises.NextTable();
                yield return Delay(.38f);
                int site = Seating.Site(firstPlan, i);
                foreach (var goal in Restaurant.Goals.Where(g => Restaurant.Station(g) == i))
                    Check("map label " + goal, goal.GetGoalLocation() == Restaurant.Room(site));
                Check("tour room label " + i, Exercises.Station.Contains(Restaurant.SiteName(site)) &&
                    (i < 5 || Exercises.Station.Contains(LayoutDrills.Label(i))));
                Snapshot("station-" + i);
            }
            Exercises.NextTable();
            Check("tour cycles back to the altar", Exercises.Station.Contains(Room.Lessons["tour.altar"]));
            Room.Select(Course.Layout);
            yield return Delay(.4f);
            Check("reshuffle changes altar", Seating.Site(Restaurant.Layout, 0) != altar);
            yield return CheckStations();
            yield return CheckWallHints(rat, screen, box);
            if (!Round.Active || !game.GetCurrentGoals().SequenceEqual(WallPair))
            {
                Check("wall pair ready in the local round", false);
                yield break;
            }
            yield return CheckWallRoutes(alarm, box, cables, Seating.DiningAlarm, Seating.EastBox);
            // 先查已经完成的机关能否带着进度回家，再由练习房还原题目。
            Restaurant.Apply(0);
            yield return Delay(.35f);
            Check("reset keeps both native completions", game.GoalIsCompleteNow(alarm.GameGoal) &&
                game.GoalIsCompleteNow(box.GameGoal) && alarm.CompletedBy == rat && box.CompletedBy == rat &&
                cables.All(c => !c.gameObject.activeSelf && c.BrokenCable.activeInHierarchy));
            Check("original locations restored", Restaurant.Layout == 0 && GameGoal.PrankCall.GetGoalLocation() == Location.Hearth &&
                alarm.GameGoal.GetGoalLocation() == Location.Entrance && box.GameGoal.GetGoalLocation() == Location.StorageRoom &&
                screen.TodoText.text == screen.GetGoalsText() && screen.TodoText.text.Contains(Location.Entrance.TranslateEnum()));
            var velocity = AccessTools.FieldRefAccess<NewAlarmInteractable, Vector3>(alarm, "buttonVelo");
            Room.Trace($"Layout reset alarm={alarm.transform.position:F4} button={alarm.Button.position:F4} " +
                $"home={button:F4} cache={ButtonHome(alarm):F4} velocity={velocity:F4} box={box.transform.position:F4} " +
                $"hinge={hinge.eulerAngles.z:F2}->{box.DoorHingeTransform.localEulerAngles.z:F2} puzzle={puzzle}->{box.PuzzleIndexVar.Value}");
            Check("alarm pose restored", Near(alarm.transform.position, alarmHome.position) &&
                Quaternion.Angle(alarm.transform.rotation, alarmHome.rotation) < .1f);
            Check("alarm spring restored", Near(ButtonHome(alarm), button) &&
                Near(alarm.Button.position, button) && Near(velocity, Vector3.zero));
            Check("box pose restored", Near(box.transform.position, boxHome.position) &&
                Quaternion.Angle(box.transform.rotation, boxHome.rotation) < .1f);
            Check("door and puzzle restored", Quaternion.Angle(box.DoorHingeTransform.localRotation, hinge) < .1f &&
                box.PuzzleIndexVar.Value == puzzle);
        }
        finally
        {
            LayoutInput.Jump = LayoutInput.Book = false;
            DrillInput.Move = move;
            game.InTestModeVar.Value = true;
            TestingLayouts = false;
            Restaurant.Apply(0);
            alarm.CompletedBy = oldAlarmOwner;
            alarm.IsCompletedVar.Value = false;
            alarm.CompletionsVar.Value = 0;
            alarm.SelectedNumberVar.Value = initialDigit;
            AccessTools.FieldRefAccess<NewAlarmInteractable, float>(alarm, "succesTimer") = timer;
            AccessTools.FieldRefAccess<NewAlarmInteractable, float>(alarm, "topTermTimer") = messageTime;
            AccessTools.FieldRefAccess<NewAlarmInteractable, int>(alarm, "curTopIndex") = messageIndex;
            alarm.TopText.text = message;
            box.CompletedBy = oldBoxOwner;
            box.CurrentCableIndexVar.Value = 0;
            foreach (var cable in cables)
            {
                cable.BrokenCable.SetActive(false);
                cable.gameObject.SetActive(true);
            }
            LayoutGoals(goals);
            Room.Select(Course.Sprint);
        }
        yield return Delay(.7f);
        Check("layout course returns to the original goals", LayoutGoals().SequenceEqual(goals) &&
            !screen.AlertMessageElements.Any(IsObjectivePin) && !alarm.IsCompleted && !box.IsCompleted &&
            alarm.SelectedNumberVar.Value == initialDigit && alarm.CompletionsVar.Value == 0 && box.CurrentCableIndexVar.Value == 0 &&
            alarm.CompletedBy == oldAlarmOwner && box.CompletedBy == oldBoxOwner &&
            cables.All(c => c.isActiveAndEnabled && !c.BrokenCable.activeSelf));
    }

    private static IEnumerator CheckStations()
    {
        var saved = LayoutGoals();
        try
        {
            // 练习模式允许全部任务。让真实任务卡都执行原版 Update，短清单只显示前两个。
            LayoutGoals(WallPair.Concat(Restaurant.Goals.Except(WallPair)).Select(g => (int)g));
            yield return CheckStationPlans();
        }
        finally { LayoutGoals(saved); }
    }

    // 从摆位表独立算出是否需要绕路。原版题名可以另有短译文，不能拿长题名去比短清单。
    private static bool StationHint(PlanElement page, GameGoal goal, int plan, string sum = null)
    {
        int site = Seating.Site(plan, Restaurant.Station(goal));
        var (key, source) = goal switch
        {
            GameGoal.SleepingPill => ("layout.pill", Restaurant.Room(Seating.Site(plan, 8))),
            GameGoal.PlayTape => ("layout.tape", Restaurant.Room(Seating.Site(plan, 10))),
            _ => ("layout.note", Restaurant.NoteRoom(site))
        };
        string place = Restaurant.SiteName(site);
        string clue = source == Location.None || source == Restaurant.Room(site) ? "" :
            StationWords.Format(key, source.TranslateEnum());
        string detail = PlanElement.GetGoalText(goal);
        string title = PlanElement.GetGoalText(goal, true);
        string line = clue == "" ? "" : "\n<i>" + clue + "</i>";
        // 隔离的密码合计试验会在末尾另加一段，原版便签提示只给房名。
        string body = sum == null ? detail : detail.Replace(" · " + sum, "");
        return page && page.GoalText.text.Contains(detail) && page.GoalText.text.Contains(place) &&
            Restaurant.ClueText(goal) == clue && body == body.Split('\n')[0] + line &&
            PlanElement.GetGoalText(goal, true, true) == title + " <size=70%>(" + place + ")</size>" &&
            (clue == "" || !title.Contains(clue));
    }

    private static readonly TextTable StationWords = new(typeof(Restaurant), "tasks");

    // 读实际写入的卡片和短清单。原版地点行与材料来源分开核对，防止搬房后多留一条旧地点。
    private static bool TaskViews(GameScreen screen, GameGoal goal, string caption, string room,
        string clue = null, string bookRoom = null)
    {
        var page = screen.PlanParent.GetComponentsInChildren<PlanElement>(true).FirstOrDefault(p => p.MyGoal == goal);
        string title = "• " + caption;
        string book = title + (clue == null ? "" : "\n<i>" + clue + "</i>") +
            "\n<i>" + "label_location".Translate(LocParam.Create("location", bookRoom ?? room));
        string list = title + " <size=70%>(" + room + ")</size>";
        return page && page.GoalText.text == book && PlanElement.GetGoalText(goal, true) == title &&
            screen.TodoText.text == screen.GetGoalsText() && screen.TodoText.text.Split('\n').Contains(list);
    }

    private static IEnumerator CheckStationPlans()
    {
        var screen = GameCanvas.instance.GetScreen<GameScreen>();
        var altar = Object.FindAnyObjectByType<Pentagram>();
        var bell = Object.FindAnyObjectByType<BellInteractable>();
        var phone = Object.FindAnyObjectByType<PhoneInteractable>();
        var computer = Object.FindAnyObjectByType<Computer>();
        var ring = GameObject.Find("RingInteractable");
        var alarm = Object.FindAnyObjectByType<NewAlarmInteractable>();
        var box = Object.FindAnyObjectByType<ElectricalBox>();
        var cables = box.GetComponentsInChildren<CutCableInteractable>();
        var mouse = Exercises.Mice[0];
        var lighter = Object.FindObjectsByType<PickUpInteractable>(FindObjectsSortMode.None)
            .First(p => p.ItemId == "lighter" && !p.HeldBy);
        var desk = computer.transform.position;
        var originals = Object.FindObjectsByType<HighlightIfActive>(FindObjectsSortMode.None).Length;
        var landings = new HashSet<(int, int)>();
        var rows = new HashSet<string>();
        var buttonOffset = alarm.ButtonTarget.position - alarm.Button.position;
        var homeTurn = Quaternion.Inverse(Restaurant.Rotation(Seating.Site(Restaurant.Layout, 6))) * box.transform.rotation;
        bool sample = Room.HasArg("-ratlab-v17-check") && !Room.HasArg("-ratlab-layout-check");
        // 综合检查保留五个代表场景。专项逐一摆放，最后留下基础组末案给后面的机关操作。
        var plans = sample ? new[] { 1, 9, 17, 25, 32 } :
            Enumerable.Range(1, Seating.Plans).Where(n => n != Seating.MainPlans).Append(Seating.MainPlans).ToArray();
        foreach (int n in plans)
        {
            int plan = Seating.Compose((n - 1) % Seating.Altars + 1, n);
            int Site(int station) => Seating.Site(plan, station);
            Vector3 Table(int station) => Restaurant.Place(Site(station));
            rows.Add(string.Join(",", Enumerable.Range(1, Seating.Objects - 1).Select(Site)));
            Restaurant.Apply(plan);
            if (n == Seating.Plans)
            {
                Restaurant.Apply(plan + 1);
                Restaurant.Apply(plan + 2);
                Restaurant.Apply(-1);
                Check("last allowed layout survives invalid altar and plan numbers",
                    Restaurant.Layout == plan && Site(5) == Seating.DiningAlarm && Site(6) == Seating.BarBox);
            }
            yield return null;
            yield return Delay(.10f);
            Check($"layout {n} applied without closed shelves", Restaurant.Layout == plan &&
                !Seating.Uses(plan, 11) && !Seating.Uses(plan, 13) && !Seating.Uses(plan, 27));
            if (Restaurant.Layout != plan)
                yield break;
            var pages = screen.PlanParent.GetComponentsInChildren<PlanElement>(true);
            foreach (var goal in Restaurant.Goals)
            {
                int site = Site(Restaurant.Station(goal));
                string location = Restaurant.SiteName(site);
                var page = pages.FirstOrDefault(p => p.MyGoal == goal);
                Check($"layout {n} short and Tab location {goal}", location.Length > 0 &&
                    goal.GetGoalLocation() == Restaurant.Room(site) &&
                    PlanElement.GetGoalText(goal, true, true).Contains(location) && page && page.GoalText.text.Contains(location));
                string key = goal switch
                {
                    GameGoal.RingBell when site != 7 => "layout.bell",
                    GameGoal.OpenSafe when site != 33 => "layout.safe",
                    GameGoal.PushBottle when site != 36 => "layout.bottle",
                    _ => null
                };
                if (key != null)
                {
                    string caption = StationWords[key];
                    Check($"layout {n} neutral title for {goal} on Tab, todo and scout", page &&
                        page.GoalText.text.Contains(caption) && PlanElement.GetGoalText(goal, true, true).Contains(caption) &&
                        PlanElement.GetGoalText(goal, true).Contains(caption));
                }
                if (goal is GameGoal.SleepingPill or GameGoal.PlayTape or GameGoal.OpenSafe)
                    Check($"layout {n} only Tab names a required detour for {goal}", StationHint(page, goal, plan));
            }
            Check($"layout {n} cached pair", screen.TodoText.text == screen.GetGoalsText() &&
                WallPair.All(goal => screen.TodoText.text.Contains(PlanElement.GetGoalText(goal, true, true))));
            Check($"layout {n} original furniture", !GameObject.Find("salontafel(Clone)") &&
                computer.transform.position == desk &&
                Object.FindObjectsByType<HighlightIfActive>(FindObjectsSortMode.None).Length == originals);
            Check($"layout {n} ritual and lights", Vector3.Distance(altar.transform.position, Table(0)) < .02f &&
                altar.GetComponentsInChildren<WaxineInteractable>().Count(x => Vector3.Distance(x.transform.position, Table(0)) < .75f) == 5);
            Check($"layout {n} bell and sound", Vector3.Distance(bell.transform.position, Table(1)) < .02f &&
                Vector3.Distance(bell.AlertTransform.position, Table(1)) < .5f);
            Check($"layout {n} phone and controls", phone.GetComponentsInChildren<PhoneButtonInteractable>()
                .Count(key => Vector3.Distance(key.transform.position, Table(2)) < .52f) >= 10);
            Check($"layout {n} ring stays in box", Vector3.Distance(ring.transform.position, Table(3)) < .21f);
            Check($"layout {n} computer and keys", Vector3.Distance(computer.transform.position, Table(4)) < .25f &&
                computer.GetComponentsInChildren<Interactable>().Count(x => Vector3.Distance(x.transform.position, Table(4)) < 1) >= 10);
            Check($"layout {n} alarm and spring", Near(alarm.transform.position, Table(5)) &&
                Near(alarm.Button.position, ButtonHome(alarm)) && Near(alarm.ButtonTarget.position - ButtonHome(alarm), buttonOffset) &&
                Vector3.Distance(alarm.TimeText.transform.position, Table(5)) < .1f);
            Check($"layout {n} cables and hinge", Near(box.transform.position, Table(6)) &&
                Quaternion.Angle(box.transform.rotation, Restaurant.Rotation(Site(6)) * homeTurn) < .1f &&
                cables.Length == 4 && cables.All(c => c.isActiveAndEnabled && Vector3.Distance(c.transform.position, Table(6)) < 1) &&
                Mathf.Abs(Mathf.DeltaAngle(box.DoorHingeTransform.localEulerAngles.z, 160)) < .2f);
            bool Visible(Component device) => device.GetComponentsInChildren<MeshRenderer>().All(r => !r.forceRenderingOff);
            Check($"layout {n} devices remain visible", Visible(altar) && Visible(phone) && Visible(bell) && Visible(computer) &&
                (Site(5) != Seating.DiningAlarm || Visible(alarm)) && (Site(6) == 18 || Visible(box)));
            for (int station = 0; station < Seating.Objects; station++)
            {
                int site = Site(station);
                if (!landings.Add((station, site)))
                    continue;
                Exercises.FocusStation(station);
                yield return Delay(.45f);
                var offset = mouse.CharacterController.transform.position - Table(station);
                Check($"tour {site}/{station} lands on furniture", station switch
                {
                    >= 5 and <= 8 or 11 or 12 => LayoutDrills.Standing(mouse, LayoutDrills.Feet(site)),
                    >= 9 => mouse.CharacterController.isGrounded && LayoutDrills.Flat(offset).magnitude < 1.3f,
                    _ => offset.y is > -.02f and < .48f && LayoutDrills.Flat(offset).magnitude < 1.1f
                });
                Room.Trace($"Tour {site}/{station} offset={offset}");
                if (station == 0 || site is 9 or 12 || station >= 5)
                    Snapshot($"spot-{site}-{station}");
                if (station >= 5)
                {
                    string label = LayoutDrills.Label(station);
                    Check($"tour {site} displays the object and room", Exercises.Station.Contains(label) &&
                        Exercises.Station.Contains(Restaurant.SiteName(site)) && screen.GetComponentsInChildren<TMPro.TextMeshProUGUI>()
                            .Any(text => text.isActiveAndEnabled && text.text == Exercises.Station));
                }
                if (site == 17)
                    yield return SelectWallControl(site, alarm);
                if (site is 18 or Seating.BarBox or Seating.DiningBox)
                    foreach (var cable in cables)
                        yield return SelectWallControl(site, cable);
            }
            // 旧台面近距瞄准按整套桌面复测，法阵按独立点去重。新增墙面另从家具走跳。
            if (n <= Seating.Altars)
            {
                lighter.StartInteract(mouse);
                foreach (var candle in altar.GetComponentsInChildren<WaxineInteractable>())
                    yield return CanReach(n, 0, candle, Table(0));
                lighter.Drop(mouse);
            }
            if (n <= 8)
            {
                yield return CanReach(n, 1, bell, Table(1));
                yield return CanReach(n, 2, phone.GetComponentsInChildren<PhoneButtonInteractable>()[0], Table(2));
                yield return CanReach(n, 3, ring.GetComponent<StealInteractable>(), Table(3));
            }
            if (n == 1)
                yield return CanReach(n, 4, computer.GetComponentsInChildren<NumpadInteractable>()[0], Table(4));
        }
        Check($"{plans.Length} unique layouts and all wall landings", rows.Count == plans.Length &&
            landings.Count(pair => pair.Item1 is 5 or 6) == (sample ? 4 : 6));
        if (!sample)
            Check("41 unique station landings include the dining wine bottle", landings.Count == 41 &&
                landings.Contains((12, 38)));
        if (!sample)
            foreach (int site in Enumerable.Range(19, 19).Where(s => s != 27))
                Check($"tour covers site {site}", landings.Any(pair => pair.Item2 == site));
    }

    private static IEnumerator CanReach(int row, int station, Interactable control, Vector3 top)
    {
        var mouse = Exercises.Mice[0];
        var collider = control.GetComponentInChildren<Collider>();
        Vector3 target = collider ? collider.bounds.center : control.transform.position;
        var axis = Restaurant.Rotation(Seating.Site(Restaurant.Layout, station));
        foreach (var direction in new[] { Vector3.right, Vector3.left, Vector3.forward, Vector3.back })
        {
            var point = target + axis * direction * .17f;
            point.y = top.y + .14f;
            mouse.TeleportTo(point, Quaternion.identity);
            yield return Delay(.12f);
            mouse.FirstPersonCameraPosition.LookAt(target);
            yield return Delay(.09f);
            if (mouse.PossibleInteractables.Contains(control))
            {
                Check($"layout {row} usable {control.GetType().Name}", true);
                yield break;
            }
        }
        Room.Trace($"Site {Seating.Site(Restaurant.Layout, station)} target={target} eye={mouse.FirstPersonCameraPosition.position} accepts={control.CanBeInteractedBy(mouse)} held={mouse.HeldObject?.ItemId}");
        Check($"layout {row} usable {control.GetType().Name}", false);
    }

    private static IEnumerator CheckWallHints(RatController rat, GameScreen screen, ElectricalBox box)
    {
        var game = GameManager.instance;
        // 仅在本机自检切回原版的两项揭晓顺序。Isolation 仍暂停整局扣星与解锁。
        TestingLayouts = true;
        game.InTestModeVar.Value = false;
        LayoutInput.Book = true;
        var other = new[] { GameGoal.RingBell, GameGoal.PrankCall };
        var locked = new[] { GameGoal.SleepingPill, GameGoal.PlayTape, GameGoal.OpenSafe };
        LayoutGoals(other.Concat(WallPair).Concat(locked).Select(g => (int)g));
        // 原版 Destroy 延至帧尾，末尾一张才是刚创建的保险箱卡片。
        var parent = screen.PlanParent;
        var last = parent.childCount == 0 ? null : parent.GetChild(parent.childCount - 1).GetComponent<PlanElement>();
        Check("late native list hides queued safe before its first Update", last &&
            last.MyGoal == GameGoal.OpenSafe && last.GoalText.text.Contains("???"));
        yield return Delay(.45f);
        bool Page(GameGoal goal, string text) =>
            screen.PlanParent.GetComponentsInChildren<PlanElement>().Any(p => p.MyGoal == goal &&
                p.GoalText.isActiveAndEnabled && p.GoalText.text.Contains(text));
        Check("Tab hides unrevealed devices and the cable door closes", Round.Active &&
            game.GetCurrentGoals().SequenceEqual(other) && screen.TodoList.localScale.x > .5f &&
            WallPair.All(g => Page(g, "???")) && GameGoal.TriggerAlarm.GetGoalLocation() == Location.Entrance &&
            Mathf.Abs(Mathf.DeltaAngle(box.DoorHingeTransform.localEulerAngles.z, 0)) < .2f);
        Check("locked pickup and code locations stay hidden",
            locked.All(g => Page(g, "???") && Restaurant.ClueText(g).Length == 0));
        LayoutGoals(WallPair.Concat(other).Select(g => (int)g));
        yield return Delay(.4f);
        Check("Tab reveals the moved pair only and the cable door opens", game.GetCurrentGoals().SequenceEqual(WallPair) &&
            Page(GameGoal.TriggerAlarm, Location.MainRestaurant.TranslateEnum()) &&
            Page(GameGoal.ChewCables, Location.StorageRoom.TranslateEnum()) && other.All(g => Page(g, "???")) &&
            Mathf.Abs(Mathf.DeltaAngle(box.DoorHingeTransform.localEulerAngles.z, 160)) < .2f);
        Snapshot("layout-book");
        LayoutInput.Book = false;
        Exercises.FocusStation(5);
        yield return Delay(.45f);
        // 练习房用巡览条代替短清单。这里检查原版缓存，画面核对使用上面的 Tab 和巡览条。
        Check("short list cache contains only the moved pair", !InputController.instance.GetShowTodo() &&
            screen.TodoText.text == screen.GetGoalsText() &&
            WallPair.All(g => screen.TodoText.text.Contains(PlanElement.GetGoalText(g, true, true))));
        RoleRuntime.Press(RoleRuntime.Of(Job.Scout));
        foreach (var goal in WallPair)
        {
            int station = goal == GameGoal.TriggerAlarm ? 5 : 6;
            Exercises.FocusStation(station);
            yield return Delay(.35f);
            CheckScoutTarget(rat, screen);
            var pin = screen.GetAlertWithId("ratlab-goal-" + goal);
            var target = Restaurant.Place(Seating.Site(Restaurant.Layout, station));
            Check("scout follows moved " + goal, pin && Near(pin.WorldPos, target));
            Snapshot("layout-scout-" + station);
        }
        RoleRuntime.Press(RoleRuntime.Of(Job.Scout));
        yield return Delay(.3f);
        Check("scout cleared before walking", !screen.AlertMessageElements.Any(IsObjectivePin) &&
            Jobs.State(rat).BoostUntil == 0);
    }

    private static IEnumerator SelectWallControl(int site, Interactable control)
    {
        var rat = Exercises.Mice[0];
        var face = site switch
        {
            Seating.EastBox => Vector3.right,
            Seating.BarBox => Vector3.back,
            18 => Vector3.left,
            _ => Vector3.forward
        };
        foreach (var delay in LayoutDrills.Aim(rat, control, face))
            yield return delay;
        string key = InputController.instance.GetActionDisplayString(control.InteractionKey);
        string prompt = control.GetText(rat);
        var screen = GameCanvas.instance.GetScreen<GameScreen>();
        bool displayed = screen.InteractElements.Any(e => e && e.isActiveAndEnabled && e.Enable &&
            e.ControlText.text == key && e.InteractText.text == prompt);
        bool aimed = LayoutDrills.Selected(rat, control);
        bool standing = LayoutDrills.Standing(rat, LayoutDrills.Feet(site));
        Room.Trace($"Layout {site} {control.name} eye={rat.FirstPersonCameraPosition.position:F3} " +
            $"aimed={aimed} standing={standing} prompt={displayed} key={key} text={prompt}");
        Check($"layout {site} selects {control.name} with native hint", aimed && standing && displayed &&
            !string.IsNullOrEmpty(key) && !string.IsNullOrEmpty(prompt));
    }

    private static IEnumerator CheckCrossRoomCables(System.Action<int> afterBites = null)
    {
        var box = Object.FindAnyObjectByType<ElectricalBox>();
        if (!box || !box.IsSpawned || box.CurrentCableIndexVar.Value != 0 || Restaurant.Layout != 0)
        {
            Check("a fresh cable box is present", false);
            yield break;
        }
        var cables = box.GetComponentsInChildren<CutCableInteractable>();
        if (cables.Length != 4 || cables.Any(c => !c.IsSpawned || !c.BrokenCable || c.BrokenCable.activeSelf))
        {
            Check("four working cables for cross-room routes", false);
            yield break;
        }
        var home = new Pose(box.transform.position, box.transform.rotation);
        var owner = box.CompletedBy;
        var saved = LayoutGoals();
        var move = DrillInput.Move;
        void ResetBox()
        {
            box.CurrentCableIndexVar.Value = 0;
            box.CompletedBy = owner;
            foreach (var wire in cables)
            {
                wire.BrokenCable.SetActive(false);
                wire.gameObject.SetActive(true);
            }
        }
        try
        {
            Room.Select(Course.Layout);
            yield return Delay(.5f);
            LayoutGoals(new[] { (int)GameGoal.ChewCables });
            foreach (int site in new[] { Seating.BarBox, Seating.DiningBox })
            {
                int layout = Enumerable.Range(1, Seating.Plans).Select(p => Seating.Compose(2, p))
                    .First(p => Seating.Site(p, 6) == site);
                Restaurant.Apply(layout);
                yield return Delay(.4f);
                Check($"cable box {site} and open door", Restaurant.Layout == layout &&
                    GameGoal.ChewCables.GetGoalLocation() == Restaurant.Room(site) &&
                    Near(box.transform.position, Restaurant.Place(site)) &&
                    Quaternion.Angle(box.transform.rotation, Restaurant.Rotation(site) * home.rotation) < .1f &&
                    Mathf.Abs(Mathf.DeltaAngle(box.DoorHingeTransform.localEulerAngles.z, 160)) < .2f);
                if (Restaurant.Layout != layout)
                    yield break;
                yield return CheckWallRoutes(null, box, cables, site);
                afterBites?.Invoke(site);
                // 记录复位前的实际进度。即使到达或选线失败，也独立检查原位置和已完成的步骤有没有改变。
                bool solved = box.IsCompleted && box.CompletedBy == Exercises.Mice[0] &&
                    cables.All(c => !c.gameObject.activeSelf && c.BrokenCable.activeInHierarchy);
                int progress = box.CurrentCableIndexVar.Value;
                var credited = box.CompletedBy;
                var models = cables.Select(c => (c.gameObject.activeSelf, c.BrokenCable.activeInHierarchy)).ToArray();
                Room.Trace($"Cable box {site} before restore index={progress} solved={solved}");
                Restaurant.Apply(0);
                yield return Delay(.2f);
                Check($"cable box {site} restores original pose and keeps progress", box.CurrentCableIndexVar.Value == progress &&
                    box.CompletedBy == credited && Near(box.transform.position, home.position) &&
                    Quaternion.Angle(box.transform.rotation, home.rotation) < .1f &&
                    cables.Select(c => (c.gameObject.activeSelf, c.BrokenCable.activeInHierarchy)).SequenceEqual(models));
                Check($"cable box {site} restores with original completion", solved && box.IsCompleted &&
                    box.CompletedBy == Exercises.Mice[0] && cables.All(c => !c.gameObject.activeSelf && c.BrokenCable.activeInHierarchy));
                ResetBox();
            }
        }
        finally
        {
            LayoutInput.Jump = false;
            DrillInput.Move = move;
            Restaurant.Apply(0);
            ResetBox();
            LayoutGoals(saved);
        }
    }

    private static IEnumerator CheckWallRoutes(NewAlarmInteractable alarm, ElectricalBox box,
        CutCableInteractable[] cables, params int[] sites)
    {
        foreach (int site in sites)
        {
            bool button = site == Seating.DiningAlarm;
            var starts = site switch
            {
                Seating.DiningAlarm => new[] { new Vector3(-4.40f, 2.2473f, 8.50f), new Vector3(-3.45f, 2.2473f, 8.50f), new Vector3(-3.60f, 1.541f, 7.65f) },
                Seating.EastBox => new[] { new Vector3(1.30f, 1.9063f, -14.05f), new Vector3(1.27f, 1.9063f, -14.45f), new Vector3(.30f, 1.508f, -14.05f) },
                Seating.BarBox => new[] { new Vector3(3.70f, 2.21245f, -10.40f), LayoutDrills.BarClueFeet, new Vector3(3.02f, 1.394f, -9.95f) },
                Seating.DiningBox => new[] { new Vector3(-3.74f, 2.2473f, 8.48f), new Vector3(-4.46f, 2.2473f, 8.37f), new Vector3(-3.65f, 1.5407f, 7.60f) },
                _ => throw new System.ArgumentOutOfRangeException(nameof(site))
            };
            for (int i = 0; i < starts.Length; i++)
            {
                int before = _failed;
                bool jump = i == starts.Length - 1;
                bool fromFloor = jump && site is Seating.BarBox or Seating.DiningBox;
                if (fromFloor)
                    yield return CheckWireClimb(site);
                if (_failed != before)
                    continue;
                yield return ApproachWall(site, button ? alarm.transform : box.transform, starts[i], jump, fromFloor);
                if (_failed != before)
                    continue;
                if (site is Seating.BarBox or Seating.DiningBox)
                {
                    // 原生阻尼使鼠在停键后仍缓行数毫米，先让眼位稳定再对准只有几毫米余量的弯线。
                    yield return Delay(.30f);
                    Check($"wire {site} stopped on shelf before aiming", LayoutDrills.Flat(Exercises.Mice[0].Velocity).magnitude < .001f &&
                        LayoutDrills.Standing(Exercises.Mice[0], LayoutDrills.Feet(site)));
                }
                if (button)
                    yield return SelectWallControl(site, alarm);
                else
                    foreach (var cable in cables)
                        yield return SelectWallControl(site, cable);
                // 保留真实起跳后的落点，禁止用巡览或回正位置补测。
                if (!jump || _failed != before)
                    continue;
                if (button)
                    yield return RingAlarm(alarm);
                else
                    yield return ReadAndCut(site, box, cables);
            }
        }
    }

    private static bool InFrame(Renderer mesh)
    {
        if (!mesh || !mesh.enabled || !mesh.gameObject.activeInHierarchy || mesh.forceRenderingOff)
            return false;
        var cam = GameCamera.instance.Cam;
        var center = cam.WorldToViewportPoint(mesh.bounds.center);
        return center.z > cam.nearClipPlane && center.x is > 0 and < 1 && center.y is > 0 and < 1;
    }

    private static IEnumerator RingAlarm(NewAlarmInteractable alarm)
    {
        var rat = Exercises.Mice[0];
        var anchor = rat.CharacterController.bounds.center;
        var format = AccessTools.Method(typeof(NewAlarmInteractable), "FormatTime");
        int total = GameDifficultySettings.Current.AlarmPresses;
        for (int press = 1; press <= total; press++)
        {
            int digit = alarm.SelectedNumberVar.Value;
            // “已完成 1/3”也含有 1 和 3。必须确实轮播到插入本轮数字的题词。
            var terms = alarm.TopTerms.Select(t => t.Translate(LocParam.Create("number", digit.ToString())))
                .Where(t => t.Contains(digit.ToString())).ToArray();
            // 成功提示先占屏两秒。让原版轮播完一轮题词，再留一次整秒数字变化。
            float deadline = Time.unscaledTime + 2 * alarm.TopTerms.Count + 5;
            bool match = false;
            do
            {
                yield return null;
                string shown = alarm.TimeText.text;
                string current = (string)format.Invoke(alarm, new object[] { alarm.NetworkManager.LocalTime.TimeAsFloat });
                match = terms.Contains(alarm.TopText.text) && shown == current && shown.Contains(digit.ToString()) &&
                    AccessTools.FieldRefAccess<NewAlarmInteractable, float>(alarm, "succesTimer") < 0;
            } while (!match && Time.unscaledTime < deadline);
            if (!match || !LayoutDrills.Selected(rat, alarm) || !LayoutDrills.Standing(rat, LayoutDrills.Feet(Seating.DiningAlarm)) ||
                Vector3.Distance(anchor, rat.CharacterController.bounds.center) > .025f)
            {
                Check($"alarm press {press} stationary match {digit}, saw {alarm.TopText.text} / {alarm.TimeText.text}", false);
                yield break;
            }
            Check($"alarm {press} both displays in view", InFrame(alarm.TimeText.GetComponent<Renderer>()) &&
                InFrame(alarm.TopText.GetComponent<Renderer>()));
            Room.Trace($"Layout alarm digit={digit} top={alarm.TopText.text} display={alarm.TimeText.text}");
            if (press == 1)
                Snapshot("layout-alarm");
            alarm.StartInteract(rat);
            Restaurant.Apply(Restaurant.Layout);
            bool stroke = Near(alarm.Button.position, alarm.ButtonTarget.position);
            yield return Delay(.45f);
            Check($"alarm real press {press}/{total} survives repeated frame and springs back", stroke &&
                Near(alarm.Button.position, ButtonHome(alarm)) && alarm.CompletionsVar.Value == press &&
                alarm.CompletedBy == rat && alarm.IsCompleted == (press == total));
            if (alarm.CompletionsVar.Value != press)
                yield break;
        }
        Check("alarm completed and disabled", alarm.IsCompleted && !alarm.CanBeInteractedBy(rat) &&
            !rat.PossibleInteractables.Contains(alarm) && alarm.TimeText.text == string.Empty &&
            !string.IsNullOrEmpty(alarm.TopText.text));
        Snapshot("layout-alarm-done");
    }

    private static IEnumerator InspectCard(ElectricalBox box, string name)
    {
        var eye = Exercises.Mice[0].FirstPersonCameraPosition;
        var clue = box.DoorHingeTransform.GetComponentsInChildren<MeshRenderer>()
            .FirstOrDefault(r => r.sharedMaterials.Contains(box.PostItMaterial));
        if (clue)
        {
            eye.LookAt(clue.bounds.center);
            yield return Delay(.25f);
        }
        var puzzle = box.CurrentPuzzle;
        Check($"{name} in view with native texture", InFrame(clue) && puzzle.PostItImage &&
            box.PostItMaterial.mainTexture == puzzle.PostItImage);
        Snapshot(name);
    }

    private static IEnumerator ReadAndCut(int site, ElectricalBox box, CutCableInteractable[] cables)
    {
        var rat = Exercises.Mice[0];
        var anchor = rat.CharacterController.bounds.center;
        var eye = rat.FirstPersonCameraPosition;
        var puzzle = box.CurrentPuzzle;
        string suffix = site == Seating.EastBox ? "" : "-" + site;
        yield return InspectCard(box, "layout-wiring-angle" + suffix);
        var sequence = puzzle.Sequence;
        if (sequence.Count != 4 || sequence.Distinct().Count() != 4 || cables.Any(c => !sequence.Contains(c.Cable)))
        {
            Check("native four-color puzzle matches the four cables", false);
            yield break;
        }
        for (int i = 0; i < sequence.Count; i++)
        {
            var wire = cables.Single(c => c.Cable == sequence[i]);
            yield return SelectWallControl(site, wire);
            if (!LayoutDrills.Selected(rat, wire) || !LayoutDrills.Standing(rat, LayoutDrills.Feet(site)) ||
                Vector3.Distance(anchor, rat.CharacterController.bounds.center) > .025f ||
                box.CurrentPuzzle != puzzle || box.CurrentCableIndexVar.Value != i)
            {
                Check($"cable {wire.Cable} still selected from original landing", false);
                yield break;
            }
            if (i == 0)
                Snapshot("layout-wiring" + suffix);
            // 在同一帧开关门，防止 ElectricalBox.Update 按任务状态自动开门干扰遮挡反例。
            try
            {
                box.SetDoorOpen(false);
                Physics.SyncTransforms();
                var blocked = LayoutDrills.FirstHit(rat, eye.forward);
                Check($"shut door blocks {wire.Cable}", blocked && blocked.transform.IsChildOf(box.DoorHingeTransform));
            }
            finally
            {
                box.SetDoorOpen(true);
                Physics.SyncTransforms();
            }
            yield return null;
            if (!LayoutDrills.Selected(rat, wire))
            {
                Check($"same ray selects {wire.Cable} after reopening", false);
                yield break;
            }
            wire.StartInteract(rat);
            yield return null;
            bool advanced = box.CurrentCableIndexVar.Value == i + 1 && box.CompletedBy == rat &&
                box.IsCompleted == (i + 1 == sequence.Count);
            Check($"native bite {i + 1}/{sequence.Count} {wire.Cable}", advanced && wire.BrokenCable.activeInHierarchy &&
                !wire.gameObject.activeSelf && !rat.PossibleInteractables.Contains(wire) &&
                cables.Count(c => c.isActiveAndEnabled) == sequence.Count - i - 1);
            if (!advanced)
                yield break;
        }
        Check("cables solved on the ledge", box.IsCompleted && !rat.IsStunnedOrDead() &&
            Vector3.Distance(anchor, rat.CharacterController.bounds.center) <= .025f);
        Snapshot("layout-wiring-done" + suffix);
    }
}
