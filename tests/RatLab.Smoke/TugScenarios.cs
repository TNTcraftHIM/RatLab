using System.Linq;
using RatLab.Advanced;
using UnityEngine;

internal static partial class Scenarios
{
    private static readonly Job[] TugDrill = { Job.Trickster, Job.Strongman, Job.Scout, Job.Shaman };

    private static void StartHeldTug()
    {
        PickFood(Fighter, 4314, .3f).CompleteInstantInteraction(Fighter);
        Tick(Time.time + .25f);
        Fighter.Grab(Chef);
        Bus.Inject(Fighter.OwnerClientId, AimedRequest(90));
        Require(Last(Fighter).Struggle == 1 && Fighter.HeldByVar.Subscribers == 1,
            "one paid tug attaches exactly one server-side listener to this grip");
    }

    private static void CheckTug()
    {
        EnterLobby(Time.time + 1);
        SeatPlayers(3, 3);
        StartRound(Time.time + 1, new[] { Job.Strongman, Job.None, Job.None }, ChefStyle.Listen);
        PickFood(Runner, 4311, .475f).CompleteInstantInteraction(Runner);
        Tick(Time.time + .125f);
        float charge = Time.time;
        Runner.TauntServerRpc();
        Require(Last(Runner).Energy == 12.5f && Last(Runner).Wait == 5, "a normal rush spends thirty-five before the chef grabs the rat");
        Runner.Grab(Chef);
        Tick(charge + .125f);
        float first = Time.time;
        int before = Bus.Sent.Count;
        Runner.TauntServerRpc();
        var tug = Effects(before, EffectKind.Rush).Single();
        var viewer = Snapshot(Chef);
        Require(tug.Id == Chef.OwnerClientId && tug.Cast.Yaw == 4 && tug.Cast.Actor == Runner.NetworkObjectId &&
            tug.Cast.Start == first && tug.Cast.X is -1 or 1 && tug.Cast.Y == 0 && tug.Cast.Z == 0 &&
            Last(Runner).Energy == 7.5f && Last(Runner).Struggle == 1 && Last(Runner).Wait == 4.875f && Last(Chef).GripLock == 0 &&
            Runner.IsHeldByChef && Chef.HeldRat == Runner,
            "a captive can spend five during rush cooldown and send one signed tug only to the actual holder");
        before = Bus.Sent.Count;
        Runner.TauntServerRpc();
        Tick(first + .1875f);
        Runner.TauntServerRpc();
        Require(Effects(before, EffectKind.Rush).Length == 0 && Last(Runner).Energy == 7.5f && Last(Runner).Struggle == 1,
            "duplicate presses inside the 0.2-second interval never spend energy or advance the escape");
        Tick(first + .203125f);
        Runner.TauntServerRpc();
        Require(Effects(before, EffectKind.Rush).Length == 1 && Last(Runner).Energy == 2.5f &&
            Last(Runner).Wait == charge + 5 - Time.time && Last(Runner).Struggle == 2 && Runner.IsHeldByChef,
            "the next tug is available after 0.2 seconds and leaves the opening rush deadline unchanged");
        Tick(first + .5f);
        Runner.TauntServerRpc();
        Require(Effects(before, EffectKind.Rush).Length == 1 && Last(Runner).Energy == 2.5f &&
            Last(Runner).Struggle == 2 && Runner.pickup.drops == 0 && Chef.HeldRat == Runner,
            "insufficient reserve never causes an overdraft or a free escape");
        Time.time = first;
        CheckTugOwner(viewer, tug.Bytes, tug.Cast.X);
        CheckRemoteTug();
        CheckTugBalance();
        CheckTugCarryOver();
    }

    private static void CheckTugOwner(byte[] viewer, byte[] tug, float side)
    {
        var body = Chef.CharacterController;
        body.SimulateMovement = true;
        body.transform.position = Vector3.zero;
        body.transform.eulerAngles = new Vector3(5, 30, 2);
        float time = Time.time;
        Require(Runner.HeldByVar.Subscribers == 1, "the server tracks the paid tugs until leaving this match");
        const int listeners = 0;
        AsGuest(Chef, messages =>
        {
            messages.Inject(Fighter.OwnerClientId, tug);
            foreach (var (offset, value) in new[] { (24, 0f), (24, float.NaN), (24, 2f), (28, 1f), (32, 1f) })
            {
                var invalid = (byte[])tug.Clone();
                System.BitConverter.GetBytes(value).CopyTo(invalid, offset);
                messages.Inject(0, invalid);
            }
            var wrongRat = (byte[])tug.Clone();
            System.BitConverter.GetBytes(Scout.NetworkObjectId).CopyTo(wrongRat, 8);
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
            System.BitConverter.GetBytes((double)Time.time).CopyTo(next, 16);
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
        Skill(nameof(Tuning.PullCost)).Value = 20;
        StartRound(Time.time + 1, new[] { Job.None, Job.Strongman, Job.None }, ChefStyle.Listen);
        Skill(nameof(Tuning.PullCost)).Value = 5;
        PickFood(Fighter, 4312, .2f).CompleteInstantInteraction(Fighter);
        Tick(Time.time + .125f);
        ulong id = Fighter.OwnerClientId;
        Fighter.Grab(Chef);
        int before = Bus.Sent.Count;
        Fighter.TauntServerRpc();
        Bus.Inject(Scout.OwnerClientId, AimedRequest(90));
        Bus.Inject(id, AimedRequest(float.NaN));
        Bus.Inject(id, AimedRequest(90), TestProtocol.PreviousChannel);
        Chef.IsBotVar.Value = true;
        Bus.Inject(id, AimedRequest(90));
        Chef.IsBotVar.Value = false;
        Chef.HeldRat = Scout;
        Bus.Inject(id, AimedRequest(90));
        Chef.HeldRat = Fighter;
        Fighter.RatStateVar.Value = RatController.RatState.Stunned;
        Bus.Inject(id, AimedRequest(90));
        Fighter.RatStateVar.Value = RatController.RatState.Normal;
        Require(Bus.Sent.Count == before && Last(Fighter).Energy == 20 && Last(Fighter).Wait == 0,
            "a native remote taunt, wrong sender, invalid aim, bot holder, broken grip or stunned rat cannot tug");
        var ready = Snapshot(Fighter);
        Bus.Inject(id, AimedRequest(90));
        Bus.Inject(id, AimedRequest(90));
        var pull = Effects(before, EffectKind.Rush).Single();
        Require(pull.Id == Chef.OwnerClientId && pull.Cast.Actor == Fighter.NetworkObjectId && pull.Cast.Yaw == 4 &&
            Last(Fighter).Energy == 0 && Last(Fighter).Struggle == 1 && Last(Fighter).Wait == 0 && Last(Fighter).Cooldown == 5 &&
            Fighter.IsHeldByChef && Chef.HeldRat == Fighter,
            "the host accepts the exact opening tug cost once without triggering a rush cooldown");
        AsGuest(Fighter, messages =>
        {
            Fighter.FirstPersonCameraPosition.eulerAngles = new Vector3(5, 123);
            InputController.instance.taunt = true;
            Draw();
            var command = messages.Sent.Single();
            Require(command.Id == 0 && command.Bytes.SequenceEqual(AimedRequest(123)),
                "a held remote strongman sends one normal aimed request without a client-selected tug direction");
        }, ready);
    }

    private static void CheckTugBalance()
    {
        foreach (bool right in new[] { false, true })
        {
            EnterLobby(Time.time + 1);
            SeatPlayers(3, 3);
            StartRound(Time.time + 1, new[] { Job.Strongman, Job.None, Job.None }, ChefStyle.Listen);
            PickFood(Runner, 4313, 1f).CompleteInstantInteraction(Runner);
            Tick(Time.time + .125f);
            Runner.Grab(Chef);
            UnityEngine.Random.PickLast = right;
            float balance = 0;
            for (int i = 0; i < 20; i++)
            {
                Tick(Time.time + (i == 19 ? 8f : .25f));
                if (i == 19)
                {
                    Require(Last(Runner).Struggle == 19 && Last(Runner).Energy == 5 && Runner.IsHeldByChef,
                        "a long pause never erases the nineteen paid pulls or spends the last five energy");
                    Runner.pickup.IsSpawned = false;
                    int blocked = Bus.Sent.Count;
                    Runner.TauntServerRpc();
                    Runner.pickup.IsSpawned = true;
                    Tick(Time.time + .5f);
                    Require(Effects(blocked, EffectKind.Rush).Length == 0 && Last(Runner).Struggle == 19 &&
                        Last(Runner).Energy == 5 && Runner.IsHeldByChef, "a missing release component cannot consume the last payment");
                }
                int before = Bus.Sent.Count;
                Runner.TauntServerRpc();
                var effects = Effects(before, EffectKind.Rush);
                var pulse = effects.Single(effect => effect.Cast.Yaw == 4);
                balance += pulse.Cast.X;
                Require(pulse.Id == Chef.OwnerClientId && pulse.Cast.Actor == Runner.NetworkObjectId &&
                    pulse.Cast.Yaw == 4 && pulse.Cast.X is -1 or 1 && balance is >= -2 and <= 2 &&
                    Last(Runner).Energy == 95 - i * 5 && Last(Runner).Wait == 0 &&
                    Last(Runner).Struggle == (i + 1) % 20 && Runner.IsHeldByChef == (i < 19),
                    "twenty paid tugs stay within two net turns even with a one-sided random source");
                if (i < 19)
                    Require(effects.Length == 1 && Chef.HeldRat == Runner && Last(Chef).GripLock == 0,
                        "a partial tug cannot stun or release the chef");
                else
                {
                    var stun = effects.Single(effect => effect.Cast.Yaw == 6);
                    Require(effects.Length == 2 && stun.Id == Chef.OwnerClientId && stun.Cast.Actor == Chef.NetworkObjectId &&
                        stun.Cast.Start == Net.ServerTime.Time && stun.Cast.X == 0 && stun.Cast.Y == 0 && stun.Cast.Z == 0 &&
                        !Chef.HeldRat && Runner.pickup.drops == 1 && Runner.HeldByVar.Subscribers == 0 &&
                        Last(Chef).GripLock == 1 && Last(Chef).EscapeLock == 0,
                        "only the twentieth tug disarms the chef for one second without giving fighter immunity");
                }
            }
            UnityEngine.Random.PickLast = false;
            float escaped = Time.time;
            Runner.pickup.DropRatAndTeleportServerRpc(new(Runner), new(Chef));
            Require(Runner.pickup.boxes == 0, "a late cage delivery cannot recapture the escaped strongman");
            Tick(escaped + .875f);
            Fighter.Grab(Chef);
            Require(!Fighter.IsHeldByChef, "the stunned chef cannot grab even a different rat");
            Tick(escaped + 1f);
            Fighter.Grab(Chef);
            Require(Fighter.IsHeldByChef, "grabs reopen exactly one second after the last paid tug");
        }
    }

    private static void CheckTugCarryOver()
    {
        EnterLobby(Time.time + 1);
        SeatPlayers(4, 4);
        Skill(nameof(Tuning.StrongTugs)).Value = 2;
        Skill(nameof(Tuning.PullCost)).Value = 10;
        StartRound(Time.time + 1, TugDrill, ChefStyle.Listen);
        Skill(nameof(Tuning.StrongTugs)).Value = 20;
        Skill(nameof(Tuning.PullCost)).Value = 5;
        StartHeldTug();
        Require(Almost(Last(Fighter).Energy, 20) && Last(Fighter).Tuning.StrongTugs == 2,
            "a custom opening threshold and cost are independent of later config edits");
        Fighter.pickup.DropRatServerRpc(new(Fighter), new(Chef));
        Fighter.Grab(Chef);
        Require(Fighter.HeldByVar.Subscribers == 0, "a same-frame release and recapture clears the old grip");
        Tick(Time.time + .25f);
        Bus.Inject(Fighter.OwnerClientId, AimedRequest(90));
        Require(Fighter.IsHeldByChef && Last(Fighter).Struggle == 1 && Almost(Last(Fighter).Energy, 10),
            "the first paid pull in a new grip cannot inherit progress even with the same holder");
        Tick(Time.time + 2f);
        int before = Bus.Sent.Count;
        Bus.Inject(Fighter.OwnerClientId, AimedRequest(90));
        Require(!Fighter.IsHeldByChef && Last(Fighter).Struggle == 0 && Almost(Last(Fighter).Energy, 0) &&
            Last(Chef).GripLock == 1 && Fighter.pickup.drops == 2,
            "a remote strongman escapes on the second new pull at the configured exact cost");
        var stun = Effects(before, EffectKind.Rush).Single(effect => effect.Cast.Yaw == 6);
        float start = Time.time;
        AsGuest(Chef, messages =>
        {
            messages.Inject(Scout.OwnerClientId, stun.Bytes);
            Chef.PhysicsTick();
            Require(Chef.WalkDuringStep == Chef.Acceleration, "a peer cannot stun the remote chef");
            Tick(start + .5f);
            messages.Inject(0, stun.Bytes);
            Chef.Velocity = new Vector3(.3f, .01f, -.2f);
            Chef.PhysicsTick();
            Require(Chef.WalkDuringStep == 0 && Chef.CrouchDuringStep == 0 && Chef.Velocity == new Vector3(0, .01f, 0) &&
                !Chef.HeldRat, "the chef loses horizontal movement and retains gravity during the remaining half second");
            Tick(start + 1f);
            messages.Inject(0, stun.Bytes);
            Chef.PhysicsTick();
            Require(Chef.WalkDuringStep == Chef.Acceleration && Chef.CrouchDuringStep == Chef.CrouchAcceleration,
                "a delayed or duplicate stun cannot extend the original server deadline");

            // 两种效果都以厨师为收件人。同帧挣脱不能吞掉击退，后到的普通击退也不能盖掉尚有效的眩晕。
            byte[] Event(double at, float phase)
            {
                var data = (byte[])stun.Bytes.Clone();
                System.BitConverter.GetBytes(at).CopyTo(data, 16);
                if (phase != 6)
                {
                    System.BitConverter.GetBytes(1f).CopyTo(data, 24);
                    System.BitConverter.GetBytes(3.5f).CopyTo(data, 28);
                    System.BitConverter.GetBytes(phase).CopyTo(data, 36);
                }
                return data;
            }
            Tick(start + 2);
            messages.Inject(0, Event(start + 2, 6));
            messages.Inject(0, Event(start + 2, 5));
            Chef.PhysicsTick();
            Require(Chef.WalkDuringStep == 0 && Chef.CharacterController.AppliedStep.x > 0,
                "an escape and a hit sharing a stamp still deliver both stun and shove");
            Tick(start + 3);
            messages.Inject(0, Event(start + 3, 1));
            messages.Inject(0, Event(start + 2.875, 6));
            Chef.PhysicsTick();
            Require(Chef.WalkDuringStep == 0 && Chef.CharacterController.AppliedStep.x > 0,
                "a late but live escape still stuns after a newer ordinary shove");
            Tick(start + 4);
            var early = Event(start + 4.125, 6);
            messages.Inject(0, early);
            Chef.PhysicsTick();
            Require(Chef.WalkDuringStep == 0, "a small clock offset does not delay the stun");
            Tick(start + 5);
            messages.Inject(0, early);
            Chef.PhysicsTick();
            Require(Chef.WalkDuringStep == Chef.Acceleration, "clock skew and replay cannot exceed one local second");

            // 模拟持有关系比最后两份效果更晚同步。无论先收到拉扯还是挣脱，醒来都不补播最后一次拉扯。
            var lastPull = Effects(before, EffectKind.Rush).Single(effect => effect.Cast.Yaw == 4);
            foreach (bool escapeFirst in new[] { false, true })
            {
                float at = Time.time + 1;
                Tick(at);
                Fighter.HeldByVar.Value = new(Chef);
                Chef.HeldRat = Fighter;
                var pull = (byte[])lastPull.Bytes.Clone();
                System.BitConverter.GetBytes((double)at).CopyTo(pull, 16);
                var escaped = Event(at, 6);
                var heading = Chef.CharacterController.transform.eulerAngles;
                Chef.Velocity = Vector3.zero;
                messages.Inject(0, escapeFirst ? escaped : pull);
                messages.Inject(0, escapeFirst ? pull : escaped);
                Chef.PhysicsTick();
                Tick(at + 1.125f);
                Chef.PhysicsTick();
                Require(Chef.CharacterController.AppliedStep == Vector3.zero &&
                    Chef.CharacterController.transform.eulerAngles == heading && Chef.WalkDuringStep == Chef.Acceleration,
                    "an overdue release cannot make the last tug move or turn the recovered chef");
                Fighter.HeldByVar.Value = default;
                Chef.HeldRat = null;
            }
        });
    }
}
