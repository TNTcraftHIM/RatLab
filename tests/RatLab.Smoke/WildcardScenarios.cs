using System.Linq;
using BepInEx.Configuration;
using RatLab.Advanced;
using UnityEngine;

internal static partial class Scenarios
{
    private static ConfigEntry<bool> JobSwitch(Job job) =>
        (ConfigEntry<bool>)_advanced.Config.Items[("Rats", job.ToString())];

    private static void CheckRotatingJobs()
    {
        SeatPlayers(8, 0);
        EnterLobby(600);
        // All six unique seats are occupied. Scout is the only repeatable job still enabled.
        JobSwitch(Job.Wildcard).Value = true;
        JobSwitch(Job.Trickster).Value = JobSwitch(Job.Glider).Value = false;
        StartRound(600);
        var rats = Game.RatControllers;
        var wildcard = rats.Single(rat => Last(rat).RotationAt > 0);
        var scout = rats.Single(rat => rat != wildcard && Last(rat).Job == Job.Scout);
        Require(Last(wildcard).Job == Job.Scout && Last(wildcard).RotationAt == 630 &&
            Last(Chef).RotationAt == 0 && rats.All(rat => Last(rat).Job != Job.Wildcard),
            "only the rotating rat receives a deadline and the wire role is its actual skill");
        Require(new[] { Job.Fighter, Job.Shaman, Job.Medium, Job.Magician, Job.Bowl, Job.Spring }
            .All(job => rats.Count(rat => Last(rat).Job == job) == 1), "the rotating rat does not steal a unique seat");

        // A change to the saved options applies only on the next opening draw.
        JobSwitch(Job.Trickster).Value = JobSwitch(Job.Glider).Value = true;
        Tick(629.875f);
        Require(Last(wildcard).Job == Job.Scout && Last(wildcard).RotationAt == 630, "rotation never fires early");
        wildcard.caged = true;
        wildcard.TauntServerRpc();
        scout.TauntServerRpc();
        Require(Last(wildcard).BoostUntil == 633.875 && Last(scout).BoostUntil == 633.875,
            "the caged wildcard can use its current scan alongside the fixed scout");
        wildcard.caged = false;
        Tick(630);
        Require(Last(wildcard).Job == Job.None && Last(wildcard).RotationAt == 660 && Last(wildcard).BoostUntil <= 630 &&
            Last(scout).Job == Job.Scout && Last(scout).BoostUntil == 633.875,
            "rotation stops the borrowed scan without affecting the fixed scout");
        var emptyTurn = Bus.Sent.Last(packet => packet.Id == wildcard.OwnerClientId).Bytes;
        Net.IsHost = false;
        Net.LocalClientId = wildcard.OwnerClientId;
        wildcard.IsOwner = true;
        Bus.Inject(0, emptyTurn);
        Draw();
        Require(UiProbe.Hud == $"match/None/None/{wildcard.NetworkObjectId}" && Decode<Frame>(UiProbe.LocalFrame).RotationAt == 660,
            "the client sees the empty turn with the next server deadline");
        wildcard.IsOwner = false;
        Net.LocalClientId = 0;
        Net.IsHost = true;
        int before = Bus.Sent.Count;
        wildcard.TauntServerRpc();
        Require(Bus.Sent.Count == before, "an empty turn cannot cast the previous skill");
        Tick(660);
        Require(Last(wildcard).Job == Job.Scout && Last(wildcard).RotationAt == 690, "the skill returns after one empty turn");
        wildcard.TauntServerRpc();
        Require(Last(wildcard).BoostUntil == 664 && Last(scout).BoostUntil == 0, "the rotating scout can use its own reserve");

        EnterLobby(670);
        Skill(nameof(Tuning.RotationSeconds)).Value = 10;
        JobSwitch(Job.Trickster).Value = JobSwitch(Job.Glider).Value = false;
        StartRound(670);
        wildcard = rats.Single(rat => Last(rat).RotationAt > 0);
        Tick(679.5f);
        wildcard.TauntServerRpc();
        Tick(680);
        Tick(690);
        var returning = Last(wildcard);
        Require(returning.Job == Job.Scout && returning.Energy == 2.5f && returning.Wait == 2,
            "returning to scout after a ten-second empty slot preserves the minimum spend and remaining cooldown");
        Tick(695);
        Require(Last(wildcard).Energy == 3 && Last(wildcard).Wait == 0, "a rotated skill recharges at its original rate");

        // The native RPC can arrive before Advanced.Update on the very frame the skill expires.
        Time.time = 700;
        Time.frameCount++;
        int sent = Bus.Sent.Count;
        wildcard.TauntServerRpc();
        Require(Bus.Sent.Count == sent, "the expired skill cannot fire ahead of the host's rotation tick");
        Tick(700);
        Tick(710);
        Require(Last(wildcard).Job == Job.Scout && Last(wildcard).Energy == 4 && Last(wildcard).Wait == 0,
            "a rejected cast at the cutoff spends neither energy nor cooldown");

        SeatPlayers(10, 0);
        EnterLobby(710);
        JobSwitch(Job.Trickster).Value = JobSwitch(Job.Glider).Value = true;
        Skill(nameof(Tuning.RotationSeconds)).Value = 20;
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
        Skill(nameof(Tuning.RotationSeconds)).Value = 30;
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
        Skill(nameof(Tuning.WallCost)).Value = 40;
        StartRound(800);
        Skill(nameof(Tuning.WallCost)).Value = 25;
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
    }

    private static void CheckProjectedWildcard()
    {
        SeatPlayers(1, 1);
        EnterLobby(820);
        JobSwitch(Job.Wildcard).Value = JobSwitch(Job.Medium).Value = true;
        JobSwitch(Job.Glider).Value = false;
        Skill(nameof(Tuning.RotationSeconds)).Value = 10;
        UiProbe.AllowSceneEffect = true;
        StartRound(820);
        Tick(829.5f);
        Require(Last(Runner).Job == Job.Medium && Last(Runner).RotationAt == 830,
            "the wildcard borrows an available spirit slot");
        Runner.TauntServerRpc();
        Tick(830);
        Require(Game.Ghosts.Count == 1 && Last(Runner).Job == Job.Medium && Last(Runner).RotationAt == 830,
            "a projection in progress can finish after the deadline");
        InputController.instance.taunt = true;
        Tick(830.5f);
        Require(Runner.IsControlled && Game.Ghosts.Count == 0 && Last(Runner).Job == Job.None &&
            Last(Runner).RotationAt == 840.5, "returning to the body ends the expired skill and rotates exactly once");
    }

    private static void CheckDelayedGliderFrame()
    {
        SeatPlayers(2, 0);
        EnterLobby(785);
        JobSwitch(Job.Glider).Value = true;
        Skill(nameof(Tuning.RotationSeconds)).Value = 10;
        StartRound(785);
        var rat = Game.RatControllers.Single(r => Last(r).RotationAt > 0);
        Tick(794.75f);
        var packet = Bus.Sent.Last(m => m.Id == rat.OwnerClientId).Bytes;
        Net.IsHost = false;
        Net.LocalClientId = rat.OwnerClientId;
        rat.IsOwner = true;
        Bus.Inject(0, packet);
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

        jump.Held = false;
        rat.IsOwner = false;
        Net.LocalClientId = 0;
        Net.IsHost = true;
        Skill(nameof(Tuning.RotationSeconds)).Value = 30;
    }
}
