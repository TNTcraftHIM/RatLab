using System.Linq;
using BepInEx.Configuration;
using RatLab.Advanced;
using UnityEngine;

internal static partial class Scenarios
{
    private static ConfigEntry<bool> JobSwitch(Job job) =>
        Registered(job.ToString())?.Enabled ?? (ConfigEntry<bool>)_advanced.Config.Items[("Rats", job.ToString())];

    private static void CheckRotatingJobs()
    {
        SeatPlayers(7, 0);
        EnterLobby(600);
        // All five unique seats are occupied. Scout is the only repeatable job still enabled.
        var fill = MatchOption("FillRoles");
        fill.Value = true;
        JobSwitch(Job.Wildcard).Value = true;
        JobSwitch(Job.Wisp).Value = JobSwitch(Job.Tarot).Value = false;
        JobSwitch(Job.Trickster).Value = JobSwitch(Job.Glider).Value = false;
        StartRound(600);
        var rats = Game.RatControllers;
        var wildcard = rats.Single(rat => Last(rat).RotationAt > 0);
        var scout = rats.Single(rat => rat != wildcard && Last(rat).Job == Job.Scout);
        Require(Last(wildcard).Job == Job.Scout && Last(wildcard).RotationAt == 630 &&
            Last(Chef).RotationAt == 0 && rats.All(rat => Last(rat).Job != Job.Wildcard),
            "only the rotating rat receives a deadline and the wire role is its actual skill");
        Require(new[] { Job.Fighter, Job.Shaman, Job.Medium, Job.Magician, Job.Puppeteer }
            .All(job => rats.Count(rat => Last(rat).Job == job) == 1) && rats.Count(rat => Last(rat).Job == Job.None) == 0,
            "the rotating rat does not steal a unique seat");

        // A change to the saved options applies only on the next opening draw.
        JobSwitch(Job.Trickster).Value = JobSwitch(Job.Glider).Value = true;
        Tick(629.75f);
        Require(Last(wildcard).Job == Job.Scout && Last(wildcard).RotationAt == 630, "rotation never fires early");
        wildcard.caged = true;
        wildcard.PressTaunt();
        Require(Last(wildcard).BoostUntil == 0 && Last(wildcard).Energy == 4 && Last(wildcard).Wait == 0,
            "a caged wildcard cannot use or pay for its borrowed scan");
        wildcard.caged = false;
        Tick(629.875f);
        wildcard.PressTaunt();
        scout.PressTaunt();
        Require(Last(wildcard).BoostUntil == 633.875 && Last(scout).BoostUntil == 633.875,
            "after release the wildcard and fixed scout can scan together");
        Tick(630);
        Require(Last(wildcard) is { Job: Job.None, RotationAt: 660, Energy: 0, Cooldown: 0, Wait: 0, BoostUntil: 0 } &&
            Last(scout).Job == Job.Scout && Last(scout).BoostUntil == 633.875,
            "rotation stops the borrowed scan without affecting the fixed scout");
        var emptyTurn = Bus.Sent.Last(packet => packet.Id == wildcard.OwnerClientId).Bytes;
        int before = Bus.Sent.Count;
        wildcard.PressTaunt();
        Require(Bus.Sent.Count == before, "an empty turn cannot cast the previous skill");
        Tick(660);
        Require(Last(wildcard).Job == Job.Scout && Last(wildcard).RotationAt == 690, "the skill returns after one empty turn");
        wildcard.PressTaunt();
        Require(Last(wildcard).BoostUntil == 664 && Last(scout).BoostUntil == 0, "the rotating scout can use its own reserve");

        Time.time = 630;
        AsGuest(wildcard, messages =>
        {
            Require(UiProbe.Hud == $"match/None/None/{wildcard.NetworkObjectId}" && Decode<Frame>(UiProbe.LocalFrame).RotationAt == 660,
                "the client sees the empty turn with the next server deadline");
        }, emptyTurn);

        EnterLobby(670);
        Skill("wildcard.rotation").Value = 10;
        JobSwitch(Job.Trickster).Value = JobSwitch(Job.Glider).Value = false;
        OpenWithSkills(() => StartRound(670), ("scout.rest", 12));
        wildcard = rats.Single(rat => Last(rat).RotationAt > 0);
        Tick(679.75f);
        int opening = Bus.Sent.Count;
        wildcard.PressTaunt();
        Require(Bus.Sent.Count == opening + 1 && Bus.Sent[opening].Id == wildcard.OwnerClientId &&
            Last(wildcard).BoostUntil > 680, "a borrowed scan also updates just the scout");
        // The stop reaches the host at rotation, before either Update or the scheduled refresh.
        Time.time = 680;
        Time.frameCount++;
        int closing = Bus.Sent.Count;
        wildcard.PressTaunt();
        Require(RefreshedAllPeers(closing) &&
            Last(wildcard) is { Job: Job.None, RotationAt: 690, Energy: 0, Cooldown: 0, Wait: 0 },
            "closing a scan at rotation refreshes everyone and hides the old refill delay");
        Tick(680);
        Require(RefreshedAllPeers(closing), "the next tick does not repeat the rotation refresh");
        Tick(690);
        var returning = Last(wildcard);
        Require(returning is { Job: Job.Scout, Energy: 2.5f, Wait: 0, Cooldown: 2 },
            "returning after a ten-second gap restores the two seconds left on the opening delay and the usable reserve");
        Tick(692);
        Require(Last(wildcard) is { Energy: 2.5f, Wait: 0, Cooldown: 0 },
            "the borrowed scan can be ready without recharging before the original twelve seconds");
        Tick(695);
        Require(Last(wildcard).Energy == 3 && Last(wildcard).Wait == 0, "a rotated skill recharges at its original rate");

        // The native RPC can arrive before Advanced.Update on the very frame the skill expires.
        Time.time = 700;
        Time.frameCount++;
        int sent = Bus.Sent.Count;
        wildcard.PressTaunt();
        Require(Bus.Sent.Count == sent, "the expired skill cannot fire ahead of the host's rotation tick");
        Tick(700);
        Tick(710);
        Require(Last(wildcard).Job == Job.Scout && Last(wildcard).Energy == 4 && Last(wildcard).Wait == 0,
            "a rejected cast at the cutoff spends neither energy nor cooldown");

        SeatPlayers(9, 0);
        EnterLobby(710);
        JobSwitch(Job.Trickster).Value = JobSwitch(Job.Glider).Value = true;
        Skill("wildcard.rotation").Value = 20;
        StartRound(710);
        wildcard = Game.RatControllers.Single(rat => Last(rat).RotationAt > 0);
        var first = Last(wildcard);
        Require(first.RotationAt == 730 && JobDraw.CanRepeat(first.Job), "the custom period starts with the new round");
        Tick(730);
        var next = Last(wildcard);
        Require(next.RotationAt == 750 && next.Job != first.Job && (next.Job == Job.None || JobDraw.CanRepeat(next.Job)),
            "the next slot never repeats the current skill or a teammate's exclusive job");

        EnterLobby(750);
        foreach (var job in RatJobs)
            JobSwitch(job).Value = false;
        Skill("wildcard.rotation").Value = 30;
        StartRound(750);
        wildcard = Game.RatControllers.Single(rat => Last(rat).RotationAt > 0);
        Require(Last(wildcard).RotationAt == 780 && Game.RatControllers.All(rat => Last(rat).Job == Job.None),
            "an empty deck leaves everyone ordinary with one active rotation timer");
        Tick(780);
        Require(Last(wildcard).RotationAt == 810 && Last(wildcard).Job == Job.None,
            "rotation still advances when no skill is eligible");

        CheckDelayedGliderFrame();
        SeatPlayers(2, 2);
        EnterLobby(800);
        JobSwitch(Job.Wildcard).Value = false;
        JobSwitch(Job.Glider).Value = true;
        Skill("glider.kick-cost").Value = 40;
        StartRound(800);
        Skill("glider.kick-cost").Value = 25;
        Physics.Wall = true;
        Runner.IsSprinting = false;
        Runner.Airborne(.3f, -.1f);
        Runner.SprintAmountVar.Value = .5f;
        Runner.TapJump();
        Runner.PhysicsTick();
        Physics.Wall = false;
        Require(Last(Runner).Job == Job.Glider && Runner.Velocity.y > 0 && Almost(Runner.SprintAmountVar.Value, .1f),
            "the host glider uses the forty-percent wall cost selected at the start");
        Runner.IsGroundedOrClimbing = true;
        Runner.PhysicsTick();
        Physics.Wall = true;
        InputController.instance.Move = new Vector3(1);
        InputController.instance.PlayerInput.actions["Jump"].Held = false;
        Runner.CharacterController.SimulateMovement = true;
        Runner.Airborne(.3f, 0);
        Runner.SprintAmountVar.Value = .5f;
        Runner.PhysicsTick();
        Require(Almost(Runner.CharacterController.AppliedStep.y, 1.2f * Time.fixedDeltaTime) &&
            Almost(Runner.SprintAmountVar.Value, .496f), "the configured kick cost does not replace continuous sprint-rate climbing");
        Runner.CharacterController.SimulateMovement = false;
        Physics.Wall = false;
        fill.Value = false;
    }

    private static void CheckProjectedWildcard()
    {
        SeatPlayers(1, 1);
        EnterLobby(820);
        JobSwitch(Job.Wildcard).Value = JobSwitch(Job.Medium).Value = true;
        JobSwitch(Job.Glider).Value = false;
        Skill("wildcard.rotation").Value = 10;
        UiProbe.AllowSceneEffect = true;
        StartRound(820);
        Tick(829.5f);
        Require(Last(Runner).Job == Job.Medium && Last(Runner).RotationAt == 830,
            "the wildcard borrows an available spirit slot");
        Runner.caged = true;
        Runner.PressTaunt();
        Tick(830);
        Require(Game.Ghosts.Count == 1 && Last(Runner).Job == Job.Medium && Last(Runner).RotationAt == 830,
            "a projection in progress can finish after the deadline");
        InputController.instance.taunt = true;
        Tick(830.5f);
        Draw();
        Require(Runner.IsControlled && Game.Ghosts.Count == 0 &&
            Last(Runner) is { Job: Job.None, RotationAt: 840.5, Wait: 0, Cooldown: 0, Energy: 0 },
            "returning to the body ends the expired skill and clears the visible reserve on rotation");
        foreach (bool borrowed in new[] { true, false })
        {
            EnterLobby(Time.time + 1);
            SeatPlayers(1, 1);
            StartRound(Time.time + 1);
            if (!borrowed)
                Tick(Time.time + 10);
            var card = Last(Runner);
            Require(card.Job == (borrowed ? Job.Medium : Job.None), "the expected skill is active at death");
            Tick((float)card.RotationAt - 1);
            Runner.KillMeServerRpc();
            Tick(Time.time + .125f);
            Tick((float)card.RotationAt + 2);
            Game.CreateGhostRatServerRpc(0, 0, Vector3.zero);
            Tick(Time.time + .5f);
            Require(Last(Game.Ghosts.Single()).Job == (borrowed ? Job.Medium : Job.Ghost),
                "the first-death privilege follows the card at death even when the deck rotates before the ghost spawns");
        }

        // Timeout past the rotation deadline with deferred remote death keeps Medium until death is confirmed.
        SeatPlayers(2, 0);
        EnterLobby(Time.time + 1);
        UnityEngine.Random.Pick = (low, _) => low;
        StartRound(Time.time + 1);
        UnityEngine.Random.Pick = null;
        var wild = Game.RatControllers.Single(rat => Last(rat).RotationAt > 0);
        var corpse = Game.RatControllers.Single(rat => rat != wild);
        Require(Last(wild).Job == Job.Medium, "the remote wildcard borrows Medium before testing deferred timeout");
        corpse.RatStateVar.Value = RatController.RatState.Dead;
        corpse.ControllingClientIdVar.Value = 999;
        wild.DeferDeath = true;
        Tick((float)Last(wild).RotationAt - .5f);
        wild.PressTaunt();
        var deferredGhost = Game.Ghosts.Single();
        Tick(Time.time + 16);
        PressMedium(deferredGhost.OwnerClientId);
        Require(Last(deferredGhost).Job == Job.Ghost && !wild.IsStunnedOrDead() && corpse.IsSpawned,
            "wildcard timeout past rotation cannot grant afterlife revival before deferred death is confirmed");
        wild.RatStateVar.Value = RatController.RatState.Dead;
        Tick(Time.time + .5f);
        Require(Last(deferredGhost) is { Job: Job.Medium, BoostUntil: 0 },
            "confirming the deferred body death grants the wildcard its Medium afterlife chance");
    }

    private static void CheckPuppetRotation()
    {
        SeatPlayers(2, 0);
        EnterLobby(831);
        JobSwitch(Job.Medium).Value = false;
        JobSwitch(Job.Puppeteer).Value = true;
        var fill = MatchOption("FillRoles");
        bool oldFill = fill.Value;
        fill.Value = true;
        StartRound(831);
        fill.Value = oldFill;
        var wildcard = Game.RatControllers.Single(rat => Last(rat).RotationAt > 0);
        Require(Last(wildcard).Job == Job.None && Game.RatControllers.Count(rat => Last(rat).Job == Job.Puppeteer) == 1,
            "the only enabled skill cannot be borrowed when a fixed puppeteer already has it");

        // Two rats auto-scale to one skill slot, leaving an ordinary teammate. The last eligible choice is the wildcard.
        EnterLobby(832);
        UnityEngine.Random.PickLast = true;
        StartRound(832);
        UnityEngine.Random.PickLast = false;
        wildcard = Game.RatControllers.Single(rat => Last(rat).RotationAt > 0);
        var partner = Game.RatControllers.Single(rat => rat != wildcard);
        Require(Last(wildcard).Job == Job.Puppeteer && Last(wildcard).RotationAt == 842 && Last(partner).Job == Job.None,
            "the wildcard can borrow puppetry if the fixed seat is absent");
        Tick(841.875f);
        wildcard.PressPuppet(partner.NetworkObject);
        Require(Last(Chef).PuppetActor == wildcard.NetworkObjectId && Last(Chef).PuppetShell == partner.NetworkObjectId &&
            Last(wildcard).Wait == 20,
            "a borrowed puppet can wear an ordinary teammate right up to rotation");
        Tick(842);
        Require(Last(wildcard).Job == Job.None && Last(wildcard).RotationAt == 852 &&
            Last(Chef).PuppetActor == 0 && Last(partner).PuppetShell == 0,
            "switching skills releases the passenger for both teams at the cutoff");
        Tick(852);
        int sent = Bus.Sent.Count;
        wildcard.PressPuppet(partner.NetworkObject);
        Require(Last(wildcard).Job == Job.Puppeteer && Last(wildcard).Wait == 9.875f && Last(wildcard).Cooldown == 20 &&
            Bus.Sent.Count == sent && Last(partner).PuppetShell == 0,
            "a wildcard returning to puppetry cannot bypass its personal cooldown");
        JobSwitch(Job.Puppeteer).Value = false;
        JobSwitch(Job.Medium).Value = true;
    }

    private static void CheckDelayedGliderFrame()
    {
        SeatPlayers(2, 0);
        EnterLobby(785);
        JobSwitch(Job.Glider).Value = true;
        Skill("wildcard.rotation").Value = 10;
        var otherStyles = JobDraw.Styles.Where(style => style != ChefStyle.Cloak)
            .Select(StyleOption)
            .Where(option => option.Value).ToArray();
        foreach (var style in otherStyles)
            style.Value = false;
        StartRound(785);
        foreach (var style in otherStyles)
            style.Value = true;
        var rat = Game.RatControllers.Single(r => Last(r).RotationAt > 0);
        Tick(793);
        ShiftAt(793.25f);
        Tick(794.75f);
        Require(Last(rat).Cloak == CloakPhase.Hidden, "the cloak interval crosses a wildcard rotation");
        AsGuest(rat, messages =>
        {
            var jump = InputController.instance.PlayerInput.actions["Jump"];
            jump.Held = true;
            rat.SprintAmountVar.Value = .8f;
            rat.Airborne(.3f, -.1f);
            rat.PhysicsTick();
            Draw();
            Require(UiProbe.Gliding && Decode<Frame>(UiProbe.LocalFrame).Job == Job.Glider,
                "the remote wildcard can glide up to the server deadline");
            Tick(795);
            rat.Airborne(.4f, -.1f);
            rat.PhysicsTick();
            Draw();
            Require(!UiProbe.Gliding && Decode<Frame>(UiProbe.LocalFrame).Job == Job.None,
                "a delayed replacement cannot extend the borrowed glide or show it as usable");
            Require(AudioProbe.Matches(true), "a borrowed skill expiring cannot end the shared cloak early");

            jump.Held = false;
        });
        Skill("wildcard.rotation").Value = 30;
    }
}
