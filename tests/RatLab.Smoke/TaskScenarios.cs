using System;
using System.Linq;
using BepInEx.Configuration;
using RatLab.Advanced;
using UnityEngine;

internal static partial class Scenarios
{
    private const GameGoal Ovens = (GameGoal)1001, Toilets = (GameGoal)1002, Doors = (GameGoal)1003;
    private const GameGoal Heist = (GameGoal)1007, Relight = (GameGoal)1008, Paper = (GameGoal)1009;
    private const GameGoal Flour = (GameGoal)1010, Napkins = (GameGoal)1011;
    private const string FlourChinese = "割面粉袋", FlourEnglish = "Cut flour sacks";
    private const string NapkinsChinese = "烧厕纸团", NapkinsEnglish = "Burn paper balls";
    private const string HeistChinese = "偷走戒指和预订牌", HeistEnglish = "Steal the ring and reserved sign";
    private const string RelightChinese = "回头点灯", RelightEnglish = "Relight the candles";

    private static readonly string[] RetiredTasks =
    {
        "GoalDoors", "GoalCandles", "GoalPour", "GoalSinks", "GoalPriority", "Puzzles", "ShuffleCables", "BottleWeight", "SafeSum"
    };

    private static ConfigEntry<bool> MatchOption(string name) =>
        (ConfigEntry<bool>)_advanced.Config.Items[("Match", name)];

    private static void CheckOriginalQuestions()
    {
        var computer = new Computer();
        computer.GeneratePuzzles();
        Require(computer.Puzzles.Count == 4 && computer.Puzzles.All(p => p.GetText() == "3+12 = ?" && p.Result == 15),
            "the original computer keeps both its native question cache and its addition result");
    }

    private static void CheckMixedQuestions()
    {
        var computer = new Computer();
        static bool Product(ComputerPuzzle p) => p.InputA is >= 2 and <= 9 && p.InputB is >= 2 and <= 9 &&
            p.GetText() == $"{p.InputA}x{p.InputB} = ?" && p.Result == p.InputA * p.InputB;
        static bool Division(ComputerPuzzle p) => p.InputB is >= 2 and <= 9 && p.Result is >= 2 and <= 9 &&
            p.GetText() == $"{p.InputA}/{p.InputB} = ?" && p.InputA == p.InputB * p.Result;
        var native = new[] { ("3+12 = ?", 15), ("12-3 = ?", 9), ("?+3 = 12", 9) };
        for (int count = 1; count <= 6; count++)
        {
            computer.Count = count;
            computer.GeneratePuzzles();
            var group = computer.Puzzles.Take(5).ToArray();
            var others = group.Where(p => !Product(p) && !Division(p)).Select(p => (p.GetText(), p.Result)).ToArray();
            Require(computer.Puzzles.Count == count && group.Count(Product) == 1 &&
                group.Count(Division) == (count == 1 ? 0 : 1) && others.Distinct().Count() == others.Length &&
                others.All(native.Contains) && (count < 6 || Product(computer.Puzzles[5])),
                $"the {count}-question computer mixes distinct solvable expressions and keeps every answer exact");
        }
    }

    private static void CheckTaskVariants()
    {
        EnterLobby(Time.time + 1);
        SeatPlayers(3, 3);
        var traps = MatchOption("Traps");
        var expanded = MatchOption("ExpandedGoals");
        Require(traps.Value && expanded.Value && !_advanced.Config.Items.ContainsKey(("Match", "ExtraTasks")),
            "expanded goals and traps default on without the obsolete bonus option");
        CheckOriginalQuestions();
        UnityEngine.Random.PickLast = true;
        StartRound(Time.time + 1);
        UnityEngine.Random.PickLast = false;
        traps.Value = false;
        Require(Last(Chef).Layout == 3078 && Last(Runner).Layout == 3078 && Last(Chef).TrapMeters == 0,
            "the last wall combination and altar open on both teams with traps enabled");

        CheckOriginalQuestions();
        var layoutFrame = Snapshot(Fighter);
        AsGuest(Fighter, messages =>
        {
            CheckOriginalQuestions();
            Require(Decode<Frame>(UiProbe.LocalFrame).Layout == 3078, "a late guest can display the last base plan and altar");
            CheckCompletionText(messages, layoutFrame);
        });

        EnterLobby(Time.time + 1);
        StartRound(Time.time + 1);
        traps.Value = true;
        CheckOriginalQuestions();
        var trap = new Mousetrap();
        int before = Bus.Sent.Count;
        var cheese = new PickUpInteractable { Food = new RatEatable { FoodAmount = 1 } };
        var original = new Mousetrap();
        original.Press(new Collider { Parent = cheese, attachedRigidbody = cheese });
        Require(original.HasTriggeredVar.Value && Effects(before, EffectKind.Trap).Length == 0,
            "when the enhancement is off, ordinary food still triggers the native trap");
        trap.Hit(Fighter);
        Tick(Time.time + .5f);
        Require(Last(Chef).TrapMeters == -1 && Last(Fighter).TrapMeters == -1 &&
            Fighter.IsStunnedOrDead() && trap.HasTriggeredVar.Value && Effects(before, EffectKind.Trap).Length == 0,
            "the disabled trap feature leaves native stun and activation intact until the next opening draw");

        CheckTaskLocations();
        CheckServiceTasks();
        CheckKitchenGoals();
        CheckTaskHints();
    }

    private static void CheckCompletionText(Unity.Netcode.CustomMessagingManager messages, byte[] layoutFrame)
    {
        var screen = GameCanvas.instance.GetScreen<GameScreen>();
        Game.SetGoals(GameGoal.RingBell, GameGoal.HackComputer, GameGoal.OpenSafe, Heist);
        screen.InitializePlanElements();
        Require(screen.TodoRefreshes == 1 && screen.Plans.Count == 4 && screen.Plans.All(p => p.GoalText == "•  ???"),
            "the real plan transpiler refreshes the short list and hides stock and extra titles on the first frame");
        Require(Ovens.GetGoalLocation() == Location.Multiple && Toilets.GetGoalLocation() == Location.RestRoom &&
            GameGoal.OpenSafe.GetGoalLocation() == Location.Bar,
            "the custom cards keep their own locations without rewriting the original safe location");
        string original = SokLoc.instance.CurrentLanguage;
        const string name = "Bartresor 7";
        try
        {
            S.Terms["label_game_goals_left"] = "[amount] left";
            S.Terms["gamegoal_pushbottle_completed"] = "[name] hat eine teure Flasche vom Barregal geschoben!";
            // Each group of 32 layouts has the same equipment. Include the untouched map and both moves of each object.
            foreach (var (plan, safe, bottle) in new[] { (0, 0, 0), (1, 33, 36), (33, 35, 37), (65, 34, 36), (97, 35, 38), (129, 33, 38) })
            {
                messages.Inject(0, WithPlan(layoutFrame, plan));
                SokLoc.instance.CurrentLanguage = "German";
                S.Terms["gamegoal_opensafe_completed"] = "[name] hat den Bartresor geöffnet!";
                screen.ShowGoalCompletedMessage(GameGoal.OpenSafe, 2, name);
                string noun = safe is 34 or 35 ? "Tresor" : "Bartresor";
                Require(screen.CompletedText == $"{name} hat den {noun} geöffnet!" && screen.RemainingText == "2 left",
                    $"safe site {safe} changes the German location only before inserting the player name");
                screen.ShowGoalCompletedMessage(GameGoal.PushBottle, 3, name);
                string expected = bottle is 37 or 38 ? $"{name} pushed over an expensive bottle!" :
                    $"{name} hat eine teure Flasche vom Barregal geschoben!";
                Require(screen.CompletedText == expected && screen.RemainingText == "3 left",
                    $"bottle site {bottle} drops the shelf reference only when moved and leaves the task count intact");
                SokLoc.instance.CurrentLanguage = "English";
                S.Terms["gamegoal_opensafe_completed"] = "[name] opened the safe!";
                screen.ShowGoalCompletedMessage(GameGoal.OpenSafe, 4, name);
                Require(screen.CompletedText == $"{name} opened the safe!" && screen.RemainingText == "4 left",
                    $"non-German safe completion remains the original sentence at site {safe}");
            }
        }
        finally
        {
            Game.SetGoals();
            SokLoc.instance.CurrentLanguage = original;
            S.Terms.Clear();
        }
    }

    private static byte[] WithPlan(byte[] snapshot, int plan, bool annexOven = false)
    {
        var frame = (byte[])snapshot.Clone();
        int layout = Is<TaskFrame>(frame) ? At<TaskFrame>(nameof(TaskFrame.Layout)) : At<Frame>(nameof(Frame.Layout));
        BitConverter.GetBytes((plan << 3) | (annexOven ? 0x1000 : 0)).CopyTo(frame, layout);
        return frame;
    }

    private static void CheckTaskLocations()
    {
        var roles = MatchOption("Enabled");
        var extras = MatchOption("ExpandedGoals");
        var altar = MatchOption("ShuffleRitual");
        var saved = (roles.Value, extras.Value, altar.Value, SokLoc.instance.CurrentLanguage);
        try
        {
            roles.Value = extras.Value = altar.Value = false;
            SokLoc.instance.CurrentLanguage = "English";
            S.Terms["gamegoal_ringbell_short"] = "Kitchen bell";
            S.Terms["gamegoal_opensafe_short"] = "Bar safe";
            S.Terms["gamegoal_pushbottle_short"] = "Bar shelf";
            // Table 2, wall 4 and equipment 2. Plan 58 is legal with any of the four restaurant reorders.
            UnityEngine.Random.Pick = (low, high) => (high - low) switch { 4 => low + 3, 8 or 12 => low + 1, _ => low };
            BeginServiceRound(GameGoal.RingBell, GameGoal.OpenSafe, GameGoal.PlayTape, GameGoal.PushBottle);
            UnityEngine.Random.Pick = null;
            Require(Last(Fighter).Layout == 58 << 3 && Last(Chef).Layout == 58 << 3,
                "the host distributes the same cross-room placement to both teams");
            var snapshot = Snapshot(Fighter);
            CheckPlan58();
            CheckAnnexClues(58);
            AsGuest(Fighter, messages =>
            {
                CheckPlan58();
                CheckAnnexClues(58);
                CheckItemOrigins(messages, snapshot);
                messages.Inject(0, WithPlan(snapshot, 85));
                CheckAnnexClues(85);
                // The long-table bottle is legal on stock, annex and back-room-only layouts.
                messages.Inject(0, WithPlan(snapshot, 97));
                Game.SetGoals(GameGoal.PushBottle, GameGoal.PlayTape, GameGoal.SleepingPill);
                Require(GameGoal.PushBottle.GetGoalLocation() == Location.MainRestaurant &&
                    GameCanvas.instance.GetScreen<GameScreen>().GetGoalsText().Contains("Push the bottle over <size=70%>(MainRestaurant)"),
                    "a new placement moves the bottle from the kitchen to the dining room");
                messages.Inject(0, WithPlan(snapshot, 0));
                Require(GameGoal.PushBottle.GetGoalLocation() == Location.Bar &&
                    PlanElement.GetGoalText(GameGoal.PushBottle, true, true) == "• Bar shelf <size=70%>(Bar)</size>" &&
                    PlanElement.GetGoalText(GameGoal.PlayTape) == "• PlayTape",
                    "disabling task placement restores native short titles and removes the tape clue");
                messages.Inject(0, snapshot);
                Require(GameGoal.PushBottle.GetGoalLocation() == Location.Kitchen,
                    "reapplying the host frame restores the kitchen bottle before leaving");
            }, snapshot);
            EnterLobby(Time.time + 1);
            Require(GameGoal.PushBottle.GetGoalLocation() == Location.Bar && PlanElement.GetGoalText(GameGoal.PlayTape) == "• PlayTape",
                "leaving the match removes old hints even while the previous list still exists");
        }
        finally
        {
            UnityEngine.Random.Pick = null;
            TaskScene.RoomName = null;
            Game.SetGoals();
            S.Terms.Clear();
            (roles.Value, extras.Value, altar.Value, SokLoc.instance.CurrentLanguage) = saved;
        }
    }

    private static void CheckPlan58()
    {
        var screen = GameCanvas.instance.GetScreen<GameScreen>();
        var stock = Game.GetPickableGoals();
        Require(stock.Count == 18, "check the complete native restaurant draw");
        foreach (var goal in stock)
        {
            // Expected rooms come from the station review, independently of the production site lookup.
            var home = GoalExtensions.StockLocation(goal);
            var room = goal switch
            {
                GameGoal.RingBell => Location.Hearth,
                GameGoal.PrankCall or GameGoal.ChewCables or GameGoal.SleepingPill => Location.Bar,
                GameGoal.StealRing or GameGoal.TriggerAlarm => Location.MainRestaurant,
                GameGoal.OpenSafe => Location.StorageRoom,
                GameGoal.PushBottle => Location.Kitchen,
                _ => home
            };
            string title = "• " + (goal switch
            {
                GameGoal.RingBell => "Ring the bell a lot",
                GameGoal.OpenSafe => "Open the safe",
                GameGoal.PushBottle => "Push the bottle over",
                _ => goal.ToString()
            });
            string clue = goal switch
            {
                GameGoal.SleepingPill => "Sleeping pill: BackOffice",
                GameGoal.PlayTape => "Haunted tape: StorageRoom",
                GameGoal.OpenSafe => "Sticky notes: BackOffice",
                _ => ""
            };
            var rest = stock.Where(other => other != goal).Take(3).ToArray();
            Game.SetGoals(rest[0], rest[1], goal, rest[2]);
            screen.InitializePlanElements();
            var page = screen.Plans[2];
            page.Update();
            Require(page.GoalText == "•  ???" && goal.GetGoalLocation() == home && PlanElement.GetGoalText(goal) == "• " + goal,
                $"plan 58 hides the destination and item clue of {goal}");
            if (Game.IsHost)
                Game.SettleGoals(rest[0]);
            else
                Game.SetGoals(rest[1], goal, rest[2]);
            page.Update();
            string card = clue == "" ? "" : $"\n<i>{clue}</i>";
            Require(goal.GetGoalLocation() == room && page.GoalText == title + card + "\n<i>" + room &&
                screen.GetGoalsText().Contains(title + $" <size=70%>({room})</size>\n") &&
                PlanElement.GetGoalText(goal, true) == title,
                $"plan 58 shows {goal} at {room} with item origins only on Tab");
            if (!Game.IsHost)
                continue;
            Game.SettleGoals(goal);
            page.Update();
            Require(page.GoalText == "<s>" + title + "</s>" && goal.GetGoalLocation() == home,
                $"completed {goal} keeps its neutral caption and drops location details");
        }
    }

    private static void CheckItemOrigins(Unity.Netcode.CustomMessagingManager messages, byte[] snapshot)
    {
        void Check(GameGoal goal, string expected)
        {
            Game.SetGoals(goal, GameGoal.HackComputer, GameGoal.TriggerAlarm);
            Require(PlanElement.GetGoalText(goal) == "• " + expected,
                $"{goal} gives only the necessary starting room on Tab at {Game.GoalDifficultyVar.Value}");
        }

        messages.Inject(0, WithPlan(snapshot, 1));
        Check(GameGoal.SleepingPill, "SleepingPill"); // Both items start in the nest.
        Check(GameGoal.PlayTape, "PlayTape");
        Check(GameGoal.PrankCall, "PrankCall"); // The number stays beside the phone.
        messages.Inject(0, WithPlan(snapshot, 257));
        Check(GameGoal.PlayTape, "PlayTape"); // Tape and TV both in the office.
        Check(GameGoal.SleepingPill, "SleepingPill\n<i>Sleeping pill: StorageRoom</i>");

        // Easy has the full code on either note. The other levels need both. Each pair shares a room.
        var saved = Game.GoalDifficultyVar.Value;
        try
        {
            foreach (var level in new[] { GoalDifficulty.Easy, GoalDifficulty.Medium, GoalDifficulty.Hard })
            {
                Game.GoalDifficultyVar.Value = level;
                messages.Inject(0, WithPlan(snapshot, 1));
                Check(GameGoal.OpenSafe, "OpenSafe"); // The original safe and all five native note spawns are at the bar.
                messages.Inject(0, WithPlan(snapshot, 58));
                Check(GameGoal.OpenSafe, "Open the safe\n<i>Sticky notes: BackOffice</i>");
                messages.Inject(0, WithPlan(snapshot, 85));
                Check(GameGoal.OpenSafe, "Open the safe\n<i>Sticky notes: Kitchen</i>");
            }
        }
        finally
        {
            Game.GoalDifficultyVar.Value = saved;
        }
    }

    private static void CheckAnnexClues(int plan)
    {
        void Check(GameGoal goal, Location duplicate, string label, string clue = null)
        {
            TaskScene.RoomName = room => room == duplicate ? label : null;
            Game.SetGoals(goal, GameGoal.HackComputer, GameGoal.TriggerAlarm);
            var page = new PlanElement { MyGoal = goal };
            page.Update();
            // Rooms owns Tab's separate native location line. Advanced writes the item clues and moved-safe title.
            string list = GameCanvas.instance.GetScreen<GameScreen>().GetGoalsText();
            bool shown = clue != null ? page.GoalText.Contains(clue) && !list.Contains(clue) :
                goal.GetGoalLocation() == duplicate && list.Contains($"Open the safe <size=70%>({label})</size>");
            Require(shown &&
                !PlanElement.GetGoalText(goal, true).Contains(label),
                $"plan {plan} distinguishes the original {duplicate} for {goal} without changing the scout label");
        }
        if (plan == 58)
        {
            Check(GameGoal.SleepingPill, Location.BackOffice, "Original office", "Sleeping pill: Original office");
            Check(GameGoal.PlayTape, Location.StorageRoom, "Original storage", "Haunted tape: Original storage");
            Check(GameGoal.OpenSafe, Location.BackOffice, "Original office", "Sticky notes: Original office");
            Check(GameGoal.OpenSafe, Location.StorageRoom, "Original storage");
        }
        else
        {
            Check(GameGoal.SleepingPill, Location.StorageRoom, "Original storage", "Sleeping pill: Original storage");
            Check(GameGoal.PlayTape, Location.BackOffice, "Original office", "Haunted tape: Original office");
            Check(GameGoal.OpenSafe, Location.BackOffice, "Original office");
        }
        TaskScene.RoomName = null;
    }

    private static void CheckServiceTasks()
    {
        EnterLobby(Time.time + 1);
        SeatPlayers(3, 3);
        var male = new ClogToiletInteractable();
        var female = new ClogToiletInteractable { IsMaleToilet = false };
        TaskScene.Bowls = new[] { female, male };
        var paper = PreparePaper(3801);
        var east = new BigRotatingDoorInteractable(2, -4.6f);
        var north = new BigRotatingDoorInteractable(-2.4f, 3);
        var west = new BigRotatingDoorInteractable(-5.983f, -4.6f);
        var unrelated = new BigRotatingDoorInteractable(0, 0);
        TaskScene.Doors = new[] { north, unrelated, west, east };
        Game.SetGoals(GameGoal.RingBell, GameGoal.PlayTape, GameGoal.ClogToiletMale);
        StartRound(Time.time + 1);
        Require(!TaskScene.Eligible().Toilets, "an unrevealed single-toilet goal still reserves the paper");
        Game.SetGoals(GameGoal.RingBell, GameGoal.PlayTape, GameGoal.ClogToiletFemale);
        Require(!TaskScene.Eligible().Toilets, "either native toilet task excludes the paired task");
        Game.SetGoals(GameGoal.RingBell, GameGoal.PlayTape, GameGoal.OverflowSinkToilet);
        Require(!TaskScene.Eligible().Toilets, "the washroom sink goal excludes double-toilet delivery");
        Game.SetGoals(GameGoal.RingBell, GameGoal.PlayTape);
        paper[7].Item.transform.position.x = 7;
        Require(!TaskScene.Eligible().Toilets, "seven nearby papers and no refill cannot supply both toilets");
        paper[7].Item.transform.position.x = 6;
        Require(TaskScene.Eligible().Toilets, "a paper on the six-metre boundary counts as the eighth");
        paper[7].Item.transform.position.x = 0;
        paper[7].Hit.enabled = false;
        Require(!TaskScene.Eligible().Toilets, "a disabled paper collider does not supply the eighth delivery");
        paper[7].Hit.enabled = true;
        paper[7].Item.NetworkObjectId = paper[0].Item.NetworkObjectId;
        Require(!TaskScene.Eligible().Toilets, "duplicate references do not double the paper supply");
        paper[7].Item.NetworkObjectId = 3808;
        east.transform.position.x += .25f;
        Require(!TaskScene.Eligible().Doors, "a different door cannot substitute for a missing hinge");
        east.transform.position.x -= .25f;
        TaskScene.Kitchen.MicrowaveDoor.enabled = false;
        Require(!TaskScene.Eligible().Ovens, "a disabled microwave door prevents the oven draw");
        TaskScene.Kitchen.MicrowaveDoor.enabled = true;
        var storageRoot = TaskScene.Storage.transform.parent;
        string originalRoot = storageRoot.name;
        storageRoot.name = TaskScene.Kitchen.transform.parent.name;
        Require(!TaskScene.Eligible().Ovens, "two kitchen roots cannot substitute for a kitchen and storage pair");
        storageRoot.name = originalRoot;
        Require(TaskScene.Eligible() == (true, true, true), "the scene supports both live goals and the isolated door drill");
        // Exercise the real practice check with a working pair of ovens. It never draws a random alternative.
        UnityEngine.Random.Pick = (_, _) => throw new InvalidOperationException("a practice lookup must not roll");
        try
        {
            foreach (int count in new[] { 0, 1, 2, 7, 8, 9 })
            {
                TaskScene.Paper = Enumerable.Range(0, count).Select(id => new Cloggable((ulong)id)).ToArray();
                Game.SetGoals(GameGoal.RingBell, GameGoal.PlayTape);
                Require(TaskScene.PracticeToilets() == (count >= 8 ? 1 : 0), $"practice with {count} available paper balls");
                Game.SetGoals(GameGoal.RingBell, GameGoal.PlayTape, GameGoal.OverflowSinkToilet);
                Require(TaskScene.PracticeToilets() == 0, "a hidden bathroom conflict also excludes the practice task");
            }
        }
        finally
        {
            UnityEngine.Random.Pick = null;
            TaskScene.Paper = paper;
            Game.SetGoals(GameGoal.RingBell, GameGoal.PlayTape);
        }
        CheckGoalChoices();
        CheckOpeningDraws();
        CheckHeist();
        CheckCandles();
        CheckRelight();
        CheckPaperTask();
        CheckPour();
        CheckSinks();
        CheckFaucetDraws();
        CheckRetiredGoals(east);
        CheckServiceAdmission();
        CheckIndependentTasks();
        CheckMissingTargets(male, east);
        CheckOvenAlerts();
        CheckOvenReset();
        CheckToiletTask(male, female, paper);
        CheckSameFrameToilets(male, female);
        CheckToiletBatch(male, female);
        CheckToiletLock(male, female);
        CheckDoorTask(east, north, unrelated);
        CheckDoorSubstitution(east, north, west);
        CheckDoorLock(east, north);
        CheckLockedDoorSubstitution(east, north, west);
        TaskScene.Doors = Array.Empty<BigRotatingDoorInteractable>();
        TaskScene.Bowls = Array.Empty<ClogToiletInteractable>();
        TaskScene.Paper = Array.Empty<Cloggable>();
        Game.SetGoals();
    }

    private static Cloggable[] PreparePaper(int first)
    {
        foreach (var bowl in TaskScene.Bowls)
            bowl.ClogCheckCollider.Contacts = Array.Empty<Collider>();
        return TaskScene.Paper = Enumerable.Range(first, 8).Select(id => new Cloggable((ulong)id)).ToArray();
    }

    private static void CheckMissingTargets(ClogToiletInteractable bowl, BigRotatingDoorInteractable door)
    {
        BeginExperimentalRound(ToiletPool | DoorPool, GameGoal.RingBell, GameGoal.PlayTape, Toilets, Doors);
        Require(TaskProgress.Toilets(Last(Chef).TaskProgress) == 0 && TaskScene.Nearest(Toilets, bowl.transform.position) == null,
            "an unrevealed toilet card has no progress or scout target");
        bowl.IsSpawned = door.Available = false;
        Game.SettleGoals(GameGoal.RingBell, GameGoal.PlayTape);
        Tick(Time.time + .5f);
        Require(TaskScene.Nearest(Doors, door.transform.position) == null &&
            TaskProgress.Toilets(Last(Runner).TaskProgress) == 0, "both cards wait for missing objects on reveal");
        int searches = TaskScene.Searches;
        for (int i = 0; i < 6; i++)
        {
            Tick(Time.time + 1f / 60f);
            Game.SettleGoals();
            TaskScene.Nearest(Doors, door.transform.position);
        }
        Require(TaskScene.Searches == searches, "neither the host nor the scout scans the scene every frame");
        bowl.IsSpawned = door.Available = true;
        Tick(Time.time + .5f);
        Require(TaskScene.Nearest(Doors, door.transform.position) == door &&
            TaskProgress.Toilets(Last(Runner).TaskProgress) == 1,
            "both cards recover independently when their objects return");
        door.Push(10, Runner.OwnerClientId);
        Tick(Time.time + 1f / 60f);
        Require(TaskProgress.Doors(Last(Runner).TaskProgress) == 1, "bound doors still update on the next tick");
        door.Push(0, Runner.OwnerClientId);
    }

    private static void CheckGoalPage()
    {
        var master = MatchOption("ExpandedGoals");
        var walls = MatchOption("ShuffleWalls");
        walls.Value = false;
        Require(Draw("随机复活法阵") && Draw("任务锁定") && !MatchOption("GoalLock").Value &&
            Draw("扩展任务池") && !master.Value, "turning off the extra pool keeps the Tasks sheet open");
        MatchOption("GoalOvens").Value = MatchOption("GoalToilets").Value = MatchOption("GoalHeist").Value =
            MatchOption("GoalRelight").Value = MatchOption("GoalPaper").Value =
            MatchOption("GoalFlour").Value = MatchOption("GoalNapkins").Value = true;
        Draw();
        string[] pool = { "两台微波炉同时运转", "堵住男女厕马桶", HeistChinese, "从抽纸架抽纸", RelightChinese,
            FlourChinese, NapkinsChinese };
        Require(pool.All(key => UiProbe.Toggles[key]) && !UiProbe.Toggles.ContainsKey("扩展任务优先"),
            "the saved pool shows the seven approved tasks without the retired switch");
        Require(Draw("堵住男女厕马桶") && !MatchOption("GoalToilets").Value && !master.Value,
            "presetting a task cannot change the master");
        Require(Draw("扩展任务池") && master.Value && !MatchOption("GoalToilets").Value,
            "restoring the master preserves the previous choice");
        MatchOption("GoalOvens").Value = false;
        Draw();
        Require(MatchOption("GoalRelight").Value, "relight defaults on");
        Require(!MatchOption("GoalOvens").Value, "microwaves stay disabled in the candidate setup");
        Require(MatchOption("GoalHeist").Value, "heist remains selected");
        Require(Draw(HeistChinese) && !MatchOption("GoalHeist").Value && !Draw("扩展任务优先"),
            "the heist switch works and the old pool control no longer accepts input");
        Require(Draw("堵住男女厕马桶") && MatchOption("GoalToilets").Value &&
            !Draw("厨房门留缝") && !Draw("两桌吹烛") && !Draw("别让这杯溢了") && !Draw("两边放水"),
            "toilets can be toggled and old labels no longer accept input");
        Require(Draw("扩展任务池") && !master.Value, "turn the master off before resetting the Tasks tab");
        ResetTab();
        Require(pool.All(key => UiProbe.Toggles[key]) && !UiProbe.Toggles.ContainsKey("扩展任务优先") &&
            master.Value && walls.Value && MatchOption("ShuffleRitual").Value && MatchOption("GoalLock").Value &&
            MatchOption("GoalOvens").Value && MatchOption("GoalToilets").Value &&
            MatchOption("GoalHeist").Value && MatchOption("GoalRelight").Value,
            "resetting the Tasks tab restores the master, site choices, all seven pool defaults and task lock");
    }

    private static void CheckGoalChoices()
    {
        GameGoal[] original = { GameGoal.PlayTape, GameGoal.RingBell, GameGoal.OpenSafe, GameGoal.PrankCall,
            GameGoal.HackComputer, GameGoal.PushBottle };
        int[] slots = { 1, 3, 4, 5 };
        GameGoal[] cards = { Ovens, Toilets, Heist, Paper, Relight };
        var options = new[] { MatchOption("GoalOvens"), MatchOption("GoalToilets"), MatchOption("GoalHeist"), MatchOption("GoalPaper"),
            MatchOption("GoalRelight") };
        var master = MatchOption("ExpandedGoals");
        var flour = MatchOption("GoalFlour");
        var napkins = MatchOption("GoalNapkins");
        Require(options.All(o => o.DefaultValue) && master.DefaultValue && flour.DefaultValue && napkins.DefaultValue,
            "all seven approved candidates default on under the existing master");
        // Keep the original five-card scan matrix isolated from the kitchen props tested below.
        flour.Value = napkins.Value = false;
        master.Value = true;
        TaskScene.Props[PaperRackName] = new GameObject(PaperRackName);
        TaskScene.Candles = Enumerable.Range(4100, 5).Select(i => StockCandle(i, i < 4102)).ToArray();
        TaskScene.Pickups = new[] { StockLighter() };
        TaskScene.Rings = new[] { new RingInteractable() };
        TaskScene.StealItems = new[] { new StealInteractable { GameGoal = GameGoal.StealReservedSign } };

        // Force distinct replaceable slots in the native drawing order. Leave role, map and style rolls alone.
        int firstRange = Game.GetPickableGoals().Count - (original.Length - slots.Length) + 1;
        int calls = 0, searched = 0;
        try
        {
            UnityEngine.Random.Pick = (low, high) =>
            {
                if (low != 0 || high < firstRange || high >= firstRange + 6)
                    return null;
                Require(high == firstRange + calls, "disabled candidates never advance the draw range");
                return calls++;
            };
            TaskScene.Scanning = type => searched |= type == typeof(MicrowaveTimerInteractable) ? 1 :
                type == typeof(ClogToiletInteractable) || type == typeof(Cloggable) ? 2 :
                type == typeof(StealInteractable) || type == typeof(RingInteractable) ? 4 :
                type == typeof(CandleInteractable) || type == typeof(PickUpInteractable) ? 16 :
                type == typeof(BigRotatingDoorInteractable) || type == typeof(BeerTapGoal) || type == typeof(SinkOverflow) ? 32 : 0;
            const int unscanned = 8; // 抽纸架按名字取，不扫场景。
            for (int mask = 0; mask < 32; mask++)
            {
                for (int i = 0; i < cards.Length; i++)
                    options[i].Value = (mask & (1 << i)) != 0;
                var allowed = cards.Where((_, i) => options[i].Value).ToArray();
                var expected = original.ToArray();
                for (int i = 0; i < Math.Min(allowed.Length, slots.Length); i++)
                    if (allowed[i] != Relight || slots[i] < original.Length - 1)
                        expected[slots[i]] = allowed[i];
                calls = searched = 0;
                BeginServiceRound(original);
                Require(calls == allowed.Length && searched == (mask & ~unscanned) &&
                    Game.ChosenGoals.SequenceEqual(expected.Select(g => (int)g)) &&
                    Game.ChosenGoals.Distinct().Count() == original.Length && Game.RestaurantRatingVar.Value == 5 &&
                    Game.GoalCountVar.Value == 5 && Game.GetCurrentGoals().SequenceEqual(expected.Take(2)),
                    $"goal mask {mask} offers only selected cards in order and retains props, rating and spare");
            }
            master.Value = false;
            calls = searched = 0;
            BeginServiceRound(original);
            Require(calls == 0 && searched == 0 && Game.ChosenGoals.SequenceEqual(original.Select(g => (int)g)) &&
                options.All(o => o.Value), "the master skips all selected tasks without erasing the selection");
            master.Value = true;
            options[2].Value = options[3].Value = options[4].Value = false;
            var conflict = original.ToArray();
            conflict[4] = GameGoal.ClogToiletMale;
            calls = searched = 0;
            BeginServiceRound(conflict);
            Require(calls == 1 && Game.ChosenGoals[1] == (int)Ovens && Game.ChosenGoals[3] == (int)GameGoal.PrankCall &&
                Game.ChosenGoals[4] == (int)GameGoal.ClogToiletMale && !Game.ChosenGoalsContains(Toilets),
                "a hidden native bathroom goal still excludes only the paired candidate");
            options[0].Value = false;
            TaskScene.Paper[0].Item.IsSpawned = false;
            calls = searched = 0;
            BeginServiceRound(original);
            Require(calls == 0 && searched == 2 && Game.ChosenGoals.SequenceEqual(original.Select(g => (int)g)),
                "an unavailable selection never falls back to a disabled candidate");
        }
        finally
        {
            UnityEngine.Random.Pick = null;
            TaskScene.Scanning = null;
            TaskScene.Paper[0].Item.IsSpawned = true;
            TaskScene.Candles = Array.Empty<CandleInteractable>();
            TaskScene.Pickups = Array.Empty<PickUpInteractable>();
            TaskScene.Rings = Array.Empty<RingInteractable>();
            TaskScene.StealItems = Array.Empty<StealInteractable>();
            TaskScene.ClearProps();
            master.Value = true;
            flour.Value = napkins.Value = true;
            foreach (var option in options)
                option.Value = true;
        }
    }

    private static void CheckOpeningDraws()
    {
        var options = new[] { MatchOption("GoalOvens"), MatchOption("GoalToilets"), MatchOption("GoalHeist"), MatchOption("GoalRelight"),
            MatchOption("GoalPaper"), MatchOption("GoalFlour"), MatchOption("GoalNapkins") };
        var saved = options.Select(o => o.Value).ToArray();
        GameGoal[] cards = { Ovens, Toilets, Doors, Candles, Pour, Sinks, Heist, Relight };
        TaskScene.Rings = new[] { new RingInteractable() };
        TaskScene.StealItems = new[] { new StealInteractable { GameGoal = GameGoal.StealReservedSign } };
        TaskScene.Sinks = new[] { new SinkOverflow(Location.Kitchen, 6001), new SinkOverflow(Location.RestRoom, 6002) };
        GameGoal[] stock = { GameGoal.PlayTape, GameGoal.RingBell, GameGoal.OpenSafe, GameGoal.HackComputer };
        TaskScene.Bars = new[] { Bar() };
        TaskScene.Candles = Enumerable.Range(4100, 5).Select(i => StockCandle(i, i < 4102)).ToArray();
        TaskScene.Pickups = new[] { StockLighter() };
        try
        {
            // Roll the first replaceable slot for each offer. Only selected, eligible tasks can appear there.
            foreach (var option in options.Skip(4))
                option.Value = false;
            UnityEngine.Random.PickLast = false;
            void CheckOpening(int mask)
            {
                var choice = (GameGoal)Game.ChosenGoals[1];
                var allowed = cards.Where((_, i) => (mask & (1 << i)) != 0);
                Require((mask == 0 ? choice == stock[1] : allowed.Contains(choice)) &&
                    Game.GetCurrentGoals().SequenceEqual(new[] { stock[0], choice }) &&
                    Game.ChosenGoals.Skip(2).SequenceEqual(stock.Skip(2).Select(g => (int)g)) &&
                    Game.GoalCountVar.Value == 3 && Game.RestaurantRatingVar.Value == 3,
                    $"draw mask {mask} respects the reserved tape, safe, spare and opening budget");
            }
            // Bits 6 and 7 select heist and relighting. Bits 2–5 belong to the four retired experiments.
            foreach (int mask in Enumerable.Range(0, 16).Select(bits => (bits & 3) | (bits & 12) << 4))
            {
                options[0].Value = (mask & 1) != 0;
                options[1].Value = (mask & 2) != 0;
                options[2].Value = (mask & 64) != 0;
                options[3].Value = (mask & 128) != 0;
                BeginServiceRound(stock);
                CheckOpening(mask);
                // Even a stale caller passing all four retired bits must stay within the live subset.
                Game.SetGoals(stock);
                TaskScene.DrawLive(mask | RetiredPool);
                CheckOpening(mask);
            }
            // Keep the historical six-card combinations isolated from actual host presets.
            options[2].Value = options[3].Value = false;
            for (int mask = 0; mask < 64; mask++)
            {
                BeginExperimentalRound(mask, stock);
                CheckOpening(mask);
            }
            options[0].Value = false;
            foreach (var (index, conflict) in new[] { (1, GameGoal.ClogToiletMale), (3, GameGoal.ExtinguishCandles), (4, GameGoal.EmptyBeerTaps) })
            {
                GameGoal[] reserved = { GameGoal.SleepingPill, GameGoal.RingBell, GameGoal.OpenSafe, conflict };
                if (index == 1)
                    BeginServiceRound(reserved);
                else
                    BeginExperimentalRound(1 << index, reserved);
                Require(!Game.ChosenGoalsContains(cards[index]) && Game.ChosenGoals[3] == (int)conflict,
                    $"the spare {conflict} excludes the conflicting candidate");
            }
            options[1].Value = false;
            options[0].Value = true;
            TaskScene.Kitchen.MicrowaveDoor.enabled = false;
            BeginServiceRound(stock);
            Require(Game.ChosenGoals.SequenceEqual(stock.Select(g => (int)g)), "no substitution for a missing oven");
            TaskScene.Kitchen.MicrowaveDoor.enabled = true;
            BeginServiceRound(GameGoal.SleepingPill, GameGoal.OpenSafe, GameGoal.RingBell, GameGoal.HackComputer);
            Require(Game.ChosenGoals.SequenceEqual(new[] { (int)GameGoal.SleepingPill, (int)GameGoal.OpenSafe,
                (int)Ovens, (int)GameGoal.HackComputer }), "two protected opening goals leave the next slot available");
            BeginServiceRound(GameGoal.PlayTape, GameGoal.RingBell);
            Require(Game.ChosenGoals.SequenceEqual(new[] { (int)GameGoal.PlayTape, (int)Ovens }) &&
                Game.RestaurantRatingVar.Value == 1, "a one-star draw can replace its spare while keeping the tape");

            // A missed draw cannot create an opening card, even with a stale caller's retired high bit.
            UnityEngine.Random.PickLast = true;
            BeginServiceRound(stock);
            Require(Game.ChosenGoals.SequenceEqual(stock.Select(g => (int)g)), "a single enabled candidate can miss");
            TaskScene.DrawLive(1 | (1 << 30));
            Require(Game.ChosenGoals.SequenceEqual(stock.Select(g => (int)g)), "a retired draw flag cannot force an opening");
            UnityEngine.Random.PickLast = false;
            int range = Game.GetPickableGoals().Count - 1;
            UnityEngine.Random.Pick = (low, high) => low == 0 && high == range ? 1 : null;
            BeginServiceRound(stock);
            Require(Game.ChosenGoals.SequenceEqual(new[] { (int)stock[0], (int)stock[1], (int)stock[2], (int)Ovens }),
                "an oven drawn into the spare slot stays there");

            // Both candidates roll the same slot. The last offer wins without a third roll.
            options[1].Value = true;
            MatchOption("Enabled").Value = false;
            int rolls = 0;
            UnityEngine.Random.Pick = (_, high) =>
            {
                if (high == range || rolls > 0)
                    rolls++;
                return null;
            };
            BeginServiceRound(stock);
            Require(rolls == 2 && Game.ChosenGoals[1] == (int)Toilets && !Game.ChosenGoalsContains(Ovens),
                "an ordinary opening win consumes no extra draw or replacement");

            // Lose a paper between the eligibility scan and the final supply check.
            UnityEngine.Random.Pick = null;
            int scans = 0;
            TaskScene.Scanning = type =>
            {
                if (type == typeof(Cloggable) && ++scans == 2)
                    TaskScene.Paper[0].Item.IsSpawned = false;
            };
            BeginServiceRound(stock);
            Require(scans == 2 && Game.ChosenGoals.SequenceEqual(stock.Select(g => (int)g)),
                "a failed paper refill restores the original goal without retrying the earlier offer");
        }
        finally
        {
            UnityEngine.Random.PickLast = false;
            UnityEngine.Random.Pick = null;
            TaskScene.Scanning = null;
            TaskScene.Paper[0].Item.IsSpawned = true;
            TaskScene.Kitchen.MicrowaveDoor.enabled = true;
            TaskScene.Sinks = Array.Empty<SinkOverflow>();
            TaskScene.Bars = Array.Empty<BeerTapGoal>();
            TaskScene.Candles = Array.Empty<CandleInteractable>();
            TaskScene.Pickups = Array.Empty<PickUpInteractable>();
            TaskScene.Rings = Array.Empty<RingInteractable>();
            TaskScene.StealItems = Array.Empty<StealInteractable>();
            MatchOption("Enabled").Value = true;
            for (int i = 0; i < options.Length; i++)
                options[i].Value = saved[i];
        }
    }

    private static void CheckHeist()
    {
        var ring = new RingInteractable();
        var sign = new StealInteractable { GameGoal = GameGoal.StealReservedSign };
        sign.transform.position.x = 5;
        TaskScene.Rings = new[] { ring };
        TaskScene.StealItems = new[] { sign };
        var stock = new[] { GameGoal.PlayTape, GameGoal.RingBell, GameGoal.OpenSafe, GameGoal.PrankCall };
        var goalLock = MatchOption("GoalLock");
        string language = SokLoc.instance.CurrentLanguage;
        string Brief() => PlanElement.GetGoalText(Heist, true, false);
        void OriginalOnly(string reason)
        {
            BeginServiceRound(stock);
            Require(Game.ChosenGoals.SequenceEqual(stock.Select(goal => (int)goal)), reason);
        }
        try
        {
            MatchOption("GoalOvens").Value = MatchOption("GoalToilets").Value = false;
            UnityEngine.Random.PickLast = false;
            foreach (var single in new[] { GameGoal.StealRing, GameGoal.StealReservedSign })
            {
                BeginServiceRound(GameGoal.PlayTape, GameGoal.RingBell, GameGoal.OpenSafe, single);
                Require(!Game.ChosenGoalsContains(Heist) && !ring.CanBeInteractedBy(Runner) && !sign.CanBeInteractedBy(Runner),
                    $"even a spare {single} excludes heist and keeps both pickups hidden");
                Require(TaskScene.HasTargets(Heist, Runner), "an undrawn heist has no outlines");
                BeginServiceRound(single, GameGoal.RingBell, GameGoal.OpenSafe, GameGoal.PlayTape);
                Require(!Game.ChosenGoalsContains(Heist) && ring.CanBeInteractedBy(Runner) == (single == GameGoal.StealRing) &&
                    sign.CanBeInteractedBy(Runner) == (single == GameGoal.StealReservedSign),
                    $"a native {single} alone permits only the selected pickup");
                Game.SettleGoals(single);
                Require(Game.RestaurantRatingVar.Value == 2 && Game.GoalCompleted(single), "a stock theft still costs one star");
            }
            ring.IsSpawned = false;
            OriginalOnly("a missing ring cannot supply heist");
            ring.IsSpawned = true;
            sign.HoldableByRat = false;
            OriginalOnly("an unusable sign cannot supply heist");
            sign.HoldableByRat = true;
            var spare = new StealInteractable { GameGoal = GameGoal.StealRing };
            TaskScene.StealItems = new[] { sign, spare };
            OriginalOnly("duplicate rings cannot supply a unique pair");
            TaskScene.StealItems = new[] { sign };
            OpenServiceRound(stock, "0.0.29");
            Require(!Game.ChosenGoalsContains(Heist), "a previous version prevents a heist draw");
            // Keep the last map layout for the location hints, and roll the heist into the first free slot.
            int range = Game.GetPickableGoals().Count - 1;
            UnityEngine.Random.PickLast = true;
            UnityEngine.Random.Pick = (low, high) => low == 0 && high == range ? 0 : null;
            BeginServiceRound(stock);
            UnityEngine.Random.Pick = null;
            UnityEngine.Random.PickLast = false;
            Require(Game.ChosenGoals.SequenceEqual(new[] { (int)stock[0], (int)Heist, (int)stock[2], (int)stock[3] }) &&
                Game.GoalCountVar.Value == 3 && Game.RestaurantRatingVar.Value == 3 && Heist.GetGoalLocation() == Location.Multiple,
                "heist replaces one opening goal without changing the budget, safe, tape or spare");
            Require(ring.CanBeInteractedBy(Runner) && sign.CanBeInteractedBy(Runner) && !sign.CanBeInteractedBy(Chef) &&
                !Game.GoalIsActive(GameGoal.StealRing) && !Game.GoalIsActive(GameGoal.StealReservedSign) &&
                Brief().Contains("偷走戒指和预订牌并带回鼠窝 0/2") && PlanElement.GetGoalText(Heist, false, true).Contains("MainRestaurant") &&
                TaskScene.Nearest(Heist, Vector3.zero) == ring && TaskScene.Nearest(Heist, sign.transform.position) == sign,
                "both stock pickup gates open for rats without activating either single goal");
            Require(TaskScene.HasTargets(Heist, Runner, ring, sign),
                "both loose heist items are outlined even though the Scout picks only the closest");
            var plan = new PlanElement { MyGoal = Heist };
            plan.Update();
            Require(plan.GoalText.Contains("戒指位置：BackOffice，预订牌位置：MainRestaurant") &&
                plan.GoalText.EndsWith("\n<i>Multiple", StringComparison.Ordinal),
                "different starting rooms are both named on the revealed card");
            ring.StartInteract(Runner);
            ring.Update();
            Require(ring.HeldBy == Runner && ring.CanBeInteractedBy(Runner) && !sign.CanBeInteractedBy(Runner),
                "the carrier can drop the ring but cannot pick up the sign with full hands");
            int searches = TaskScene.Searches;
            Require(TaskScene.HasTargets(Heist, Runner),
                "the ring carrier has no heist pickup to highlight");
            Require(TaskScene.HasTargets(Heist, Fighter, sign) && TaskScene.Nearest(Heist, ring.transform.position) == sign,
                "a teammate and the scout skip the carried ring even when it is closer");
            sign.HeldByVar.Value = new(Fighter);
            Require(TaskScene.HasTargets(Heist, Scout) && TaskScene.Nearest(Heist, Vector3.zero) == null,
                "there is no loose target while two couriers are delivering both items");
            sign.HeldByVar.Value = default;
            Require(TaskScene.Searches == searches, "checking the cached heist pair does not rescan the room");
            ring.Drop(Runner);
            Require(TaskScene.HasTargets(Heist, Runner, ring, sign) && TaskScene.Nearest(Heist, ring.transform.position) == ring,
                "dropping the ring outside the nest makes it available again");
            sign.HeldByVar.Value = new(Fighter);
            Require(TaskScene.HasTargets(Heist, Runner, ring) && TaskScene.Nearest(Heist, sign.transform.position) == ring,
                "a carried sign cannot hide the loose ring from the other rats");
            sign.HeldByVar.Value = default;
            ring.InNest = true;
            SettleService();
            plan.Update();
            plan.Update();
            Require(ring.Drops == 1 && !Runner.HeldObject && Game.RestaurantRatingVar.Value == 3 && Game.GoalCredits.Count == 0 &&
                Brief().Contains("偷走预订牌并带回鼠窝 1/2") && TaskScene.Nearest(Heist, Vector3.zero) == sign && plan.Updates == 2 &&
                Heist.GetGoalLocation() == Location.MainRestaurant && plan.GoalText.EndsWith("\n<i>MainRestaurant", StringComparison.Ordinal) &&
                !plan.GoalText.Contains("BackOffice"),
                "the first trip frees the rat, updates the card once and directs the scout to the sign without scoring");
            sign.StartInteract(Runner);
            sign.Update();
            Require(TaskScene.HasTargets(Heist, Runner) && TaskScene.HasTargets(Heist, Fighter) &&
                TaskScene.Nearest(Heist, sign.transform.position) == null,
                "no pickup remains when the ring is delivered and the sign is being carried");
            sign.Drop(Runner);
            sign.InNest = true;
            SettleService();
            SettleService();
            Require(sign.Drops == 1 && Game.RestaurantRatingVar.Value == 2 && Game.GoalCountVar.Value == 3 &&
                Game.GoalCredits.Single() == (Heist, Runner.OwnerClientId) && Game.GoalCompleted(Heist) &&
                Brief().Contains("2/2") && TaskScene.HasTargets(Heist, Runner) && TaskScene.Nearest(Heist, Vector3.zero) == null &&
                Heist.GetGoalLocation() == Location.Multiple && !PlanElement.GetGoalText(Heist).Contains("起点"),
                "one rat making two trips earns exactly one credit and removes one star");
            var screen = GameCanvas.instance.GetScreen<GameScreen>();
            S.Terms["label_game_goals_left"] = "[amount] left";
            screen.ShowGoalCompletedMessage(Heist, 2, "Rat A");
            Require(screen.CompletedText.Contains("Rat A 偷走了戒指和预订牌") && screen.RemainingText == "2 left",
                "the completion message keeps the last courier and native remaining count");

            ring.InNest = sign.InNest = false;
            goalLock.Value = true;
            BeginServiceRound(GameGoal.RingBell, GameGoal.PlayTape, Heist, GameGoal.OpenSafe);
            goalLock.Value = false;
            int lockSeconds = ExpectedLockSeconds(Game.RatControllers.Count);
            plan = new PlanElement { MyGoal = Heist };
            plan.Update();
            Require(!ring.CanBeInteractedBy(Runner) && !sign.CanBeInteractedBy(Runner) &&
                TaskScene.HasTargets(Heist, Runner) && TaskScene.Nearest(Heist, Vector3.zero) == null && Brief().Contains("0/2") &&
                plan.GoalText == "•  ???" && Heist.GetGoalLocation() == Location.Multiple &&
                !PlanElement.GetGoalText(Heist, true, true).Contains("起点"),
                "a new hidden card clears the previous completion and grants neither pickup nor scout guidance");
            Game.SettleGoals(GameGoal.RingBell);
            CheckGoalHints((ring, lockSeconds), (sign, lockSeconds));
            int starts = ring.Starts;
            ring.StartInteract(Runner);
            sign.InNest = true;
            SettleService();
            Require(ring.Starts == starts && Brief().Contains("0/2"), "the host freezes both pickup and progress during goal lock");
            Tick(Time.time + lockSeconds);
            SettleService();
            plan.Update();
            Require(Brief().Contains("偷走戒指并带回鼠窝 1/2") && TaskScene.Nearest(Heist, sign.transform.position) == ring &&
                Heist.GetGoalLocation() == Location.BackOffice && plan.GoalText.EndsWith("\n<i>BackOffice", StringComparison.Ordinal) &&
                !plan.GoalText.Contains("MainRestaurant"),
                "sign first directs the scout to the ring after unlocking");
            sign.InNest = false;
            SettleService();
            Require(Brief().Contains("0/2") && TaskScene.HasTargets(Heist, Runner, ring, sign),
                "taking the sign out of the nest restores both outlines and removes its credit");
            ring.InNest = true;
            SettleService();
            Require(Game.RestaurantRatingVar.Value == 2 && !Game.GoalCompleted(Heist),
                "visiting the nest at separate times cannot score");
            sign.LastHeldBy = Fighter;
            sign.InNest = true;
            Tick(Time.time + .125f);
            Require(Brief().Contains("2/2") && !Game.GoalCompleted(Heist), "a full nest awaits native settlement");
            sign.InNest = false;
            SettleService();
            Require(Game.RestaurantRatingVar.Value == 2 && Game.GoalCredits.Count == 0 && Brief().Contains("1/2"),
                "losing the sign between the update and the native check cancels the pending star");
            sign.InNest = true;
            SettleService();
            Require(Game.GoalCredits.Single() == (Heist, Fighter.OwnerClientId) && Game.RestaurantRatingVar.Value == 1,
                "the second courier receives the team's only credit");

            ring.InNest = sign.InNest = false;
            BeginServiceRound(stock);
            ring.InNest = sign.InNest = true;
            SettleService();
            ring.InNest = sign.InNest = false;
            SettleService();
            Require(Game.GoalCredits.Single() == (Heist, Fighter.OwnerClientId) && Game.RestaurantRatingVar.Value == 2 &&
                Brief().Contains("2/2"), "same-frame deliveries credit the sign carrier once and settled progress stays complete");

            TaskScene.Rings = Array.Empty<RingInteractable>();
            TaskScene.StealItems = new[] { sign, spare };
            BeginServiceRound(stock);
            Require(spare.CanBeInteractedBy(Runner) && Brief().Contains("0/2"), "an alternate stock ring binds after the restart");
            spare.InNest = true;
            SettleService();
            var snapshot = Snapshot(Fighter);
            AsGuest(Fighter, messages =>
            {
                SokLoc.instance.CurrentLanguage = "English";
                Require(Brief().Contains("Steal reserved sign and bring it to the nest 1/2") && TaskScene.Nearest(Heist, Vector3.zero) == sign &&
                    Heist.GetGoalLocation() == Location.MainRestaurant &&
                    sign.CanBeInteractedBy(Fighter) && TaskScene.HasTargets(Heist, Fighter, sign),
                    "the guest reads the native item positions and sees the remaining pickup");
                sign.HeldByVar.Value = new(Runner);
                Require(TaskScene.HasTargets(Heist, Fighter) && TaskScene.Nearest(Heist, sign.transform.position) == null,
                    "the guest does not mark a carried sign when the other item is in the nest");
                sign.HeldByVar.Value = default;
                sign.InNest = true;
                Require(Brief().Contains("2/2") && !Game.GoalIsCompleteNow(Heist) && Game.GoalCredits.Count == 0 &&
                    Game.RestaurantRatingVar.Value == 3 && messages.Sent.Count == 0,
                    "the guest can display both items without claiming a star or sending a score");
                spare.InNest = sign.InNest = false;
                TaskScene.RoomName = room => room == Location.BackOffice ? "Original office" : null;
                messages.Inject(0, WithPlan(snapshot, 0));
                var card = new PlanElement { MyGoal = Heist };
                card.Update();
                Require(card.GoalText.Contains("Ring: Original office, reserved sign: MainRestaurant") &&
                    Heist.GetGoalLocation() == Location.Multiple && !Brief().Contains("Original office"),
                    "the annex identifies the original office on the card without exposing it on a scout marker");
                messages.Inject(0, WithPlan(snapshot, 58));
                card.Update();
                Require(!card.GoalText.Contains("Ring:") && !card.GoalText.Contains("office") &&
                    card.GoalText.EndsWith("\n<i>MainRestaurant", StringComparison.Ordinal) &&
                    GameGoal.StealRing.GetGoalLocation() == Location.BackOffice &&
                    GameCanvas.instance.GetScreen<GameScreen>().GetGoalsText().Contains("(MainRestaurant)"),
                    "the revealed pair shares one dining-room destination without revealing a separate ring task");
                Game.SetGoals(GameGoal.PlayTape, GameGoal.RingBell, Heist, GameGoal.OpenSafe);
                Require(Heist.GetGoalLocation() == Location.Multiple && !PlanElement.GetGoalText(Heist).Contains("MainRestaurant") &&
                    !GameCanvas.instance.GetScreen<GameScreen>().GetGoalsText().Contains("reserved sign"),
                    "a hidden pair cannot give away its shared dining-room start");
                Game.SetGoals(Heist, Ovens, GameGoal.OpenSafe);
                Require(PlanElement.GetGoalText(Heist, true, true).Contains("(MainRestaurant)") &&
                    PlanElement.GetGoalText(Ovens, true, true).Contains("Kitchen, StorageRoom"),
                    "both revealed cards have locations before leaving");
            }, snapshot);
            EnterLobby(Time.time + 1);
            Require(Game.ChosenGoalsContains(Heist) && Game.ChosenGoalsContains(Ovens) &&
                !PlanElement.GetGoalText(Heist).Contains("<size=70%>") && !PlanElement.GetGoalText(Ovens, true, true).Contains("<size=70%>"),
                "a lingering list cannot retain pickup or oven location hints in the lobby");
        }
        finally
        {
            TaskScene.RoomName = null;
            SokLoc.instance.CurrentLanguage = language;
            S.Terms.Remove("label_game_goals_left");
            TaskScene.Rings = Array.Empty<RingInteractable>();
            TaskScene.StealItems = Array.Empty<StealInteractable>();
            UnityEngine.Random.Pick = null;
            UnityEngine.Random.PickLast = goalLock.Value = false;
            MatchOption("GoalOvens").Value = MatchOption("GoalToilets").Value = true;
        }
    }

    private static void CheckRetiredGoals(BigRotatingDoorInteractable door)
    {
        // Deliberately feed stale goal IDs to a normal round, immediately after a set of experimental draws.
        var candle = StockCandle(4100, true);
        var bar = Bar();
        var sink = new SinkOverflow(Location.Kitchen, 6010);
        var stale = new[] { Candles, Pour, Sinks, Doors };
        TaskScene.Candles = new[] { candle, StockCandle(4101, true), StockCandle(4102, false), StockCandle(4103, false) };
        TaskScene.Bars = new[] { bar };
        TaskScene.Sinks = new[] { sink, new SinkOverflow(Location.RestRoom, 6011) };
        try
        {
            BeginServiceRound(stale);
            var native = (GameGoal[])Enum.GetValues(typeof(GameGoal));
            var pickable = Game.GetPickableGoals();
            Require(pickable.Count == 18 && pickable.SequenceEqual(native.Where(g => g != GameGoal.SetOffTraps)) &&
                Game.RegisteredGoals.OrderBy(g => g).SequenceEqual(native.Concat(new[] { Ovens, Toilets, Heist, Relight, Paper, Flour, Napkins })),
                "the live cache registers seven approved cards in addition to stock and keeps all 18 pickable goals");
            foreach (var goal in stale)
                Require(PlanElement.GetGoalText(goal, false, false) == "• " + goal &&
                    TaskScene.Nearest(goal, Vector3.zero) == null,
                    $"stale goal {(int)goal} has no task book override or scout target");
            candle.Send(Runner);
            bar.Handles[0].Send(Runner);
            bar.Update();
            sink.Tap.Send(Fighter);
            sink.Update();
            door.Push(10, Runner.OwnerClientId);
            SettleService();
            Require(candle.RawCredits == 1 && candle.Effects == 1 && !candle.IsOnVar.Value &&
                bar.Handles[0].NativeToggles == 1 && bar.CompletedBy == Runner && bar.Updates == 1 &&
                sink.IsOpenVar.Value && sink.CompletedBy == Fighter && sink.FillAmountVar.Value > 0 && sink.Updates == 1 &&
                door.OpenAmountVar.Value == 10 && Last(Chef).TaskProgress == 0 && Game.GoalCredits.Count == 0,
                "leftover experimental IDs cannot take over native actions or score a star");
        }
        finally
        {
            door.Push(0, Runner.OwnerClientId);
            TaskScene.Candles = Array.Empty<CandleInteractable>();
            TaskScene.Bars = Array.Empty<BeerTapGoal>();
            TaskScene.Sinks = Array.Empty<SinkOverflow>();
        }
    }

    private static void CheckServiceAdmission()
    {
        GameGoal[] original = { GameGoal.PlayTape, GameGoal.RingBell, GameGoal.OpenSafe, GameGoal.PrankCall };
        var expanded = MatchOption("ExpandedGoals");
        foreach (string reported in new[] { null, "", "0.0.16" })
        {
            OpenServiceRound(original, reported);
            Require(Game.ChosenGoals.SequenceEqual(original.Select(goal => (int)goal)) && UiProbe.LocalFrame == null,
                "missing reports, API-only peers and a previous Advanced version keep the original draw");
        }
        expanded.Value = false;
        BeginServiceRound(original);
        Require(Game.ChosenGoals.SequenceEqual(original.Select(goal => (int)goal)),
            "the host can opt out of expansion even in a fully compatible room");
        expanded.Value = true;
        UnityEngine.Random.PickLast = true;
        BeginServiceRound(original);
        UnityEngine.Random.PickLast = false;
        Require(Game.ChosenGoals.SequenceEqual(original.Select(goal => (int)goal)),
            "eligible candidates are not guaranteed to replace a native card");
        foreach (var reserved in new[] { GameGoal.PlayTape, GameGoal.SleepingPill })
        {
            original[0] = reserved;
            BeginServiceRound(original);
            Require(Game.ChosenGoals.SequenceEqual(new[] { (int)reserved, (int)Toilets, (int)GameGoal.OpenSafe,
                (int)GameGoal.PrankCall }) && Game.RestaurantRatingVar.Value == 3 && Game.GoalCountVar.Value == 3,
                "a compatible draw changes only an unreserved slot and preserves the goal budget and spare");
        }
    }

    private static void BeginServiceRound(params GameGoal[] goals) => OpenServiceRound(goals, RatLab.API.Panel.Version);

    private const int ToiletPool = 2, DoorPool = 4, CandlePool = 8, PourPool = 16, SinkPool = 32;
    private const int RetiredPool = DoorPool | CandlePool | PourPool | SinkPool;

    // The shipped host draws only from its real preset. Historical drills call the private test path
    // after host initialization and before the game builds its goal object cache.
    private static void BeginExperimentalRound(int pool, params GameGoal[] goals)
    {
        ReportTaskVersions(RatLab.API.Panel.Version);
        Game.SetGoals(goals);
        var expansion = MatchOption("ExpandedGoals");
        bool saved = expansion.Value;
        try
        {
            expansion.Value = false;
            StartSession(Time.time + 1, MatchOption("Enabled").Value ? Phase.Match : Phase.Tasks);
        }
        finally
        {
            expansion.Value = saved;
        }
        TaskScene.DrawExperimental(pool);
        Game.InitGoals();
        SettleService();
    }

    private static void AsExperimentalGuest(PlayerController player, Action<Unity.Netcode.CustomMessagingManager> replay,
        byte[] snapshot = null, Action<Unity.Netcode.CustomMessagingManager> beforeFrame = null)
    {
        try
        {
            AsGuest(player, replay, snapshot, messages =>
            {
                TaskScene.Experimental(true);
                beforeFrame?.Invoke(messages);
            });
        }
        finally
        {
            TaskScene.Experimental(false);
        }
    }

    private static void ReportTaskVersions(string lastVersion, string apiVersion = RatLab.API.Panel.Version)
    {
        EnterLobby(Time.time + 1);
        SendMatchReports(lastVersion, apiVersion);
        Draw();
    }

    private static void SendMatchReports(string lastVersion, string apiVersion = RatLab.API.Panel.Version)
    {
        string version = RatLab.API.Panel.Version;
        // Pick a real remote connection even when the chef is the host.
        ulong peer = Net.ConnectedClientsIds.Where(id => id != Net.LocalClientId).DefaultIfEmpty().Max();
        foreach (ulong id in Net.ConnectedClientsIds.Where(id => id != Net.LocalClientId))
        {
            string advanced = id == peer ? lastVersion : version;
            if (advanced == null)
                continue;
            string api = id == peer ? apiVersion : version;
            string list = (advanced.Length == 0 ? "" : $"ratlab.advanced={advanced}|") + $"ratlab.api={api}";
            ReportModules(Net, id, list);
        }
    }

    private static void OpenServiceRound(GameGoal[] goals, string lastVersion)
    {
        ReportTaskVersions(lastVersion);
        Game.SetGoals(goals);
        if (lastVersion == RatLab.API.Panel.Version)
            StartSession(Time.time + 1, MatchOption("Enabled").Value ? Phase.Match : Phase.Tasks);
        else
            StartRejectedRound(Time.time + 1);
        Game.InitGoals();
        SettleService();
    }

    private static void SettleService()
    {
        Game.SettleGoals();
        Tick(Time.time + .5f);
    }

    private static void CheckOvenAlerts()
    {
        var kitchen = TaskScene.Kitchen;
        var storage = TaskScene.Storage;
        UiProbe.KitchenRunning = UiProbe.StorageRunning = false;
        BeginServiceRound(GameGoal.RingBell, GameGoal.PlayTape, Ovens, GameGoal.OpenSafe);
        int start = Game.NamedAlerts.Count;
        UiProbe.Toast = null;
        kitchen.Toggle(Runner.OwnerClientId);
        Game.SettleGoals(GameGoal.RingBell);
        SettleService();
        Draw();
        Require(Game.NamedAlerts.Count == start && UiProbe.Toast == null,
            "revealing an already running oven cannot reveal a prior action or invent an alert");
        kitchen.Toggle(Runner.OwnerClientId);
        kitchen.Toggle(Chef.OwnerClientId);
        kitchen.Toggle(Chef.OwnerClientId);
        kitchen.MicrowaveDoor.IsOpenVar.Value = true;
        kitchen.Toggle(Runner.OwnerClientId);
        kitchen.Toggle(Runner.OwnerClientId);
        kitchen.MicrowaveDoor.IsOpenVar.Value = false;
        kitchen.Toggle(ulong.MaxValue);
        kitchen.Toggle(ulong.MaxValue);
        Require(Game.NamedAlerts.Count == start, "an open door, the chef and a missing sender cannot raise an oven alert");

        var enabled = MatchOption("GoalLock");
        enabled.Value = true;
        BeginServiceRound(Ovens, GameGoal.RingBell, GameGoal.PlayTape, GameGoal.OpenSafe);
        enabled.Value = false;
        int lockSeconds = ExpectedLockSeconds(Game.RatControllers.Count);
        Game.SettleGoals(GameGoal.RingBell);
        kitchen.Toggle(Runner.OwnerClientId);
        Tick(Time.time + lockSeconds);
        kitchen.Toggle(Runner.OwnerClientId);
        SettleService();
        Require(Game.NamedAlerts.Count == start, "an activation during the lock cannot alert now or on resume");

        var home = storage.transform.position;
        foreach (var (receiverIsChef, annex, moved) in new[]
        {
            (true, false, false), (false, false, false),
            (true, true, false), (false, true, false),
            (true, true, true), (false, true, true)
        })
        {
            string original = receiverIsChef ? "原储藏室" : "Main storage";
            string added = receiverIsChef ? "备货间" : "Service pantry";
            string storageName = moved ? added : original;
            TaskScene.RoomName = room => annex && room == Location.StorageRoom ? original : null;
            TaskScene.AnnexOvenRoomName = annex ? added : null;
            // Invert the fixture's north/south order before discovery. Identity must survive a change of position.
            storage.transform.position = moved ? new Vector3(-13, 1, kitchen.transform.position.z + 1) : home;
            UiProbe.KitchenRunning = UiProbe.StorageRunning = false;
            UnityEngine.Random.PickLast = moved;
            BeginServiceRound(Ovens, GameGoal.RingBell, GameGoal.PlayTape, GameGoal.OpenSafe);
            UnityEngine.Random.PickLast = false;
            PlayerController viewer = receiverIsChef ? Chef : Fighter;
            var initial = Snapshot(viewer);
            int layout = Decode<Frame>(initial).Layout;
            Require(((layout & 0x1000) != 0) == moved && Last(Chef).Layout == layout && Last(Fighter).Layout == layout &&
                TaskProgress.Ovens(Decode<Frame>(initial).TaskProgress) == (int)OvenProgress.Idle,
                "each fresh draw names the same second oven for both teams with no progress from the last round");
            start = Game.NamedAlerts.Count;
            var first = receiverIsChef ? kitchen : storage;
            var other = receiverIsChef ? storage : kitchen;
            string location = receiverIsChef ? "kitchen" : "storage";
            Location remaining = receiverIsChef ? Location.StorageRoom : Location.Kitchen;
            string expected = receiverIsChef ? "厨房微波炉已启动" :
                annex ? "Microwave started in " + storageName : "Storage microwave started";
            string language = SokLoc.instance.CurrentLanguage;
            SokLoc.instance.CurrentLanguage = receiverIsChef ? "Chinese (Simplified)" : "English";
            UiProbe.Toast = null;
            var page = new PlanElement { MyGoal = Ovens };
            page.Update();
            string list = PlanElement.GetGoalText(Ovens, true, true);
            Require(Ovens.GetGoalLocation() == Location.Multiple && page.GoalText.Contains(storageName) == annex &&
                list.Contains(storageName) == annex && !page.GoalText.Contains(moved ? original : added) &&
                !list.Contains(moved ? original : added),
                "the task book and short list use only the room containing the actual second microwave");
            if (moved)
            {
                new MicrowaveTimerInteractable("Microwave (1)", home.z).Toggle(Runner.OwnerClientId);
                SettleService();
                Require(Game.NamedAlerts.Count == start && Game.GoalCredits.Count == 0 &&
                    TaskProgress.Ovens(Last(Fighter).TaskProgress) == (int)OvenProgress.Idle,
                    "a timer outside the bound pair at the old site cannot announce or advance the task");
            }
            first.Toggle(Runner.OwnerClientId);
            SettleService();
            Draw();
            var partial = Snapshot(viewer);
            page.Update();
            var running = receiverIsChef ? OvenProgress.Kitchen : OvenProgress.Storage;
            Require(TaskProgress.Ovens(Decode<Frame>(partial).TaskProgress) == (int)running &&
                TaskScene.Nearest(Ovens, first.transform.position) == other,
                "the active timer keeps its identity and scouting skips it even after the move");
            Require(Ovens.GetGoalLocation() == remaining && page.GoalText.EndsWith("\n<i>" + remaining, StringComparison.Ordinal) &&
                page.GoalText.Contains(storageName) == (annex && receiverIsChef) &&
                PlanElement.GetGoalText(Ovens, true, true).Contains(storageName) == (annex && receiverIsChef),
                "the Tab location points to the other oven while the alert identifies the one just started");
            Require(Game.NamedAlerts.Count == start + 1 && Game.NamedAlerts.Last().Id == "ratlab.oven." + location &&
                Game.NamedAlerts.Last().Point == first.transform.position && UiProbe.Toast?.MessageText.text == expected,
                "only the running microwave gets a native direction alert and its confirmed station notice");
            var alert = Game.NamedAlerts.Last();
            UiProbe.Toast = null;
            first.Toggle(Runner.OwnerClientId);
            first.Toggle(Runner.OwnerClientId);
            SettleService();
            Draw();
            Require(Game.NamedAlerts.Count == start + 1 && UiProbe.Toast == null,
                "switching the same microwave rapidly cannot stack a sound, pin or message");
            other.Toggle(Scout.OwnerClientId);
            Tick(Time.time + .125f);
            Require(Game.NamedAlerts.Count == start + 1 && !Game.GoalCompleted(Ovens),
                "the final station waits for native settlement");
            SettleService();
            SettleService();
            Draw();
            Require(Game.GoalCompleted(Ovens) && Ovens.GetGoalLocation() == Location.Multiple && Game.NamedAlerts.Count == start + 2 &&
                Game.NamedAlerts.Last().Id != alert.Id && Game.NamedAlerts.Last().Point == other.transform.position &&
                Game.GoalCredits.Single() == (Ovens, Scout.OwnerClientId) && Game.RestaurantRatingVar.Value == 2 &&
                UiProbe.Toast == null, "native completion alerts at the actual second station once without an extra notice");

            // Replay the first operation on each receiving role, then a duplicate progress frame without an RPC.
            Game.SetGoals(Ovens, GameGoal.RingBell, GameGoal.PlayTape, GameGoal.OpenSafe);
            if (moved)
                TaskScene.AnnexOvenRoomName = null;
            AsGuest(viewer, messages =>
            {
                if (moved)
                {
                    var late = new PlanElement { MyGoal = Ovens };
                    late.Update();
                    Require(late.GoalText.Contains(original) && !late.GoalText.Contains(added) &&
                        PlanElement.GetGoalText(Ovens, true, true).Contains(original),
                        "an early host frame cannot direct the guest to a room before local placement succeeds");
                    TaskScene.AnnexOvenRoomName = added;
                    messages.Inject(0, initial);
                    late.Update();
                    Require(late.GoalText.Contains(added) && !late.GoalText.Contains(original) &&
                        PlanElement.GetGoalText(Ovens, true, true).Contains(added),
                        "the same idle frame refreshes a cached card once the local room is ready");
                }
                int visible = Game.VisibleAlerts.Count;
                UiProbe.Toast = null;
                if (!receiverIsChef)
                {
                    messages.Inject(0, partial);
                    Draw();
                    Require(UiProbe.Toast == null, "initial snapshots cannot replay a microwave notice without a fresh event");
                }
                Game.ShowAlertWithIdClientRpc(alert.Point, new Unity.Collections.FixedString64Bytes(alert.Id));
                Draw();
                Require(UiProbe.Toast == null && Game.VisibleAlerts.Count == visible + (receiverIsChef ? 1 : 0),
                    "native alert visibility belongs to the chef while the station notice waits for confirmed progress");
                if (moved && !receiverIsChef)
                {
                    storage.transform.position = home;
                    messages.Inject(0, partial);
                    Draw();
                    Require(UiProbe.Toast == null,
                        "a storage alert at the new site waits while the guest's timer is still at the old site");
                    storage.transform.position = alert.Point;
                }
                messages.Inject(0, partial);
                Draw();
                Require(UiProbe.Toast?.MessageText.text == expected,
                    "both receiving roles see the station that just changed without a remaining-target hint");
                UiProbe.Toast = null;
                messages.Inject(0, partial);
                Draw();
                Require(UiProbe.Toast == null && Ovens.GetGoalLocation() == remaining &&
                    TaskProgress.Ovens(TaskScene.ReceivedProgress()) == (int)running &&
                    PlanElement.GetGoalText(Ovens, true, true).Contains(storageName) == (annex && receiverIsChef),
                    "a repeated snapshot retains the guest's remaining room without replaying the alert");
                if (moved)
                {
                    Game.SetGoals(Ovens, GameGoal.OpenSafe, GameGoal.PlayTape);
                    messages.Inject(0, WithPlan(initial, 58, annexOven: true));
                    Require(PlanElement.GetGoalText(Ovens, true, true).Contains(added) &&
                        PlanElement.GetGoalText(GameGoal.OpenSafe, true, true).Contains("(" + original + ")"),
                        "moving the microwave leaves the plan 58 safe in the original storage room");
                }
            }, initial);
            storage.transform.position = home;
            TaskScene.RoomName = null;
            TaskScene.AnnexOvenRoomName = null;
            SokLoc.instance.CurrentLanguage = language;
        }
        UiProbe.KitchenRunning = UiProbe.StorageRunning = false;
    }

    private static void CheckOvenReset()
    {
        var shuffle = MatchOption("ShuffleGoals");
        var equipment = MatchOption("ShuffleEquipment");
        var saved = (shuffle.Value, equipment.Value, UnityEngine.Random.PickLast);
        try
        {
            TaskScene.RoomName = room => room == Location.StorageRoom ? "原储藏室" : null;
            UnityEngine.Random.PickLast = true;
            foreach (var (goals, devices, ready) in new[] { (true, false, true), (false, true, true), (true, true, false) })
            {
                shuffle.Value = goals;
                equipment.Value = devices;
                TaskScene.AnnexOvenRoomName = ready ? "备货间" : null;
                BeginServiceRound(GameGoal.RingBell, GameGoal.PlayTape, Ovens, GameGoal.OpenSafe);
                var page = new PlanElement { MyGoal = Ovens };
                page.Update();
                Require(page.GoalText == "•  ???" && !PlanElement.GetGoalText(Ovens, true, true).Contains("备货间") &&
                    (Last(Chef).Layout & 0x1000) == 0 && (Last(Fighter).Layout & 0x1000) == 0,
                    "a fixed, disabled or unavailable oven move cannot follow the last round into an unrevealed objective");
                Game.SettleGoals(GameGoal.RingBell);
                SettleService();
                page.Update();
                Require(page.GoalText.Contains("原储藏室") && PlanElement.GetGoalText(Ovens, true, true).Contains("原储藏室") &&
                    TaskProgress.Ovens(Last(Fighter).TaskProgress) == (int)OvenProgress.Idle &&
                    TaskScene.Nearest(Ovens, TaskScene.Storage.transform.position) == TaskScene.Storage,
                    "revealing the task now points to the original, idle storage microwave");
            }
        }
        finally
        {
            TaskScene.RoomName = null;
            TaskScene.AnnexOvenRoomName = null;
            (shuffle.Value, equipment.Value, UnityEngine.Random.PickLast) = saved;
        }
    }

    private static void ReleasePaper(ClogToiletInteractable bowl, Cloggable paper, RatController actor)
    {
        paper.Item.PickupServerRpc(new(actor), actor.OwnerClientId);
        paper.Item.Update();
        paper.Item.DropServerRpc(new(actor));
        bowl.ClogCheckCollider.Contacts = new[] { paper.Hit };
    }

    private static int ToiletStatus() => TaskProgress.Toilets(Last(Fighter).TaskProgress);

    private static void CheckToiletTask(ClogToiletInteractable male, ClogToiletInteractable female, Cloggable[] paper)
    {
        male.transform.position = male.ClogCheckCollider.bounds.center = new Vector3(1, .25f, 1);
        female.transform.position = female.ClogCheckCollider.bounds.center = new Vector3(-1, .25f, 1);
        BeginServiceRound(Ovens, Toilets, GameGoal.PlayTape, GameGoal.RingBell);
        int alerts = Game.NamedAlerts.Count;
        int stars = Game.RestaurantRatingVar.Value;
        Require(stars == 3 && Game.ChosenGoals.Count == 4 && Game.GetCurrentGoals().SequenceEqual(new[] { Ovens, Toilets }) &&
            ToiletStatus() == 1 && Last(Runner).TaskProgress == Last(Chef).TaskProgress,
            "two formal goals occupy the native active slots and both toilet counts start at zero");
        var pickups = TaskScene.Pickups;
        var bowls = new Component[] { male, female };
        var sheets = paper.Select(tag => tag.Item).ToArray();
        TaskScene.Pickups = sheets;
        Require(TaskScene.HasTargets(Ovens, Runner, TaskScene.Kitchen, TaskScene.Storage) &&
            TaskScene.HasTargets(Toilets, Runner, bowls.Concat(sheets).ToArray()),
            "both idle ovens, both bowls and all the loose paper are outlined");
        var open = Snapshot(Fighter);
        var first = paper[0];
        first.Item.PickupServerRpc(new(Runner), Runner.OwnerClientId);
        Require(TaskScene.HasTargets(Toilets, Runner, bowls) &&
            TaskScene.HasTargets(Toilets, Fighter, bowls.Concat(sheets.Skip(1)).ToArray()),
            "a paper carrier sees both bowls, teammates also see the remaining paper");
        male.ClogCheckCollider.Contacts = new[] { first.Hit };
        first.Item.LastHeldBy = Fighter;
        SettleService();
        Require(first.Item.IsSpawned && ToiletStatus() == 1, "held paper cannot count as a drop");
        first.Item.Update();
        first.Item.DropServerRpc(new(Runner));
        first.Item.IsOwner = false;
        SettleService();
        Require(first.Item.IsSpawned && ToiletStatus() == 1 && Game.NamedAlerts.Count == alerts,
            "unreturned paper gives neither credit nor a false bathroom alert");
        first.Item.IsOwner = true;
        TaskScene.Kitchen.Toggle(Runner.OwnerClientId);
        SettleService();
        Require(!first.Item.IsSpawned && ToiletStatus() == 2 &&
            TaskProgress.Ovens(Last(Runner).TaskProgress) == (int)OvenProgress.Kitchen &&
            Last(Runner).TaskProgress == Last(Chef).TaskProgress && Game.RestaurantRatingVar.Value == stars,
            "both teams receive independent oven and toilet progress before either earns a star");
        Require(TaskScene.Nearest(Toilets, male.transform.position) == male &&
            TaskScene.Nearest(Ovens, TaskScene.Kitchen.transform.position) == TaskScene.Storage,
            "a single delivery keeps its toilet eligible while a running oven is skipped");
        Require(TaskScene.HasTargets(Ovens, Runner, TaskScene.Storage) &&
            TaskScene.HasTargets(Toilets, Runner, bowls.Concat(sheets.Skip(1)).ToArray()),
            "the started oven and consumed paper disappear without hiding either unfinished bowl");
        Require(Game.NamedAlerts.Count == alerts + 2 && Game.NamedAlerts.Last().Id == "ratlab.toilet.male" &&
            Game.NamedAlerts.Last().Point == male.ClogCheckCollider.bounds.center,
            "a confirmed delivery points the chef to its actual bowl");
        var oneZero = Snapshot(Fighter);
        var firstAlert = Game.NamedAlerts.Last();

        // A missing eighth paper cannot block valid drops while all refill sites are busy.
        paper[7].Item.IsSpawned = false;
        ReleasePaper(female, paper[1], Fighter);
        SettleService();
        Require(!paper[1].Item.IsSpawned && ToiletStatus() == 7 && !Game.GoalCompleted(Toilets) &&
            Game.NamedAlerts.Count == alerts + 3 && Game.NamedAlerts.Last().Id == "ratlab.toilet.female" &&
            Game.RestaurantRatingVar.Value == stars && Game.GoalCredits.Count == 0,
            "a valid second drop still counts once and alerts while a replacement is unavailable");
        paper[7].Item.IsSpawned = true;
        SettleService();
        Require(paper[7].Item.IsSpawned && ToiletStatus() == 7 && Game.NamedAlerts.Count == alerts + 3,
            "returning the missing paper preserves both counts without replaying the previous alert");
        var oneOne = Snapshot(Fighter);
        var femaleAlert = Game.NamedAlerts.Last();
        ReleasePaper(male, paper[2], Runner);
        SettleService();
        Require(!paper[2].Item.IsSpawned && ToiletStatus() == 8 && Game.NamedAlerts.Count == alerts + 3,
            "a second distinct ball counts on the same side during its three-second sound cooldown");
        var twoOne = Snapshot(Fighter);
        for (int i = 3; i <= 4; ++i)
        {
            ReleasePaper(male, paper[i], Scout);
            SettleService();
            Require(!paper[i].Item.IsSpawned && ToiletStatus() == TaskProgress.ToiletCode(i, 1) &&
                !Game.GoalCompleted(Toilets) && Game.RestaurantRatingVar.Value == stars, "male paper " + i);
        }
        Require(TaskScene.HasTargets(Toilets, Runner, female, sheets[5], sheets[6], sheets[7]) &&
            TaskScene.Nearest(Toilets, male.transform.position) == female,
            "a full male toilet leaves only the female toilet and remaining paper, the Scout points to the female toilet");
        int beforeFull = Game.NamedAlerts.Count;
        ReleasePaper(male, paper[5], Fighter);
        SettleService();
        Require(paper[5].Item.IsSpawned && ToiletStatus() == 10 && Game.NamedAlerts.Count == beforeFull,
            "a fifth ball at the full toilet stays available without a new alert");
        male.ClogCheckCollider.Contacts = Array.Empty<Collider>();
        var late = new byte[2][];
        for (int i = 5; i < 7; ++i)
        {
            ReleasePaper(female, paper[i], Fighter);
            SettleService();
            Require(!paper[i].Item.IsSpawned && ToiletStatus() == TaskProgress.ToiletCode(4, i - 3) &&
                Game.RestaurantRatingVar.Value == stars && Game.GoalCredits.Count == 0,
                "partial female delivery preserves the remaining star and no player receives credit");
            late[i - 5] = Snapshot(Fighter);
        }
        Tick(Time.time + 4.5f);
        alerts = Game.NamedAlerts.Count;
        UiProbe.Toast = null;
        ReleasePaper(female, paper[7], Fighter);
        Tick(Time.time + .125f);
        Require(ToiletStatus() == 25 && !Game.GoalCompleted(Toilets) && TaskScene.HasTargets(Toilets, Runner) &&
            TaskScene.Nearest(Toilets, male.transform.position) == null &&
            Game.NamedAlerts.Count == alerts, "the eighth delivery hides both targets and waits for native settlement");
        TaskScene.Pickups = pickups;
        SettleService();
        SettleService();
        Draw();
        Require(paper.All(p => !p.Item.IsSpawned) && Game.GoalCompleted(Toilets) && ToiletStatus() == 25 &&
            Game.RestaurantRatingVar.Value == stars - 1 && Game.GoalCredits.Single() == (Toilets, Fighter.OwnerClientId) &&
            Game.GoalIsActive(GameGoal.PlayTape) && male.ClogAmountVar.Value == 0 && female.ClogAmountVar.Value == 0,
            "only the eighth drop earns a star and credits its owner without changing the single-toilet counters");
        Require(Game.NamedAlerts.Count == alerts + 1 && Game.NamedAlerts.Last().Id == "ratlab.toilet.female" &&
            Game.NamedAlerts.Last().Point == female.ClogCheckCollider.bounds.center && UiProbe.Toast == null,
            "settlement alerts once at the last toilet without a stale progress notice");
        TaskScene.Storage.Toggle(Scout.OwnerClientId);
        SettleService();
        SettleService();
        Require(Game.GoalCompleted(Ovens) && Game.RestaurantRatingVar.Value == stars - 2 && Game.GoalCredits.Count == 2 &&
            Game.GoalCredits.Last() == (Ovens, Scout.OwnerClientId), "the second microwave earns exactly one star for its operator");
        UiProbe.KitchenRunning = UiProbe.StorageRunning = false;
        var done = Snapshot(Fighter);
        Game.SetGoals(Ovens, Toilets, GameGoal.PlayTape, GameGoal.RingBell);
        AsGuest(Fighter, messages =>
        {
            int Status() => TaskProgress.Toilets(UiProbe.TaskProgress);
            Require(Status() == 1, "a guest starts with both sides remaining");
            messages.Inject(Chef.OwnerClientId, oneZero);
            Draw();
            Require(Status() == 1, "a peer cannot advance a personal copy of the host's goals");
            UiProbe.Toast = null;
            messages.Inject(0, oneZero);
            Draw();
            Require(Status() == 2 && TaskProgress.Ovens(UiProbe.TaskProgress) == (int)OvenProgress.Kitchen &&
                UiProbe.Toast == null, "a snapshot without an alert updates both counts silently");
            Game.ShowAlertWithIdClientRpc(firstAlert.Point, new Unity.Collections.FixedString64Bytes(firstAlert.Id));
            messages.Inject(0, oneZero);
            Draw();
            Require(UiProbe.Toast == null, "duplicate progress cannot replay the previous paper delivery");
            messages.Inject(0, oneOne);
            Draw();
            Require(Status() == 7 && UiProbe.Toast == null, "female progress cannot confirm a pending male alert");
            messages.Inject(0, twoOne);
            Draw();
            Require(Status() == 8 && UiProbe.Toast?.MessageText.text == "男厕马桶里有厕纸团（2/4）",
                "a fresh same-side increase confirms the alert with both current counts");
            UiProbe.Toast = null;
            void FemaleAlert() => Game.ShowAlertWithIdClientRpc(femaleAlert.Point, new Unity.Collections.FixedString64Bytes(femaleAlert.Id));
            float shown = Time.time;
            Tick(shown + 3.875f);
            messages.Inject(0, twoOne);
            FemaleAlert();
            messages.Inject(0, late[0]);
            Draw();
            Require(Status() == 15 && UiProbe.Toast == null, "both stations share one four-second text cooldown");
            Tick(shown + 4);
            FemaleAlert();
            messages.Inject(0, late[1]);
            Draw();
            Require(Status() == 20 && UiProbe.Toast?.MessageText.text == "女厕马桶里有厕纸团（3/4）",
                "the next eligible alert shows current progress for the other station");
            UiProbe.Toast = null;
            Tick(shown + 8);
            messages.Inject(0, late[1]);
            FemaleAlert();
            messages.Inject(0, done);
            Draw();
            Require(Status() == 25 && UiProbe.TaskProgress == Decode<Frame>(done).TaskProgress && UiProbe.Toast == null,
                "the final frame resolves both tasks and suppresses a pending partial-progress notice");
        }, open);
    }

    private static void CheckSameFrameToilets(ClogToiletInteractable male, ClogToiletInteractable female)
    {
        var paper = PreparePaper(3821);
        BeginServiceRound(Toilets, GameGoal.RingBell, GameGoal.PlayTape);
        int alerts = Game.NamedAlerts.Count;
        int stars = Game.RestaurantRatingVar.Value;
        // The fixture enumerates the women's bowl first. Credit belongs to the final
        // actual drop when both sides finish before the same settlement.
        for (int round = 0; round < 4; ++round)
        {
            if (round == 3)
                Tick(Time.time + 4);
            ReleasePaper(female, paper[round * 2], Fighter);
            ReleasePaper(male, paper[round * 2 + 1], Runner);
            SettleService();
            Require(ToiletStatus() == TaskProgress.ToiletCode(round + 1, round + 1) &&
                Game.RestaurantRatingVar.Value == stars - (round == 3 ? 1 : 0),
                "both confirmed drops are counted in the same tick, pair " + (round + 1));
        }
        SettleService();
        Require(Game.NamedAlerts.Count == alerts + 4 && Game.NamedAlerts[alerts].Point == female.ClogCheckCollider.bounds.center &&
            Game.NamedAlerts[alerts + 1].Point == male.ClogCheckCollider.bounds.center &&
            Game.NamedAlerts.Last().Point == male.ClogCheckCollider.bounds.center &&
            Game.GoalCredits.Single() == (Toilets, Runner.OwnerClientId),
            "simultaneous deliveries preserve both station positions and a single native goal credit");
    }

    private static void CheckToiletBatch(ClogToiletInteractable male, ClogToiletInteractable female)
    {
        var paper = PreparePaper(3831);
        BeginServiceRound(Toilets, GameGoal.RingBell, GameGoal.PlayTape);
        int alerts = Game.NamedAlerts.Count;
        int stars = Game.RestaurantRatingVar.Value;
        foreach (var ball in paper)
            ReleasePaper(female, ball, Fighter);
        var duplicate = new Cloggable(paper[0].Item.NetworkObjectId);
        duplicate.Item.LastHeldBy = Runner;
        // One collider can appear twice, and an unregistered clone can reuse an ID.
        // Four valid contacts must be accepted in this tick. The fifth stays available.
        female.ClogCheckCollider.Contacts = new[] { duplicate.Hit, paper[0].Hit, paper[0].Hit,
            paper[1].Hit, paper[2].Hit, paper[3].Hit, paper[4].Hit };
        Tick(Time.time + .125f);
        Require(ToiletStatus() == 21 && paper.Take(4).All(p => !p.Item.IsSpawned) &&
            paper.Skip(4).All(p => p.Item.IsSpawned) && duplicate.Item.IsSpawned &&
            Game.RestaurantRatingVar.Value == stars && Game.NamedAlerts.Count == alerts + 1,
            "one batch accepts exactly four original papers, leaving duplicates and excess unconsumed");
        female.ClogCheckCollider.Contacts = Array.Empty<Collider>();
        ReleasePaper(male, paper[7], Scout);
        male.ClogCheckCollider.Contacts = paper.Skip(4).Select(p => p.Hit).ToArray();
        Tick(Time.time + .125f);
        Require(ToiletStatus() == 25 && paper.All(p => !p.Item.IsSpawned) && !Game.GoalCompleted(Toilets),
            "the other batch consumes all four remaining papers before the next settlement");
        SettleService();
        SettleService();
        Require(Game.RestaurantRatingVar.Value == stars - 1 && Game.GoalCredits.Single() == (Toilets, Scout.OwnerClientId) &&
            Game.NamedAlerts.Count == alerts + 2, "one station alert per batch and one star for the last accepted owner");
    }

    private static void CheckToiletLock(ClogToiletInteractable male, ClogToiletInteractable female)
    {
        var paper = PreparePaper(3841);
        var enabled = MatchOption("GoalLock");
        enabled.Value = true;
        BeginServiceRound(Toilets, GameGoal.RingBell, GameGoal.PlayTape, GameGoal.OpenSafe);
        enabled.Value = false;
        int lockSeconds = ExpectedLockSeconds(Game.RatControllers.Count);
        for (int i = 0; i < 7; ++i)
        {
            ReleasePaper(i < 4 ? female : male, paper[i], Runner);
            SettleService();
        }
        Require(ToiletStatus() == 24 && TaskScene.Nearest(Toilets, female.transform.position) == male,
            "a full female toilet leaves the final male drop pending");
        float start = Time.time;
        Game.SettleGoals(GameGoal.RingBell);
        Tick(start);
        int alerts = Game.NamedAlerts.Count;
        ReleasePaper(male, paper[7], Fighter);
        Tick(start + lockSeconds - .125f);
        Game.SettleGoals();
        Require(Last(Chef).GoalLockUntil == start + lockSeconds && ToiletStatus() == 24 && paper[7].Item.IsSpawned &&
            !Game.GoalCompleted(Toilets) && Game.RestaurantRatingVar.Value == 2 && Game.NamedAlerts.Count == alerts,
            "the lock freezes the final paper, both counts and alerts");
        Tick(start + lockSeconds);
        SettleService();
        SettleService();
        Require(!paper[7].Item.IsSpawned && ToiletStatus() == 25 && Game.GoalCompleted(Toilets) &&
            Game.RestaurantRatingVar.Value == 1 && Game.GoalCredits.Single() == (Toilets, Fighter.OwnerClientId),
            "after unlocking the eighth paper is credited once to its actual dropper");
    }

    private static void CheckDoorTask(BigRotatingDoorInteractable east, BigRotatingDoorInteractable north,
        BigRotatingDoorInteractable unrelated)
    {
        BeginExperimentalRound(DoorPool, GameGoal.RingBell, GameGoal.PlayTape, Doors, GameGoal.OpenSafe);
        int alerts = Game.NamedAlerts.Count;
        east.Push(10, Runner.OwnerClientId);
        north.Push(-10, Fighter.OwnerClientId);
        SettleService();
        Require(!Game.GoalIsActive(Doors) && TaskProgress.Doors(Last(Chef).TaskProgress) == 0 &&
            TaskScene.Nearest(Doors, east.transform.position) == null,
            "an unrevealed door goal cannot start a timer or reveal its progress");
        Game.SettleGoals(GameGoal.RingBell);
        SettleService();
        Require(Game.GoalIsActive(Doors) && Doors.GetGoalLocation() == Location.Kitchen &&
            TaskProgress.Doors(Last(Chef).TaskProgress) == 8,
            "two doors already ajar on reveal must be reset before a rat can earn credit");
        east.Push(70, Runner.OwnerClientId);
        unrelated.Push(10, Runner.OwnerClientId);
        SettleService();
        Require(TaskProgress.Doors(Last(Chef).TaskProgress) == 1,
            "a fully open door and an unrelated hinge cannot substitute for the second gap");
        Require(TaskScene.Nearest(Doors, east.transform.position) == east,
            "scouting selects the nearest door still needing a gap");
        east.Push(10, Chef.OwnerClientId);
        SettleService();
        Require(TaskProgress.Doors(Last(Runner).TaskProgress) == 8 && !Game.GoalCompleted(Doors),
            "a chef opening the second gap cannot start the rat timer");
        Require(Game.NamedAlerts.Count == alerts, "the hidden, unrelated, wide and chef-opened doors cannot alert");
        east.Push(0, Fighter.OwnerClientId);
        UiProbe.Toast = null;
        east.Push(-10, Fighter.OwnerClientId);
        Require(Game.NamedAlerts.Count == alerts + 1 && Game.NamedAlerts.Last().Id == "ratlab.door.east" &&
            Game.NamedAlerts.Last().Point == east.transform.position, "the second gap alerts while the chef can still stop the hold");
        float opened = Time.time;
        Tick(opened);
        Require(DoorStatus() == 90 && TaskProgress.Doors(Last(Chef).TaskProgress) == 90 &&
            TaskScene.Nearest(Doors, east.transform.position) == east &&
            UiProbe.Toast?.MessageText.text == "厨房东门留了条缝",
            "an eight-second hold starts at code 90 on both teams and scouting points to an active gap");
        Tick(opened + 2);
        Game.SettleGoals();
        Require(DoorStatus() == 70 && !Game.GoalCompleted(Doors) && Game.RestaurantRatingVar.Value == 2,
            "the former two-second deadline leaves six seconds and no star");
        Tick(opened + 7.999f);
        Require(DoorStatus() == 11 && !Game.GoalCompleted(Doors),
            "a partial final tenth rounds up to one instead of showing a completed goal");
        north.Push(0, Scout.OwnerClientId);
        north.Push(10, Scout.OwnerClientId);
        float restart = Time.time;
        Tick(restart);
        Require(DoorStatus() == 90, "even a same-frame close and reopen restarts all eight seconds");
        Tick(restart + 7.999f);
        Game.SettleGoals();
        Require(DoorStatus() == 11 && !Game.GoalCompleted(Doors), "the second hold cannot settle at 7.999 seconds");
        Tick(restart + 8);
        Game.SettleGoals();
        Game.SettleGoals();
        Require(DoorStatus() == 2 && Game.GoalCompleted(Doors) && Game.RestaurantRatingVar.Value == 1 &&
            Game.GoalCredits.Single() == (Doors, Scout.OwnerClientId),
            "eight uninterrupted seconds earn a single star for the player who reopened the second gap");
        Require(Game.NamedAlerts.Count == alerts + 2 && Game.NamedAlerts.Last().Id == "ratlab.door.north" &&
            Game.NamedAlerts.Last().Point == north.transform.position,
            "the new gap gets its own direction and settlement never doubles a recent alert");
    }

    private static int DoorStatus() => TaskProgress.Doors(Last(Runner).TaskProgress);

    private static void CheckDoorSubstitution(BigRotatingDoorInteractable east, BigRotatingDoorInteractable north,
        BigRotatingDoorInteractable west)
    {
        east.Push(0, Runner.OwnerClientId);
        north.Push(0, Fighter.OwnerClientId);
        BeginExperimentalRound(DoorPool, Doors, GameGoal.RingBell, GameGoal.PlayTape, GameGoal.OpenSafe);
        east.Push(10, Runner.OwnerClientId);
        north.Push(-10, Fighter.OwnerClientId);
        float started = Time.time;
        Tick(started + 5);
        int alerts = Game.NamedAlerts.Count;
        west.Push(-10, Scout.OwnerClientId);
        Tick(started + 6);
        Require(DoorStatus() == 30 && Game.NamedAlerts.Count == alerts,
            "opening an extra gap leaves the original pair's countdown and alerts alone");
        east.Push(70, Chef.OwnerClientId);
        float swapped = Time.time;
        Tick(swapped);
        Require(DoorStatus() == 90 && !Game.GoalCompleted(Doors),
            "opening an original hinge wide restarts the remaining pair from eight seconds");
        Tick(started + 8);
        Game.SettleGoals();
        Require(DoorStatus() == 70 && !Game.GoalCompleted(Doors),
            "two gaps on a different pair do not inherit the abandoned pair's deadline");
        Tick(swapped + 7.999f);
        Game.SettleGoals();
        Require(DoorStatus() == 11 && Game.GoalCredits.Count == 0, "the replacement pair still needs its final millisecond");
        Tick(swapped + 8);
        Game.SettleGoals();
        Require(Game.GoalCredits.Single() == (Doors, Scout.OwnerClientId) && Game.RestaurantRatingVar.Value == 2,
            "credit goes to the player who opened the third gap, not the one who broke the previous pair");
        west.Push(0, Scout.OwnerClientId);
    }

    private static void CheckDoorLock(BigRotatingDoorInteractable east, BigRotatingDoorInteractable north)
    {
        east.Push(0, Runner.OwnerClientId);
        north.Push(0, Fighter.OwnerClientId);
        var enabled = MatchOption("GoalLock");
        enabled.Value = true;
        BeginExperimentalRound(DoorPool, Doors, GameGoal.RingBell, GameGoal.PlayTape, GameGoal.OpenSafe);
        enabled.Value = false;
        int lockSeconds = ExpectedLockSeconds(Game.RatControllers.Count);
        int alerts = Game.NamedAlerts.Count;
        east.Push(10, Runner.OwnerClientId);
        north.Push(10, Fighter.OwnerClientId);
        Require(Game.NamedAlerts.Count == alerts + 2 && Game.NamedAlerts[alerts].Point == east.transform.position &&
            Game.NamedAlerts[alerts + 1].Point == north.transform.position, "each new gap has exactly one independent alert");
        Tick(Time.time + .5f);
        float start = Time.time;
        Game.SettleGoals(GameGoal.RingBell);
        Tick(start);
        Require(Last(Chef).GoalLockUntil == start + lockSeconds && DoorStatus() == 85 && !Game.GoalCompleted(Doors),
            "an ordinary goal freezes the door timer with 7.5 seconds left");
        Tick(start + lockSeconds - .125f);
        Require(DoorStatus() == 85 && TaskProgress.Doors(Last(Chef).TaskProgress) == 85,
            "the paused countdown stays unchanged on both teams");
        Tick(start + lockSeconds);
        Game.SettleGoals();
        Require(DoorStatus() == 85 && !Game.GoalCompleted(Doors) && Game.RestaurantRatingVar.Value == 2,
            "unlocking resumes the same pair without using paused time or resetting the hold");
        Tick(start + lockSeconds + 7.499f);
        Game.SettleGoals();
        Require(DoorStatus() == 11 && !Game.GoalCompleted(Doors), "the hold needs its last millisecond after unlocking");
        Tick(start + lockSeconds + 7.5f);
        Game.SettleGoals();
        Require(Game.GoalCompleted(Doors) && Game.RestaurantRatingVar.Value == 1 &&
            Game.GoalCredits.Single() == (Doors, Fighter.OwnerClientId),
            "the remaining hold resumes after unlocking and awards the original operator");
        Require(Game.NamedAlerts.Count == alerts + 2,
            "a lock that outlasts the alert cooldown cannot re-announce an old door at settlement");
    }

    private static void CheckLockedDoorSubstitution(BigRotatingDoorInteractable east, BigRotatingDoorInteractable north,
        BigRotatingDoorInteractable west)
    {
        east.Push(0, Runner.OwnerClientId);
        north.Push(0, Fighter.OwnerClientId);
        var enabled = MatchOption("GoalLock");
        bool original = enabled.Value;
        enabled.Value = true;
        BeginExperimentalRound(DoorPool, Doors, GameGoal.RingBell, GameGoal.PlayTape, GameGoal.OpenSafe);
        enabled.Value = original;
        int lockSeconds = ExpectedLockSeconds(Game.RatControllers.Count);
        east.Push(10, Runner.OwnerClientId);
        north.Push(10, Fighter.OwnerClientId);
        Tick(Time.time + 6);
        float paused = Time.time;
        Game.SettleGoals(GameGoal.RingBell);
        Tick(paused);
        Require(DoorStatus() == 30 && Last(Chef).GoalLockUntil == paused + lockSeconds, "the lock begins with two seconds left");
        int alerts = Game.NamedAlerts.Count;
        west.Push(10, Scout.OwnerClientId);
        east.Push(0, Runner.OwnerClientId);
        Tick(paused + lockSeconds);
        Tick(paused + lockSeconds + 8);
        Game.SettleGoals();
        Require(DoorStatus() == 8 && !Game.GoalCompleted(Doors) && Game.NamedAlerts.Count == alerts,
            "changing a paused pair cancels the old hold and cannot automatically start the new one");
        north.Push(0, Fighter.OwnerClientId);
        Tick(Time.time);
        Require(DoorStatus() == 1, "dropping below two gaps rearms the hold");
        north.Push(-10, Fighter.OwnerClientId);
        float rearmed = Time.time;
        Tick(rearmed);
        Require(DoorStatus() == 90 && Game.NamedAlerts.Count == alerts + 1, "a fresh rat action restarts all eight seconds");
        Tick(rearmed + 8);
        Game.SettleGoals();
        Require(Game.GoalCredits.Single() == (Doors, Fighter.OwnerClientId) && Game.RestaurantRatingVar.Value == 1,
            "the newly armed pair gives one star to the new opener after the full hold");
    }
}
