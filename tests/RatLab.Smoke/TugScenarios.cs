using System.Linq;
using System.Reflection;
using RatLab.Advanced;
using RatLab.API;
using Unity.Netcode;
using UnityEngine;

internal static partial class Scenarios
{
    private static readonly Job[] TugDrill = { Job.Trickster, Job.Fighter, Job.Scout, Job.Shaman };

    private static void StartHeldTug()
    {
        Tick(Time.time + .25f);
        Fighter.Grab(Chef);
        Fighter.PressTaunt();
        Require(Last(Fighter).Struggle == 1 && Fighter.HeldByVar.Subscribers == 1,
            "the first held press attaches exactly one server-side listener to this grip");
    }

    private static void CheckTug()
    {
        EnterLobby(Time.time + 1);
        SeatPlayers(3, 3);
        StartRound(Time.time + 1, new Job[3], ChefStyle.Listen);
        float refresh = Time.time + .4f;
        Runner.Grab(Chef);
        int before = Bus.Sent.Count;
        Runner.PressTaunt();
        Runner.TauntClientRpc();
        Require(Last(Runner).Struggle == 1 && Bus.Sent.Count == before && Runner.IsHeldByChef,
            "the host's first press and native RPC echo start one pair without any remote traffic");
        Tick(Time.time + .125f);
        float first = Time.time;
        Runner.PressTaunt();
        var tug = Effects(before, EffectKind.Tug).Single();
        var viewer = Snapshot(Chef);
        Require(Bus.Sent.Count == before + 1 && tug.Id == Chef.OwnerClientId && tug.Cast.Actor == Runner.NetworkObjectId &&
            tug.Cast.Start == first && tug.Cast.X is -1 or 1 && tug.Cast.Y == 0 && tug.Cast.Z == 0 && tug.Cast.Yaw == 0 &&
            Last(Runner).Struggle == 0 && Last(Runner).Wait == 0 && Capture.BlockSecondsLeft(Chef.OwnerClientId) == 0 &&
            Runner.IsHeldByChef && Chef.HeldRat == Runner,
            "a losing second F sends a signed tug only to the holder and leaves the passenger held");
        Tick(first + .0625f);
        Runner.PressTaunt();
        before = Bus.Sent.Count;
        Tick(first + .1875f);
        Runner.PressTaunt();
        Require(Bus.Sent.Count == before && Last(Runner).Struggle == 1,
            "a second press inside the 0.2-second interval is rejected without losing the first");
        Tick(first + .203125f);
        Runner.PressTaunt();
        Require(Effects(before, EffectKind.Tug).Length == 1 && Last(Runner).Struggle == 0 &&
            Runner.pickup.drops == 0 && Chef.HeldRat == Runner, "the next valid press completes the retained pair once");
        before = Bus.Sent.Count;
        Tick(refresh);
        Require(RefreshedAllPeers(before) && Last(Chef).GripLock == 0,
            "private progress and pulls leave the original 0.4-second refresh on time");
        // The next native taunt reaches the host at the deadline, before Update runs.
        Time.time += .4f;
        Time.frameCount++;
        before = Bus.Sent.Count;
        Runner.PressTaunt();
        Require(RefreshedAllPeers(before) && Last(Runner).Struggle == 1,
            "a press at the deadline refreshes everyone immediately with the new progress");
        Tick(Time.time);
        Require(RefreshedAllPeers(before), "the following Update does not repeat that refresh");
        Time.time = first;
        CheckTugOwner(viewer, tug.Bytes, tug.Cast.X);
        CheckRemoteTug();
        CheckTugBalance();
        CheckTugCarryOver();
        CheckFighterProgress();
        CheckFastFighter();
        CheckHostEscapeInput();
        CheckHeldSkills();
        CheckLuckyTug();
    }

    private static void CheckLuckyTug()
    {
        EnterLobby(Time.time + 1);
        SeatPlayers(3, 3);
        StartRound(Time.time + 1, new[] { Job.Scout, Job.Fighter, Job.None }, ChefStyle.Listen);
        var ordinary = Scout;
        ordinary.Grab(Chef);
        var saved = UnityEngine.Random.Pick;
        int draws = 0;
        UnityEngine.Random.Pick = (low, high) =>
        {
            if (low != 0 || high != 1000)
                return null;
            return ++draws == 1 ? 0 : 1;
        };
        try
        {
            ordinary.PressTaunt();
            Require(draws == 0 && Last(ordinary).Struggle == 1, "an unfinished pair never rolls for release");
            Tick(Time.time + .125f);
            int before = Bus.Sent.Count;
            ordinary.PressTaunt();
            Require(draws == 1 && ordinary.IsHeldByChef && Last(ordinary).Struggle == 0 &&
                !Effects(before, EffectKind.LuckyEscape).Any() && Effects(before, EffectKind.Tug).Length == 1,
                "one ordinary tug rolls once, a miss keeps the grip without a success notice");
            Tick(Time.time + .0625f);
            ordinary.PressTaunt();
            Tick(Time.time + .0625f);
            ordinary.PressTaunt();
            Require(draws == 1 && Last(ordinary).Struggle == 1 && ordinary.IsHeldByChef,
                "pressing too soon retains the half-pair without rolling for a release");
            Tick(Time.time + .125f);
            before = Bus.Sent.Count;
            UiProbe.Message = UiProbe.Banner = null;
            ordinary.PressTaunt();
            Require(draws == 2 && Effects(before, EffectKind.Tug).Single().Id == Chef.OwnerClientId &&
                !Chef.HeldRat && !ordinary.IsHeldByChef && ordinary.pickup.drops == 1 && ordinary.HeldByVar.Subscribers == 0 &&
                Last(ordinary).Struggle == 0 && RefreshedAllPeers(before),
                "the next accepted tug rolls once, releases the passenger and immediately refreshes everyone");
            CheckLuckyNotice(before, EffectKind.LuckyEscape, ordinary);
            Require(UiProbe.Message == null && UiProbe.Banner == null,
                "the host sees no private notice when a remote rat breaks free");
            Require(Effects(before, EffectKind.FighterStun).Length == 0 && Last(Chef).EscapeLock == 0 &&
                Last(Chef).GripLock == 0 && Capture.BlockSecondsLeft(Chef.OwnerClientId) == 0,
                "luck does not stun the chef or grant fighter immunity or a grab lock");
            ordinary.Grab(Chef);
            Require(Chef.HeldRat == ordinary, "a lucky drop grants no fighter protection against a fresh pickup");
            before = Bus.Sent.Count;
            ordinary.pickup.DropRatServerRpc(new(ordinary), new(Chef));
            Require(!Effects(before, EffectKind.LuckyEscape).Any(), "a manual release gives no lucky escape notice");

            Runner.Grab(Chef);
            Require(HostTaunt().Struggle == 1, "the host scout starts a new pair");
            before = Bus.Sent.Count;
            var freed = HostTaunt();
            Require(draws == 3 && !Runner.IsHeldByChef && freed is { Struggle: 0, BoostUntil: 0, Energy: 4 },
                "the winning taunt must not start a scan in the host's LateUpdate");
            CheckLuckyNotice(before, EffectKind.LuckyEscape, Runner);
            Require(UiProbe.Banner == "厨师手滑了，快跑！" && UiProbe.BannerWhenFree,
                "the host passenger gets its own escape banner");
            Require(HostTaunt().BoostUntil == Net.ServerTime.Time + 4, "the next F starts the scout's scan");

            Fighter.Grab(Chef);
            before = Bus.Sent.Count;
            EscapeAfterPresses(Fighter, Time.time + 1.25f);
            Require(draws == 3 && Effects(before, EffectKind.FighterStun).Length == 1 && Last(Chef).EscapeLock == 10 &&
                !Effects(before, EffectKind.LuckyEscape).Any(),
                "a ready fighter only uses the configured escape, even with a winning ticket queued");
            Tick(Time.time + 11);
            Fighter.Grab(Chef);
            Fighter.PressTaunt();
            Tick(Time.time + .125f);
            before = Bus.Sent.Count;
            Fighter.PressTaunt();
            Require(draws == 4 && !Fighter.IsHeldByChef && Effects(before, EffectKind.FighterStun).Length == 0 &&
                Last(Chef).EscapeLock == 0, "a cooling fighter can win an ordinary tug without stunning the chef");
            var notice = CheckLuckyNotice(before, EffectKind.LuckyEscape, Fighter);
            Fighter.Grab(Chef);
            Tick(Time.time + .125f);
            Fighter.PressTaunt();
            Require(Last(Fighter) is { Struggle: 1, Wait: 33.75f },
                "a lucky release leaves the original fighter escape cooldown unchanged");
            AsGuest(Fighter, messages =>
            {
                messages.Inject(0, ActionPacket(new Cast { Kind = EffectKind.Swapped, Actor = Scout.NetworkObjectId, Yaw = 1 }));
                Require(UiProbe.BannerUrgent && UiProbe.Banner.Contains("你被抓着"),
                    "a swap into the chef's hands starts an urgent capture warning");
                messages.Inject(0, notice);
                Require(UiProbe.Banner == "厨师手滑了，快跑！" && UiProbe.BannerWhenFree && UiProbe.BannerUrgent,
                    "a lucky escape replaces the urgent swap warning and waits for the local grip to clear");
                Scout.pickup.PickupClientRpc();
                Require(UiProbe.Banner != null, "another rat's pickup preserves the escape notice");
                Fighter.pickup.PickupClientRpc();
                Require(UiProbe.Banner == null, "a fresh pickup cancels the old escape notice");
            });
            AsGuest(Chef, messages =>
            {
                messages.Inject(0, notice);
                Require(UiProbe.Banner == null && UiProbe.Message == null,
                    "a private notice replayed on the former holder stays silent");
            });
            AsGuest(Scout, messages =>
            {
                messages.Inject(0, notice);
                Require(UiProbe.Banner == null && UiProbe.Message == null,
                    "a private notice replayed on an unrelated body stays silent");
            });
            CheckFailedLuckyTug();
        }
        finally
        {
            UnityEngine.Random.Pick = saved;
        }
    }

    private static void CheckFailedLuckyTug()
    {
        // The fixture still draws a winning ticket for every completed ordinary pull.
        EnterLobby(Time.time + 1);
        SeatPlayers(3, 3);
        StartRound(Time.time + 1, new Job[3], ChefStyle.Listen);
        Fighter.Grab(Chef);
        Fighter.PressTaunt();
        Tick(Time.time + .125f);
        int before = Bus.Sent.Count;
        Fighter.pickup.IsSpawned = false;
        Fighter.PressTaunt();
        Fighter.pickup.IsSpawned = true;
        Require(Fighter.IsHeldByChef && Effects(before, EffectKind.Tug).Length == 1 &&
            !Effects(before, EffectKind.LuckyEscape).Any(), "a winning ticket without an actual drop stays silent");

        Tick(Time.time + .125f);
        Fighter.PressTaunt();
        Tick(Time.time + .125f);
        uint previous = _epoch;
        int restarted = -1;
        void Restart(NetworkBehaviourReference from, NetworkBehaviourReference to)
        {
            StartRound(Time.time + 1, new Job[3], ChefStyle.Listen);
            restarted = Bus.Sent.Count;
        }
        Chef.HeldRatVar.OnValueChanged += Restart;
        Fighter.PressTaunt();
        Chef.HeldRatVar.OnValueChanged -= Restart;
        Require(restarted >= 0 && _epoch != previous && !Effects(restarted, EffectKind.LuckyEscape).Any(),
            "restarting inside the native drop never sends the old escape into the next match");
    }

    private static void CheckTugOwner(byte[] viewer, byte[] tug, float side)
    {
        var body = Chef.CharacterController;
        body.SimulateMovement = true;
        body.transform.position = Vector3.zero;
        body.transform.eulerAngles = new Vector3(5, 30, 2);
        float time = Time.time;
        Require(Runner.HeldByVar.Subscribers == 1, "the server tracks the active grip until leaving this match");
        const int listeners = 0;
        AsGuest(Chef, messages =>
        {
            messages.Inject(Fighter.OwnerClientId, tug);
            foreach (var (field, value) in new[] { (nameof(Cast.X), 0f), (nameof(Cast.X), float.NaN), (nameof(Cast.X), 2f),
                (nameof(Cast.Y), 1f), (nameof(Cast.Z), 1f), (nameof(Cast.Yaw), 1f) })
            {
                var invalid = (byte[])tug.Clone();
                System.BitConverter.GetBytes(value).CopyTo(invalid, At<Cast>(field));
                messages.Inject(0, invalid);
            }
            foreach (double stamp in new[] { double.NaN, double.PositiveInfinity, -1, time - .5, time + .5 })
            {
                var invalid = (byte[])tug.Clone();
                System.BitConverter.GetBytes(stamp).CopyTo(invalid, At<Cast>(nameof(Cast.Start)));
                messages.Inject(0, invalid);
            }
            var wrongRat = (byte[])tug.Clone();
            System.BitConverter.GetBytes(Scout.NetworkObjectId).CopyTo(wrongRat, At<Cast>(nameof(Cast.Actor)));
            messages.Inject(0, wrongRat);
            Chef.PhysicsTick();
            Require(body.transform.position == Vector3.zero && body.transform.eulerAngles.y == 30,
                "a peer, invalid impulse or unrelated rat cannot move or turn the holder");
            messages.Inject(0, tug);
            Chef.Velocity = new Vector3(0, .01f, .02f);
            for (int step = 0; step < 5; step++)
            {
                Time.time = time + step * Time.fixedDeltaTime;
                Chef.PhysicsTick();
            }
            Require(body.transform.position.x * side > 0 && Almost(body.transform.position.y, .05f) &&
                body.transform.position.z is > 0 and < .08f && Chef.HeldRat == Runner && Runner.IsHeldByChef &&
                Chef.CanControlCharacter(), "the tug reduces forward travel while leaving vertical motion, input and grip intact");
            Require((body.transform.eulerAngles.y - 30) * side is > 5.3f and < 5.45f && body.transform.eulerAngles.x == 5 &&
                body.transform.eulerAngles.z == 2 && Almost(Chef.Velocity.x, 0) && Almost(Chef.Velocity.z, .02f),
                "the first tenth turns the chef gradually and restores the native velocity after every step");
            body.transform.eulerAngles.y += 13;
            float interrupted = body.transform.eulerAngles.y;
            Runner.pickup.DropRatServerRpc(new(Runner), new(Chef));
            float released = body.transform.position.x;
            Require(!Chef.HeldRat && Runner.HeldByVar.Subscribers == listeners,
                "a normal drop unbinds the old passenger immediately");
            Runner.Grab(Chef);
            messages.Inject(0, tug);
            Time.time += Time.fixedDeltaTime;
            Chef.PhysicsTick();
            Require(Almost(body.transform.position.x, released),
                "a same-frame re-grab and replay cannot revive the interrupted pull");
            for (int step = 0; step < 20; step++)
            {
                Time.time += Time.fixedDeltaTime;
                Chef.PhysicsTick();
            }
            Require(Almost(body.transform.position.x, released) && body.transform.eulerAngles.y == interrupted &&
                Almost(body.AppliedStep.z, .02f), "a drop preserves the angle already reached and restores full forward movement");
        }, viewer);

        Time.time = time;
        Chef.Drag = .8f;
        Chef.Velocity = Vector3.zero;
        body.transform.position = Vector3.zero;
        body.transform.eulerAngles = new Vector3(5, 30, 2);
        float exitHeading = 0;
        AsGuest(Chef, messages =>
        {
            messages.Inject(0, tug);
            for (int step = 0; step < 30; step++)
            {
                Time.time = time + step * Time.fixedDeltaTime;
                if (step == 6)
                    messages.Inject(0, tug);
                Chef.PhysicsTick();
            }
            Require(body.transform.position.x * side is > .378f and < .382f &&
                System.Math.Abs(body.transform.eulerAngles.y - 30 - 10 * side) < .0001f &&
                Almost(Chef.Velocity.x, 0) && Runner.HeldByVar.Subscribers == listeners,
                "one pull moves about 38 centimetres after native drag and leaves ten degrees of turn despite a duplicate");
            var next = (byte[])tug.Clone();
            System.BitConverter.GetBytes((double)Time.time).CopyTo(next, At<Cast>(nameof(Cast.Start)));
            messages.Inject(0, next);
            Chef.Velocity = new Vector3(-.04f * side);
            Chef.PhysicsTick();
            exitHeading = body.transform.eulerAngles.y;
            Require(body.AppliedStep.x * side < 0 && Almost(Chef.Velocity.x, -.032f * side),
                "the chef can steer against a fresh pull and keeps the normal drag-adjusted input");
        }, viewer);
        Require(body.transform.eulerAngles.y == exitHeading && Runner.HeldByVar.Subscribers == listeners,
            "the end of a session removes the active impulse without forcing a turn back");

        // A physical step can run before the next session poll or the native release notification.
        void Interrupt(System.Action<bool> invalidate, string reason)
        {
            Time.time = time;
            body.transform.position = Vector3.zero;
            body.transform.eulerAngles = Vector3.zero;
            Chef.Velocity = Vector3.zero;
            AsGuest(Chef, messages =>
            {
                messages.Inject(0, tug);
                Require(Runner.HeldByVar.Subscribers == listeners + 1, "the guest accepted a fresh tug");
                invalidate(true);
                Chef.PhysicsTick();
                Require(body.transform.position == Vector3.zero && body.transform.eulerAngles.y == 0 &&
                    Runner.HeldByVar.Subscribers == listeners, $"{reason} cancels tug before the next poll");
                invalidate(false);
            }, viewer);
        }
        Interrupt(stop => Game.CurrentGameResult.Value = stop ? GameResult.Over : GameResult.None, "a game result");
        Interrupt(stop => Unity.Netcode.NetworkManager.Singleton.ShutdownInProgress = stop, "network shutdown");
        Interrupt(stop => Runner.IsSpawned = !stop, "passenger despawn");
    }

    private static void CheckRemoteTug()
    {
        EnterLobby(Time.time + 1);
        SeatPlayers(3, 3);
        StartRound(Time.time + 1, new[] { Job.None, Job.Trickster, Job.None }, ChefStyle.Listen);
        ulong id = Fighter.OwnerClientId;
        Fighter.Grab(Chef);
        int before = Bus.Sent.Count;
        Bus.Inject(id, AimedRequest(90));
        Bus.Inject(id, AimedRequest(float.NaN));
        Bus.Inject(id, AimedRequest(90), TestProtocol.PreviousChannel);
        Request(id, 5);
        Request(id, 6);
        Require(Bus.Sent.Count == before && Last(Fighter).Struggle == 0 && Last(Fighter).Wait == 0,
            "a delayed angle, afterlife request or unknown command cannot advance a captive trickster's input");

        void Rejected()
        {
            Tick(Time.time + .0625f);
            int sent = Bus.Sent.Count;
            Fighter.PressTaunt();
            Require(Bus.Sent.Count == sent && Fighter.HeldByVar.Subscribers == 0,
                "a broken grip or invalid body cannot start a tug");
        }
        Chef.IsBotVar.Value = true;
        Rejected();
        Chef.IsBotVar.Value = false;
        Chef.HeldRat = Scout;
        Rejected();
        Chef.HeldRat = Fighter;
        Fighter.RatStateVar.Value = RatController.RatState.Stunned;
        Rejected();
        Fighter.RatStateVar.Value = RatController.RatState.Dead;
        Rejected();
        Fighter.RatStateVar.Value = RatController.RatState.Normal;
        Fighter.ControllingClientIdVar.Value = 999;
        Rejected();
        Fighter.ControllingClientIdVar.Value = id;
        Tick(Time.time + .125f);
        Fighter.PressTaunt();
        var halfway = Snapshot(Fighter);
        Require(Last(Fighter).Struggle == 1 && Last(Fighter).Wait == 0, "a remote trickster uses the native F route while held");
        Fighter.pickup.DropRatServerRpc(new(Fighter), new(Chef));
        Fighter.Grab(Chef);
        Tick(Time.time + .125f);
        Fighter.PressTaunt();
        var fresh = Snapshot(Fighter);
        Tick(Time.time + .125f);
        Bus.Inject(id, AimedRequest(90));
        Fighter.PressTaunt();
        var pull = Effects(before, EffectKind.Tug).Single();
        Require(pull.Id == Chef.OwnerClientId && pull.Cast.Actor == Fighter.NetworkObjectId &&
            Effects(before, EffectKind.Rat).Length == 0 && Last(Fighter).Struggle == 0 && Last(Fighter).Wait == 0,
            "a second taunt completes the pair without spending or casting the decoy");
        var complete = Snapshot(Fighter);
        AsGuest(Fighter, messages =>
        {
            InputController.instance.taunt = true;
            Draw();
            InputController.instance.taunt = false;
            Require(messages.Sent.Count == 0 && Decode<Frame>(UiProbe.LocalFrame).Struggle == 1,
                "the captive guest receives its half-pair but sends no extra angle packet");
            UiProbe.StruggleBarVisible = true;
            Scout.pickup.PickupClientRpc();
            Draw();
            Require(UiProbe.StruggleBarVisible && Decode<Frame>(UiProbe.LocalFrame).Struggle == 1,
                "another rat's pickup leaves this half-pair intact");
            // A drop and re-grab in one network tick can leave both holder references unchanged.
            Fighter.pickup.PickupClientRpc();
            Draw();
            Require(Fighter.IsHeldByChef && !UiProbe.StruggleBarVisible && Decode<Frame>(UiProbe.LocalFrame).Struggle == 0,
                "a new pickup of this passenger clears the guest meter before the next host frame");
            messages.Inject(0, fresh);
            Draw();
            Require(Decode<Frame>(UiProbe.LocalFrame).Struggle == 1, "the next press starts a new pair");
            messages.Inject(0, complete);
            Draw();
            UiProbe.StruggleBarVisible = true; // The full bar can linger for 0.14s after the count returns to zero.
            Fighter.pickup.PickupClientRpc();
            Require(Decode<Frame>(UiProbe.LocalFrame).Struggle == 0 && !UiProbe.StruggleBarVisible && messages.Sent.Count == 0,
                "another pickup also dismisses the completed bar without a guest command");
        }, halfway, messages =>
        {
            foreach (int presses in new[] { -1, 2 })
            {
                var bad = (byte[])halfway.Clone();
                System.BitConverter.GetBytes(presses).CopyTo(bad, At<Frame>(nameof(Frame.Struggle)));
                messages.Inject(0, bad);
                Draw();
                Require(UiProbe.LocalFrame == null, "a non-fighter can only receive zero or one pending press");
            }
        });
    }

    private static void CheckTugBalance()
    {
        foreach (bool right in new[] { false, true })
        {
            EnterLobby(Time.time + 1);
            SeatPlayers(3, 3);
            StartRound(Time.time + 1, new[] { right ? Job.Wildcard : Job.None, Job.Fighter, Job.None }, ChefStyle.Listen);
            Require((Last(Runner).RotationAt > 0) == right && Last(Runner).Job != Job.Fighter,
                "the same pairing rule is tested with a fixed and a rotating non-fighter seat");
            Runner.Grab(Chef);
            UnityEngine.Random.PickLast = right;
            try
            {
                float balance = 0;
                for (int i = 0; i < 20; i++)
                {
                    Tick(Time.time + .125f);
                    int before = Bus.Sent.Count;
                    Runner.PressTaunt();
                    Require(Last(Runner).Struggle == 1 && Effects(before, EffectKind.Tug).Length == 0,
                        "every pair starts without movement or stored escape progress");
                    Tick(Time.time + (i == 19 && !right ? 8f : .125f));
                    Runner.PressTaunt();
                    var pulse = Effects(before, EffectKind.Tug).Single();
                    balance += pulse.Cast.X;
                    Require(pulse.Id == Chef.OwnerClientId && pulse.Cast.Actor == Runner.NetworkObjectId &&
                        pulse.Cast.X is -1 or 1 && balance is >= -2 and <= 2 && Last(Runner).Struggle == 0 &&
                        Runner.IsHeldByChef && Chef.HeldRat == Runner && Capture.BlockSecondsLeft(Chef.OwnerClientId) == 0 &&
                        Runner.pickup.drops == 0,
                        "twenty missed rolls keep the grip and pulls stay within two net turns, even with a pause");
                }
            }
            finally
            {
                UnityEngine.Random.PickLast = false;
            }
            if (right)
            {
                Tick(Time.time + .125f);
                Runner.PressTaunt();
                var pending = Last(Runner);
                Tick((float)pending.RotationAt);
                Require(pending.Struggle == 1 && Last(Runner).Struggle == 0 && Runner.IsHeldByChef &&
                    Runner.HeldByVar.Subscribers == 0, "rotation clears the previous skill's incomplete pair while still held");
            }
        }
    }

    private static void CheckTugCarryOver()
    {
        EnterLobby(Time.time + 1);
        SeatPlayers(4, 4);
        var requirement = Skill("fighter.escape");
        requirement.Value = 3;
        StartRound(Time.time + 1, TugDrill, ChefStyle.Listen);
        Require(Locked("fighter.escape") == 2 && requirement.Value == 3,
            "a hand-edited odd threshold is rounded down to a complete pair only in the opening snapshot");
        requirement.Value = 8;
        StartHeldTug();
        Fighter.pickup.DropRatServerRpc(new(Fighter), new(Chef));
        Fighter.Grab(Chef);
        Require(Fighter.HeldByVar.Subscribers == 0, "a same-frame release and recapture clears the old grip");
        Tick(Time.time + .25f);
        Fighter.PressTaunt();
        Require(Fighter.IsHeldByChef && Last(Fighter).Struggle == 1 && Locked("fighter.escape") == 2,
            "the first press in a new grip cannot inherit progress or a new lobby preset");
        var eligible = Snapshot(Fighter);
        Tick(Time.time + 2f);
        Fighter.pickup.IsSpawned = false;
        int before = Bus.Sent.Count;
        Fighter.PressTaunt();
        Require(Bus.Sent.Count == before && Fighter.IsHeldByChef && Last(Fighter).Struggle == 1 &&
            Last(Fighter).Wait == 0 && Last(Chef).EscapeLock == 0, "a missing pickup cannot consume the last press or trigger a pull");
        Fighter.pickup.IsSpawned = true;
        Tick(Time.time + .125f);
        before = Bus.Sent.Count;
        Fighter.PressTaunt();
        float escaped = Time.time;
        Require(RefreshedAllPeers(before), "a successful escape immediately refreshes every player");
        Require(!Fighter.IsHeldByChef && Last(Fighter).Struggle == 0 && Last(Fighter).Wait == 0 &&
            Last(Fighter).BoostUntil == 0 && Last(Chef).GripLock == 1.25f && Last(Chef).EscapeLock == 10 &&
            Fighter.pickup.drops == 2 && Effects(before, EffectKind.Tug).Single().Id == Chef.OwnerClientId,
            "the second valid press sends the last tug and frees the fighter exactly once");
        Tick(escaped + 1.25f);
        Fighter.Grab(Chef);
        before = Bus.Sent.Count;
        Fighter.PressTaunt();
        Tick(escaped + 1.375f);
        Fighter.PressTaunt();
        Require(Bus.Sent.Count == before + 3 && Fighter.IsHeldByChef && Last(Fighter).Struggle == 0 &&
            Last(Fighter).Wait == 43.625f && Last(Fighter).BoostUntil == 0 && Effects(before, EffectKind.Tug).Length == 1,
            "a cooling fighter still pulls once per private pair without escaping");
        Tick(escaped + 44.875f);
        Fighter.PressTaunt();
        var cooling = Snapshot(Fighter);
        Tick(escaped + 45f);
        Runner.PressTaunt(); // Broadcast the ready state before the fighter finishes the pair.
        var ready = Snapshot(Fighter);
        Require(Decode<Frame>(cooling) is { Struggle: 1, Wait: .125f, EscapeLock: 0 } &&
            Decode<Frame>(ready) is { Struggle: 1, Wait: 0, EscapeLock: 0 },
            "the host reports the same pending press on both sides of the cooldown");
        Fighter.PressTaunt();
        var pulled = Snapshot(Fighter);
        Require(Fighter.IsHeldByChef && Last(Fighter).Wait == 0 && Last(Fighter).Struggle == 0 &&
            Effects(before, EffectKind.Tug).Length == 2, "a pair started on cooldown cannot count toward a fresh escape");
        EscapeAfterPresses(Fighter, escaped + 45.25f, required: 2);

        // Restore the held posture for replaying the captive's snapshots on a fresh guest.
        Tick(escaped + 46.5f);
        Fighter.Grab(Chef);
        void CheckHalf(bool ordinary, string reason) => Require(UiProbe.LocalFrame != null &&
            Decode<Frame>(UiProbe.LocalFrame) is { Struggle: 1, Wait: 0, EscapeLock: 0 } &&
            UiProbe.OrdinaryHalf == ordinary, reason);
        AsGuest(Fighter, messages =>
        {
            CheckHalf(true, "both packets before the first draw leave a half tug and zero escape presses");
            Fighter.pickup.PickupClientRpc();
            messages.Inject(0, eligible);
            Draw();
            CheckHalf(false, "a ready first press after a new pickup counts immediately");
        }, ready, messages => messages.Inject(0, cooling));
        AsGuest(Fighter, messages =>
        {
            messages.Inject(0, ready);
            Draw();
            CheckHalf(true, "drawing between receives preserves the same ordinary half");
            GameCanvas.instance.ShowLoadingScreen = true;
            Draw();
            GameCanvas.instance.ShowLoadingScreen = false;
            Draw();
            CheckHalf(true, "temporarily hiding the HUD does not end a grip");
            messages.Inject(0, pulled);
            messages.Inject(0, eligible);
            Draw();
            CheckHalf(false, "completing the ordinary pair and starting an eligible one can also share a draw");
        }, cooling);
    }

    private static void CheckFastFighter()
    {
        EnterLobby(Time.time + 1);
        SeatPlayers(4, 4);
        StartRound(Time.time + 1, TugDrill, ChefStyle.Listen);
        Fighter.Grab(Chef);
        Require(Locked("fighter.escape") == 8, "a fresh room requires eight valid presses");
        int before = Bus.Sent.Count;
        void Tap(float delay, int expected)
        {
            Tick(Time.time + delay);
            Fighter.PressTaunt();
            int sent = Bus.Sent.Count;
            Fighter.TauntClientRpc();
            Require(Bus.Sent.Count == sent && Last(Fighter).Struggle == expected &&
                Fighter.IsHeldByChef == (expected != 0), $"the native echo leaves the accepted count at {expected}");
        }

        // Ten clicks in less than .15 s. Key three starts the next pair, early retries leave it pending.
        for (int press = 1; press <= 10; press++)
            Tap(.015625f, System.Math.Min(press, 3));
        Require(Effects(before, EffectKind.Tug).Length == 1 && Fighter.pickup.drops == 0 && Last(Fighter).Wait == 0,
            "rapid taps cannot bypass the pull interval or spend the escape cooldown");
        for (int valid = 4; valid <= 8; valid++)
            Tap(.125f, valid % 8);
        var tugs = Effects(before, EffectKind.Tug);
        Require(tugs.Length == 4 && tugs.All(tug => tug.Id == Chef.OwnerClientId) &&
            Enumerable.Range(1, 3).All(i => tugs[i].Cast.Start - tugs[i - 1].Cast.Start >= .20) &&
            Fighter.pickup.drops == 1 && !Chef.HeldRat && Last(Fighter).Wait == 0 && Last(Fighter).BoostUntil == 0 &&
            Last(Chef).GripLock == 1.25f && Almost(Last(Chef).EscapeLock, 10),
            "the fourth real tug completes eight valid presses, protects the chef and leaves the burst unused");
        CheckEscapeStun(before);
    }

    // 挣脱只花挣脱自己的冷却，厨师定住一秒。爆发随时能用，再被抱时才看得到挣脱还要等多久。
    private static void CheckEscapeStun(int before)
    {
        bool CanMove(PlayerController actor)
        {
            ulong savedId = Net.LocalClientId;
            bool savedOwner = actor.IsOwner;
            Net.LocalClientId = actor.OwnerClientId;
            actor.IsOwner = true;
            try
            { return actor.CanControlCharacter(); }
            finally { Net.LocalClientId = savedId; actor.IsOwner = savedOwner; }
        }
        var notice = Effects(before, EffectKind.FighterStun).Single();
        double freed = Net.ServerTime.Time;
        Require(notice.Id == Chef.OwnerClientId && notice.Cast.Actor == Chef.NetworkObjectId && notice.Cast.Start == freed,
            "only the chef who lost the rat hears about the stun");
        Require(!CanMove(Chef) && CanMove(Runner) && CanMove(Fighter),
            "the freed fighter's chef is the only player who cannot move");
        // The guest's next input can arrive in the same server frame as the escape.
        Fighter.PressTaunt();
        Require(Last(Fighter).Wait == 45 && Last(Fighter).BoostUntil == freed + 4,
            "a separate guest burst in the same server frame starts its own cooldown");
        Tick((float)freed + .984375f);
        Require(!CanMove(Chef), "the chef stays stunned for the whole second");
        Tick((float)freed + 1);
        Require(CanMove(Chef) && Capture.BlockSecondsLeft(Chef.OwnerClientId) == .25f,
            "the chef moves after one second and still cannot grab for a quarter of a second");
        // Use a different rat so the fighter's personal protection cannot mask a missing chef lock.
        Runner.pickup.PickUpRatServerRpc(new(Runner), new(Chef));
        Require(Runner.pickup.grabs == 0 && !Runner.IsHeldByChef && !Chef.HeldRat,
            "the mobile chef still cannot pick up another rat one second after the escape");
        Tick((float)freed + 1.25f);
        Runner.pickup.PickUpRatServerRpc(new(Runner), new(Chef));
        Require(Runner.pickup.grabs == 1 && Runner.IsHeldByChef && Chef.HeldRat == Runner,
            "the same pickup succeeds exactly when the chef lock expires");
        Runner.pickup.DropRatServerRpc(new(Runner), new(Chef));
        Tick((float)freed + 5);
        Fighter.Grab(Chef);
        Tick((float)freed + 5.5f);
        Require(Almost(Last(Fighter).Wait, 39.5f), "a held fighter sees the escape cooldown");
        AsGuest(Chef, messages =>
        {
            double now = Time.time;
            Require(Chef.CanControlCharacter(), "a guest chef moves until the notice arrives");
            messages.Inject(0, ActionPacket(notice.Cast with { Start = now }));
            Require(!Chef.CanControlCharacter(), "a guest chef is stunned by the notice");
            Tick((float)now + .984375f);
            Require(!Chef.CanControlCharacter(), "a guest chef stays stunned for the whole second");
            Tick((float)now + 1);
            Require(Chef.CanControlCharacter(), "a guest chef moves again one second after the escape");
        });
    }

    // The host drops the rat inside the stock RPC. LateUpdate still sees that frame's F.
    private static Frame HostTaunt()
    {
        Tick(Time.time + .125f);
        InputController.instance.taunt = true;
        Runner.TauntServerRpc();
        Draw();
        InputController.instance.taunt = false;
        return Decode<Frame>(UiProbe.LocalFrame);
    }

    private static void CheckHostEscapeInput()
    {
        EnterLobby(Time.time + 1);
        SeatPlayers(3, 3);
        StartRound(Time.time + 1, new[] { Job.Fighter, Job.None, Job.None }, ChefStyle.Listen);
        Runner.Grab(Chef);

        for (int press = 1; press < 8; press++)
            Require(HostTaunt().Struggle == press && Runner.IsHeldByChef, $"host fighter is held after press {press}");
        var freed = HostTaunt();
        Require(!Runner.IsHeldByChef && !Chef.HeldRat && Runner.pickup.drops == 1 && freed.Struggle == 0,
            "the host fighter escapes on the eighth taunt");
        Require(freed.Wait == 0 && freed.BoostUntil == 0,
            $"the escape key must leave burst ready, got wait {freed.Wait} and boost until {freed.BoostUntil}");
        var burst = HostTaunt();
        Require(burst.Wait == 45 && burst.BoostUntil == Net.ServerTime.Time + 4,
            "the next F starts the host fighter's burst and its own cooldown");
    }

    private static void CheckFighterProgress()
    {
        EnterLobby(Time.time + 1);
        SeatPlayers(4, 4);
        Skill("fighter.escape").Value = 30;
        StartRound(Time.time + 1, TugDrill, ChefStyle.Listen);
        Skill("fighter.escape").Value = 8;
        Fighter.Grab(Chef);
        int before = Bus.Sent.Count;
        for (int press = 1; press < 30; press++)
        {
            Tick(Time.time + .125f);
            int sent = Bus.Sent.Count;
            Fighter.PressTaunt();
            Require(Bus.Sent.Count == sent + (press % 2 == 0 ? 2 : 1) && Last(Fighter).Struggle == press,
                $"fighter press {press} sends private progress and only completed pairs add a tug");
        }
        var progress = Snapshot(Fighter);
        Require(Last(Fighter).Struggle == 29 && Fighter.IsHeldByChef && Effects(before, EffectKind.Tug).Length == 14,
            "twenty-nine presses leave one more to go at the maximum threshold");
        Tick(Time.time + .125f);
        Fighter.PressTaunt();
        var released = Snapshot(Fighter);
        Require(!Fighter.IsHeldByChef && Last(Fighter).Struggle == 0 && Effects(before, EffectKind.Tug).Length == 15,
            "the thirtieth valid press is the fifteenth and final pull");
        AsGuest(Fighter, messages =>
        {
            var state = Decode<Frame>(UiProbe.LocalFrame);
            Require(state.Struggle == 29 && Locked("fighter.escape") == 30,
                "the guest uses the host's progress and upper limit even with a different local preset");
            Fighter.pickup.PickupClientRpc();
            Draw();
            Require(!Fighter.IsHeldByChef && Decode<Frame>(UiProbe.LocalFrame).Struggle == 0,
                "an early pickup notification also clears the fighter count before the holder reference arrives");
            messages.Inject(0, released);
            Draw();
            state = Decode<Frame>(UiProbe.LocalFrame);
            Require(state.Struggle == 0 && state.Wait == 0 && state.BoostUntil == 0,
                "the release frame clears the progress and leaves the burst ready");
        }, progress, messages =>
        {
            foreach (int presses in new[] { -1, 30, 31 })
            {
                var bad = (byte[])progress.Clone();
                System.BitConverter.GetBytes(presses).CopyTo(bad, At<Frame>(nameof(Frame.Struggle)));
                messages.Inject(0, bad);
                Draw();
                Require(UiProbe.LocalFrame == null, "the guest cannot display negative or completed escape progress");
            }
        });
    }

    private static void CheckHeldSkills()
    {
        foreach (var job in new[] { Job.None, Job.Scout, Job.Glider, Job.Shaman, Job.Medium, Job.Puppeteer })
        {
            EnterLobby(Time.time + 1);
            SeatPlayers(3, 3);
            StartRound(Time.time + 1, new[] { Job.None, job, Job.None }, ChefStyle.Listen);
            Fighter.Grab(Chef);
            var original = Last(Fighter);
            int sent = Bus.Sent.Count;
            Fighter.PressTaunt();
            Require(Bus.Sent.Count == sent + 1 && Last(Fighter).Struggle == 1,
                $"only the held {job} receives the first press");
            Tick(Time.time + .125f);
            Fighter.PressTaunt();
            var current = Last(Fighter);
            Require(Bus.Sent.Count == sent + 3 && current.Struggle == 0 && current.Wait == 0 && current.Energy == original.Energy &&
                current.BoostUntil == 0 && current.PuppetActor == 0 && Fighter.IsHeldByChef &&
                Effects(sent, EffectKind.Tug).Single().Id == Chef.OwnerClientId,
                $"a held {job} completes a pair with one private frame and one tug to the chef without spending its skill");
        }

        ShepherdRound(3);
        Recruit(Runner);
        Runner.Grab(Chef);
        int before = Bus.Sent.Count;
        Tick(Time.time + .125f);
        Runner.PressTaunt();
        Require(Last(Runner).Job == Job.Mole && Last(Runner).Struggle == 1, "a mole can start a tug");
        Tick(Time.time + .125f);
        Runner.PressTaunt();
        Require(Last(Runner).Struggle == 0 && Last(Runner).Wait == 0 && Effects(before, EffectKind.Tug).Length == 1 &&
            Runner.IsHeldByChef, "a mole's held presses do not start a report or use its cooldown");

        EnterLobby(Time.time + 1);
        SeatPlayers(3, 3);
        StartRound(Time.time + 1, new[] { Job.None, Job.Magician, Job.None }, ChefStyle.Listen);
        Fighter.Grab(Chef);
        var preview = _advanced.GetType().Assembly.GetType("RatLab.Advanced.Swap")
            .GetMethod("CanSwapHeld", BindingFlags.Static | BindingFlags.NonPublic);
        bool CanSwap() => (bool)preview.Invoke(null, new object[] { Fighter, Skill("magician.cost").Value / 100f });
        Require(!CanSwap(), "a held magician has no swap prompt while the rats coincide");
        before = Bus.Sent.Count;
        Fighter.PressTaunt();
        Require(Bus.Sent.Count == before + 1 && Last(Fighter).Struggle == 1 && Last(Fighter).Wait == 0 &&
            Fighter.HungerAmountVar.Value == 1, "without a destination only the magician gets a progress frame at no cost");
        Runner.CharacterController.transform.position = new Vector3(2);
        var cargo = CarryForMove(Runner, 4720);
        Runner.pickup.IsSpawned = false;
        Require(!CanSwap(), "a missing replacement grip cannot offer a held swap");
        Runner.pickup.IsSpawned = true;
        Require(CanSwap() && CanSwap() && Runner.HeldObject == cargo && cargo.Drops == 0 &&
            Last(Fighter).Struggle == 1 && Fighter.HungerAmountVar.Value == 1,
            "repeated held-swap previews accept a carrying teammate without dropping the item or spending the press");
        bool emptyAtCapture = false;
        void CheckGrip(NetworkBehaviourReference beforeGrip, NetworkBehaviourReference afterGrip) =>
            emptyAtCapture = Runner.IsHeldByChef && !Runner.HeldObject;
        Runner.HeldByVar.OnValueChanged += CheckGrip;
        Tick(Time.time + .125f);
        int swap = Bus.Sent.Count;
        var saved = UnityEngine.Random.Pick;
        int draws = 0;
        UnityEngine.Random.Pick = (low, high) => low == 0 && high == 1000 ? ++draws : null;
        try
        {
            Fighter.PressTaunt();
        }
        finally
        {
            UnityEngine.Random.Pick = saved;
            Runner.HeldByVar.OnValueChanged -= CheckGrip;
        }
        Require(RefreshedAllPeers(swap), "a magician swapping out of a grip immediately refreshes every player");
        Require(Chef.HeldRat == Runner && !Fighter.IsHeldByChef && Last(Fighter).Struggle == 0 &&
            Last(Fighter).Wait == 20 && Almost(Fighter.HungerAmountVar.Value, .85f) &&
            draws == 0 && Effects(before, EffectKind.Tug).Length == 0 && Effects(before, EffectKind.Swapping).Length == 1,
            "a valid swap takes priority even on the second press and never rolls for a lucky release");
        Require(emptyAtCapture, "the replacement releases cargo before the chef receives the passenger");
        RequireLeftBehind(cargo, Runner, new Vector3(2));
        Runner.pickup.DropRatServerRpc(new(Runner), new(Chef));
        Fighter.Grab(Chef);
        Tick(Time.time + .125f);
        Fighter.PressTaunt();
        Tick(Time.time + .125f);
        Fighter.PressTaunt();
        Require(Fighter.IsHeldByChef && Last(Fighter).Struggle == 0 && Last(Fighter).Wait == 19.75f &&
            Almost(Fighter.HungerAmountVar.Value, .85f) && Effects(before, EffectKind.Tug).Length == 1 &&
            Effects(before, EffectKind.NoSwap).Length == 0, "a cooling magician can still complete a normal tug");
    }

    // A teammate under a bowl or in a pipe mouth can be picked. The caster and the Magician card keep the stricter rule.
    private static void CheckCoveredSwap()
    {
        EnterLobby(Time.time + 1);
        SeatPlayers(3, 3);
        StartRound(Time.time + 1, new[] { Job.None, Job.Magician, Job.None }, ChefStyle.Listen);
        var home = new Vector3(6);
        var cover = new Vector3(2);
        void Place()
        {
            Tick(Time.time + 20.5f);
            Fighter.CharacterController.transform.position = Scout.CharacterController.transform.position = home;
            Runner.CharacterController.transform.position = cover;
            Fighter.HungerAmountVar.Value = 1;
        }
        bool Swapped() => Fighter.CharacterController.transform.position == cover && Last(Fighter).Wait == 20 &&
            Almost(Fighter.HungerAmountVar.Value, .85f);
        bool Kept() => Fighter.CharacterController.transform.position == home && Last(Fighter).Wait == 0 &&
            Fighter.HungerAmountVar.Value == 1;
        var bowl = RatEnterable.Spawn(4730, cover);
        bool TakenOver() => !Runner.EnteredObject && Fighter.EnteredObject == bowl && bowl.EnteredBy == Fighter &&
            bowl.OwnerClientId == Fighter.OwnerClientId;

        Place();
        bowl.LetRatEnterServerRpc(new(Runner));
        Fighter.PressTaunt();
        Require(Swapped() && Runner.CharacterController.transform.position == home && TakenOver(),
            "a magician takes over the bowl and its owner while the hidden teammate walks free");
        Place();
        Fighter.PressTaunt();
        Require(Kept() && TakenOver(), "a magician under a bowl cannot swap");
        bowl.LetRatLeaveServerRpc();

        bowl.LetRatEnterServerRpc(new(Runner));
        bowl.EnteredBy = Scout;
        Fighter.PressTaunt();
        Require(Kept() && Runner.EnteredObject == bowl, "a bowl registered to another rat leaves the teammate out of the draw");
        bowl.EnteredBy = Runner;

        Fighter.Grab(Chef);
        Fighter.PressTaunt();
        Require(Swapped() && Chef.HeldRat == Runner && !Fighter.IsHeldByChef && TakenOver(),
            "a held magician pulls the hidden teammate out of the bowl into the chef's grip");
        Runner.pickup.DropRatServerRpc(new(Runner), new(Chef));
        bowl.LetRatLeaveServerRpc();

        Place();
        var outward = Quaternion.Euler(0, 180, 0);
        Runner.Teleport = new TeleportTube();
        Runner.FirstPersonCameraPosition.rotation = outward;
        Fighter.FirstPersonCameraPosition.rotation = Quaternion.Euler(0, 90, 0);
        Fighter.PressTaunt();
        Require(Swapped() && Runner.CharacterController.transform.position == home &&
            Fighter.FirstPersonCameraPosition.rotation.Equals(outward),
            "a magician landing in a pipe mouth faces the way the teammate did, so the pipe does not pull him in");
        Runner.Teleport = null;

        Place();
        bowl.LetRatEnterServerRpc(new(Runner));
        Runner.RatStateVar.Value = RatController.RatState.Stunned;
        Fighter.PressTaunt();
        Require(Kept() && Runner.EnteredObject == bowl, "a stunned teammate stays out of the draw under a bowl too");
        Runner.RatStateVar.Value = RatController.RatState.Normal;
        bowl.LetRatLeaveServerRpc();
    }
}
