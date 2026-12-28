using System;
using System.Linq;
using BepInEx.Configuration;
using RatLab.Advanced;
using UnityEngine;

internal static partial class Scenarios
{
    private const GameGoal Ovens = (GameGoal)1001, Toilets = (GameGoal)1002, Doors = (GameGoal)1003;

    private static ConfigEntry<bool> MatchOption(string name) =>
        (ConfigEntry<bool>)_advanced.Config.Items[("Match", name)];

    private static void CheckOriginalQuestions()
    {
        var computer = new Computer();
        computer.GeneratePuzzles();
        Require(computer.Puzzles.Count == 4 && computer.Puzzles.All(p => p.GetText() == "3+12 = ?" && p.Result == 15),
            "the original computer keeps both its native question cache and its addition result");
    }

    private static void CheckTaskVariants()
    {
        EnterLobby(Time.time + 1);
        SeatPlayers(3, 3);
        var puzzles = MatchOption("Puzzles");
        var traps = MatchOption("Traps");
        var expanded = MatchOption("ExpandedGoals");
        Require(puzzles.Value && traps.Value && expanded.Value && !_advanced.Config.Items.ContainsKey(("Match", "ExtraTasks")),
            "expanded goals, puzzle variants and traps default on without the obsolete bonus option");
        CheckOriginalQuestions();
        UnityEngine.Random.PickLast = true;
        StartRound(Time.time + 1);
        UnityEngine.Random.PickLast = false;
        puzzles.Value = traps.Value = false;
        Require(Last(Chef).Layout == 3078 && Last(Runner).Layout == 3078 && Last(Chef).TrapMeters == 0,
            "the last wall combination and altar open on both teams with traps enabled");

        var computer = new Computer();
        computer.GeneratePuzzles();
        static bool IsProduct(ComputerPuzzle p) => p.InputA is >= 2 and <= 9 && p.InputB is >= 2 and <= 9 &&
            p.GetText() == $"{p.InputA}x{p.InputB} = ?" && p.Result == p.InputA * p.InputB;
        var expected = new[] { ("3+12 = ?", 15), ("12-3 = ?", 9), ("?+3 = 12", 9) };
        Require(computer.Puzzles.Count == 4 && computer.Puzzles.Count(IsProduct) == 1 &&
            expected.All(pair => computer.Puzzles.Count(p => p.GetText() == pair.Item1 && p.Result == pair.Item2) == 1),
            "all four displayed expressions agree with their server answers after the stored switch changes");
        computer.Count = 1;
        computer.GeneratePuzzles();
        var only = computer.Puzzles.Single();
        Require(IsProduct(only),
            "one-question difficulty still gets a solvable multiplication and drops the old questions");
        AsGuest(Fighter, messages =>
        {
            CheckOriginalQuestions();
            Require(Decode<Frame>(UiProbe.LocalFrame).Layout == 3078, "a late guest can display the largest legal layout");
        });

        EnterLobby(Time.time + 1);
        StartRound(Time.time + 1);
        puzzles.Value = traps.Value = true;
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

        CheckServiceTasks();
    }

    private static void CheckServiceTasks()
    {
        EnterLobby(Time.time + 1);
        SeatPlayers(3, 3);
        var male = new ClogToiletInteractable();
        var female = new ClogToiletInteractable { IsMaleToilet = false };
        TaskScene.Bowls = new[] { female, male };
        var first = new Cloggable(3801);
        var second = new Cloggable(3802);
        TaskScene.Paper = new[] { first, second };
        var east = new BigRotatingDoorInteractable(2, -4.6f);
        var north = new BigRotatingDoorInteractable(-2.4f, 3);
        var west = new BigRotatingDoorInteractable(-5.983f, -4.6f);
        var unrelated = new BigRotatingDoorInteractable(0, 0);
        TaskScene.Doors = new[] { north, unrelated, west, east };
        Game.SetGoals(GameGoal.RingBell, GameGoal.PlayTape, GameGoal.ClogToiletMale);
        StartRound(Time.time + 1);
        Require(!TaskScene.Eligible().Toilets, "an unrevealed single-toilet goal still reserves the paper");
        Game.SetGoals(GameGoal.RingBell, GameGoal.PlayTape, GameGoal.OverflowSinkToilet);
        Require(!TaskScene.Eligible().Toilets, "the washroom sink goal excludes double-toilet delivery");
        Game.SetGoals(GameGoal.RingBell, GameGoal.PlayTape);
        second.Item.transform.position.x = 7;
        Require(!TaskScene.Eligible().Toilets, "one nearby paper ball is insufficient for both toilets");
        second.Item.transform.position.x = 0;
        east.transform.position.x += .25f;
        Require(!TaskScene.Eligible().Doors, "a different door cannot substitute for a missing hinge");
        east.transform.position.x -= .25f;
        TaskScene.Kitchen.MicrowaveDoor.enabled = false;
        Require(!TaskScene.Eligible().Ovens, "a disabled microwave door prevents the oven draw");
        TaskScene.Kitchen.MicrowaveDoor.enabled = true;
        Require(TaskScene.Eligible() == (true, true, true), "three independently playable scene goals can enter the pool");
        CheckServiceAdmission();
        CheckMissingTargets(second, east);
        CheckOvenAlerts();
        CheckToiletTask(male, female, first, second);
        CheckSameFrameToilets(male, female);
        CheckDoorTask(east, north, unrelated);
        CheckDoorLock(east, north);
        TaskScene.Doors = Array.Empty<BigRotatingDoorInteractable>();
        TaskScene.Bowls = Array.Empty<ClogToiletInteractable>();
        TaskScene.Paper = Array.Empty<Cloggable>();
        Game.SetGoals();
    }

    private static void CheckMissingTargets(Cloggable paper, BigRotatingDoorInteractable door)
    {
        BeginServiceRound(GameGoal.RingBell, GameGoal.PlayTape, Toilets, Doors);
        paper.Item.IsSpawned = door.Available = false;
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
        paper.Item.IsSpawned = door.Available = true;
        Tick(Time.time + .5f);
        Require(TaskScene.Nearest(Doors, door.transform.position) == door &&
            TaskProgress.Toilets(Last(Runner).TaskProgress) == (int)OvenProgress.Toilets,
            "both cards recover independently when their objects return");
        door.Push(10, Runner.OwnerClientId);
        Tick(Time.time + 1f / 60f);
        Require(TaskProgress.Doors(Last(Runner).TaskProgress) == 1, "bound doors still update on the next tick");
        door.Push(0, Runner.OwnerClientId);
    }

    private static void CheckServiceAdmission()
    {
        GameGoal[] original = { GameGoal.PlayTape, GameGoal.RingBell, GameGoal.OpenSafe, GameGoal.PrankCall };
        var expanded = MatchOption("ExpandedGoals");
        foreach (string reported in new[] { null, "", "0.0.16" })
        {
            OpenServiceRound(original, reported);
            Require(Game.ChosenGoals.SequenceEqual(original.Select(goal => (int)goal)) && Last(Chef).TaskProgress == 0,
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
            Require(Game.ChosenGoals.SequenceEqual(new[] { (int)reserved, (int)Doors, (int)GameGoal.OpenSafe,
                (int)GameGoal.PrankCall }) && Game.RestaurantRatingVar.Value == 3 && Game.GoalCountVar.Value == 3,
                "a compatible draw changes only an unreserved slot and preserves the goal budget and spare");
        }
    }

    private static void BeginServiceRound(params GameGoal[] goals) => OpenServiceRound(goals, RatLab.API.Panel.Version);

    private static void OpenServiceRound(GameGoal[] goals, string lastVersion)
    {
        EnterLobby(Time.time + 1);
        string version = RatLab.API.Panel.Version;
        foreach (ulong id in Net.ConnectedClientsIds.Where(id => id != Net.LocalClientId))
        {
            string advanced = id == Chef.OwnerClientId ? lastVersion : version;
            if (advanced == null)
                continue;
            string list = (advanced.Length == 0 ? "" : $"ratlab.advanced={advanced}|") + $"ratlab.api={version}";
            byte[] manifest = System.Text.Encoding.UTF8.GetBytes(list);
            byte[] packet = new byte[] { 1 }.Concat(BitConverter.GetBytes((uint)id + 1)).Concat(manifest).ToArray();
            Bus.Inject(id, packet, TestProtocol.Lobby);
        }
        Draw();
        Game.SetGoals(goals);
        StartRound(Time.time + 1);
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
        var duration = (ConfigEntry<int>)_advanced.Config.Items[("Match", "GoalLockSeconds")];
        enabled.Value = true;
        duration.Value = 2;
        BeginServiceRound(Ovens, GameGoal.RingBell, GameGoal.PlayTape, GameGoal.OpenSafe);
        enabled.Value = false;
        duration.Value = 15;
        Game.SettleGoals(GameGoal.RingBell);
        kitchen.Toggle(Runner.OwnerClientId);
        Tick(Time.time + 2);
        kitchen.Toggle(Runner.OwnerClientId);
        SettleService();
        Require(Game.NamedAlerts.Count == start, "an activation during the lock cannot alert now or on resume");

        foreach (bool receiverIsChef in new[] { true, false })
        {
            UiProbe.KitchenRunning = UiProbe.StorageRunning = false;
            BeginServiceRound(Ovens, GameGoal.RingBell, GameGoal.PlayTape, GameGoal.OpenSafe);
            PlayerController viewer = receiverIsChef ? Chef : Fighter;
            var initial = Snapshot(viewer);
            start = Game.NamedAlerts.Count;
            var first = receiverIsChef ? kitchen : storage;
            var other = receiverIsChef ? storage : kitchen;
            string location = receiverIsChef ? "kitchen" : "storage";
            string expected = receiverIsChef ? "厨房微波炉已启动" : "Storage microwave started";
            string language = SokLoc.instance.CurrentLanguage;
            SokLoc.instance.CurrentLanguage = receiverIsChef ? "Chinese (Simplified)" : "English";
            UiProbe.Toast = null;
            first.Toggle(Runner.OwnerClientId);
            SettleService();
            Draw();
            var partial = Snapshot(viewer);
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
            Require(Game.GoalCompleted(Ovens) && Game.NamedAlerts.Count == start + 2 &&
                Game.NamedAlerts.Last().Id != alert.Id && Game.NamedAlerts.Last().Point == other.transform.position &&
                UiProbe.Toast == null, "native completion alerts at the actual second station once without an extra notice");

            // Replay the first operation on each receiving role, then a duplicate progress frame without an RPC.
            Game.SetGoals(Ovens, GameGoal.RingBell, GameGoal.PlayTape, GameGoal.OpenSafe);
            AsGuest(viewer, messages =>
            {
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
                messages.Inject(0, partial);
                Draw();
                Require(UiProbe.Toast?.MessageText.text == expected,
                    "both receiving roles see the station that just changed without a remaining-target hint");
                UiProbe.Toast = null;
                messages.Inject(0, partial);
                Draw();
                Require(UiProbe.Toast == null, "a repeated snapshot has no alert event to replay");
            }, initial);
            SokLoc.instance.CurrentLanguage = language;
        }
        UiProbe.KitchenRunning = UiProbe.StorageRunning = false;
    }

    private static void CheckToiletTask(ClogToiletInteractable male, ClogToiletInteractable female, Cloggable first, Cloggable second)
    {
        male.ClogCheckCollider.bounds.center = new Vector3(1, .25f, 1);
        female.ClogCheckCollider.bounds.center = new Vector3(-1, .25f, 1);
        BeginServiceRound(Ovens, Toilets, GameGoal.PlayTape, GameGoal.RingBell);
        int alerts = Game.NamedAlerts.Count;
        int stars = Game.RestaurantRatingVar.Value;
        Require(stars == 3 && Game.ChosenGoals.Count == 4 && Game.GetCurrentGoals().SequenceEqual(new[] { Ovens, Toilets }) &&
            TaskProgress.Toilets(Last(Runner).TaskProgress) == (int)OvenProgress.Toilets &&
            Last(Runner).TaskProgress == Last(Chef).TaskProgress,
            "two formal goals occupy the native active slots while the last task remains a spare");
        var open = Snapshot(Fighter);
        first.Item.PickupServerRpc(new(Runner), Runner.OwnerClientId);
        male.ClogCheckCollider.Contacts = new[] { first.Hit };
        first.Item.LastHeldBy = Fighter;
        SettleService();
        Require(first.Item.IsSpawned && TaskProgress.Toilets(Last(Chef).TaskProgress) == (int)OvenProgress.Toilets,
            "held paper cannot count as a drop");
        first.Item.DropServerRpc(new(Runner));
        first.Item.IsOwner = false;
        SettleService();
        Require(first.Item.IsSpawned && TaskProgress.Toilets(Last(Chef).TaskProgress) == (int)OvenProgress.Toilets,
            "even a released ball must return to the host before consumption");
        first.Item.IsOwner = true;
        Require(Game.NamedAlerts.Count == alerts, "held or unreturned paper gives no false bathroom direction");
        TaskScene.Kitchen.Toggle(Runner.OwnerClientId);
        SettleService();
        Require(!first.Item.IsSpawned && TaskProgress.Toilets(Last(Chef).TaskProgress) == (int)OvenProgress.Male &&
            TaskProgress.Ovens(Last(Runner).TaskProgress) == (int)OvenProgress.Kitchen &&
            Last(Runner).TaskProgress == Last(Chef).TaskProgress && Game.RestaurantRatingVar.Value == stars,
            "both sides receive independent oven and toilet progress before either earns a star");
        Require(TaskScene.Nearest(Toilets, male.transform.position) == female &&
            TaskScene.Nearest(Ovens, TaskScene.Kitchen.transform.position) == TaskScene.Storage,
            "scouting skips the completed side of each revealed pair");
        Require(Game.NamedAlerts.Count == alerts + 2 && Game.NamedAlerts.Last().Id == "ratlab.toilet.male" &&
            Game.NamedAlerts.Last().Point == male.ClogCheckCollider.bounds.center,
            "the chef alert points to the confirmed delivery, not the scout's next toilet");
        var partial = Snapshot(Fighter);
        second.Item.PickupServerRpc(new(Fighter), Fighter.OwnerClientId);
        second.Item.DropServerRpc(new(Fighter));
        male.ClogCheckCollider.Contacts = new[] { second.Hit };
        SettleService();
        Require(second.Item.IsSpawned && TaskProgress.Toilets(Last(Fighter).TaskProgress) == (int)OvenProgress.Male,
            "a repeat drop on one side keeps the paper");
        Require(Game.NamedAlerts.Count == alerts + 2, "a repeated drop cannot create an alert");
        female.ClogCheckCollider.Contacts = new[] { second.Hit };
        SettleService();
        Require(!second.Item.IsSpawned && Game.GoalCompleted(Toilets) && Game.RestaurantRatingVar.Value == stars - 1 &&
            Game.GoalCredits.Single() == (Toilets, Fighter.OwnerClientId) && Game.GoalIsActive(GameGoal.PlayTape) &&
            male.ClogAmountVar.Value == 0 && female.ClogAmountVar.Value == 0,
            "the second drop earns one native star and credits its player without changing the single-toilet counters");
        Require(Game.NamedAlerts.Count == alerts + 3 && Game.NamedAlerts.Last().Id == "ratlab.toilet.female" &&
            Game.NamedAlerts.Last().Point == female.ClogCheckCollider.bounds.center, "the actual other toilet alerts once on completion");
        TaskScene.Storage.Toggle(Scout.OwnerClientId);
        SettleService();
        SettleService();
        Require(Game.GoalCompleted(Ovens) && Game.RestaurantRatingVar.Value == stars - 2 && Game.GoalCredits.Count == 2 &&
            Game.GoalCredits.Last() == (Ovens, Scout.OwnerClientId), "the second microwave earns exactly one star for its operator");
        UiProbe.KitchenRunning = UiProbe.StorageRunning = false;
        var done = Snapshot(Fighter);
        AsGuest(Fighter, messages =>
        {
            Require(TaskProgress.Toilets(UiProbe.TaskProgress) == (int)OvenProgress.Toilets,
                "a guest starts with both sides remaining");
            messages.Inject(Chef.OwnerClientId, partial);
            Draw();
            Require(TaskProgress.Toilets(UiProbe.TaskProgress) == (int)OvenProgress.Toilets,
                "a peer cannot advance a personal copy of the host's goals");
            messages.Inject(0, partial);
            Draw();
            Require(TaskProgress.Toilets(UiProbe.TaskProgress) == (int)OvenProgress.Male &&
                TaskProgress.Ovens(UiProbe.TaskProgress) == (int)OvenProgress.Kitchen, "both partial states reach the guest");
            messages.Inject(0, done);
            Draw();
            Require(UiProbe.TaskProgress == Decode<Frame>(done).TaskProgress,
                "the newest server snapshot recovers the settled states after a missed frame");
        }, open);
    }

    private static void CheckSameFrameToilets(ClogToiletInteractable male, ClogToiletInteractable female)
    {
        var first = new Cloggable(3803);
        var second = new Cloggable(3804);
        TaskScene.Paper = new[] { first, second };
        BeginServiceRound(Toilets, GameGoal.RingBell, GameGoal.PlayTape);
        int alerts = Game.NamedAlerts.Count;
        first.Item.LastHeldBy = Fighter;
        second.Item.LastHeldBy = Runner;
        // This fixture enumerates the women's bowl first. Both papers land before the same settlement.
        female.ClogCheckCollider.Contacts = new[] { first.Hit };
        male.ClogCheckCollider.Contacts = new[] { second.Hit };
        SettleService();
        SettleService();
        Require(Game.NamedAlerts.Count == alerts + 2 && Game.NamedAlerts[alerts].Point == female.ClogCheckCollider.bounds.center &&
            Game.NamedAlerts[alerts + 1].Point == male.ClogCheckCollider.bounds.center &&
            Game.GoalCredits.Single() == (Toilets, Runner.OwnerClientId),
            "simultaneous deliveries preserve both actual station positions and one native goal credit");
    }

    private static void CheckDoorTask(BigRotatingDoorInteractable east, BigRotatingDoorInteractable north,
        BigRotatingDoorInteractable unrelated)
    {
        BeginServiceRound(GameGoal.RingBell, GameGoal.PlayTape, Doors, GameGoal.OpenSafe);
        int alerts = Game.NamedAlerts.Count;
        east.Push(10, Runner.OwnerClientId);
        north.Push(-10, Fighter.OwnerClientId);
        SettleService();
        Require(!Game.GoalIsActive(Doors) && TaskProgress.Doors(Last(Chef).TaskProgress) == 0 &&
            TaskScene.Nearest(Doors, east.transform.position) == null,
            "an unrevealed door goal cannot start a timer or reveal its progress");
        Game.SettleGoals(GameGoal.RingBell);
        SettleService();
        Require(Game.GoalIsActive(Doors) && TaskProgress.Doors(Last(Chef).TaskProgress) == 8,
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
        east.Push(-10, Fighter.OwnerClientId);
        Require(Game.NamedAlerts.Count == alerts + 1 && Game.NamedAlerts.Last().Id == "ratlab.door.east" &&
            Game.NamedAlerts.Last().Point == east.transform.position, "the second gap alerts while the chef can still stop the hold");
        Tick(Time.time + 1.875f);
        Game.SettleGoals();
        Require(!Game.GoalCompleted(Doors) && Game.RestaurantRatingVar.Value == 2, "two gaps cannot score early");
        north.Push(0, Scout.OwnerClientId);
        north.Push(10, Scout.OwnerClientId);
        float restart = Time.time;
        Tick(restart + 1.875f);
        Game.SettleGoals();
        Require(!Game.GoalCompleted(Doors), "a brief close breaks the previous two-second interval");
        Tick(restart + 2);
        Game.SettleGoals();
        Game.SettleGoals();
        Require(Game.GoalCompleted(Doors) && Game.RestaurantRatingVar.Value == 1 &&
            Game.GoalCredits.Single() == (Doors, Scout.OwnerClientId),
            "two uninterrupted seconds earn a single star for the player who reopened the second gap");
        Require(Game.NamedAlerts.Count == alerts + 2 && Game.NamedAlerts.Last().Id == "ratlab.door.north" &&
            Game.NamedAlerts.Last().Point == north.transform.position,
            "the new gap gets its own direction and settlement never doubles a recent alert");
    }

    private static void CheckDoorLock(BigRotatingDoorInteractable east, BigRotatingDoorInteractable north)
    {
        east.Push(0, Runner.OwnerClientId);
        north.Push(0, Fighter.OwnerClientId);
        var enabled = MatchOption("GoalLock");
        var duration = (ConfigEntry<int>)_advanced.Config.Items[("Match", "GoalLockSeconds")];
        enabled.Value = true;
        duration.Value = 2;
        BeginServiceRound(Doors, GameGoal.RingBell, GameGoal.PlayTape, GameGoal.OpenSafe);
        enabled.Value = false;
        duration.Value = 15;
        int alerts = Game.NamedAlerts.Count;
        east.Push(10, Runner.OwnerClientId);
        north.Push(10, Fighter.OwnerClientId);
        Require(Game.NamedAlerts.Count == alerts + 2 && Game.NamedAlerts[alerts].Point == east.transform.position &&
            Game.NamedAlerts[alerts + 1].Point == north.transform.position, "each new gap has exactly one independent alert");
        Tick(Time.time + .5f);
        float start = Time.time;
        Game.SettleGoals(GameGoal.RingBell);
        Tick(start);
        Require(Last(Chef).GoalLockUntil == start + 2 && !Game.GoalCompleted(Doors),
            "an ordinary goal can lock a door hold already in progress");
        Tick(start + 2);
        Game.SettleGoals();
        Require(!Game.GoalCompleted(Doors) && Game.RestaurantRatingVar.Value == 2,
            "the locked period cannot count toward the two-second door hold");
        Tick(start + 3.375f);
        Game.SettleGoals();
        Require(!Game.GoalCompleted(Doors), "the hold still needs its last fraction after unlocking");
        Tick(start + 3.5f);
        Game.SettleGoals();
        Require(Game.GoalCompleted(Doors) && Game.RestaurantRatingVar.Value == 1 &&
            Game.GoalCredits.Single() == (Doors, Fighter.OwnerClientId),
            "the remaining hold resumes after unlocking and awards the original operator");
        Require(Game.NamedAlerts.Count == alerts + 2,
            "a lock that outlasts the alert cooldown cannot re-announce an old door at settlement");
    }
}
