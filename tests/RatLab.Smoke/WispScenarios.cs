using System.Linq;
using BepInEx.Configuration;
using RatLab.Advanced;
using UnityEngine;

internal static partial class Scenarios
{
    private static void CheckWisp()
    {
        EnterLobby(Time.time + 1);
        SeatPlayers(3, 0);
        StartRound(Time.time + 1, new[] { Job.Wisp, Job.Puppeteer, Job.None }, ChefStyle.Listen);
        var identity = Runner.NetworkObjectId + 1;
        Require(Last(Chef).WispActorPlusOne == identity && Last(Runner).Job == Job.Wisp &&
            Game.RatControllers.All(rat => Last(rat).WispActorPlusOne == 0),
            "only the chef receives the Wisp body, never a rat or the Wisp itself");

        void Visible(float opacity, string reason)
        {
            Draw();
            Require(Almost(UiProbe.WispOpacity, opacity) &&
                (opacity == 1 || UiProbe.WispChef == Chef && UiProbe.WispRat == Runner), reason);
        }
        Runner.Velocity = new Vector3(20);
        Visible(.1f, "the chef uses synchronized movement instead of a remote body's local velocity");
        Runner.SyncedVelocity.Value = new Vector3(.45f, -.6f);
        Visible(.55f, "vertical movement contributes to the Wisp's speed");
        Runner.SyncedVelocity.Value = new Vector3(0, 0, -1.5f);
        Visible(1, "the Wisp is fully visible at the speed threshold");
        Runner.SyncedVelocity.Value = Vector3.zero;
        var food = new PickUpInteractable();
        food.PickupServerRpc(new(Runner), Runner.OwnerClientId);
        Visible(.1f, "a carrying Wisp still fades");
        int sent = Bus.Sent.Count;
        Runner.TauntServerRpc();
        Require(Bus.Sent.Count == sent && Last(Runner).Wait == 0 && Last(Runner).Cooldown == 0 &&
            Last(Runner).Energy == 0 && Runner.HungerAmountVar.Value == 1 &&
            Runner.HeldObject == food && food.HeldBy == Runner && food.Drops == 0,
            "an unheld Wisp's native taunt cannot cast, spend or drop the carried item");
        food.DropServerRpc(new(Runner));
        Runner.caged = true;
        Visible(1, "cage entry restores opacity before the next broadcast");
        Runner.caged = false;
        Runner.Teleport = new Component();
        Visible(1, "a Wisp in a pipe is visible");
        Runner.Teleport = null;
        Runner.EnteredObject = new Component();
        Visible(1, "inside an object the original appearance takes over");
        Runner.EnteredObject = null;
        Runner.RatStateVar.Value = RatController.RatState.Stunned;
        Visible(1, "a stunned Wisp is visible");
        Runner.RatStateVar.Value = RatController.RatState.Dead;
        Visible(1, "a dead Wisp is visible");
        Runner.RatStateVar.Value = RatController.RatState.Normal;
        Visible(.1f, "normal movement rules resume after recovery");
        Runner.Grab(Chef);
        Visible(1, "a capture immediately reveals the Wisp");
        Tick(Time.time + .125f);
        Runner.TauntServerRpc();
        Require(Last(Runner).Struggle == 1 && Last(Runner).Wait == 0 &&
            Last(Chef).WispActorPlusOne == identity, "a held Wisp can struggle while keeping its identity");
        Runner.pickup.DropRatServerRpc(new(Runner), new(Chef));
        Visible(.1f, "a release can restore the fade between two broadcasts");

        Scout.CharacterController.transform.position = new Vector3(5);
        Tick(Time.time + .125f);
        Fighter.TauntServerRpc();
        Require(Last(Chef).PuppetShell == Runner.NetworkObjectId, "the puppeteer has worn the Wisp");
        Visible(1, "a puppet shell cannot lend the Wisp fade to another rat");
        Tick(Time.time + .125f);
        Fighter.TauntServerRpc();
        Visible(.1f, "unpairing restores the Wisp's own appearance");
        Runner.ControllingClientIdVar.Value = 999;
        Tick(Time.time + .5f);
        Require(Last(Chef).WispActorPlusOne == 0 && !UiProbe.WispRat, "a parked body leaves the chef frame");
        var previous = Runner;
        Game.RatControllers[0] = new RatController(previous.OwnerClientId) { NetworkObjectId = 730 };
        Tick(Time.time + .5f);
        Require(Last(Chef).WispActorPlusOne == 731 && UiProbe.WispRat == Runner && previous != Runner,
            "the next owner frame points to the replacement body only");

        ShepherdRound(2, localChef: true, first: Job.Wisp);
        Require(Last(Chef).WispActorPlusOne != 0, "the shepherd initially sees the Wisp");
        Recruit(Runner);
        Require(Last(Chef).WispActorPlusOne == 0 && !UiProbe.WispRat, "recruitment withdraws the Wisp identity");
        CheckGuestWisp();
        CheckWispRotation();
    }

    private static void CheckGuestWisp()
    {
        EnterLobby(Time.time + 1);
        SeatPlayers(2, 2);
        Runner.NetworkObjectId = 0;
        var breath = (ConfigEntry<bool>)_advanced.Config.Items[("Chef", "Breath")];
        bool enabled = breath.Value;
        breath.Value = true;
        StartRound(Time.time + 1, new[] { Job.Wisp, Job.None }, ChefStyle.Listen);
        breath.Value = enabled;
        Require(Last(Runner).Job == Job.Wisp && !UiProbe.WispRat && Last(Chef).WispActorPlusOne == 1,
            "network body zero is distinct from an absent Wisp");
        Chef.MovementStateVar.Value = ChefMovementState.Prone;
        Tick(Time.time + .125f);
        Tick(Time.time + .625f);
        var chefFrame = Snapshot(Chef);
        var hiding = Decode<Frame>(chefFrame);
        Require(hiding.HiddenUntil > Time.time && hiding.HiddenActor == Chef.NetworkObjectId &&
            hiding.WispActorPlusOne == 1 && Last(Runner).HiddenUntil == 0 && Last(Runner).WispActorPlusOne == 0,
            "breath still identifies the chef independently of the Wisp in the same private frame");
        Runner.SyncedVelocity.Value = new Vector3(.75f);
        Request(Chef.OwnerClientId, 0);
        Tick((float)Last(Chef).CueUntil + .125f);
        var heard = Snapshot(Chef);
        Require(Last(Chef).HiddenUntil == 0 && Last(Chef).WispActorPlusOne == 1 &&
            Last(Chef).Cue == Cue.Heard && Last(Runner).Cue == Cue.Detected,
            "a partially transparent Wisp remains detectable by the chef's first strike");
        Runner.SyncedVelocity.Value = Vector3.zero;
        AsGuest(Chef, messages =>
        {
            Require(UiProbe.WispRat == Runner && UiProbe.WispChef == Chef && Almost(UiProbe.WispOpacity, .1f),
                "a guest chef can resolve a host rat without the host's connection table");
            Runner.ControllingClientIdVar.Value = 999;
            Draw();
            Require(UiProbe.WispOpacity == 1, "a guest restores the parked body before a replacement frame");
            Runner.ControllingClientIdVar.Value = Runner.OwnerClientId;
            Runner.IsSpawned = false;
            Draw();
            Require(!UiProbe.WispRat, "a retained frame cannot fade a despawned rat");
            Runner.IsSpawned = true;
            GameCamera.instance.InFreeModeOrEndOfGame = true;
            Draw();
            Require(!UiProbe.WispRat, "a free camera does not inherit the chef's effect");
            GameCamera.instance.InFreeModeOrEndOfGame = false;
            Draw();
            Require(UiProbe.WispRat == Runner, "returning to the chef restores the effect");
            int resets = UiProbe.WispResets;
            Tick(Time.time + 1.75f);
            Draw();
            Require(UiProbe.WispResets > resets && !UiProbe.WispRat && UiProbe.WispOpacity == 1,
                "an expired guest frame resets the view even while the native actors remain");
            messages.Inject(0, heard);
            Draw();
            Require(UiProbe.WispRat == Runner && messages.Sent.Count == 0,
                "fresh frames restore the fade without a skill request");
        }, chefFrame);
        Require(!UiProbe.WispRat && UiProbe.WispOpacity == 1, "changing the network manager releases the old Wisp");
    }

    private static void CheckWispRotation()
    {
        EnterLobby(Time.time + 1);
        SeatPlayers(1, 0);
        var slots = (ConfigEntry<int>)_advanced.Config.Items[("Match", "SkillSlots")];
        int original = slots.Value;
        var saved = JobDraw.Roles.ToDictionary(job => job, job => JobSwitch(job).Value);
        foreach (var job in saved.Keys)
            JobSwitch(job).Value = job is Job.Wildcard or Job.Wisp;
        slots.Value = 1;
        StartRound(Time.time + 1);
        slots.Value = original;
        foreach (var pair in saved)
            JobSwitch(pair.Key).Value = pair.Value;
        var first = Last(Runner);
        Require(first.Job == Job.Wisp && first.RotationAt > Time.time &&
            Last(Chef).WispActorPlusOne == Runner.NetworkObjectId + 1 && UiProbe.WispRat == Runner,
            "a wildcard borrowing the only eligible skill is the current Wisp");
        int resets = UiProbe.WispResets;
        Tick((float)first.RotationAt);
        Require(UiProbe.WispResets > resets && !UiProbe.WispRat,
            "rotation releases faded materials before a same-frame decoy can copy them");
        Require(Last(Runner).Job == Job.None && Last(Chef).WispActorPlusOne == 0 && !UiProbe.WispRat,
            "the wildcard's empty turn withdraws the chef view at the cutoff");
        Tick((float)Last(Runner).RotationAt);
        Require(Last(Runner).Job == Job.Wisp && Last(Chef).WispActorPlusOne != 0 && UiProbe.WispRat == Runner,
            "the next Wisp turn restores the private identity");
        EnterLobby(Time.time + 1);
        Require(!UiProbe.WispRat && UiProbe.WispOpacity == 1, "the lobby has no leftover Wisp");
    }
}
