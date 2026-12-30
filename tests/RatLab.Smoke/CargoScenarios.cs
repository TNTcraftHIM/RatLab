using System;
using System.Linq;
using BepInEx.Configuration;
using RatLab.Advanced;
using UnityEngine;

internal static partial class Scenarios
{
    // Use the public lobby manifests and the normal draw. No drill overrides for either new role.
    private static void CheckCargo()
    {
        var roles = JobDraw.Roles.ToDictionary(job => job, job => JobSwitch(job).Value);
        var styles = JobDraw.Styles.ToDictionary(style => style, style => StyleOption(style).Value);
        var slots = (ConfigEntry<int>)_advanced.Config.Items[("Match", "SkillSlots")];
        int oldSlots = slots.Value;
        var contacts = Physics.Pressure;
        var hit = Physics.FirstHit;
        bool pickLast = UnityEngine.Random.PickLast;
        try
        {
            foreach (var style in JobDraw.Styles)
                StyleOption(style).Value = StyleOption(style).DefaultValue;
            foreach (var job in JobDraw.Roles)
                JobSwitch(job).Value = JobSwitch(job).DefaultValue;
            Require(JobDraw.Roles.Count(job => JobSwitch(job).Value) == 11 && !JobSwitch(Job.Packer).Value &&
                JobDraw.Styles.Count(style => StyleOption(style).Value) == 8 && !StyleOption(ChefStyle.Doorman).Value &&
                JobSwitch(Job.Tarot).Value && StyleOption(ChefStyle.Gambler).Value,
                "Tarot and Gambler join the default roster while Packer and Doorman remain opt-in");
            JobSwitch(Job.Tarot).Value = StyleOption(ChefStyle.Gambler).Value = false;
            // Use every eligible rat slot and draw the last chef style so both opt-ins are observable.
            slots.Value = 11;
            SeatPlayers(12, 12);
            UnityEngine.Random.PickLast = true;
            foreach (bool packer in new[] { false, true })
                foreach (bool doorman in new[] { false, true })
                {
                    JobSwitch(Job.Packer).Value = packer;
                    StyleOption(ChefStyle.Doorman).Value = doorman;
                    ReportTaskVersions(RatLab.API.Panel.Version);
                    StartRound(Time.time + 1);
                    var frames = Game.RatControllers.Select(rat => Last(rat)).ToArray();
                    var chef = Last(Chef);
                    Require(frames.Count(frame => frame.Job == Job.None) == (packer ? 1 : 2) &&
                        frames.Count(frame => frame.Job == Job.Packer) == (packer ? 1 : 0) &&
                        JobDraw.CanRepeat(frames.Single(frame => frame.RotationAt > 0).Job) &&
                        chef.Style == (doorman ? ChefStyle.Doorman : ChefStyle.Exile) && chef.Cooldown == (doorman ? 30 : 22),
                        $"the full roster honors independent opt-ins for Packer={packer} and Doorman={doorman}");
                }
            UnityEngine.Random.PickLast = false;

            foreach (var style in JobDraw.Styles)
                StyleOption(style).Value = style == ChefStyle.Doorman;
            foreach (var job in JobDraw.Roles)
                JobSwitch(job).Value = job == Job.Packer;
            slots.Value = 3;
            SeatPlayers(3, 3);
            ReportTaskVersions("0.0.43");
            StartRound(Time.time + 1);
            Require(Last(Chef).Style == ChefStyle.None && Game.RatControllers.All(r => Last(r).Job == Job.None),
                "one older peer excludes both roles from an otherwise eligible draw");
            SeatPlayers(1, 1);
            ReportTaskVersions(RatLab.API.Panel.Version);
            StartRound(Time.time + 1);
            Require(Last(Runner).Job == Job.None && Last(Chef).Style == ChefStyle.Doorman,
                "a lone rat needs a teammate to pack but the chef can still hang a curtain");

            SeatPlayers(3, 3);
            ReportTaskVersions(RatLab.API.Panel.Version);
            StartRound((float)Math.Ceiling(Time.time + 1));
            Require(Last(Runner).Job == Job.Packer && Last(Fighter).Job == Job.None && Last(Chef).Style == ChefStyle.Doorman,
                "the only enabled specialist and chef style reach their owners");
            CheckPacking();
            CheckDoorCurtain();
        }
        finally
        {
            Physics.Pressure = contacts;
            Physics.FirstHit = hit;
            UnityEngine.Random.PickLast = pickLast;
            slots.Value = oldSlots;
            foreach (var pair in roles)
                JobSwitch(pair.Key).Value = pair.Value;
            foreach (var pair in styles)
                StyleOption(pair.Key).Value = pair.Value;
            EnterLobby(Time.time + 1);
        }
    }

    private static void CheckPacking()
    {
        void Refused(string reason)
        {
            // Round filters duplicate taunts in one frame, including rejected attempts.
            Tick(Time.time + .25f);
            int sent = Bus.Sent.Count;
            Runner.TauntServerRpc();
            Require(Bus.Sent.Count == sent && Last(Runner).Wait == 0 && Last(Chef).PackUntil == 0, reason);
        }
        Refused("empty hands cannot spend the packing cooldown");
        var cigarette = PickFood(Runner, 9200, -.1f);
        Refused("an edible with no positive food value cannot be packed");
        cigarette.PickupInteractable.Drop(Runner);
        var meal = PickFood(Runner, 9201, .25f, instant: false);
        meal.StartInteract(Runner);
        Refused("a meal being eaten cannot start packing");
        meal.StopInteract(Runner);
        meal.PickupInteractable.OwnerClientId = Fighter.OwnerClientId;
        Refused("an incomplete ownership transfer cannot start packing");
        meal.PickupInteractable.OwnerClientId = Runner.OwnerClientId;
        meal.IsPoisonedVar.Value = true;
        float start = Time.time + .25f;
        Tick(start);
        Runner.TauntServerRpc();
        var chef = Snapshot(Chef);
        Require(Last(Runner) is { Wait: 30, Cooldown: 30, BoostUntil: 0 } && Last(Runner).PackUntil == start + 6 &&
            Last(Fighter).PackUntil == start + 6 && Last(Fighter).Wait == 0 && Last(Chef).PackUntil == start + 6 &&
            BitConverter.ToDouble(chef, 388) == start + 6 && UiProbe.PackUntil == 0 &&
            meal.PickupInteractable.HeldBy == Runner && meal.IsPoisonedVar.Value && meal.Meals == 0,
            "a positive meal opens a shared six-second window without consuming food or drawing a parcel for the rat");
        Tick(start + 1);
        int before = Bus.Sent.Count;
        Runner.TauntServerRpc();
        Require(Bus.Sent.Count == before && Last(Runner).Wait == 29 && Last(Chef).PackUntil == start + 6,
            "pressing again cannot extend packing");
        meal.PickupInteractable.Drop(Runner);
        var sign = CarryForMove(Runner, 9202, sign: true);
        Tick(start + 5.5f);
        Require(Last(Chef).PackUntil == start + 6 && sign.HeldBy == Runner, "changing cargo keeps the original deadline");
        Tick(start + 6);
        Require(Last(Chef).PackUntil == 0 && Last(Runner).Wait == 24, "the parcel window closes on time during cooldown");
        Tick(start + 30);
        Runner.TauntServerRpc();
        Require(Last(Chef).PackUntil == start + 36 && sign.HeldBy == Runner, "the reserved sign can be packed at cooldown expiry");
        sign.Drop(Runner);
        var ring = new RingInteractable { NetworkObjectId = 9203 };
        ring.PickupServerRpc(new(Runner), Runner.OwnerClientId);
        Tick(start + 60);
        Runner.TauntServerRpc();
        Require(Last(Chef).PackUntil == start + 66 && ring.HeldBy == Runner && ring.Drops == 0,
            "the native ring stays in the rat's mouth during packing");
        AsGuest(Chef, messages => Require(UiProbe.PackUntil == start + 66,
            "the chef's copy passes the same server deadline to the package renderer"));
    }

    private static void CheckDoorCurtain()
    {
        // Inject existing hinge contacts and actor positions. The host computes the aim, crossing and occupancy.
        var east = new BigRotatingDoorInteractable(2, -4.6f);
        var north = new BigRotatingDoorInteractable(-2.4f, 3);
        Physics.Pressure = new[] { new Collider { Parent = east }, new Collider { Parent = north } };
        Physics.FirstHit = null;
        SeatPlayers(3, 3);
        ReportTaskVersions(RatLab.API.Panel.Version);
        StartRound((float)Math.Ceiling(Time.time + 1));
        float start = Time.time;
        Chef.CharacterController.WorldExtents = new Vector3(.4f, 1.18f, .4f);
        Chef.CharacterController.transform.position = new Vector3(0, 0, -4);
        AimAt(new Vector3(2, 1.6f, -4));
        int sent = Bus.Sent.Count;
        var food = Chef.HoldCheese(9210);
        Request(3, 0);
        food.Drop(Chef);
        Physics.FirstHit = new Collider();
        Request(3, 0);
        Physics.FirstHit = null;
        Require(Bus.Sent.Count == sent && Last(Chef).Wait == 0 && Last(Runner).CurtainDoor == 0 && Last(Chef).PackUntil == 0,
            "occupied hands and an obstructed aim do not start a curtain or revive last round's parcels");
        var runner = Runner.CharacterController.transform;
        runner.position = new Vector3(1.5f, 0, -4);
        Request(3, 0);
        var raised = Snapshot(Chef);
        Require(Last(Chef) is { CurtainDoor: 1, Wait: 30, Cooldown: 30 } && Last(Runner).CurtainUntil == start + 8 &&
            UiProbe.CurtainDoor == 1 && BitConverter.ToDouble(raised, 396) == start + 8 && raised[404] == 1,
            "the host validates a remote chef's east door and sends an eight-second window to both sides");
        runner.position = new Vector3(2, 0, -4);
        Tick(start + .5f);
        Require(Last(Chef).CurtainDoor == 1, "a rat still in the opening cannot lower the curtain");
        runner.position = new Vector3(2.5f, 0, -4);
        Tick(start + 1);
        Require(Last(Chef).CurtainDoor == 3 && Last(Fighter).CurtainUntil == start + 3 &&
            Last(Runner).CurtainDoor == 3 && UiProbe.CurtainUntil == start + 3 && !east.IsOpenVar.Value,
            "a complete passage lowers the curtain behind the rat for two seconds without moving the door");
        var lowered = Snapshot(Chef);
        Tick(start + 3);
        Require(Last(Chef) is { CurtainDoor: 0, CurtainUntil: 0, Wait: 27 } && Last(Runner).CurtainDoor == 0,
            "the door clears at the deadline while the chef's cooldown continues");
        var cleared = Snapshot(Chef);
        AsGuest(Chef, messages =>
        {
            Require(UiProbe.CurtainDoor == 1 && UiProbe.CurtainUntil == start + 8,
                "the Doorman receives the raised east curtain");
            Chef.NetworkManager.ServerTime.Offset = -2;
            messages.Inject(0, lowered);
            Draw();
            Require(UiProbe.CurtainDoor == 3 && UiProbe.CurtainUntil == start + 3,
                "the chef receives the same lower command as the rat");
            Chef.NetworkManager.ServerTime.Offset = 0;
            messages.Inject(0, cleared);
            Draw();
            Require(UiProbe.CurtainDoor == 0 && UiProbe.CurtainUntil == 0, "a clear frame retires the curtain on the guest");
        }, raised, messages =>
        {
            // Corrupt only one field of an otherwise valid Doorman frame.
            Chef.NetworkManager.ServerTime.Offset = -3;
            foreach (double until in new[] { 0, -1, double.NaN, double.PositiveInfinity })
            {
                var bad = (byte[])raised.Clone();
                BitConverter.GetBytes(until).CopyTo(bad, 396);
                messages.Inject(0, bad);
                Draw();
                Require(UiProbe.LocalFrame == null, "an active curtain requires a finite positive deadline");
            }
            foreach (byte door in new byte[] { 0, 5 })
            {
                var bad = (byte[])raised.Clone();
                bad[404] = door;
                messages.Inject(0, bad);
                Draw();
                Require(UiProbe.LocalFrame == null, "a curtain deadline requires one of the four active states");
            }
        });

        SeatPlayers(3, 0);
        ReportTaskVersions(RatLab.API.Panel.Version);
        StartRound(Time.time + 1);
        Chef.CharacterController.WorldExtents = new Vector3(.4f, 1.18f, .4f);
        var cook = Chef.CharacterController.transform;
        cook.position = new Vector3(-3, 0, 2);
        AimAt(new Vector3(-3, 1.6f, 3));
        PressShift();
        Require(Last(Runner).CurtainDoor == 2, "the local chef's sprint binding arms the north door");
        cook.position = new Vector3(-3, 0, 3);
        Tick(Time.time + .5f);
        cook.position = new Vector3(-3, 0, 4);
        Tick(Time.time + .5f);
        Require(Last(Chef).CurtainDoor == 4 && Last(Runner).CurtainDoor == 4 && !north.IsOpenVar.Value,
            "the chef can trigger the same closure as a rat when crossing north");
        Tick(Time.time + 29);
        AimAt(new Vector3(-3, 1.6f, 3));
        PressShift();
        Require(Last(Chef).CurtainDoor == 2, "the Doorman can arm the same door from the other side at cooldown expiry");
        cook.position = new Vector3(-3, 0, 3);
        Tick(Time.time + .5f);
        cook.position = new Vector3(-3, 0, 2);
        Runner.CharacterController.transform.position = new Vector3(-3, 0, 3);
        Tick(Time.time + .5f);
        Require(Last(Runner) is { CurtainDoor: 0, CurtainUntil: 0 } && Last(Chef).Wait == 29,
            "a second body in the opening cancels the first crossing without refunding the cooldown");
        Runner.CharacterController.transform.position = new Vector3(-3, 0, 2.5f);
        Tick(Time.time + .5f);
        Require(Last(Runner).CurtainDoor == 0, "leaving the occupied doorway cannot lower the cancelled curtain later");
    }
}
