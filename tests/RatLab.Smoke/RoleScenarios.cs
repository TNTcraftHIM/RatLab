using System;
using System.Linq;
using RatLab.Advanced;
using UnityEngine;

internal static partial class Scenarios
{
    private static bool Almost(float value, float expected) => Math.Abs(value - expected) < .00001f;

    private static void StartAs(float time, Job job)
    {
        EnterLobby(time - .25f, job);
        Game.StartRound();
        GameCanvas.instance.CurrentScreen = new GameScreen();
        Tick(time);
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
        Scout.TauntServerRpc();
        Require(Last(2).BoostUntil == 55, "other scout can activate independently");
        Tick(52.5f);
        Runner.TauntServerRpc();
        Draw();
        Require(UiProbe.BoostUntil <= Time.time && Almost(UiProbe.Energy, 2.5f) && UiProbe.Wait > 0,
            "scout can stop without losing the full reserve");
        Require(Last(2).BoostUntil == 55, "stopping does not cancel another scout");
        Runner.PhysicsTick();
        Require(Almost(Runner.SprintAmountVar.Value, .316f), "normal sprint cost resumes");
        InputController.instance.sprintHeld = false;
        Tick(55.1f);
        Require(Last(2).Energy == 0 && Last(2).BoostUntil <= Time.time && Last(2).Wait > 0,
            "second scout times out without retoggling");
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
        Request(1, (byte)Job.Shaman);
        Request(2, (byte)Job.Glider);
        Request(3, (byte)Job.Medium);
        Game.StartRound();
        GameCanvas.instance.CurrentScreen = new GameScreen();
        Tick(58);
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
        Require(Last(1).Wait == 40 && Last(1).StormUntil > Time.time,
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
        Game.CurrentGameState.Value = GameState.InLobby;
        GameCanvas.instance.CurrentScreen = new LobbySettingsScreen();
        Tick(300);
        Draw("随机均分职业");
        var rats = new[] { 1UL, 2UL, 3UL, 5UL, 6UL, 7UL, 8UL }.Select(id => new RatController(id)).ToArray();
        Game.RatControllers.AddRange(rats);
        foreach (var rat in rats)
        {
            rat.CharacterController.transform.position = new Vector3(6);
            Request(rat.OwnerClientId, (byte)(rat.OwnerClientId < 3 ? Job.Fighter :
                rat.OwnerClientId < 6 ? Job.Trickster : rat.OwnerClientId < 8 ? Job.Shaman : Job.Swapper));
        }
        Request(4, (byte)Job.Scout);
        Game.StartRound();
        GameCanvas.instance.CurrentScreen = new GameScreen();
        Tick(300.3f);
        var secondChef = Game.ChefControllers.Single(c => c.OwnerClientId == 0);
        rats[0].Grab(Chef);
        Struggle(rats[0], 301);
        Require(!rats[0].IsHeldByChef && Last(1).Wait == 60, "first escape");
        rats[2].TauntServerRpc();
        rats[3].TauntServerRpc();
        Require(Last(3).BoostUntil > 301 && Last(5).BoostUntil > 301, "simultaneous personal sprints");
        rats[4].TauntServerRpc();
        Require(Last(6).Wait == 40 && Last(7).Wait == 40, "one shared weather cooldown");
        UiProbe.AllowSceneEffect = false;
        rats[6].TauntServerRpc();
        Require(Last(8).Job == Job.Swapper && Last(8).Wait == 0, "rejected swap keeps the skill ready");
        Tick(302);
        UiProbe.AllowSceneEffect = true;
        rats[6].TauntServerRpc();
        Require(UiProbe.Swaps == 2 && Last(8).Wait > 0, "swap starts cooldown on success");

        Tick(303);
        rats[1].Grab(Chef);
        Tick(304);
        rats[1].TauntServerRpc();
        Require(rats[1].IsHeldByChef && Last(2).EscapeLock == 7 && Last(2).Wait == 0,
            "same chef resists repeated escape without spending a personal cooldown");
        rats[1].pickup.DropRatServerRpc(new(rats[1]), new(Chef));
        rats[1].Grab(secondChef);
        Struggle(rats[1], 305);
        Require(!rats[1].IsHeldByChef && Last(2).Wait == 60, "second chef does not inherit immunity");
        Tick(311);
        Require(Last(4).EscapeLock == 0, "chef immunity ends after ten seconds");
        Tick(341);
        rats[5].TauntServerRpc();
        Require(Last(6).StormUntil == 345, "the next shaman can call another storm");
        rats[0].Grab(Chef);
        Tick(360);
        rats[0].TauntServerRpc();
        Require(rats[0].IsHeldByChef, "one second left on escape cooldown");
        Struggle(rats[0], 361.6f);
        Require(!rats[0].IsHeldByChef && Last(1).Wait == 60, "same fighter can escape again after sixty seconds");
        Tick(366);
        UiProbe.AllowSceneEffect = false;
        rats[1].TauntServerRpc();
        Require(Last(2).Wait == 0, "failed interception starts no cooldown");
        Tick(367);
        UiProbe.AllowSceneEffect = true;
        rats[1].TauntServerRpc();
        Require(Last(2).Wait == 30 && UiProbe.Intercepts == 2, "free fighter intercept has a 30 second cooldown");
        rats[1].Grab(secondChef);
        Tick(369);
        rats[1].TauntServerRpc();
        Require(Last(2).Wait == 28 && Last(2).Struggle == 0 && rats[1].IsHeldByChef,
            "successful interception blocks escape on the same clock");
        rats[1].pickup.DropRatServerRpc(new(rats[1]), new(secondChef));
    }

    private static void CheckFullDeck()
    {
        Game.CurrentGameState.Value = GameState.InLobby;
        GameCanvas.instance.CurrentScreen = new LobbySettingsScreen();
        for (ulong id = 5; id <= 8; id++)
        {
            Net.ConnectedClients.Add(id, new object());
            Game.RatControllers.Add(new RatController(id));
        }
        Tick(210);
        for (ulong id = 1; id <= 8; id++)
            Request(id, (byte)Job.Fighter);
        Game.StartRound();
        GameCanvas.instance.CurrentScreen = new GameScreen();
        Tick(211);
        var roles = Game.RatControllers.Select(r => Last(r.OwnerClientId).Job).ToArray();
        Require(roles.Length == 7 && roles.Distinct().Count() == 7 && roles.All(Roster.Selectable),
            "balanced deck contains seven distinct rat roles even with identical preferences");
        Require(Last(4).Job == Job.Chef && Last(4).Wait == 0 && Last(4).BreathWait == 0,
            "chefs excluded from the deck, new round restores resources");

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
}
