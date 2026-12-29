using System.Linq;
using RatLab.Advanced;
using UnityEngine;

internal static partial class Scenarios
{
    private static void CheckListenFollow()
    {
        EnterLobby(1799);
        SeatPlayers(11, 11);
        StartRound(1800, new Job[11], ChefStyle.Listen);
        var rats = Game.RatControllers;
        foreach (var rat in rats.Take(10))
            rat.SyncedVelocity.Value = new Vector3(2);
        Request(11, 0);
        Tick(1802);
        Require(Last(Chef).Cue == Cue.Heard && Last(Chef).CueUntil == 1808 &&
            rats.Take(10).All(rat => Last(rat).Cue == Cue.Detected) && Last(rats[10]).Cue == Cue.Quiet,
            "the first strike selects only the ten moving bodies and opens six seconds from resolution");
        foreach (var rat in rats)
            rat.SyncedVelocity.Value = default;
        rats[10].SyncedVelocity.Value = new Vector3(2);
        Scout.EnteredObject = new Component();
        Tick(1807.875f);
        var available = Snapshot(Chef);
        int before = Bus.Sent.Count;
        var cheese = Chef.HoldCheese(3800);
        Request(11, 0);
        cheese.Drop(Chef);
        Request(Fighter.OwnerClientId, 0);
        Require(Bus.Sent.Count == before && Last(Chef).Wait == 18.125f,
            "occupied hands and requests from rats cannot spend the follow-up or extend the cooldown");
        Request(11, 0);
        var warning = Last(Chef);
        Require(warning.Cue == Cue.FollowWindup && warning.Sequence == 2 && Almost((float)(warning.CueUntil - Time.time), .4f) &&
            warning.Cooldown == 31 && warning.Wait == 23.125f && NoMark(warning) && Last(rats[10]).Cue == Cue.None &&
            rats.Take(10).All(rat => Last(rat).Cue == Cue.FollowWindup && Last(rat).CueUntil == warning.CueUntil),
            "a late follow-up warns the original hits for 0.4 seconds and extends the opening 26-second cooldown by five");
        var chefWarning = Snapshot(Chef);
        var guestWarning = Snapshot(Fighter);
        before = Bus.Sent.Count;
        Request(11, 0);
        Require(Bus.Sent.Count == before, "a duplicate during the second warning cannot charge five more seconds");

        // Stop running and swap visibility during the warning. Eligibility is sampled at impact.
        Runner.CharacterController.transform.position = new Vector3(50, 1, 2);
        Fighter.CharacterController.transform.position = new Vector3(60, 2, 3);
        Scout.CharacterController.transform.position = new Vector3(70, 3, 4);
        Scout.EnteredObject = null;
        rats[3].caged = true;
        rats[4].Grab(Chef);
        rats[5].EnteredObject = new Component();
        rats[6].Teleport = new Component();
        rats[7].RatStateVar.Value = RatController.RatState.Dead;
        rats[8].RatStateVar.Value = RatController.RatState.Stunned;
        rats[9].NetworkObjectId += 1000;
        Tick(1808.25f);
        Require(Last(Chef).Cue == Cue.FollowWindup && Last(Fighter).Cue == Cue.FollowWindup &&
            Effects(before, EffectKind.Echo).Length == 0, "crossing the six-second deadline cannot shorten the pending warning");
        Tick(1808.3125f);
        var hit = Last(Chef);
        var echoes = Effects(before, EffectKind.Echo);
        Require(hit.Cue == Cue.Rooted && hit.Cooldown == 31 && hit.Sequence == 2 && hit.CueUntil == Time.time + 1.5d &&
            hit.X == 50 && hit.Y == 1 && hit.Z == 2 &&
            echoes.Length == 2 && echoes.All(e => e.Id == 11 && e.Cast.Start == hit.CueUntil) &&
            echoes.Any(e => e.Cast.Actor == Fighter.NetworkObjectId && e.Cast.X == 60 && e.Cast.Y == 2 && e.Cast.Z == 3) &&
            echoes.Any(e => e.Cast.Actor == Scout.NetworkObjectId && e.Cast.X == 70 && e.Cast.Y == 3 && e.Cast.Z == 4),
            "the listening chef alone receives all three fresh positions, including stationary rats and a rat now out of hiding");
        Require(rats.Take(3).All(rat => Last(rat).Cue == Cue.Rooted && Almost((float)(Last(rat).CueUntil - Time.time), .6f)) &&
            rats.Skip(3).Take(6).All(rat => Last(rat).Cue == Cue.Quiet) &&
            Last(rats[9]).Cue == Cue.None && Last(rats[10]).Cue == Cue.None && rats.All(rat => NoMark(Last(rat))),
            "caged, held, hidden, teleporting, dead, stunned, replacement and previously quiet rats avoid the root");
        var guestRoot = Snapshot(Fighter);
        rats[4].pickup.DropRatServerRpc(new(rats[4]), new(Chef));
        Runner.CharacterController.transform.position = new Vector3(100);
        before = Bus.Sent.Count;
        Request(11, 0);
        Require(Bus.Sent.Count == before, "a second hit never opens a third strike");
        Tick(1809);
        Require(Last(Fighter).Cue != Cue.Rooted && Last(Chef).X == 50 && Last(Chef).CueUntil == hit.CueUntil &&
            Effects(before, EffectKind.Echo).Length == 0, "the root ends before the stationary second marker expires");
        Tick(1810);
        Require(Last(Chef).Cue == Cue.None && NoMark(Last(Chef)), "the second marker expires after 1.5 seconds");
        Tick(1830.875f);
        before = Bus.Sent.Count;
        Request(11, 0);
        Require(Bus.Sent.Count == before && Last(Chef).Wait == .125f, "the extended cooldown cannot end early");
        Tick(1831);
        Request(11, 0);
        Require(Last(Chef).Cue == Cue.Windup && Last(Chef).Wait == 26 && Last(Chef).Cooldown == 26,
            "a new first strike is available exactly 31 seconds after the original input and uses the base cooldown");

        CheckGuestFollow(available, chefWarning);
        CheckGuestRoot(guestWarning, guestRoot);
        CheckFollowLimits();
        CheckListenMarkerSettings();
        CheckRootedSkills();
    }

    private static void CheckGuestFollow(byte[] available, byte[] warning)
    {
        Time.time = 1807.875f;
        AsGuest(Chef, messages =>
        {
            var food = Chef.HoldCheese(3801);
            InputController.instance.sprint = true;
            Tick(1807.875f);
            DropAsGuest(food, Chef);
            Require(messages.Sent.Count == 0, "a guest cannot request a follow-up while holding an item");
            InputController.instance.sprint = true;
            Tick(1807.9375f);
            var request = messages.Sent.Single();
            Require(request.Id == 0 && request.Bytes.SequenceEqual(System.BitConverter.GetBytes(_epoch).Concat(new byte[] { 0 })),
                "a guest's Shift uses the original action packet during the follow-up window");
            messages.Inject(0, warning);
            InputController.instance.sprint = true;
            Tick(1807.9375f);
            Require(messages.Sent.Count == 1, "Shift cannot restart an active follow-up warning");
            messages.Inject(0, available);
            InputController.instance.sprint = true;
            Tick(1808);
            Require(messages.Sent.Count == 1, "a stale hit frame cannot authorize a guest follow-up at the deadline");
        }, available);
    }

    private static void CheckGuestRoot(byte[] warning, byte[] rooted)
    {
        Time.time = 1807.875f;
        var direction = InputController.instance.Move;
        InputController.instance.Move = new Vector3(1);
        AsGuest(Fighter, messages =>
        {
            Fighter.Velocity = new Vector3(.25f);
            Fighter.PhysicsTick();
            Require(Fighter.MoveDuringStep.x == 1 && Fighter.CharacterController.AppliedStep.x == .25f,
                "the guest can still move throughout the warning");
            Tick(1808.3125f);
            messages.Inject(Scout.OwnerClientId, rooted);
            Fighter.PhysicsTick();
            Require(Fighter.MoveDuringStep.x == 1, "another guest cannot impose a root");
            Fighter.TapJump();
            messages.Inject(0, rooted);
            Fighter.Velocity = new Vector3(.25f, 0, -.25f);
            Fighter.PhysicsTick();
            Require(Fighter.MoveDuringStep == Vector3.zero && Fighter.CharacterController.AppliedStep == Vector3.zero &&
                Fighter.NativeJumps == 0 && Fighter.CanControlCharacter(),
                "the host root clears buffered jumps and horizontal motion without blocking camera or interaction controls");
            Fighter.PossibleInteractables.Add(Game.RatCage.CageDoorInteractable);
            Fighter.Interact();
            Fighter.PossibleInteractables.Clear();
            Require(Fighter.ProcessedTargets == 1, "rooted rats can still interact outside the physics step");
            Fighter.Airborne(.4f, -.1f);
            Fighter.PhysicsTick();
            Require(Fighter.CharacterController.AppliedStep.y < -.1f && Fighter.MoveDuringStep == Vector3.zero,
                "native gravity continues during a root");
            Fighter.IsGroundedOrClimbing = true;
            // Replay a wildcard snapshot whose borrowed skill ends before the server's root deadline.
            byte[] switching = (byte[])rooted.Clone();
            System.BitConverter.GetBytes((int)Job.Scout).CopyTo(switching, sizeof(uint) + 20);
            System.BitConverter.GetBytes(1808.5d).CopyTo(switching, sizeof(uint) + 137);
            messages.Inject(0, switching);
            Tick(1808.5f);
            Fighter.Velocity = new Vector3(.5f);
            Fighter.PhysicsTick();
            Draw();
            Require(Decode<Frame>(UiProbe.LocalFrame).Job == Job.None && Fighter.MoveDuringStep == Vector3.zero &&
                Fighter.CharacterController.AppliedStep.x == 0, "a delayed wildcard rotation cannot release the rooted body");
            Tick(1808.9f);
            Fighter.PhysicsTick();
            Require(Fighter.MoveDuringStep == Vector3.zero, "the last physics step before 0.6 seconds remains rooted");
            Fighter.TapJump();
            Fighter.ReleaseJump();
            Fighter.Update();
            Tick(1808.9375f);
            messages.Inject(0, rooted);
            Fighter.Velocity = new Vector3(.25f, .125f);
            Fighter.PhysicsTick();
            Require(Fighter.ControlDuringUpdate && Fighter.MoveDuringStep.x == 1 && Fighter.NativeJumps == 0 &&
                Fighter.CharacterController.AppliedStep == new Vector3(.25f, .125f),
                "a delayed frame cannot prolong the root or replay either jump edge buffered just before expiry");
            Fighter.TapJump();
            Fighter.Update();
            Fighter.PhysicsTick();
            Require(Fighter.NativeJumps == 1, "fresh jump input works immediately after expiry");
        }, warning);
        InputController.instance.Move = direction;
    }

    private static void CheckFollowLimits()
    {
        EnterLobby(1850);
        SeatPlayers(4, 4);
        StartRound(1851, new Job[4], ChefStyle.Listen);
        Request(4, 0);
        Tick(1853);
        int before = Bus.Sent.Count;
        Request(4, 0);
        Require(Bus.Sent.Count == before && Last(Chef).Cue == Cue.Miss && Last(Chef).Wait == 28,
            "a miss cannot be followed up or charged extra");
        StartRound(1854, new Job[4], ChefStyle.Listen);
        Runner.SyncedVelocity.Value = new Vector3(1);
        Request(4, 0);
        Tick(1856);
        Tick(1862);
        before = Bus.Sent.Count;
        Request(4, 0);
        Require(Bus.Sent.Count == before && Last(Chef).Cue == Cue.None && Last(Chef).Wait == 22,
            "a remote request at exactly six seconds is too late and leaves the first cooldown unchanged");

        EnterLobby(1863);
        SeatPlayers(4, 0);
        StartRound(1864, new Job[4], ChefStyle.Listen);
        Runner.SyncedVelocity.Value = new Vector3(1);
        InputController.instance.sprint = true;
        Tick(1864.125f);
        Tick(1866.125f);
        Runner.EnteredObject = new Component();
        InputController.instance.sprint = true;
        Tick(1866.25f);
        Require(Last(Chef).Cue == Cue.FollowWindup && Last(Chef).Wait == 32.875f,
            "local Shift starts the follow-up even if every detected rat is now hidden");
        Tick(1866.6875f);
        Require(Last(Chef).Cue == Cue.Miss && NoMark(Last(Chef)) && Last(Chef).Wait == 32.4375f && Last(Chef).Cooldown == 35 &&
            Game.RatControllers.All(rat => Last(rat).Cue != Cue.Rooted),
            "an empty second scan still costs five seconds and reveals no location");
    }

    private static void CheckListenMarkerSettings()
    {
        foreach (int tenths in new[] { 5, 100 })
        {
            EnterLobby(Time.time + 1);
            SeatPlayers(4, 4);
            Skill(nameof(Tuning.EchoTenths)).Value = tenths;
            float start = Time.time + 1;
            StartRound(start, new Job[4], ChefStyle.Listen);
            Skill(nameof(Tuning.EchoTenths)).Value = 15;
            Runner.SyncedVelocity.Value = Fighter.SyncedVelocity.Value = new Vector3(2);
            int before = Bus.Sent.Count;
            Request(4, 0);
            Tick(start + 2);
            Require(Last(Chef).CueUntil == start + 8 && Last(Fighter).CueUntil == start + 8 &&
                Effects(before, EffectKind.Echo).Single().Cast.Start == Time.time + tenths / 10d,
                "neither the shortest nor the longest custom marker changes the six-second follow-up window");
            Request(4, 0);
            Tick(start + 2.5f);
            Require(Last(Chef).CueUntil == Time.time + tenths / 10d &&
                Almost((float)(Last(Fighter).CueUntil - Time.time), .6f),
                "the second reveal uses the opening marker setting independently of the 0.6-second root");
            StartRound(Time.time + .125f, new Job[4], ChefStyle.Listen);
            Require(Last(Chef).Wait == 0 && Last(Chef).Cooldown == 30 && Last(Chef).Cue == Cue.None &&
                Last(Fighter).Cue == Cue.None, "a new round clears the prior root, second marker and extended cooldown");
        }
    }

    private static void CheckRootedSkills()
    {
        var input = InputController.instance;
        var direction = input.Move;
        input.Move = new Vector3(1);
        var jump = input.PlayerInput.actions["Jump"];
        foreach (var job in new[] { Job.Trickster, Job.Fighter, Job.Glider })
        {
            EnterLobby(Time.time + 1);
            SeatPlayers(4, 4);
            StartRound(Time.time + 1, new[] { job, Job.None, Job.None, Job.None }, ChefStyle.Listen);
            Runner.SyncedVelocity.Value = new Vector3(2);
            Request(4, 0);
            Tick(Time.time + 2);
            if (job != Job.Glider)
                Runner.TauntServerRpc();
            Request(4, 0);
            Tick(Time.time + .5f);
            var frame = Last(Runner);
            Require(frame.Cue == Cue.Rooted && (job == Job.Glider || frame.BoostUntil > Time.time),
                $"the second strike overlaps the active {job} ability");
            Runner.Velocity = new Vector3(.2f);
            Runner.IsSprinting = true;
            Runner.SprintAmountVar.Value = .5f;
            if (job == Job.Glider)
            {
                jump.Held = true;
                Runner.Airborne(.4f, -.1f);
            }
            Runner.PhysicsTick();
            Draw();
            var step = Runner.CharacterController.AppliedStep;
            Require(step.x == 0 && step.z == 0 && Runner.MoveDuringStep == Vector3.zero,
                $"{job} cannot restore forward thrust during a root");
            if (job == Job.Fighter)
                Require(Runner.SprintAmountVar.Value == .5f, "rooting a sprinting fighter preserves the active stamina benefit");
            if (job == Job.Glider)
                Require(!UiProbe.Gliding && step.y < -.1f, "a rooted glider holding jump still falls under normal gravity");
            jump.Held = false;
        }
        input.Move = direction;
    }
}
