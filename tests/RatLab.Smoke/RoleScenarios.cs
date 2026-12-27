using System;
using System.Linq;
using RatLab.Advanced;
using UnityEngine;

internal static partial class Scenarios
{
    private static readonly Job[] RatJobs =
    {
        Job.Scout, Job.Trickster, Job.Fighter, Job.Glider, Job.Shaman, Job.Medium, Job.Magician
    };

    private static bool Almost(float value, float expected) => Math.Abs(value - expected) < .00001f;

    private static void StartAs(float time, Job job)
    {
        EnterLobby(time - .25f);
        var info = job == Job.Scout ? Job.Medium : Job.Scout;
        StartRound(time, new[] { job, Job.Fighter, Job.Trickster, info }, ChefStyle.Listen);
        Draw();
        Require(UiProbe.Hud?.StartsWith($"match/{job}/") == true, $"host plays {job}");
    }

    private static void CheckScout()
    {
        StartAs(51f, Job.Scout);
        Runner.IsSprinting = false;
        Runner.SprintAmountVar.Value = 0;
        InputController.instance.sprintHeld = true;
        Runner.TauntServerRpc();
        Runner.PhysicsTick();
        Draw();
        Require(UiProbe.BoostUntil == 55 && UiProbe.Energy == 4, "scout has a four-second local window");
        Require(Runner.IsSprinting && Runner.SprintAmountVar.Value == 0, "sprint with no stamina does not grant energy");
        Runner.SprintAmountVar.Value = .32f;
        Runner.PhysicsTick();
        Require(Almost(Runner.SprintAmountVar.Value, .32f), "existing stamina preserved");
        Tick(52.5f);
        Runner.TauntServerRpc();
        Draw();
        Require(UiProbe.BoostUntil <= Time.time && Almost(UiProbe.Energy, 2.5f) && UiProbe.Wait > 0,
            "scout can stop without losing the full reserve");
        Runner.PhysicsTick();
        Require(Almost(Runner.SprintAmountVar.Value, .316f), "normal sprint cost resumes");
        InputController.instance.sprintHeld = false;
    }

    private static void CheckFlight()
    {
        StartAs(56f, Job.Glider);
        var jump = InputController.instance.PlayerInput.actions["Jump"];
        Runner.IsSprinting = false;
        void Fall(float airborne = .3f, float energy = .50f)
        {
            Runner.Airborne(airborne, -.1f);
            Runner.SprintAmountVar.Value = energy;
            Runner.PhysicsTick();
            Draw();
        }
        Fall();
        Require(!UiProbe.Gliding && Runner.Velocity.y < -.1f, "no glide without held jump");
        jump.Held = true;
        Fall(.2f);
        Require(!UiProbe.Gliding, "ground grace period");
        Runner.HeldObject = new Component();
        Fall();
        Require(!UiProbe.Gliding, "no glide while carrying");
        Runner.HeldObject = null;
        Runner.TeleporterFadeProgress = .1f;
        Fall();
        Require(!UiProbe.Gliding, "no glide during transit");
        Runner.TeleporterFadeProgress = 0;
        Fall();
        Require(UiProbe.Gliding && Almost(Runner.Velocity.y, -.9f * Time.fixedDeltaTime),
            "glider caps falling after gravity");
        Require(Almost(Runner.SprintAmountVar.Value, .495f), "glider cost replaces regeneration");
        Runner.IsSprinting = true;
        Fall();
        Require(Almost(Runner.SprintAmountVar.Value, .491f), "glider cost stacks with sprint");
        Runner.IsSprinting = false;
        Fall(energy: .003f);
        Require(Runner.SprintAmountVar.Value == 0, "glider cannot overspend");
        Fall();
        Require(!UiProbe.Gliding && Runner.Velocity.y < -.1f, "no mid-air restart after exhaustion");
        Runner.IsGroundedOrClimbing = true;
        Runner.PhysicsTick();
        Fall();
        Require(UiProbe.Gliding, "landing permits another glide");
        Runner.IsGroundedOrClimbing = true;
        Runner.PhysicsTick();
        jump.Held = false;
    }

    private static void CheckLocalSpirit()
    {
        StartAs(56.5f, Job.Medium);
        UiProbe.AllowSceneEffect = true;
        Runner.TauntServerRpc();
        var spirit = Game.Ghosts.Single();
        Require(Game.GetControlledPlayerController() == spirit && !Runner.IsControlled, "local medium enters spirit");
        InputController.instance.taunt = true;
        Tick(56.6f);
        Require(spirit.IsControlled && Game.Ghosts.Count == 1, "same F press cannot recall");
        spirit.CharacterController.transform.position += new Vector3(2);
        InputController.instance.taunt = true;
        Tick(56.85f);
        Require(Game.Ghosts.Count == 1, "distant spirit cannot return");
        spirit.CharacterController.transform.position = Runner.CharacterController.transform.position;
        InputController.instance.taunt = true;
        Tick(56.95f);
        Draw();
        Require(Runner.IsControlled && Game.Ghosts.Count == 0 && UiProbe.Energy == 7f && UiProbe.Wait > 0f,
            "local F returns to the same body and pays the 3 second minimum");
    }

    private static void CheckSceneEffects()
    {
        EnterLobby(57);
        StartRound(58, new[] { Job.Trickster, Job.Shaman, Job.Glider, Job.Medium }, ChefStyle.Listen);
        Require(Last(1).Job == Job.Shaman && Last(2).Job == Job.Glider && Last(3).Job == Job.Medium,
            "new roles reach their own actors");
        UiProbe.AllowSceneEffect = false;
        Fighter.TauntServerRpc();
        Scout.TauntServerRpc();
        Other.TauntServerRpc();
        Tick(58.5f);
        Require(Last(1).Wait == 0 && Game.Ghosts.Count == 0,
            "scene rejection starts no cooldown or possession");
        UiProbe.AllowSceneEffect = true;
        Fighter.TauntServerRpc();
        Scout.TauntServerRpc();
        Other.TauntServerRpc();
        Require(Last(1).Wait == 90 && Last(1).StormUntil > Time.time,
            "successful storm starts its cooldown");
        Require(Game.Ghosts.Count == 1 && Last(3).Actor == Game.Ghosts[0].NetworkObjectId,
            "medium frame follows spirit");
        Request(3, 0);
        Require(Game.Ghosts.Count == 1, "initial trigger cannot immediately recall a spirit");
        Tick(58.875f);
        Request(2, 0);
        Require(Game.Ghosts.Count == 1, "another player cannot return the spirit");
        Request(3, 0);
        Require(Game.Ghosts.Count == 0 && Last(3).Actor == Other.NetworkObjectId, "owner returns to own body");
        Tick(59);
        Fighter.TauntServerRpc();
        Scout.TauntServerRpc();
        Require(UiProbe.Thunder == 2, "cooldowns suppress repeated calls to effect boundaries");
    }

    private static void CheckStealth()
    {
        var host = Game.ChefControllers.Single(c => c.OwnerClientId == 0);
        host.MovementStateVar.Value = ChefMovementState.Prone;
        Tick(160);
        Tick(160.45f);
        Require(Last(1).HiddenUntil == 0, "no instant stealth");
        Tick(160.7f);
        Require(Last(1).HiddenActor == host.NetworkObjectId && Last(1).HiddenUntil > 165,
            "stealth attached to the correct network object");
        host.MovementStateVar.Value = ChefMovementState.Prone;
        Chef.MovementStateVar.Value = ChefMovementState.Prone;
        Tick(161.5f);
        Require(Last(4).HiddenActor == host.NetworkObjectId, "other chef cannot interrupt an active breath");
        host.MovementStateVar.Value = ChefMovementState.Default;
        Tick(162);
        Require(Last(1).HiddenUntil == 0 && Almost(Last(4).BreathWait, 20), "standing starts team cooldown");
        Tick(183);
        Require(Last(1).HiddenUntil == 0, "holding prone through cooldown cannot restart stealth");
        Chef.MovementStateVar.Value = ChefMovementState.Default;
        Tick(184);
        Chef.MovementStateVar.Value = ChefMovementState.Prone;
        Tick(185);
        Tick(185.7f);
        Require(Last(1).HiddenActor == Chef.NetworkObjectId, "second chef can activate after reset");
        Chef.NetworkObjectId++;
        Tick(186);
        Require(Last(1).HiddenUntil == 0, "a replacement object cannot inherit stealth");
        Chef.MovementStateVar.Value = ChefMovementState.Default;
    }

    private static void CheckRepeatSkills()
    {
        Game.Ghosts.Clear();
        Game.RatControllers.Clear();
        // Eleven rats allow two of each repeatable role, and exactly one of each specialist.
        for (ulong id = 9; id <= 12; id++)
            Net.ConnectedClients.Add(id, new object());
        foreach (ulong id in Net.ConnectedClientsIds.Where(id => id != 0 && id != 4))
        {
            var rat = new RatController(id);
            rat.CharacterController.transform.position = new Vector3(6);
            Game.RatControllers.Add(rat);
        }
        EnterLobby(300);
        StartRound(300.3f);
        var roles = Game.RatControllers.ToLookup(rat => Last(rat).Job);
        foreach (var job in RatJobs)
        {
            int seats = job is Job.Magician or Job.Shaman or Job.Medium ? 1 : 2;
            Require(roles[job].Count() == seats, $"eleven-rat match has {seats} of {job}");
        }
        var firstFighter = roles[Job.Fighter].First();
        var secondFighter = roles[Job.Fighter].Last();
        var firstTrickster = roles[Job.Trickster].First();
        var secondTrickster = roles[Job.Trickster].Last();
        var firstScout = roles[Job.Scout].First();
        var secondScout = roles[Job.Scout].Last();
        var magician = roles[Job.Magician].Single();
        var shaman = roles[Job.Shaman].Single();
        var glider = roles[Job.Glider].First();
        var secondChef = Game.ChefControllers.Single(c => c.OwnerClientId == 0);
        firstFighter.Grab(Chef);
        Struggle(firstFighter, 301);
        Require(!firstFighter.IsHeldByChef && Last(firstFighter).Wait == 60, "first escape");
        firstTrickster.TauntServerRpc();
        Require(Last(firstTrickster).Wait == 30 && Last(secondTrickster).Wait == 0, "another trickster stays ready");
        secondTrickster.TauntServerRpc();
        Require(Last(firstTrickster).BoostUntil > 301 && Last(secondTrickster).BoostUntil > 301, "simultaneous personal sprints");
        firstScout.TauntServerRpc();
        secondScout.TauntServerRpc();
        Require(Last(firstScout).BoostUntil == 305 && Last(secondScout).BoostUntil == 305, "independent scout activations");
        int thunder = UiProbe.Thunder;
        glider.TauntServerRpc();
        Require(UiProbe.Thunder == thunder, "a glider cannot summon thunder");
        shaman.TauntServerRpc();
        Require(Last(shaman).Wait == 90 && Last(glider).Wait == 0 &&
            Last(glider).StormUntil == 305 && Last(4).StormUntil == 305,
            "one shaman starts the storm visible to both sides");
        UiProbe.AllowSceneEffect = false;
        magician.TauntServerRpc();
        Require(Last(magician).Wait == 0, "rejected swap keeps the skill ready");
        Tick(302);
        UiProbe.AllowSceneEffect = true;
        magician.TauntServerRpc();
        Require(UiProbe.Swaps == 2 && Last(magician).Wait == 20 && Last(magician).BoostUntil == 0,
            "successful swap starts only the magician's cooldown");
        Tick(302.5f);
        firstScout.TauntServerRpc();
        Require(Last(firstScout).Energy == 2.5f && Last(firstScout).Wait > 0 && Last(secondScout).BoostUntil == 305,
            "stopping does not cancel another scout");

        Tick(303);
        secondFighter.Grab(Chef);
        Tick(304);
        secondFighter.TauntServerRpc();
        Require(secondFighter.IsHeldByChef && Last(secondFighter).EscapeLock == 7 && Last(secondFighter).Wait == 0,
            "same chef resists repeated escape without spending a personal cooldown");
        secondFighter.pickup.DropRatServerRpc(new(secondFighter), new(Chef));
        secondFighter.Grab(secondChef);
        Struggle(secondFighter, 305);
        Require(!secondFighter.IsHeldByChef && Last(secondFighter).Wait == 60, "second chef does not inherit immunity");
        Require(Last(secondScout).Energy == 0 && Last(secondScout).BoostUntil <= Time.time && Last(secondScout).Wait > 0,
            "second scout times out without retoggling");
        Tick(311);
        Require(Last(4).EscapeLock == 0, "chef immunity ends after ten seconds");
        magician.TauntServerRpc();
        Require(UiProbe.Swaps == 2 && Last(magician).Wait == 11, "personal swap cooldown still blocks another cast");
        Tick(322);
        magician.TauntServerRpc();
        Require(UiProbe.Swaps == 3 && Last(magician).Wait == 20, "magician is ready again after twenty seconds");
        firstFighter.Grab(Chef);
        Tick(360);
        firstFighter.TauntServerRpc();
        Require(firstFighter.IsHeldByChef, "one second left on escape cooldown");
        Struggle(firstFighter, 361.6f);
        Require(!firstFighter.IsHeldByChef && Last(firstFighter).Wait == 60, "same fighter can escape again after sixty seconds");
        Tick(366);
        UiProbe.AllowSceneEffect = false;
        secondFighter.TauntServerRpc();
        Require(Last(secondFighter).Wait == 0, "failed interception starts no cooldown");
        Tick(367);
        UiProbe.AllowSceneEffect = true;
        secondFighter.TauntServerRpc();
        Require(Last(secondFighter).Wait == 30 && UiProbe.Intercepts == 2, "free fighter intercept has a 30 second cooldown");
        secondFighter.Grab(secondChef);
        Tick(369);
        secondFighter.TauntServerRpc();
        Require(Last(secondFighter).Wait == 28 && Last(secondFighter).Struggle == 0 && secondFighter.IsHeldByChef,
            "successful interception blocks escape on the same clock");
        secondFighter.pickup.DropRatServerRpc(new(secondFighter), new(secondChef));
        Tick(390.9f);
        shaman.TauntServerRpc();
        Require(UiProbe.Thunder == thunder + 1, "storm cannot repeat before its cooldown");
        Tick(391);
        shaman.TauntServerRpc();
        Require(UiProbe.Thunder == thunder + 2 && Last(shaman).StormUntil == 395, "shaman can call another storm");
    }

    private static void CheckFullDeck()
    {
        for (ulong id = 5; id <= 8; id++)
        {
            Net.ConnectedClients.Add(id, new object());
            Game.RatControllers.Add(new RatController(id));
        }
        EnterLobby(210);
        StartRound(211);
        var roles = Game.RatControllers.Select(r => Last(r).Job).ToArray();
        Require(roles.Length == 7 && RatJobs.All(roles.Contains), "seven rats cover every role");
        Require(Last(4).Job == Job.Chef && Last(4).Wait == 0 && Last(4).BreathWait == 0,
            "chefs excluded from the deck, new round restores resources");

        AssignDrill(roles, ChefStyle.Listen, ChefStyle.Hunt);
        var host = Game.ChefControllers.Single(c => c.OwnerClientId == 0);
        host.MovementStateVar.Value = ChefMovementState.Prone;
        Tick(212);
        Tick(212.7f);
        Require(Last(1).HiddenActor == host.NetworkObjectId, "fresh round can activate stealth");
        Request(4, 0);
        Require(Last(1).HiddenUntil == 0 && Last(4).Cue == Cue.Windup && Almost(Last(4).BreathWait, 20),
            "another chef's listen breaks shared stealth");

        var medium = Game.RatControllers.Single(r => Last(r.OwnerClientId).Job == Job.Medium);
        medium.caged = false;
        medium.TauntServerRpc();
        Tick(222.6f);
        Require(Game.Ghosts.Count == 1, "medium has a full 10 second window");
        Tick(222.8f);
        Require(Game.Ghosts.Count == 1 && medium.RatStateVar.Value == RatController.RatState.Dead &&
            Last(medium.OwnerClientId).Energy == 0, "expired projection leaves control with the same ghost");
    }

    private static void CheckRoomLimits()
    {
        Net.Disconnect(90);
        for (ulong id = 13; id <= 15; id++)
            Net.ConnectedClients.Add(id, new object());
        Game.RatControllers.Add(new RatController(13));
        Game.RatControllers.Add(new RatController(14));
        Game.ChefControllers.Add(new ChefController
        {
            OwnerClientId = 15,
            ControllingClientIdVar = new(15),
            NetworkObjectId = 215,
            IsOwner = false
        });
        UnityEngine.Random.PickLast = true;
        EnterLobby(420);
        StartRound(421);
        Draw();
        var jobs = Game.RatControllers.Select(rat => Last(rat).Job).ToArray();
        Require(jobs.Length == 13 && jobs.All(RatJobs.Contains), "all thirteen rats get a role in a full room");
        foreach (var job in RatJobs)
        {
            int seats = jobs.Count(role => role == job);
            bool unique = job is Job.Magician or Job.Shaman or Job.Medium;
            Require(unique ? seats == 1 : seats is 2 or 3, $"full room respects the {job} limit");
        }
        var styles = new[] { (ChefStyle)UiProbe.Style, Last(4).Style, Last(15).Style };
        Require(Last(4).Job == Job.Chef && Last(15).Job == Job.Chef &&
            styles.OrderBy(style => style).SequenceEqual(new[] { ChefStyle.Listen, ChefStyle.Scarecrow, ChefStyle.Hunt }),
            "three chefs cover all three styles");

        foreach (ulong id in Net.ConnectedClientsIds.Where(id => id > 1).ToArray())
            Net.Disconnect(id);
        Game.RatControllers.RemoveAll(rat => rat.OwnerClientId != 1);
        Game.ChefControllers.RemoveAll(chef => chef.OwnerClientId != 0);
        EnterLobby(422);
        StartRound(423);
        Require(Last(1).Phase == Phase.Match && Last(1).Job is Job.Scout or Job.Glider,
            "single rat has no swap target and gets another role");
        UnityEngine.Random.PickLast = false;
    }
}
