using System.Linq;
using RatLab.Advanced;
using UnityEngine;

internal static partial class Scenarios
{
    private static void StartListenRound(float start, Job[] jobs) =>
        StartRound(start, jobs, ChefStyle.Listen);

    private static void CheckListenFollow()
    {
        EnterLobby(1799);
        SeatPlayers(11, 11);
        StartListenRound(1800, new Job[11]);
        Require(Last(Chef).Tuning.WarningTenths == 5 && Last(Runner).Tuning.ListenScanTenths == 25 &&
            Last(Fighter).Tuning.ListenRootTenths == 12,
            "the default round warns for 0.5 seconds, listens for 2.5 and roots for 1.2");
        var rats = Game.RatControllers;
        foreach (var rat in rats)
            rat.SyncedVelocity.Value = new Vector3(2);
        int first = Bus.Sent.Count;
        Request(11, 0);
        Tick(1800.4375f);
        Require(Last(Chef).Cue == Cue.Windup && Last(Chef).CueUntil == 1800.5 &&
            rats.All(rat => Last(rat).Cue == Cue.Windup) && Effects(first, EffectKind.Echo).Length == 0,
            "movement throughout the default warning reveals nobody");

        Runner.CharacterController.transform.position = new Vector3(20, 3, 4);
        Fighter.IsGroundedVar.Value = false;
        Scout.EnteredObject = new RatEnterable();
        rats[10].SyncedVelocity.Value = default;
        Tick(1800.5f);
        var firstHit = Snapshot(Chef);
        var opening = Effects(first, EffectKind.Echo);
        Require(Last(Chef).Cue == Cue.Heard && Last(Chef).Sequence == 1 && Last(Chef).CueUntil == 1809 &&
            NoMark(Last(Chef)) && Last(Runner).Cue == Cue.Detected && Last(Runner).CueUntil == 1809 &&
            Last(Fighter).Cue == Cue.Listening && Last(Scout).Cue == Cue.Listening && Last(rats[10]).Cue == Cue.Listening &&
            Last(rats[10]).CueUntil == 1803,
            "the first footstep enables a follow-up while the original scan continues for unheard rats");
        Require(opening.Length == 8 && opening.All(e => e.Id == 11 && e.Cast.Start == 1802) &&
            opening.Any(e => e.Cast.Actor == Runner.NetworkObjectId && e.Cast.X == 20 && e.Cast.Y == 3 && e.Cast.Z == 4),
            "the chef gets each first position immediately with its own marker deadline");
        int before = Bus.Sent.Count;
        Runner.CharacterController.transform.position = new Vector3(25);
        Fighter.IsGroundedVar.Value = true;
        Fighter.SyncedVelocity.Value = new Vector3(0, 0, -.125f);
        Tick(1800.625f);
        var landing = Effects(before, EffectKind.Echo).Single();
        Require(landing.Id == 11 && landing.Cast.Actor == Fighter.NetworkObjectId && landing.Cast.Start == 1802.125 &&
            Last(Fighter).Cue == Cue.Detected, "a slow step on landing is heard without refreshing earlier positions");
        foreach (var rat in rats)
            rat.SyncedVelocity.Value = default;
        Scout.EnteredObject = null;
        Scout.SyncedVelocity.Value = new Vector3(1);
        Tick(1802.9375f);
        Require(Last(Scout).Cue == Cue.Detected && Last(Scout).CueUntil == 1809 &&
            Effects(first, EffectKind.Echo).Single(e => e.Cast.Actor == Scout.NetworkObjectId).Cast.Start == 1804.4375,
            "a warned rat can still be heard after leaving cover just before the scan ends");
        Scout.SyncedVelocity.Value = default;
        rats[10].SyncedVelocity.Value = new Vector3(2);
        Tick(1803);
        var marks = Effects(first, EffectKind.Echo);
        Require(Last(Chef).Cue == Cue.Heard && Last(Chef).CueUntil == 1809 && NoMark(Last(Chef)) &&
            rats.Take(10).All(rat => Last(rat).Cue == Cue.Detected && Last(rat).CueUntil == 1809) &&
            Last(rats[10]).Cue == Cue.Quiet && rats.All(rat => NoMark(Last(rat))) &&
            marks.Length == 10 && marks.All(e => e.Id == 11) &&
            rats.Take(10).All(rat => marks.Any(e => e.Cast.Actor == rat.NetworkObjectId)),
            "stopping preserves one hit per rat, movement at the cutoff is too late and the chef gets six seconds");
        Scout.EnteredObject = new RatEnterable();
        Tick(1808.875f);
        var available = Snapshot(Chef);
        before = Bus.Sent.Count;
        var cheese = Chef.HoldCheese(3800);
        Request(11, 0);
        cheese.Drop(Chef);
        Request(Fighter.OwnerClientId, 0);
        Require(Bus.Sent.Count == before && Last(Chef).Wait == 17.125f,
            "occupied hands and requests from rats cannot spend the follow-up or extend the cooldown");
        Request(11, 0);
        var warning = Last(Chef);
        Require(warning.Cue == Cue.FollowWindup && warning.Sequence == 2 && Almost((float)(warning.CueUntil - Time.time), .4f) &&
            warning.Cooldown == 31 && warning.Wait == 22.125f && NoMark(warning) && Last(rats[10]).Cue == Cue.None &&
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
        rats[5].EnteredObject = new RatEnterable();
        rats[6].Teleport = new Component();
        rats[7].RatStateVar.Value = RatController.RatState.Dead;
        rats[8].RatStateVar.Value = RatController.RatState.Stunned;
        rats[9].NetworkObjectId += 1000;
        Tick(1809.25f);
        Require(Last(Chef).Cue == Cue.FollowWindup && Last(Fighter).Cue == Cue.FollowWindup &&
            Effects(before, EffectKind.Echo).Length == 0, "crossing the six-second deadline cannot shorten the pending warning");
        Tick(1809.3125f);
        var hit = Last(Chef);
        var echoes = Effects(before, EffectKind.Echo);
        Require(hit.Cue == Cue.Rooted && hit.Cooldown == 31 && hit.Sequence == 2 && hit.CueUntil == Time.time + 1.5d &&
            hit.X == 50 && hit.Y == 1 && hit.Z == 2 &&
            echoes.Length == 2 && echoes.All(e => e.Id == 11 && e.Cast.Start == hit.CueUntil) &&
            echoes.Any(e => e.Cast.Actor == Fighter.NetworkObjectId && e.Cast.X == 60 && e.Cast.Y == 2 && e.Cast.Z == 3) &&
            echoes.Any(e => e.Cast.Actor == Scout.NetworkObjectId && e.Cast.X == 70 && e.Cast.Y == 3 && e.Cast.Z == 4),
            "the listening chef alone receives all three fresh positions, including stationary rats and a rat now out of hiding");
        Require(rats.Take(3).All(rat => Last(rat).Cue == Cue.Rooted && Almost((float)(Last(rat).CueUntil - Time.time), 1.2f)) &&
            rats.Skip(3).Take(6).All(rat => Last(rat).Cue == Cue.Quiet) &&
            Last(rats[9]).Cue == Cue.None && Last(rats[10]).Cue == Cue.None && rats.All(rat => NoMark(Last(rat))),
            "caged, held, hidden, teleporting, dead, stunned, replacement and previously quiet rats avoid the root");
        var guestRoot = Snapshot(Fighter);
        rats[4].pickup.DropRatServerRpc(new(rats[4]), new(Chef));
        Runner.CharacterController.transform.position = new Vector3(100);
        before = Bus.Sent.Count;
        Request(11, 0);
        Require(Bus.Sent.Count == before, "a second hit never opens a third strike");
        Tick(1810);
        Require(Last(Fighter).Cue == Cue.Rooted && Last(Fighter).CueUntil == Decode<Frame>(guestRoot).CueUntil,
            "the root survives the old 0.6-second cutoff without resetting its deadline");
        Tick(1810.5625f);
        Require(Last(Fighter).Cue != Cue.Rooted && Last(Chef).X == 50 && Last(Chef).CueUntil == hit.CueUntil &&
            Effects(before, EffectKind.Echo).Length == 0, "the root ends before the stationary second marker expires");
        Tick(1811);
        Require(Last(Chef).Cue == Cue.None && NoMark(Last(Chef)), "the second marker expires after 1.5 seconds");
        Tick(1830.875f);
        before = Bus.Sent.Count;
        Request(11, 0);
        Require(Bus.Sent.Count == before && Last(Chef).Wait == .125f, "the extended cooldown cannot end early");
        Tick(1831);
        Request(11, 0);
        Require(Last(Chef).Cue == Cue.Windup && Last(Chef).Wait == 26 && Last(Chef).Cooldown == 26,
            "a new first strike is available exactly 31 seconds after the original input and uses the base cooldown");

        CheckGuestFollow(firstHit, available, chefWarning);
        CheckGuestRoot(guestWarning, guestRoot);
        CheckImmediateFollow();
        CheckListenCancellation();
        CheckListenSwitch();
        CheckFollowLimits();
        CheckListenMarkerSettings();
        CheckListenSettings();
        CheckRootedSkills();
    }

    private static void CheckImmediateFollow()
    {
        EnterLobby(1832);
        SeatPlayers(3, 3);
        StartListenRound(1833, new Job[3]);
        Request(3, 0);
        Tick(1833.5f);
        var quiet = Snapshot(Chef);
        int sent = Bus.Sent.Count;
        Request(3, 0);
        Require(Last(Chef) is { Cue: Cue.Listening, Sequence: 1, CueUntil: 1836 } && Bus.Sent.Count == sent,
            "a scan without a footstep cannot spend a follow-up");
        Runner.SyncedVelocity.Value = new Vector3(1);
        Tick(1833.625f);
        Require(Last(Chef) is { Cue: Cue.Heard, Sequence: 1, CueUntil: 1842 } && Last(Runner).Cue == Cue.Detected &&
            Last(Fighter).Cue == Cue.Listening && Effects(sent, EffectKind.Echo).Single().Cast.Actor == Runner.NetworkObjectId,
            "a later first hit unlocks the same deadline without waiting for the end of the scan");
        Runner.SyncedVelocity.Value = default;
        Fighter.SyncedVelocity.Value = new Vector3(1);
        Request(3, 0);
        Require(Last(Chef) is { Cue: Cue.FollowWindup, Sequence: 2, Cooldown: 35, Wait: 34.375f } &&
            Last(Runner).Cue == Cue.FollowWindup && Last(Fighter).Cue == Cue.None && Last(Scout).Cue == Cue.None,
            "an immediate second strike warns only rats heard before the press");
        Tick(1833.875f);
        Tick(1834.0625f);
        Require(Last(Chef).Cue == Cue.Rooted && Last(Runner).Cue == Cue.Rooted && Last(Fighter).Cue == Cue.None &&
            Effects(sent, EffectKind.Echo).Length == 1 && Last(Chef).Wait == 33.9375f,
            "a mouse moving during the second warning cannot join the frozen list or create an extra marker");
        Time.time = 1833.5f;
        AsGuest(Chef, messages =>
        {
            PressShift();
            Require(messages.Sent.Count == 0, "a guest cannot request another strike before the first hit");
        }, quiet);

        EnterLobby(1835);
        SeatPlayers(2, 0);
        StartListenRound(1836, new Job[2]);
        PressShift();
        Runner.SyncedVelocity.Value = new Vector3(1);
        InputController.instance.sprint = true;
        Tick(1836.5f);
        Require(Last(Chef) is { Cue: Cue.Heard, Sequence: 1, Wait: 29.5f },
            "a local press before the first sample cannot queue an automatic follow-up");
        PressShift();
        Require(Last(Chef) is { Cue: Cue.FollowWindup, Sequence: 2, Wait: 34.5f } &&
            Last(Runner).Cue == Cue.FollowWindup && Last(Fighter).Cue == Cue.None,
            "a fresh local press after the first hit immediately closes the scan");
    }

    private static void CheckGuestFollow(byte[] firstHit, byte[] available, byte[] warning)
    {
        Time.time = 1800.5f;
        AsGuest(Chef, messages =>
        {
            InputController.instance.sprint = true;
            Tick(1800.625f);
            var action = System.BitConverter.GetBytes(_epoch).Concat(new byte[] { 0 }).ToArray();
            Require(messages.Sent.Count == 1 && messages.Sent[0].Id == 0 && messages.Sent[0].Bytes.SequenceEqual(action) &&
                Decode<Frame>(UiProbe.LocalFrame).Cue == Cue.Heard,
                "a guest can send the normal Shift request as soon as the first hit arrives");
            Time.time = 1808.875f;
            messages.Inject(0, available);
            var food = Chef.HoldCheese(3801);
            InputController.instance.sprint = true;
            Tick(1808.875f);
            DropAsGuest(food, Chef);
            Require(messages.Sent.Count == 1, "a guest cannot request a follow-up while holding an item");
            InputController.instance.sprint = true;
            Tick(1808.9375f);
            var request = messages.Sent.Last();
            Require(messages.Sent.Count == 2 && request.Id == 0 && request.Bytes.SequenceEqual(action),
                "a guest's Shift uses the original action packet during the follow-up window");
            messages.Inject(0, warning);
            InputController.instance.sprint = true;
            Tick(1808.9375f);
            Require(messages.Sent.Count == 2, "Shift cannot restart an active follow-up warning");
            messages.Inject(0, available);
            InputController.instance.sprint = true;
            Tick(1809);
            Require(messages.Sent.Count == 2, "a stale hit frame cannot authorize a guest follow-up at the deadline");
        }, firstHit);
    }

    private static void CheckGuestRoot(byte[] warning, byte[] rooted)
    {
        Time.time = 1808.875f;
        var direction = InputController.instance.Move;
        InputController.instance.Move = new Vector3(1);
        AsGuest(Fighter, messages =>
        {
            Fighter.Velocity = new Vector3(.25f);
            Fighter.PhysicsTick();
            Require(Fighter.MoveDuringStep.x == 1 && Fighter.CharacterController.AppliedStep.x == .25f,
                "the guest can still move throughout the warning");
            Tick(1809.3125f);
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
            System.BitConverter.GetBytes(1809.5d).CopyTo(switching, sizeof(uint) + 137);
            messages.Inject(0, switching);
            Tick(1809.5f);
            Fighter.Velocity = new Vector3(.5f);
            Fighter.PhysicsTick();
            Draw();
            Require(Decode<Frame>(UiProbe.LocalFrame).Job == Job.None && Fighter.MoveDuringStep == Vector3.zero &&
                Fighter.CharacterController.AppliedStep.x == 0, "a delayed wildcard rotation cannot release the rooted body");
            Tick(1810.5f);
            Fighter.PhysicsTick();
            Require(Fighter.MoveDuringStep == Vector3.zero, "the last physics step before 1.2 seconds remains rooted");
            Fighter.TapJump();
            Fighter.ReleaseJump();
            Fighter.Update();
            Tick(1810.515625f);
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

    private static void CheckListenCancellation()
    {
        EnterLobby(1839);
        SeatPlayers(4, 4);
        StartListenRound(1839.5f, new Job[4]);
        int before = Bus.Sent.Count;
        Request(4, 0);
        Runner.SyncedVelocity.Value = new Vector3(1);
        Tick(1842.75f);
        Require(Effects(before, EffectKind.Echo).Length == 0 && Last(Chef).Cue == Cue.Miss &&
            Last(Chef).CueUntil == 1844, "a host tick skipping the entire scan cannot sample motion after it");

        StartListenRound(1843, new Job[4]);
        before = Bus.Sent.Count;
        Request(4, 0);
        Fighter.ControllingClientIdVar.Value = 999;
        Runner.SyncedVelocity.Value = Fighter.SyncedVelocity.Value = new Vector3(2);
        Scout.SyncedVelocity.Value = new Vector3(.04f);
        Tick(1843.5f);
        Require(Effects(before, EffectKind.Echo).Single().Cast.Actor == Runner.NetworkObjectId &&
            Last(Runner).Cue == Cue.Detected, "a parked body and small idle jitter add no marks");
        Game.ChefControllers[0] = new ChefController
        {
            OwnerClientId = 4,
            ControllingClientIdVar = new(4),
            NetworkObjectId = Chef.NetworkObjectId + 1,
            IsOwner = false
        };
        Other.SyncedVelocity.Value = new Vector3(1);
        Tick(1844);
        Tick(1845);
        Require(Effects(before, EffectKind.Echo).Length == 1 && Last(Runner).Cue == Cue.None && Last(Chef).Cue == Cue.None,
            "replacing the chef during a scan ends the first hit and suppresses later positions");
        before = Bus.Sent.Count;
        Request(4, 0);
        Require(Bus.Sent.Count == before && Last(Chef).Wait == 28,
            "the same connection on a new chef retains the cooldown without inheriting a follow-up");
    }

    private static void CheckListenSwitch()
    {
        EnterLobby(1845.5f);
        SeatPlayers(4, 4);
        var styles = JobDraw.Styles.ToDictionary(style => style, style => StyleOption(style).Value);
        foreach (var style in styles.Keys)
            StyleOption(style).Value = style == ChefStyle.Listen;
        OpenWithSkills(() => StartRound(1846), (nameof(Tuning.WarningTenths), 18));
        Request(4, 0);
        StyleOption(ChefStyle.Listen).Value = false;
        Runner.SyncedVelocity.Value = new Vector3(1);
        Tick(1846.5f);
        Require(Last(Chef).Tuning.WarningTenths == 18 && Last(Runner).Cue == Cue.Windup &&
            Almost((float)(Last(Runner).CueUntil - 1846), 1.8f),
            "the host's saved 1.8-second warning remains in force after the lobby setting changes");
        Tick(1848);
        Require(Last(Chef).Cue == Cue.Heard && Last(Runner).Cue == Cue.Detected,
            "disabling the only style in settings does not interrupt an active scan");
        StartRound(1848.25f);
        int before = Bus.Sent.Count;
        Tick(1849.5f);
        int sent = Bus.Sent.Count;
        Request(4, 0);
        Require(Bus.Sent.Count == sent && Last(Chef).Tuning.WarningTenths == 5 && Last(Chef).Style == ChefStyle.None &&
            Last(Chef).Cue == Cue.None && Last(Chef).Wait == 0 &&
            Last(Runner).Cue == Cue.None && Effects(before, EffectKind.Echo).Length == 0,
            "a restart with listening disabled clears the scan and rejects the old follow-up");
        foreach (var pair in styles)
            StyleOption(pair.Key).Value = pair.Value;
    }

    private static void CheckFollowLimits()
    {
        EnterLobby(1850);
        SeatPlayers(4, 4);
        StartListenRound(1851, new Job[4]);
        Runner.caged = true;
        int before = Bus.Sent.Count;
        Request(4, 0);
        Runner.caged = false;
        Runner.SyncedVelocity.Value = Fighter.SyncedVelocity.Value = Scout.SyncedVelocity.Value = new Vector3(2);
        Fighter.EnteredObject = new RatEnterable();
        Scout.IsGroundedVar.Value = false;
        Other.SyncedVelocity.Value = new Vector3(0, 5);
        Tick(1851.5f);
        Tick(1853.875f);
        Tick(1854);
        Require(Effects(before, EffectKind.Echo).Length == 0 && Last(Runner).Cue == Cue.None &&
            Game.RatControllers.Skip(1).All(rat => Last(rat).Cue == Cue.Quiet),
            "an unwarned release, hiding, airborne travel and vertical velocity cannot produce first hits");
        before = Bus.Sent.Count;
        Request(4, 0);
        Require(Bus.Sent.Count == before && Last(Chef).Cue == Cue.Miss && Last(Chef).Wait == 27,
            "a miss cannot be followed up or charged extra");
        SeatPlayers(4, 4);
        StartListenRound(1854.5f, new Job[4]);
        Runner.SyncedVelocity.Value = new Vector3(1);
        Request(4, 0);
        Tick(1855);
        Tick(1857.5f);
        Require(Last(Chef).Cue == Cue.Heard && Last(Chef).CueUntil == 1863.5,
            "a detected rat keeps its follow-up deadline through the end of the scan");
        Tick(1863.5f);
        before = Bus.Sent.Count;
        Request(4, 0);
        Require(Bus.Sent.Count == before && Last(Chef).Cue == Cue.None && Last(Chef).Wait == 21,
            "a remote request at exactly six seconds is too late and leaves the first cooldown unchanged");

        EnterLobby(1863.75f);
        SeatPlayers(4, 0);
        StartListenRound(1864, new Job[4]);
        Runner.SyncedVelocity.Value = new Vector3(1);
        InputController.instance.sprint = true;
        Tick(1864.125f);
        Tick(1864.625f);
        Tick(1867.125f);
        Runner.EnteredObject = new RatEnterable();
        InputController.instance.sprint = true;
        Tick(1867.25f);
        Require(Last(Chef).Cue == Cue.FollowWindup && Last(Chef).Wait == 31.875f,
            "local Shift starts the follow-up even if every detected rat is now hidden");
        Tick(1867.6875f);
        Require(Last(Chef).Cue == Cue.Miss && NoMark(Last(Chef)) && Last(Chef).Wait == 31.4375f && Last(Chef).Cooldown == 35 &&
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
            StartListenRound(start, new Job[4]);
            Skill(nameof(Tuning.EchoTenths)).Value = 15;
            Runner.SyncedVelocity.Value = Fighter.SyncedVelocity.Value = new Vector3(2);
            int before = Bus.Sent.Count;
            Request(4, 0);
            Tick(start + .5f);
            Tick(start + 3);
            var echoes = Effects(before, EffectKind.Echo);
            Require(Last(Chef).CueUntil == start + 9 && Last(Fighter).CueUntil == start + 9 &&
                echoes.Length == 2 && echoes.All(e => e.Cast.Start == start + .5 + tenths / 10d),
                "neither the shortest nor the longest custom marker changes the six-second follow-up window");
            Request(4, 0);
            Tick(start + 3.5f);
            Require(Last(Chef).CueUntil == Time.time + tenths / 10d &&
                Almost((float)(Last(Fighter).CueUntil - Time.time), 1.2f),
                "the second reveal uses the opening marker setting independently of the 1.2-second root");
            if (tenths == 5)
            {
                Tick(start + 4);
                Require(Last(Chef).Cue == Cue.None && NoMark(Last(Chef)) && Last(Fighter).Cue == Cue.Rooted &&
                    Last(Fighter).CueUntil > Time.time, "a half-second marker expires before the rat's 1.2-second root");
            }
            StartRound(Time.time + .0625f, new Job[4], ChefStyle.Listen);
            Require(Last(Chef).Wait == 0 && Last(Chef).Cooldown == 30 && Last(Chef).Cue == Cue.None &&
                Last(Fighter).Cue == Cue.None, "a new round clears the prior root, second marker and extended cooldown");
        }
    }

    private static void CheckListenSettings()
    {
        // Pre-v34 values stay playable until the host chooses to reset them.
        EnterLobby(Time.time + 1);
        SeatPlayers(4, 4);
        float start = Time.time + 1;
        OpenWithSkills(() => StartListenRound(start, new Job[4]),
            (nameof(Tuning.ListenScanTenths), 15), (nameof(Tuning.ListenRootTenths), 6));
        Runner.SyncedVelocity.Value = new Vector3(2);
        Request(4, 0);
        Tick(start + .5f);
        Require(Last(Chef).Cue == Cue.Heard && Last(Chef).CueUntil == start + 8 && Last(Runner).CueUntil == start + 8 &&
            Last(Fighter).CueUntil == start + 2,
            "the saved 1.5-second scan keeps its own follow-up deadline");
        Tick(start + 2);
        Request(4, 0);
        Tick(start + 2.5f);
        Require(Last(Runner).Cue == Cue.Rooted && Almost((float)(Last(Runner).CueUntil - Time.time), .6f),
            "a saved 0.6-second root stays in force after restoring the lobby defaults");

        EnterLobby(Time.time + 1);
        SeatPlayers(4, 4);
        start = Time.time + 1;
        OpenWithSkills(() => StartListenRound(start, new Job[4]),
            (nameof(Tuning.ChefCd), 5), (nameof(Tuning.ListenScanTenths), 40), (nameof(Tuning.ListenFollow), 1),
            (nameof(Tuning.ListenCastTenths), 20), (nameof(Tuning.ListenRootTenths), 30), (nameof(Tuning.ListenExtraCd), 0));
        Runner.SyncedVelocity.Value = new Vector3(2);
        Request(4, 0);
        Tick(start + .5f);
        Require(Last(Chef).Cue == Cue.Heard && Last(Chef).CueUntil == start + 5.5 && Last(Fighter).CueUntil == start + 4.5 &&
            Last(Runner).Cue == Cue.Detected && Last(Runner).CueUntil == start + 5.5,
            "a four-second scan leaves a one-second follow-up window");
        Tick(start + 4.5f);
        Request(4, 0);
        Require(Last(Chef).Cue == Cue.FollowWindup && Last(Chef).CueUntil == start + 6.5 && Last(Chef).Cooldown == 5,
            "a two-second second warning can outlast the base cooldown without an extra charge");
        Tick(start + 6.5f);
        Require(Last(Runner).Cue == Cue.Rooted && Last(Runner).CueUntil == start + 9.5 && Last(Chef).Wait == 3,
            "the remaining wait protects the whole three-second root even with a short primary cooldown");
        int sent = Bus.Sent.Count;
        Request(4, 0);
        Require(Bus.Sent.Count == sent, "an immediate new strike cannot erase the active root");
        Tick(start + 9.4375f);
        Request(4, 0);
        Require(Last(Runner).Cue == Cue.Rooted && Last(Chef).Wait == .0625f,
            "a new first strike still waits after the second marker disappears");
        Tick(start + 9.5f);
        Request(4, 0);
        Require(Last(Chef).Cue == Cue.Windup && Last(Chef).Wait == 5 && Last(Runner).Cue == Cue.Windup,
            "the chef can start a new five-second cycle at the exact root deadline");

        EnterLobby(Time.time + 1);
        SeatPlayers(4, 4);
        start = Time.time + 1;
        OpenWithSkills(() => StartListenRound(start, new Job[4]),
            (nameof(Tuning.ListenScanTenths), 5), (nameof(Tuning.ListenFollow), 15),
            (nameof(Tuning.ListenCastTenths), 2), (nameof(Tuning.ListenRootTenths), 1), (nameof(Tuning.ListenExtraCd), 30));
        Runner.SyncedVelocity.Value = new Vector3(2);
        Request(4, 0);
        Tick(start + .5f);
        Tick(start + 1);
        Require(Last(Chef).Cue == Cue.Heard && Last(Chef).CueUntil == start + 16,
            "a half-second scan can preserve the original target for fifteen seconds");
        Tick(start + 15.875f);
        Request(4, 0);
        Tick(start + 16.0625f);
        Require(Last(Chef).Cue == Cue.FollowWindup && Last(Chef).Cooldown == 60 &&
            Almost((float)(Last(Chef).CueUntil - start), 16.075f),
            "the shortest second warning and longest surcharge both apply to a late follow-up");
        Tick(start + 16.125f);
        Require(Last(Chef).Wait == 43.875f && Last(Runner).Cue == Cue.Rooted &&
            Almost((float)(Last(Runner).CueUntil - Time.time), .1f),
            "the short root starts at actual impact and the cooldown remains anchored to the first input");
    }

    private static void CheckRootedSkills()
    {
        var input = InputController.instance;
        var direction = input.Move;
        bool allowEffects = UiProbe.AllowSceneEffect;
        UiProbe.AllowSceneEffect = true;
        input.Move = new Vector3(1);
        var jump = input.PlayerInput.actions["Jump"];
        foreach (var job in new[] { Job.Trickster, Job.Fighter, Job.Glider })
        {
            EnterLobby(Time.time + 1);
            SeatPlayers(4, 4);
            StartListenRound(Time.time + 1, new[] { job, Job.None, Job.None, Job.None });
            Runner.SyncedVelocity.Value = new Vector3(2);
            Request(4, 0);
            Tick(Time.time + .5f);
            Tick(Time.time + 2.5f);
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
        UiProbe.AllowSceneEffect = allowEffects;
    }
}
