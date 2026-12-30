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
        try
        {
            target.position = new Vector3(12, .2f, 8);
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
                Runner.caged = false;
                CageStep(Runner, 0, "leaving restores the normal drain on the first outside step");
                released = Snapshot(Runner);
                Runner.caged = true;
                CageStep(Runner, 0, "walking back does not reactivate a previous capture");
                Runner.caged = false;
                Deliver(Runner, target.position);
                Runner.caged = true;
                CageStep(Runner, multiplier, $"the next valid delivery applies x{multiplier} with the opening rule");
                if (multiplier == 6)
                    firstCapped ??= Snapshot(Runner);
            }
            var captured = Snapshot(Runner);
            Require(captured[382] == 6 && Last(Fighter).CageMultiplier == 0 && Last(Chef).CageMultiplier == 0,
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
        }
        finally
        {
            enabled.Value = true;
            Time.deltaTime = previous;
            Game.HungerTimeVar.Value = hungerTime;
            target.position = home;
        }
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
                Runner.caged = false;
                CageStep(Runner, 0, "leaving a cage restores normal mole hunger");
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
