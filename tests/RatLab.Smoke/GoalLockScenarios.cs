using System;
using BepInEx.Configuration;
using RatLab.Advanced;
using UnityEngine;

internal static partial class Scenarios
{
    // GameScreen refreshes the named defaults, leaves an unused slot, then renders
    // each possible interaction in order. The plugin runs after that native redraw.
    private static void CheckGoalHints(params (Interactable Target, int Seconds)[] choices)
    {
        var targets = Game.GetControlledPlayerController().PossibleInteractables;
        var rows = GameCanvas.instance.GetScreen<GameScreen>().InteractElements;
        var poison = new InteractElement { Enable = true, ControlName = "Interact_LMB" };
        poison.InteractText.text = "Poison food";
        rows.Add(poison);
        rows.Add(new InteractElement());
        foreach (var choice in choices)
        {
            targets.Add(choice.Target);
            rows.Add(new InteractElement { Enable = true, ControlText = { text = "X" }, InteractText = { text = "Use" } });
        }
        Draw();
        Require(poison.InteractText.text == "Poison food" && !rows[1].Enable && rows[1].InteractText.text == null,
            "the lock keeps the native poison action and skips disabled slots");
        var hud = new RatLab.API.TextTable(_advanced.GetType(), "hud");
        for (int i = 0; i < choices.Length; i++)
        {
            var (target, seconds) = choices[i];
            var row = rows[i + 2];
            string expected = seconds == 0 ? "Use" : hud.Format("goals.lock", seconds);
            Require(targets[i] == target && row.Enable && row.InteractText.text == expected &&
                row.ControlText.text == (seconds == 0 ? "X" : ""),
                $"the native {target.GetType().Name} row shows {expected} without changing the candidate");
        }
        targets.Clear();
        rows.Clear();
    }

    private static void CheckGoalLock()
    {
        var enabled = (ConfigEntry<bool>)_advanced.Config.Items[("Match", "GoalLock")];
        var duration = (ConfigEntry<int>)_advanced.Config.Items[("Match", "GoalLockSeconds")];
        Require(!enabled.Value && duration.Value == 30, "goal locking is opt-in even without a settings panel");
        SeatPlayers(4, 4);
        EnterLobby(1220);
        StartRound(1221);
        enabled.Value = true;
        Game.SetGoals(GameGoal.RingBell, GameGoal.PrankCall, GameGoal.StealRing, GameGoal.PlayTape);
        Game.SettleGoals(GameGoal.RingBell);
        Game.SettleGoals(GameGoal.PrankCall);
        Tick(1221.5f);
        Require(Game.RestaurantRatingVar.Value == 1 && Last(Chef).GoalLockUntil == 0,
            "enabling the rule mid-match leaves consecutive native completions alone");

        // 四只鼠开局，15 秒基准折算为 14 秒。局中编辑只影响下一局。
        duration.Value = 15;
        EnterLobby(1222);
        StartRound(1223, OpeningDrill, ChefStyle.Listen);
        duration.Value = 2;
        enabled.Value = false;
        Game.SetGoals(GameGoal.RingBell, GameGoal.PlayTape, GameGoal.ExtinguishCandles, GameGoal.StealRing, GameGoal.OpenSafe);
        var tape = new PlayTapeInteractable();
        tape.StartInteract(Fighter);
        tape.LateUpdate();
        float progress = tape.FillAmountVar.Value;
        Game.SettleGoals();
        Tick(1223.125f);
        Require(progress > 0 && Last(Chef).GoalLockUntil == 0, "no lock before the first star is lost");
        Game.SettleGoals(GameGoal.RingBell);
        var candle = new CandleInteractable();
        CheckGoalHints((candle, 14), (tape, 14));
        candle.StartInteract(Runner);
        tape.LateUpdate();
        Require(candle.Starts == 0 && tape.IsTimingVar.Value && tape.FillAmountVar.Value == progress,
            "the host pauses both newly revealed candles and an existing timer before broadcasting");
        var late = new PlayTapeInteractable();
        late.StartTimedInteractionServerRpc(new(Scout));
        late.LateUpdate();
        Require(late.IsTimingVar.Value && late.FillAmountVar.Value == 0,
            "a timed interaction sent before the lock cannot advance upon arrival");
        late.StopInteract(Scout);
        Require(!late.IsTimingVar.Value, "releasing a timed interaction remains possible during a lock");
        Tick(1223.25f);
        Require(Last(Runner).GoalLockUntil == 1237.125 && Last(Fighter).GoalLockUntil == 1237.125 &&
            Last(Chef).GoalLockUntil == 1237.125, "all players receive the same fourteen-second lock after the mid-round edit");
        var ordinary = new PickUpInteractable();
        var door = new CageDoorInteractable();
        CheckGoalHints((ordinary, 0), (tape, 14), (door, 0));
        var poison = new RatPoison();
        CheckGoalHints((poison, 0), (candle, 14));
        poison.StartInteract(Chef);
        Require(poison.HeldBy == Chef, "the chef can still pick up poison during a task lock");
        poison.StartInteract(Chef);
        ordinary.StartInteract(Runner);
        Require(ordinary.HeldBy == Runner, "ordinary pickup remains available during a lock");
        ordinary.StartInteract(Runner);
        door.StartInteract(Runner);
        door.LateUpdate();
        Require(!ordinary.HeldBy && door.FillAmountVar.Value > 0, "drops and cage timers stay available");
        Scout.TauntServerRpc();
        UiProbe.KitchenRunning = UiProbe.StorageRunning = true;
        Tick(1223.5f);
        UiProbe.KitchenRunning = UiProbe.StorageRunning = false;
        Require(Last(Scout).BoostUntil == 1227.25 && Last(Chef).TaskProgress == 0 &&
            Last(Chef).GoalLockUntil == 1237.125, "scouting works during a goal lock and unselected ovens award no progress");
        Game.SettleGoals(GameGoal.ExtinguishCandles);
        Tick(1237);
        CheckGoalHints((candle, 1), (door, 0));
        Game.SettleGoals();
        tape.LateUpdate();
        Require(Game.RestaurantRatingVar.Value == 3 && Last(Chef).GoalLockUntil == 1237.125 &&
            tape.FillAmountVar.Value == progress, "a pending completion cannot score or extend the lock before its deadline");
        Tick(1237.125f);
        CheckGoalHints((candle, 0), (tape, 0));
        tape.LateUpdate();
        Require(tape.FillAmountVar.Value > progress && Last(Chef).GoalLockUntil == 0,
            "progress resumes at the exact deadline and the host publishes the unlock");
        Game.SettleGoals();
        Tick(1237.25f);
        Require(Game.RestaurantRatingVar.Value == 2 && Last(Chef).GoalLockUntil == 1251.125,
            "the postponed completion scores once and starts the next lock");

        enabled.Value = true;
        EnterLobby(1239);
        StartRound(1240);
        Require(Last(Chef).GoalLockUntil == 0, "a new round clears an unfinished goal lock");
        Game.SetGoals(GameGoal.RingBell, GameGoal.PlayTape, GameGoal.HackComputer, GameGoal.StealRing, GameGoal.PrankCall);
        Game.SettleGoals(GameGoal.RingBell, GameGoal.PlayTape);
        Tick(1240.125f);
        Require(Game.RestaurantRatingVar.Value == 2 && Last(Chef).GoalLockUntil == 1242,
            "two completions in the same native check settle together before a single custom lock");
        var button = new GoalButton { GoalParent = new Computer() };
        var ring = new StealInteractable { GameGoal = GameGoal.StealRing };
        var phone = new GoalButton { GoalParent = new PhoneInteractable() };
        CheckGoalHints((phone, 0), (button, 2), (ring, 2));
        button.StartInteract(Runner);
        ring.StartInteract(Fighter);
        Require(button.Starts == 0 && ring.Starts == 0 && !ring.HeldBy,
            "a child button and an unheld objective item both respect the lock");
        ring.HeldByVar.Value = new(Fighter);
        Fighter.HeldObject = ring;
        CheckGoalHints((ring, 2));
        ring.StartInteract(Runner);
        Require(ring.Starts == 0 && ring.HeldBy == Fighter, "a different player cannot use the drop exemption");
        ring.StartInteract(Fighter);
        Require(ring.Drops == 1 && !ring.HeldBy && !Fighter.HeldObject, "a carried objective item can still be put down");
        var locked = Snapshot(Fighter);
        var idle = new PhoneInteractable();
        idle.Update();
        Require(idle.Updates == 1, "an unrevealed device still updates during the lock");
        Tick(1242);
        var unlocked = Snapshot(Fighter);
        Time.time = 1240.125f;
        AsGuest(Fighter, messages =>
        {
            ring.HeldByVar.Value = new(Fighter);
            Fighter.HeldObject = ring;
            CheckGoalHints((button, 2), (ring, 0));
            ring.HeldByVar.Value = default;
            Fighter.HeldObject = null;
            button.StartInteract(Fighter);
            Require(button.Starts == 0 && Decode<Frame>(UiProbe.LocalFrame).GoalLockUntil == 1242,
                "a guest uses the server's lock for a child button");
            messages.Inject(Chef.OwnerClientId, unlocked);
            button.StartInteract(Fighter);
            Require(button.Starts == 0, "a peer cannot unblock a task");
            Tick(1241.875f);
            CheckGoalHints((button, 0), (ring, 0));
            button.StartInteract(Fighter);
            ring.StartInteract(Fighter);
            Require(UiProbe.LocalFrame == null && button.Starts == 0 && ring.Sends == 0,
                "a stale HUD cannot shorten the lock or send a pickup before its server deadline");
            messages.Inject(0, locked);
            SokLoc.instance.CurrentLanguage = "English";
            CheckGoalHints((button, 1), (ring, 1));
            SokLoc.instance.CurrentLanguage = "Chinese (Simplified)";
            button.StartInteract(Fighter);
            Require(button.Starts == 0, "a late valid frame keeps the original server deadline");
            Tick(1242);
            CheckGoalHints((button, 0), (ring, 0));
            button.StartInteract(Fighter);
            ring.StartInteract(Fighter);
            Require(button.Starts == 1 && ring.Sends == 1, "a guest unlocks on time even before the zero-deadline frame");
        }, locked);

        Time.time = 1240.125f;
        AsGuest(Fighter, messages =>
        {
            Game.CurrentGameState.Value = GameState.InitializingGame;
            Game.CurrentGameState.Value = GameState.InGame;
            messages.Inject(0, locked);
            int starts = button.Starts;
            button.StartInteract(Fighter);
            Require(button.Starts == starts + 1, "a late lock from the last round cannot block the new one before polling");
        }, locked);

        CheckGoalDevices();
        CheckTaskOnlyLocks(duration);
        enabled.Value = false;
        duration.Value = 30;
        Game.SetGoals();
    }

    private static void CheckTaskOnlyLocks(ConfigEntry<int> duration)
    {
        var roles = MatchOption("Enabled");
        bool saved = roles.Value;
        roles.Value = false;
        foreach (var (rats, preset, seconds) in new[] { (0, 30, 30), (3, 30, 28), (7, 30, 30),
            (8, 30, 31), (10, 30, 32), (15, 30, 34), (15, 60, 60) })
        {
            // A ghost owns a parked rat as well. Neither body contributes to the opening count.
            SeatPlayers((ulong)rats + 1, 0);
            var parked = Game.RatControllers[rats];
            parked.RatStateVar.Value = RatController.RatState.Dead;
            parked.ControllingClientIdVar.Value = 999;
            var ghost = new GhostController
            {
                OwnerClientId = parked.OwnerClientId,
                ControllingClientIdVar = new(parked.OwnerClientId),
                NetworkObjectId = 900
            };
            Game.Ghosts.Add(ghost);
            duration.Value = preset;
            ReportTaskVersions(RatLab.API.Panel.Version);
            StartSession(Time.time + 1, Phase.Tasks);
            if (rats == 10)
                Net.Disconnect(10);
            Game.SetGoals(GameGoal.RingBell, GameGoal.PlayTape, GameGoal.PrankCall);
            double deadline = Net.ServerTime.Time + seconds;
            Game.SettleGoals(GameGoal.RingBell);
            Tick(Time.time + .125f);
            var packet = Snapshot(ghost);
            Require(packet.Length == TaskFrameBytes && Decode<TaskFrame>(packet).GoalLockUntil == deadline &&
                Last(Chef).GoalLockUntil == deadline && duration.Value == preset,
                $"the tasks-only host and guest lock for {seconds}s at {rats} starting rats with a {preset}s preset");
        }
        roles.Value = saved;
    }

    private static void CheckGoalDevices()
    {
        float start = 1243;
        void Check(IGameGoalObject device, Action update, Func<int> updates)
        {
            EnterLobby(start);
            StartRound(++start);
            Game.SetGoals(GameGoal.RingBell, GameGoal.ExtinguishCandles, device.GameGoal);
            Game.SettleGoals(GameGoal.RingBell);
            update();
            Require(updates() == 0, $"the revealed {device.GameGoal} update is paused");
            // These secondary controls share the task object's hierarchy in the restaurant.
            if (device is BeerTapGoal or GasLeakGoal)
            {
                Interactable secondary = device is BeerTapGoal ? new AlcoholInteractable() : new RotatingDoorInteractable();
                secondary.GoalParent = device;
                CheckGoalHints((new GoalButton { GoalParent = device }, 2), (secondary, 0));
                secondary.StartInteract(Runner);
                Require(secondary.Starts == 1, $"a secondary interaction on {device.GameGoal} stays available");
            }
            Tick(start += 2);
            update();
            Require(updates() == 1, $"{device.GameGoal} resumes when the lock expires");
            Game.SettleGoals(device.GameGoal);
            Tick(start += .125f);
            Require(Game.RestaurantRatingVar.Value == 0 && Game.GoalIsActive(GameGoal.ExtinguishCandles) &&
                Last(Chef).GoalLockUntil == 0, "the last star does not lock the spare objective");
        }

        var sink = new SinkOverflow();
        var taps = new BeerTapGoal();
        var gas = new GasLeakGoal();
        var computer = new Computer();
        var safe = new SafeInteractable();
        var phone = new PhoneInteractable();
        var toilet = new ClogToiletInteractable();
        Check(sink, sink.Update, () => sink.Updates);
        Check(taps, taps.Update, () => taps.Updates);
        Check(gas, gas.Tick, () => gas.Updates);
        Check(computer, computer.Update, () => computer.Updates);
        Check(safe, safe.Update, () => safe.Updates);
        Check(phone, phone.Update, () => phone.Updates);
        Check(toilet, toilet.Update, () => toilet.Updates);
    }
}
