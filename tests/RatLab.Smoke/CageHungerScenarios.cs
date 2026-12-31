using System.Linq;
using RatLab.Advanced;
using UnityEngine;
using State = RatController.RatState;

internal static partial class Scenarios
{
    private static void CheckCageHunger()
    {
        var enabled = MatchOption("CageHunger");
        Require(enabled.Value && enabled.DefaultValue, "new role rooms enable the cage hunger rule");
        float previous = Time.deltaTime, hungerTime = Game.HungerTimeVar.Value;
        var target = Game.RatCage.RatTargetTransform;
        var home = target.position;
        var door = Game.RatCage.CageDoorInteractable;
        bool open = door.IsOpenVar.Value;
        try
        {
            target.position = new Vector3(12, .2f, 8);
            door.IsOpenVar.Value = false;
            Time.deltaTime = 1;
            Game.HungerTimeVar.Value = 100;
            EnterLobby(Time.time + 1);
            SeatPlayers(4, 0);
            StartRound(Time.time + 1);
            enabled.Value = false;
            Runner.caged = true;
            CageStep(Runner, 0, "walking in without an active capture costs only native hunger");
            Runner.caged = false;
            Deliver(Runner, target.position);
            CageStep(Runner, 0, "a remote packet alone cannot confirm arrival");
            Runner.caged = true;
            CageStep(Runner, 2, "the first confirmed capture doubles only the stock subtraction");
            Runner.pickup.DropRatAndTeleportServerRpc(new(Runner), new(Chef), target.position);
            CageStep(Runner, 2, "a duplicate delivery cannot increment the count or repeat the teleport");
            Require(Runner.pickup.boxes == 1 && Runner.Teleports == 1, "only the original delivery reached the native RPC");
            Game.InTestModeVar.Value = true;
            float hunger = Runner.HungerAmountVar.Value;
            Runner.Update();
            Game.InTestModeVar.Value = false;
            Require(Runner.HungerAmountVar.Value == hunger, "the multiplier preserves zero native drain in test mode");
            byte[] firstCapped = null, released = null;
            foreach (int multiplier in new[] { 4, 6, 6 })
            {
                door.IsOpenVar.Value = true;
                Runner.caged = false;
                CageStep(Runner, 0, "leaving restores the normal drain on the first outside step");
                released = Snapshot(Runner);
                Runner.caged = true;
                CageStep(Runner, 0, "walking back does not reactivate a previous capture");
                Runner.caged = false;
                door.IsOpenVar.Value = false;
                Deliver(Runner, target.position);
                Runner.caged = true;
                CageStep(Runner, multiplier, $"the next valid delivery applies x{multiplier} with the opening rule");
                if (multiplier == 6)
                    firstCapped ??= Snapshot(Runner);
            }
            var captured = Snapshot(Runner);
            Require(captured[At<Frame>(nameof(Frame.CageMultiplier))] == 6 && Last(Fighter).CageMultiplier == 0 && Last(Chef).CageMultiplier == 0,
                "the cage multiplier is private and no one else's hunger is accelerated");
            int notices = UiProbe.HungerNotices;
            AsGuest(Runner, messages =>
            {
                float before = Runner.HungerAmountVar.Value;
                Runner.Update();
                Require(Decode<Frame>(UiProbe.LocalFrame).CageMultiplier == 6 && Runner.HungerAmountVar.Value == before &&
                    messages.Sent.Count == 0, "a captured guest gets the capped tier but never performs another server subtraction");
                messages.Inject(0, firstCapped);
                Draw();
                Require(UiProbe.HungerNotices == notices + 1, "the same capped cage frame announces only once on the guest");
                messages.Inject(0, released);
                Draw();
                Require(UiProbe.HungerNotices == notices + 1, "a release clears the tier without announcing");
                messages.Inject(0, captured);
                Draw();
                Require(UiProbe.HungerNotices == notices + 2, "a later capture announces again at the same capped tier");
            }, firstCapped);

            EnterLobby(Time.time + 1);
            SeatPlayers(3, 0);
            StartRound(Time.time + 1);
            enabled.Value = true;
            Deliver(Runner, target.position);
            Runner.caged = true;
            CageStep(Runner, 0, "enabling the saved rule mid-round cannot affect a room that started with it off");
            StartRound(Time.time + 1);
            CageStep(Runner, 0, "a round starting in the cage cannot inherit an earlier capture");
            Runner.caged = false;
            CheckDeliveryCancellation(target.position);
            CheckCageStarvation(target.position);
            CheckMoleHunger(target.position);
            CheckNewLife(target.position);
            CheckClosedDoorStay(target.position);
            CheckContinuousStay(target.position);
        }
        finally
        {
            enabled.Value = true;
            Time.deltaTime = previous;
            Game.HungerTimeVar.Value = hungerTime;
            target.position = home;
            door.IsOpenVar.Value = open;
        }
    }

    private static void CheckClosedDoorStay(Vector3 target)
    {
        var failures = new System.Collections.Generic.List<string>();
        var door = Game.RatCage.CageDoorInteractable;
        foreach (ulong cook in new ulong[] { 3, 0 })
        {
            EnterLobby(Time.time + 1);
            SeatPlayers(3, cook);
            StartRound(Time.time + 1);
            var rat = Runner;
            door.IsOpenVar.Value = false;
            string seat = rat.IsOwner ? "host" : "guest";
            void ReadTier(int tier, string step)
            {
                float before = rat.HungerAmountVar.Value;
                rat.Update();
                float spent = before - rat.HungerAmountVar.Value;
                Tick(Time.time + .5f);
                byte rate = Last(rat).CageMultiplier;
                if (rate != tier || !Almost(spent, .01f * Mathf.Max(1, tier)))
                    failures.Add($"{seat} {step}: expected {tier}, frame {rate}, spent {spent:F3}");
            }

            void OutsideFrame()
            {
                float before = rat.HungerAmountVar.Value;
                Time.deltaTime = 1f / 60f;
                rat.Update();
                Tick(Time.time + Time.deltaTime);
                Require(Almost(before - rat.HungerAmountVar.Value, Time.deltaTime / 100),
                    "the single unheld outside frame costs only ordinary hunger");
                Time.deltaTime = 1;
            }

            Deliver(rat, target);
            rat.caged = true;
            ReadTier(2, "first delivery");
            for (int i = 1; i <= 2; i++)
            {
                rat.Grab(Chef);
                // SetPositionToChef follows the chef's hand even when the locked cage is behind it.
                rat.CharacterController.transform.position = target + Vector3.forward * 1.2f;
                rat.caged = false;
                ReadTier(0, "held outside");
                rat.pickup.DropRatServerRpc(new(rat), new(Chef));
                Require(!door.IsOpenVar.Value && !rat.IsHeldByChef && !rat.IsInCage() && !Chef.HeldRat,
                    "a plain drop clears both grips outside the closed cage");
                OutsideFrame();
                Deliver(rat, target);
                if (!rat.IsOwner)
                    ReadTier(0, "awaiting remote cage contact");
                rat.caged = true;
                ReadTier(2, $"closed regrab {i}");
            }
            // The replicated position can also briefly leave the cage without a new pickup.
            rat.CharacterController.transform.position = target + Vector3.forward * 1.2f;
            rat.caged = false;
            OutsideFrame();
            rat.CharacterController.transform.position = target;
            rat.caged = true;
            ReadTier(2, "contact regained without opening");
            if (!rat.IsOwner)
            {
                // A slow repeat has no new arrival deadline. Only an unconfirmed first delivery expires.
                Deliver(rat, target);
                rat.caged = false;
                rat.CharacterController.transform.position = target + Vector3.forward * 1.2f;
                Tick(Time.time + 2.125f);
                ReadTier(0, "old hand position after the initial arrival timeout");
                rat.CharacterController.transform.position = target;
                rat.caged = true;
                ReadTier(2, "late return to the same closed cage");
                Deliver(rat, target);
                ReadTier(2, "another delivery after delayed contact");
            }
            door.IsOpenVar.Value = true;
            ReadTier(2, "door open, still inside");
            rat.CharacterController.transform.position = target + Vector3.forward * 3;
            rat.caged = false;
            ReadTier(0, "actual free exit");
            door.IsOpenVar.Value = false;
            Deliver(rat, target);
            rat.caged = true;
            ReadTier(4, "next capture after rescue");
        }
        Require(failures.Count == 0, "closed cage: " + string.Join(" | ", failures));
    }

    private static void CheckContinuousStay(Vector3 target)
    {
        var failures = new System.Collections.Generic.List<string>();
        foreach (ulong cook in new ulong[] { 3, 0 })
        {
            EnterLobby(Time.time + 1);
            SeatPlayers(3, cook);
            StartRound(Time.time + 1);
            var rat = Runner;
            var door = Game.RatCage.CageDoorInteractable;
            door.IsOpenVar.Value = false;
            string seat = rat.IsOwner ? "host" : "guest";
            void Sample(int expected, string stage)
            {
                float before = rat.HungerAmountVar.Value;
                rat.Update();
                float spent = before - rat.HungerAmountVar.Value;
                Tick(Time.time + .5f);
                var frame = Last(rat);
                if (frame.CageMultiplier != expected || !Almost(spent, .01f * Mathf.Max(1, expected)))
                    failures.Add($"{seat} {stage}: expected {expected}, frame {frame.CageMultiplier}, spent {spent:F3}");
            }

            void RegrabInTransit(int tier)
            {
                foreach (bool delayed in new[] { false, true })
                {
                    // The host has accepted a repeat delivery. The owner's arrival contact is still in flight.
                    Deliver(rat, target);
                    rat.caged = false;
                    if (delayed)
                        Sample(0, "awaiting repeated delivery");
                    rat.Grab(Chef);
                    Require(rat.IsHeldByChef && Chef.HeldRat == rat, "a second grip interrupts the pending arrival");
                    if (delayed)
                    {
                        Sample(0, "held during repeated delivery");
                        Tick(Time.time + 2.125f);
                    }
                    rat.caged = true;
                    rat.pickup.DropRatServerRpc(new(rat), new(Chef));
                    Require(!rat.IsHeldByChef && !Chef.HeldRat && rat.IsInCage(), "ordinary release lands inside the same cage");
                    Sample(tier, delayed ? "delayed release" : "same-frame release");
                }
            }

            Deliver(rat, target);
            rat.caged = true;
            Sample(2, "first delivery");
            // The fixture supplies cage contacts separately from the controller's movement.
            // A living rat can move inside the closed cage without becoming a free catch.
            var body = rat.CharacterController;
            body.SimulateMovement = true;
            var step = Vector3.forward * .08f;
            if (rat.IsOwner)
            {
                rat.Velocity = step;
                rat.PhysicsTick();
            }
            else
                body.Move(step);
            Require(body.transform.position == target + step && rat.IsInCage() && !door.IsOpenVar.Value,
                "the same rat moved wholly inside the closed cage");
            Sample(2, "movement inside");
            Deliver(rat, target);
            Sample(2, "immediate redelivery");
            rat.Grab(Chef);
            Require(rat.caged && rat.IsHeldByChef && !rat.IsInCage() && Chef.HeldRat == rat,
                "native IsInCage hides the cage contact while held");
            Sample(0, "held inside");
            rat.pickup.DropRatServerRpc(new(rat), new(Chef));
            Require(rat.IsInCage() && !Chef.HeldRat && !door.IsOpenVar.Value, "an ordinary drop remains inside");
            Sample(2, "dropped inside");
            Deliver(rat, target);
            Sample(2, "third delivery without exit");
            Require(rat.pickup.boxes == 3 && rat.Teleports == 3, "three real deliveries reached the original RPC");
            if (!rat.IsOwner)
                RegrabInTransit(2);

            int previous = 2;
            foreach (int tier in new[] { 4, 6, 6 })
            {
                door.IsOpenVar.Value = true;
                Sample(previous, "door open but still inside");
                body.Move(Vector3.forward * 3);
                rat.caged = false;
                Sample(0, "free outside");
                door.IsOpenVar.Value = false;
                Deliver(rat, target);
                rat.caged = true;
                Sample(tier, $"valid recapture x{tier}");
                if (!rat.IsOwner && tier == 4)
                    RegrabInTransit(tier);
                previous = tier;
            }
        }
        Require(failures.Count == 0, "continuous cage stay: " + string.Join(" | ", failures));
    }

    private static void CheckNewLife(Vector3 target)
    {
        // A real opening draw preserves the cage rule for the new body as well as the original rat.
        var jobs = JobDraw.Roles.ToDictionary(job => job, job => JobSwitch(job).Value);
        var saved = (UiProbe.AllowSceneEffect, UnityEngine.Random.PickLast);
        RatController Start(ulong chef)
        {
            EnterLobby(Time.time + 1);
            SeatPlayers(4, chef);
            ReportTaskVersions(RatLab.API.Panel.Version);
            StartSession(Time.time + 1, Phase.Match);
            // Reused connection slots can precede an earlier rat in the scene list.
            ulong first = Net.ConnectedClientsIds.First(id => id != chef);
            var medium = Game.RatControllers.Single(r => r.OwnerClientId == first);
            Require(Last(medium).Job == Job.Medium && Game.RatControllers.Where(r => r != medium).All(r => Last(r).Job == Job.None),
                "the first eligible connection gets Medium and every other rat has no skill");
            return medium;
        }
        void Capture(RatController rat, int tier)
        {
            Deliver(rat, target);
            rat.caged = true;
            CageStep(rat, tier, $"seat {rat.OwnerClientId} receives the expected tier for this life");
            Game.RatCage.CageDoorInteractable.IsOpenVar.Value = true;
            rat.caged = false;
            CageStep(rat, 0, "leaving stops the rate without consuming a revival");
            Game.RatCage.CageDoorInteractable.IsOpenVar.Value = false;
        }
        try
        {
            UiProbe.AllowSceneEffect = true;
            UnityEngine.Random.PickLast = false;
            foreach (var job in jobs.Keys)
                JobSwitch(job).Value = job == Job.Magician;
            EnterLobby(Time.time + 1);
            SeatPlayers(2, 2);
            ReportTaskVersions(RatLab.API.Panel.Version);
            StartSession(Time.time + 1, Phase.Match);
            Require(Last(Runner).Job == Job.Magician && !Game.RatCage.CageDoorInteractable.IsOpenVar.Value,
                "the host magician and a single free teammate start at a closed cage");
            var outside = target + Vector3.forward * 3;
            Fighter.CharacterController.transform.position = outside;
            Deliver(Runner, target);
            Runner.caged = true;
            CageStep(Runner, 2, "the magician begins a first stay");
            Runner.PressTaunt();
            Require(Runner.CharacterController.transform.position == outside && Fighter.CharacterController.transform.position == target &&
                !Game.RatCage.CageDoorInteractable.IsOpenVar.Value, "a real magical exchange exits without opening the door");
            Runner.caged = false;
            Fighter.caged = true;
            CageStep(Runner, 0, "the swapped-out magician no longer pays for the old cage");
            CageStep(Fighter, 0, "the incoming teammate was not captured by the chef");
            Capture(Runner, 4);

            foreach (var job in jobs.Keys)
                JobSwitch(job).Value = job == Job.Medium;
            Require(Start(4) == Runner && Runner.IsOwner, "the local rat gets the first Medium draw");
            Capture(Runner, 2);
            Capture(Fighter, 2);
            Runner.RatStateVar.Value = State.Stunned;
            Runner.ReviveClientRpc();
            Runner.PressTaunt();
            InputController.instance.taunt = true;
            Tick(Time.time + .5f);
            Draw();
            Require(Runner.IsControlled && !Runner.IsStunnedOrDead() && Game.Ghosts.Count == 0,
                "a wake-up followed by a living projection returns the same body");
            Capture(Runner, 4);

            var medium = Runner;
            var first = Scout;
            var second = Other;
            var partner = Fighter;
            first.RatStateVar.Value = State.Dead;
            first.ControllingClientIdVar.Value = 999;
            first.CharacterController.transform.position = target + new Vector3(3);
            medium.PressTaunt();
            Game.Ghosts.Single().CharacterController.transform.position = first.CharacterController.transform.position;
            InputController.instance.taunt = true;
            Tick(Time.time + .5f);
            Draw();
            var borrowed = (RatController)Game.GetControlledPlayerController();
            Require(borrowed != medium && !first.IsSpawned && medium.RatStateVar.Value == State.Dead &&
                borrowed.HungerAmountVar.Value == medium.HungerAmountVar.Value && Last(borrowed).Job == Job.Medium,
                "living possession preserves hunger and spends the chosen corpse without using the first-death return");
            Capture(borrowed, 6);
            var spirit = DieAndSpawn(borrowed);
            Require(Last(spirit) is { Job: Job.Medium, BoostUntil: 0, CageMultiplier: 0 },
                "the Medium's first actual death after voluntary possession enables the passive return");
            second.RatStateVar.Value = State.Dead;
            second.ControllingClientIdVar.Value = 999;
            second.CharacterController.transform.position = spirit.CharacterController.transform.position;
            InputController.instance.taunt = true;
            Tick(Time.time + .125f);
            Draw();
            var revived = (RatController)Game.GetControlledPlayerController();
            Require(!spirit.IsSpawned && !second.IsSpawned && revived != borrowed && revived.OwnerClientId == 0 &&
                revived.HungerAmountVar.Value == new RatController(0).HungerAmountVar.Value &&
                Last(revived) is { Job: Job.Medium, CageMultiplier: 0 },
                "a host's first-death return creates one fresh rat with the original seat and native starting fullness");
            Capture(revived, 2);
            Capture(partner, 4);
            Require(Last(DieAndSpawn(revived)).Job == Job.Ghost, "a second genuine death grants no second corpse return");
            var ordinary = DieAndSpawn(partner);
            Require(Last(ordinary).Job == Job.Ghost, "an ordinary ghost receives no Medium privilege");
            Game.ReviveGhostRatServerRpc(new(ordinary));
            Tick(Time.time + .5f);
            var teammate = (RatController)Game.GetControlledPlayerControllerForClient(partner.OwnerClientId);
            Require(teammate != partner && Last(teammate).Job == Job.None, "native revival preserves the unskilled seat");
            Capture(teammate, 2);

            var remote = Start(0);
            Require(!remote.IsOwner, "the second Medium draw belongs to a remote rat");
            Capture(remote, 2);
            Deliver(remote, target);
            var ghost = DieAndSpawn(remote);
            Game.ReviveGhostRatServerRpc(new(ghost));
            Tick(Time.time + .5f);
            revived = (RatController)Game.GetControlledPlayerControllerForClient(ghost.OwnerClientId);
            Require(!ghost.IsSpawned && revived != remote && Last(revived).Job == Job.Medium,
                "the native circle revives the remote seat before an earlier delivery can be confirmed");
            Capture(revived, 2);
            Require(Last(DieAndSpawn(revived)).Job == Job.Ghost,
                "choosing native revival on the first death also consumes the one chance");
        }
        finally
        {
            (UiProbe.AllowSceneEffect, UnityEngine.Random.PickLast) = saved;
            foreach (var job in jobs)
                JobSwitch(job.Key).Value = job.Value;
        }
    }

    // Replay the owner's native request after its three-second death delay.
    private static GhostController DieAndSpawn(RatController rat)
    {
        rat.KillMeServerRpc();
        Tick(Time.time + 3);
        Game.CreateGhostRatServerRpc(rat.OwnerClientId, rat.ControllingClientIdVar.Value, rat.CharacterController.transform.position);
        Tick(Time.time + .5f);
        return (GhostController)Game.GetControlledPlayerControllerForClient(rat.OwnerClientId);
    }

    private static void CheckMoleHunger(Vector3 target)
    {
        // Use a real opening draw to retain the host's cage hunger setting.
        var styles = JobDraw.Styles.ToDictionary(style => style, style => StyleOption(style).Value);
        try
        {
            foreach (var style in JobDraw.Styles)
                StyleOption(style).Value = style == ChefStyle.Shepherd;
            EnterLobby(Time.time + 1);
            SeatPlayers(3, 3);
            StartRound(Time.time + 1);
            Runner.HungerAmountVar.Value = .75f;
            Recruit(Runner);
            CageStep(Runner, 0, "a free mole loses hunger at the same rate as an ordinary rat");
            Require(Almost(Runner.HungerAmountVar.Value, .74f), "a host tick cannot refill the mole after natural drain");
            int notices = UiProbe.HungerNotices;
            foreach (int multiplier in new[] { 2, 4, 6 })
            {
                Game.RatCage.CageDoorInteractable.IsOpenVar.Value = true;
                Runner.caged = false;
                CageStep(Runner, 0, "leaving a cage restores normal mole hunger");
                Game.RatCage.CageDoorInteractable.IsOpenVar.Value = false;
                Deliver(Runner, target);
                Runner.caged = true;
                CageStep(Runner, multiplier, $"the mole's next capture applies ×{multiplier}");
                notices++;
                Require(Last(Runner).Job == Job.Mole && UiProbe.HungerNotices == notices,
                    "the mole's own cage warning follows the confirmed delivery");
            }
            Runner.HungerAmountVar.Value = .05f;
            Runner.StarvedFor = 29;
            Runner.Update();
            Tick(Time.time + .5f);
            Require(Runner.RatStateVar.Value == State.Dead && Last(Runner).CageMultiplier == 0 &&
                Last(Chef).Cue == Cue.MoleDown, "a mole can starve at the native deadline and the chef learns of its death");
            Runner.ControllingClientIdVar.Value = 999;
            var ghost = new GhostController { OwnerClientId = 0, IsOwner = true, ControllingClientIdVar = new(0), NetworkObjectId = 9351 };
            Game.Ghosts.Add(ghost);
            Tick(Time.time + .5f);
            Require(Last(ghost) is { Job: Job.Ghost, CageMultiplier: 0, MoleOwnerPlusOne: 1 } &&
                UiProbe.HungerNotices == notices, "the ghost keeps its side without inheriting cage drain or another notice");

            EnterLobby(Time.time + 1);
            SeatPlayers(3, 0);
            StartRound(Time.time + 1);
            Recruit(Runner);
            Deliver(Runner, target);
            Runner.caged = true;
            CageStep(Runner, 2, "a remote mole also receives the first delivery tier");
            notices = UiProbe.HungerNotices;
            AsGuest(Runner, messages =>
            {
                Require(Decode<Frame>(UiProbe.LocalFrame) is { Job: Job.Mole, CageMultiplier: 2 } &&
                    UiProbe.HungerNotices == notices + 1 && messages.Sent.Count == 0,
                    "the original mole's private frame opens a personal cage notice on the guest");
            });
        }
        finally
        {
            foreach (var pair in styles)
                StyleOption(pair.Key).Value = pair.Value;
        }
    }

    private static void Deliver(RatController rat, Vector3 point)
    {
        int before = rat.pickup.boxes;
        rat.Grab(Chef);
        Require(Chef.HeldRat == rat && rat.IsHeldByChef, "delivery begins with a confirmed two-way grip");
        rat.pickup.DropRatAndTeleportServerRpc(new(rat), new(Chef), point, Quaternion.identity);
        Require(!Chef.HeldRat && !rat.IsHeldByChef && rat.pickup.boxes == before + 1,
            "one accepted native delivery clears both references");
    }

    private static void CageStep(RatController rat, int multiplier, string reason)
    {
        float before = rat.HungerAmountVar.Value;
        rat.Update();
        float spent = before - rat.HungerAmountVar.Value;
        Tick(Time.time + .5f);
        var frame = Last(rat);
        Require(Almost(spent, .01f * Mathf.Max(1, multiplier)) && frame.CageMultiplier == multiplier,
            $"{reason} (spent {spent}, received x{frame.CageMultiplier})");
    }

    private static void CheckDeliveryCancellation(Vector3 target)
    {
        Deliver(Runner, target + new Vector3(10));
        Runner.caged = true;
        CageStep(Runner, 0, "the same RPC with a destination other than the current cage is not a capture");
        Runner.caged = false;
        Deliver(Runner, target);
        Tick(Time.time + 2.125f);
        Runner.caged = true;
        CageStep(Runner, 0, "a late cage contact cannot confirm an expired delivery");
        Runner.caged = false;
        Deliver(Runner, target);
        Runner.MoveToCageClientRpc(target, Quaternion.identity);
        Runner.caged = true;
        CageStep(Runner, 0, "a later teleport supersedes the pending delivery even at the same destination");
        Runner.caged = false;
        Deliver(Runner, target);
        Runner.caged = true;
        CageStep(Runner, 2, "none of the unconfirmed attempts increased the first real tier");
        Runner.MoveToCageClientRpc(target + Vector3.forward, Quaternion.identity);
        CageStep(Runner, 0, "a magician's move immediately cancels the old stay before contact state catches up");
        Fighter.caged = true;
        CageStep(Fighter, 0, "another rat entering the cage cannot inherit a previous occupant's tier");
        Runner.caged = false;
        Deliver(Runner, target);
        Runner.caged = true;
        CageStep(Runner, 4, "the next actual capture retains the player's earlier count");
        EnterLobby(Time.time + 1);
        StartRound(Time.time + 1);
        CageStep(Runner, 0, "a new round clears a previous confirmed stay");
        Runner.caged = false;
        Deliver(Runner, target);
        Runner.caged = true;
        CageStep(Runner, 2, "the first delivery of a new round starts at two again");
    }

    private static void CheckCageStarvation(Vector3 target)
    {
        EnterLobby(Time.time + 1);
        SeatPlayers(3, 3);
        StartRound(Time.time + 1);
        Deliver(Runner, target);
        Runner.caged = true;
        Runner.HungerAmountVar.Value = .015f;
        Runner.Update();
        Require(Runner.HungerAmountVar.Value == 0 && Runner.StarvedFor == 1 && !Runner.IsStunnedOrDead(),
            "the owning host clamps hunger to zero and accrues one unscaled starvation second");
        for (int i = 1; i < 29; i++)
        {
            Tick(Time.time + 1);
            Runner.Update();
        }
        Require(Runner.StarvedFor == 29 && !Runner.IsStunnedOrDead() && Last(Runner).CageMultiplier == 2,
            "the accelerated drain does not shorten the native thirty-second grace period");
        Tick(Time.time + 1);
        Runner.Update();
        Require(Runner.RatStateVar.Value == State.Dead && Runner.StarvedFor == 30,
            "the original owner path reaches its normal deadline after thirty empty seconds");
        Runner.HungerAmountVar.Value = .5f;
        Runner.Update();
        Require(Runner.HungerAmountVar.Value == .5f, "dead bodies skip the stock hunger subtraction");
    }
}
