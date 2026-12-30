using System;
using System.Linq;
using BepInEx.Configuration;
using RatLab.Advanced;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using State = RatController.RatState;

internal static partial class Scenarios
{
    private static void CheckCards()
    {
        var jobs = JobDraw.Roles.ToDictionary(job => job, job => JobSwitch(job).Value);
        var styles = JobDraw.Styles.ToDictionary(style => style, style => StyleOption(style).Value);
        var slots = (ConfigEntry<int>)_advanced.Config.Items[("Match", "SkillSlots")];
        var saved = (slots.Value, UnityEngine.Random.Pick, UnityEngine.Random.PickLast, Physics.Wall, GunRange.Objects, UiProbe.Interactables);
        try
        {
            foreach (var job in JobDraw.Roles)
                JobSwitch(job).Value = JobSwitch(job).DefaultValue;
            foreach (var style in JobDraw.Styles)
                StyleOption(style).Value = StyleOption(style).DefaultValue;
            Require(jobs.Count == 11 && styles.Count == 8 && jobs.Keys.All(job => JobSwitch(job).Value) &&
                styles.Keys.All(style => StyleOption(style).Value), "all eleven rat jobs and eight chef styles default on");
            slots.Value = 11;
            SeatPlayers(12, 12);
            ReportTaskVersions(RatLab.API.Panel.Version);
            UnityEngine.Random.PickLast = true;
            StartRound(Time.time + 1);
            var frames = Game.RatControllers.Select(r => Last(r)).ToArray();
            Require(frames.Count(f => f.Job == Job.None) == 1 && frames.Count(f => f.Job == Job.Tarot) == 1 &&
                JobDraw.CanRepeat(frames.Single(f => f.RotationAt > 0).Job) &&
                Last(Chef) is { Style: ChefStyle.Gambler, Cooldown: 30 },
                "all eleven skill slots fit and Gambler keeps its own cooldown in a large room");

            UnityEngine.Random.PickLast = false;
            foreach (var job in JobDraw.Roles)
                JobSwitch(job).Value = job == Job.Tarot;
            foreach (var style in JobDraw.Styles)
                StyleOption(style).Value = style == ChefStyle.Gambler;
            slots.Value = 3;
            SeatPlayers(4, 4);
            ReportTaskVersions("0.0.45");
            StartRound(Time.time + 1);
            Require(Last(Chef).Style == ChefStyle.None && Game.RatControllers.All(r => Last(r).Job == Job.None),
                "an older peer excludes both card actions");
            ReportTaskVersions(RatLab.API.Panel.Version);
            StartRound((float)Math.Ceiling(Time.time + 1));
            Require(Last(Chef).Style == ChefStyle.Gambler && Last(Runner).Job == Job.Tarot &&
                Game.RatControllers.Skip(1).All(r => Last(r).Job == Job.None),
                "a matched lobby draws Gambler and exactly one Tarot Reader");
            CheckTarotDraws();
            CheckMoleTarot();
            CheckCagedTarot(slots);
            CheckRemoteTarot();
            CheckGamble();
        }
        finally
        {
            (slots.Value, UnityEngine.Random.Pick, UnityEngine.Random.PickLast, Physics.Wall, GunRange.Objects, UiProbe.Interactables) = saved;
            foreach (var pair in jobs)
                JobSwitch(pair.Key).Value = pair.Value;
            foreach (var pair in styles)
                StyleOption(pair.Key).Value = pair.Value;
            EnterLobby(Time.time + 1);
        }
    }

    private static byte[] CardPacket<T>(T payload) where T : unmanaged, INetworkSerializeByMemcpy
    {
        using var packet = new FastBufferWriter(sizeof(uint) + FastBufferWriter.GetWriteSize<T>(), Allocator.Temp);
        packet.WriteValueSafe(_epoch);
        packet.WriteValueSafe(in payload);
        return packet.Data;
    }

    private static void CheckTarotDraws()
    {
        Runner.CharacterController.transform.position = Vector3.zero;
        Runner.FirstPersonCameraPosition.position = Runner.CharacterController.bounds.center;
        Runner.FirstPersonCameraPosition.forward = new Vector3(1);
        Fighter.CharacterController.transform.position = new Vector3(.5f);
        Scout.CharacterController.transform.position = new Vector3(.72f);
        Other.RatStateVar.Value = State.Dead;
        Other.ControllingClientIdVar.Value = 999;
        var ghost = new GhostController
        {
            OwnerClientId = Other.OwnerClientId,
            ControllingClientIdVar = new(Other.OwnerClientId),
            NetworkObjectId = 9340
        };
        Game.Ghosts.Add(ghost);
        // Deliberately return the farther hit first. A blocked or dead front rat cannot redirect the action.
        GunRange.Objects = new[] { GunTarget(Scout), GunTarget(Fighter) };
        int picks = 0;
        var card = TarotCard.Sun;
        UnityEngine.Random.Pick = (low, high) =>
        {
            if (low != 0 || high != 8)
                return high == 2 ? 1 : 0;
            picks++;
            return (int)card - 1;
        };
        void Read()
        {
            InputController.instance.taunt = true;
            Draw();
        }
        Runner.TauntServerRpc();
        Fighter.RatStateVar.Value = State.Dead;
        Read();
        Fighter.RatStateVar.Value = State.Normal;
        Physics.Wall = true;
        Read();
        Physics.Wall = false;
        Require(picks == 0 && Last(Runner).Wait == 0 && !UiProbe.Tarot.HasValue,
            "the native taunt, a dead front rat and a wall cannot roll a card or spend the cooldown");

        for (int number = 1; number <= 8; number++)
        {
            card = (TarotCard)number;
            Tick(Time.time + 30);
            Runner.HungerAmountVar.Value = .25f;
            Fighter.HungerAmountVar.Value = .625f;
            Scout.HungerAmountVar.Value = .875f;
            Other.HungerAmountVar.Value = .5f;
            Fighter.StarvedFor = 2;
            Fighter.RatStateVar.Value = card == TarotCard.Judgement ? State.Stunned : State.Normal;
            var item = card == TarotCard.Tower ? CarryForMove(Fighter, 9330, sign: true) : null;
            int sent = Bus.Sent.Count, alerts = Game.alerts.Count, shows = UiProbe.TarotShows;
            Read();
            var result = UiProbe.Tarot;
            var received = Bus.Sent.Skip(sent).Where(m => m.Bytes.Length == 39).ToArray();
            ulong partner = card == TarotCard.Lovers ? Scout.NetworkObjectId : 0;
            int delta = card == TarotCard.Lovers ? 12 : 0;
            Require(picks == number && Last(Runner) is { Cooldown: 30, Wait: 30 } && result.HasValue &&
                result.Value.Caster == Runner.NetworkObjectId && result.Value.Target == Fighter.NetworkObjectId &&
                result.Value.Card == number && result.Value.Until == Net.ServerTime.Time + 4 &&
                result.Value.Partner == partner && result.Value.ShareDelta == delta && UiProbe.TarotShows == shows + 1 &&
                received.Select(m => m.Id).OrderBy(id => id).SequenceEqual(new ulong[] { 1, 2, 3 }) &&
                received.All(m => m.Channel == TestProtocol.Channel && m.Bytes.SequenceEqual(received[0].Bytes)),
                $"{card} reaches the host rat, both teammates and the ordinary ghost once, never the chef");
            var wire = Decode<TarotResult>(received[0].Bytes);
            Require(wire.Card == card && (byte)wire.Reveal == result.Value.Reveal && wire.Caster == result.Value.Caster &&
                wire.Target == result.Value.Target && wire.Until == result.Value.Until && wire.Partner == partner && wire.ShareDelta == delta,
                $"{card} carries the same identities, result and share change for every viewer");
            float self = Runner.HungerAmountVar.Value, target = Fighter.HungerAmountVar.Value, third = Scout.HungerAmountVar.Value;
            bool effect = card switch
            {
                TarotCard.Sun => target == 1 && self == .25f,
                TarotCard.Moon => target == 0 && Fighter.StarvedFor == 2 && !Fighter.IsStunnedOrDead(),
                TarotCard.WheelUp => self == .5f && target == .875f && third == 1,
                TarotCard.WheelDown => self == 0 && target == .375f && third == .625f,
                TarotCard.Tower => !Fighter.HeldObject && !item.HeldBy && item.Drops == 1 && Game.alerts.Last() == .5f,
                TarotCard.Judgement => Fighter.ReviveRequests == 1 && Runner.ReviveRequests == 0 && Scout.ReviveRequests == 0,
                TarotCard.Fool => result.Value.Reveal == (byte)TarotCard.Sun && target == .625f && self == .25f,
                TarotCard.Lovers => target == .75f && third == .75f && self == .25f,
                _ => false
            };
            Require(effect && Other.HungerAmountVar.Value == .5f && Game.alerts.Count == alerts + (card == TarotCard.Tower ? 1 : 0),
                $"{card} applies its own effect and preserves the dead rat");
            sent = Bus.Sent.Count;
            Read();
            Require(picks == number && Bus.Sent.Count == sent && UiProbe.TarotShows == shows + 1,
                "another press cannot redraw the same card or repeat its notice");
        }
        GunRange.Objects = null;
        Tick(Time.time + 30);
        card = TarotCard.Sun;
        Read();
        Require(Runner.HungerAmountVar.Value == 1 && UiProbe.Tarot?.Target == Runner.NetworkObjectId,
            "an empty aim explicitly picks the caster");
        UnityEngine.Random.Pick = null;

        // Replay the same valid rat event after each recipient's own frame, including a deliberately misrouted copy.
        var shown = Bus.Sent.Last(m => m.Id == ghost.OwnerClientId && m.Bytes.Length == 39).Bytes;
        foreach (var viewer in new PlayerController[] { Chef, Scout, ghost })
        {
            AsGuest(viewer, messages =>
            {
                int shows = UiProbe.TarotShows;
                var frame = Snapshot(viewer);
                messages.Inject(0, frame);
                messages.Inject(0, shown, TestProtocol.PreviousChannel);
                messages.Inject(0, shown.Take(30).ToArray());
                Require(UiProbe.TarotShows == shows, "a state refresh and legacy Tarot messages cannot reveal an old card");
                messages.Inject(0, shown);
                if (viewer == Chef)
                    Require(UiProbe.TarotShows == shows && !UiProbe.Tarot.HasValue,
                        "a chef cannot see a misrouted Tarot result");
                else
                    Require(UiProbe.TarotShows == shows + 1 && UiProbe.Tarot?.Target == Runner.NetworkObjectId,
                        $"an ordinary {viewer.GetType().Name} receives the current Tarot event without spending a skill");
            });
        }
    }

    private static void CheckMoleTarot()
    {
        foreach (bool dead in new[] { false, true })
        {
            ShepherdRound(3, localChef: true, second: Job.Tarot);
            Recruit(Runner);
            PlayerController mole = Runner;
            if (dead)
            {
                Runner.RatStateVar.Value = State.Dead;
                Runner.ControllingClientIdVar.Value = 999;
                var ghost = new GhostController
                {
                    OwnerClientId = Runner.OwnerClientId,
                    ControllingClientIdVar = new(Runner.OwnerClientId),
                    NetworkObjectId = 9342
                };
                Game.Ghosts.Add(ghost);
                mole = ghost;
            }
            Tick(Time.time + .5f);
            int sent = Bus.Sent.Count, shows = UiProbe.TarotShows;
            var request = new TarotRequest { Caster = Fighter.NetworkObjectId, Target = Fighter.NetworkObjectId, At = Net.ServerTime.Time };
            Fighter.HungerAmountVar.Value = .25f;
            Scout.HungerAmountVar.Value = .5f;
            // The first living partner in scene order is the mole until its owner becomes a ghost.
            UnityEngine.Random.Pick = (low, high) => high == 8 ? (int)TarotCard.Lovers - 1 : 0;
            Bus.Inject(Fighter.OwnerClientId, CardPacket(request));
            UnityEngine.Random.Pick = null;
            var notices = Bus.Sent.Skip(sent).Where(m => m.Bytes.Length == 39).ToArray();
            Require(notices.Select(m => m.Id).OrderBy(id => id).SequenceEqual(new[] { mole.OwnerClientId, Fighter.OwnerClientId, Scout.OwnerClientId }) &&
                Last(Fighter).Wait == 30 && UiProbe.TarotShows == shows && !UiProbe.Tarot.HasValue,
                $"all three rat seats including the mole receive the result and the host chef does not (ghost={dead})");
            var card = notices.Single(m => m.Id == mole.OwnerClientId).Bytes;
            var result = Decode<TarotResult>(card);
            var partner = dead ? Scout : Runner;
            float shared = dead ? .375f : .625f;
            Require(result.Card == TarotCard.Lovers && result.Partner == partner.NetworkObjectId &&
                result.ShareDelta == (dead ? 12 : 38) && Fighter.HungerAmountVar.Value == shared &&
                partner.HungerAmountVar.Value == shared && notices.All(m => m.Bytes.SequenceEqual(card)),
                "Lovers can select a living mole and skips its abandoned body after death");
            AsGuest(mole, messages =>
            {
                var frame = Decode<Frame>(UiProbe.LocalFrame);
                Require(frame.MoleOwnerPlusOne == mole.OwnerClientId + 1 && frame.Job == (dead ? Job.Ghost : Job.Mole),
                    "the recipient remains the recruited player's current body");
                messages.Inject(0, card);
                Require(UiProbe.TarotShows == shows + 1 && UiProbe.Tarot?.Partner == partner.NetworkObjectId &&
                    UiProbe.Tarot?.ShareDelta == result.ShareDelta,
                    $"the mole sees the same Lovers result as its teammates (ghost={dead})");
            });
        }

        ShepherdRound(3, first: Job.Tarot);
        Recruit(Fighter);
        Runner.FirstPersonCameraPosition.position = Runner.CharacterController.bounds.center;
        Runner.FirstPersonCameraPosition.forward = new Vector3(1);
        Fighter.CharacterController.transform.position = new Vector3(.5f);
        GunRange.Objects = new[] { GunTarget(Fighter) };
        void DrawForMole(TarotCard card)
        {
            UnityEngine.Random.Pick = (low, high) => high == 8 ? (int)card - 1 : null;
            int sent = Bus.Sent.Count;
            InputController.instance.taunt = true;
            Draw();
            UnityEngine.Random.Pick = null;
            Require(UiProbe.Tarot?.Target == Fighter.NetworkObjectId && UiProbe.Tarot?.Card == (byte)card &&
                Last(Fighter).Job == Job.Mole && Last(Runner).Wait == 30 &&
                Bus.Sent.Skip(sent).Where(m => m.Bytes.Length == 39).Select(m => m.Id).OrderBy(id => id)
                    .SequenceEqual(new[] { Fighter.OwnerClientId, Scout.OwnerClientId }),
                $"{card} can directly target the recruited rat without sending the chef a card");
        }
        int alerts = Game.alerts.Count;
        var sign = CarryForMove(Fighter, 9343, sign: true);
        DrawForMole(TarotCard.Tower);
        Require(!Fighter.HeldObject && !sign.HeldBy && sign.Drops == 1 && Game.alerts.Count == alerts + 1 && Game.alerts.Last() == .5f,
            "the mole drops cargo and the original Tower alarm still fires once at its location");
        Tick(Time.time + 30);
        Fighter.RatStateVar.Value = State.Stunned;
        DrawForMole(TarotCard.Judgement);
        Require(Fighter.ReviveRequests == 1, "Judgement requests a native wake-up for the stunned mole");
        Fighter.RatStateVar.Value = State.Normal;
        Tick(Time.time + 30);
        Fighter.HungerAmountVar.Value = .875f;
        DrawForMole(TarotCard.WheelDown);
        Tick(Time.time + .5f);
        Require(Fighter.HungerAmountVar.Value == .625f, "the mole shares the team's Wheel penalty");
        GunRange.Objects = null;
    }

    private static void CheckCagedTarot(ConfigEntry<int> slots)
    {
        foreach (var (wildcard, self) in new[] { (false, false), (false, true), (true, false), (true, true) })
        {
            SeatPlayers(2, 2);
            JobSwitch(Job.Wildcard).Value = wildcard;
            slots.Value = 1;
            ReportTaskVersions(RatLab.API.Panel.Version);
            StartRound(Time.time + 1);
            Runner.caged = Fighter.caged = true;
            Runner.HungerAmountVar.Value = Fighter.HungerAmountVar.Value = .25f;
            Runner.FirstPersonCameraPosition.position = Runner.CharacterController.bounds.center;
            Runner.FirstPersonCameraPosition.forward = new Vector3(1);
            Fighter.CharacterController.transform.position = new Vector3(.5f);
            GunRange.Objects = new[] { GunTarget(Fighter) };
            var start = Last(Runner);
            Require(start.Job == Job.Tarot && (start.RotationAt > 0) == wildcard && Runner.IsInCage(),
                $"the caged reader owns the expected fixed or borrowed skill (wildcard={wildcard})");
            int shows = UiProbe.TarotShows;
            void Press()
            {
                InputController.instance.taunt = true;
                Draw();
            }
            Physics.Wall = true;
            Press();
            Physics.Wall = false;
            var sign = CarryForMove(Runner, 9341, sign: true);
            Press();
            sign.Drop(Runner);
            Runner.RatStateVar.Value = State.Stunned;
            Press();
            Runner.RatStateVar.Value = State.Normal;
            Require(UiProbe.TarotShows == shows && Last(Runner).Wait == 0,
                "a wall, held object or stun prevents the caged draw without redirecting it");
            if (self)
                GunRange.Objects = null;
            Press();
            Press();
            Require(UiProbe.TarotShows == shows + 1 && Last(Runner).Wait == 30 &&
                UiProbe.Tarot?.Target == (self ? Runner : Fighter).NetworkObjectId &&
                Runner.HungerAmountVar.Value == (self ? 1 : .25f) && Fighter.HungerAmountVar.Value == (self ? .25f : 1),
                $"a caged reader draws once for the chosen body (wildcard={wildcard}, self={self})");
            GunRange.Objects = null;
        }
        slots.Value = 3;
        JobSwitch(Job.Wildcard).Value = false;
    }

    private static void CheckRemoteTarot()
    {
        SeatPlayers(3, 3);
        EnterLobby(Time.time + 1);
        StartRound(Time.time + 1, new[] { Job.None, Job.Tarot, Job.None }, ChefStyle.Gambler);
        var request = new TarotRequest { Caster = Fighter.NetworkObjectId, Target = Runner.NetworkObjectId, At = Net.ServerTime.Time };
        Fighter.caged = true;
        Runner.RatStateVar.Value = State.Stunned;
        Runner.HungerAmountVar.Value = .375f;
        int sent = Bus.Sent.Count;
        var packet = CardPacket(request);
        Bus.Inject(Scout.OwnerClientId, packet);
        Bus.Inject(Fighter.OwnerClientId, packet, TestProtocol.PreviousChannel);
        Runner.NetworkObjectId += 1000;
        Bus.Inject(Fighter.OwnerClientId, packet);
        Runner.NetworkObjectId -= 1000;
        Runner.CharacterController.transform.position = new Vector3(.76f);
        Bus.Inject(Fighter.OwnerClientId, packet);
        Runner.CharacterController.transform.position = new Vector3(.75f);
        var timer = new EmergencyInteractable();
        UiProbe.Interactables = new Interactable[] { timer };
        timer.StartInteract(Fighter);
        Bus.Inject(Fighter.OwnerClientId, packet);
        timer.StopInteract(Fighter);
        UiProbe.Interactables = Array.Empty<Interactable>();
        Require(Bus.Sent.Count == sent && Last(Fighter).Wait == 0,
            "a wrong sender, old channel, replaced body, distant target or active timer cannot consume a draw");
        Time.time += .375f;
        Bus.Inject(Fighter.OwnerClientId, packet);
        Require(Bus.Sent.Count == sent && Last(Fighter).Wait == 0,
            "the same valid bodies cannot spend an out-of-date reading");
        request.At = Net.ServerTime.Time;
        UnityEngine.Random.Pick = (low, high) => high == 8 ? (int)TarotCard.Judgement - 1 : null;
        Bus.Inject(Fighter.OwnerClientId, CardPacket(request));
        UnityEngine.Random.Pick = null;
        Require(Runner.ReviveRequests == 1 && Runner.RatStateVar.Value == State.Normal && Runner.HungerAmountVar.Value == .375f &&
            Last(Fighter).Wait == 30 && UiProbe.Tarot?.Card == (byte)TarotCard.Judgement,
            "a valid remote reading wakes the local owner without healing or feeding it");
        Tick(Time.time + 30);
        request.At = Net.ServerTime.Time - .125;
        sent = Bus.Sent.Count;
        Bus.Inject(Fighter.OwnerClientId, CardPacket(request));
        Require(Bus.Sent.Count == sent && Last(Fighter).Wait == 0 && Runner.ReviveRequests == 1,
            "an input sampled during cooldown cannot be spent after the deadline");
        AsGuest(Fighter, messages =>
        {
            Fighter.FirstPersonCameraPosition.position = Fighter.CharacterController.bounds.center;
            Fighter.FirstPersonCameraPosition.forward = new Vector3(1);
            GunRange.Objects = new[] { GunTarget(Runner) };
            InputController.instance.taunt = true;
            Draw();
            GunRange.Objects = null;
            request.At = Fighter.NetworkManager.ServerTime.Time;
            var sent = messages.Sent.Single();
            Require(sent.Id == 0 && sent.Channel == TestProtocol.Channel && sent.Bytes.SequenceEqual(CardPacket(request)) &&
                !UiProbe.Tarot.HasValue, "the guest sends only the chosen identities and sample time before any result");
        });
    }

    private static void CheckGamble()
    {
        // The host watches from outside the circle. Only the two remote seats should get a private table.
        void Begin()
        {
            SeatPlayers(3, 3);
            ReportTaskVersions(RatLab.API.Panel.Version);
            StartRound((float)Math.Ceiling(Time.time + 1));
            Runner.CharacterController.transform.position = new Vector3(-7);
            Fighter.CharacterController.transform.position = new Vector3(6);
            Scout.CharacterController.transform.position = new Vector3(7);
            Chef.CharacterController.transform.position = Vector3.zero;
        }
        static byte[] Choose(byte bowl, uint turn = 1) => CardPacket(new GambleChoice { Turn = turn, Bowl = bowl });
        (ulong Id, byte[] Bytes, GambleNotice Notice)[] Notices(int sent) => Bus.Sent.Skip(sent)
            .Where(m => m.Bytes.Length == 31).Select(m => (m.Id, m.Bytes, Decode<GambleNotice>(m.Bytes))).ToArray();
        void Arm(uint turn = 1)
        {
            int sent = Bus.Sent.Count;
            UnityEngine.Random.Pick = (low, high) => low == 1 && high == 4 ? 2 : null;
            Request(Chef.OwnerClientId, 0);
            UnityEngine.Random.Pick = null;
            var pair = Notices(sent);
            Require(pair.Length == 2 && pair.All(p => p.Notice.Result == GambleResult.Pending && p.Notice.Turn == turn &&
                p.Notice.Until == Net.ServerTime.Time + 5 && p.Notice.Choice == 0) &&
                pair.Single(p => p.Id == 3).Notice is { Side: GambleSide.Chef, Bowl: 0 } chef && chef.Actor == Chef.NetworkObjectId &&
                pair.Single(p => p.Id == 1).Notice is { Side: GambleSide.Rat, Bowl: 2 } rat && rat.Actor == Fighter.NetworkObjectId &&
                Last(Chef).Wait == 30 && Runner.CanControlCharacter(), "only the chosen rat learns the secret before the guess");
        }

        Begin();
        int sent = Bus.Sent.Count;
        Fighter.CharacterController.transform.position = new Vector3(6.01f);
        Request(3, 0);
        Fighter.CharacterController.transform.position = new Vector3(6);
        Physics.Wall = true;
        Request(3, 0);
        Physics.Wall = false;
        var cheese = Chef.HoldCheese(9360);
        Request(3, 0);
        cheese.Drop(Chef);
        var timer = new EmergencyInteractable();
        UiProbe.Interactables = new Interactable[] { timer };
        timer.StartInteract(Fighter);
        Request(3, 0);
        timer.StopInteract(Fighter);
        UiProbe.Interactables = Array.Empty<Interactable>();
        Require(Bus.Sent.Count == sent && Last(Chef).Wait == 0, "range, a wall, held cargo and an active timer each prevent a table");
        var sign = CarryForMove(Fighter, 9361, sign: true);
        Arm();
        sent = Bus.Sent.Count;
        Fighter.Grab(Chef);
        sign.StartInteract(Fighter);
        timer.StartInteract(Chef);
        Bus.Inject(Fighter.OwnerClientId, Choose(2));
        Bus.Inject(3, Choose(0));
        Bus.Inject(3, Choose(2, 2));
        Bus.Inject(3, Choose(2), TestProtocol.PreviousChannel);
        Require(Bus.Sent.Count == sent && !Chef.HeldRat && Fighter.pickup.grabs == 0 && !Fighter.HeldObject &&
            !timer.IsTimingVar.Value && sign.Drops == 1 && sign.Pickups == 1,
            "a pending game drops cargo once and rejects stale pickups, grabs, timers and unrelated choices");
        Bus.Inject(3, Choose(2));
        var result = Notices(sent);
        Require(result.Length == 2 && result.All(p => p.Notice is { Result: GambleResult.Hit, Choice: 2, Bowl: 2 }) &&
            Chef.HeldRat == Fighter && Fighter.IsHeldByChef && Fighter.pickup.grabs == 1,
            "a correct guess makes one native two-way grab");
        sent = Bus.Sent.Count;
        Bus.Inject(3, Choose(2));
        Bus.Inject(3, Choose(1));
        Require(Bus.Sent.Count == sent && Fighter.pickup.grabs == 1, "a resolved turn cannot be guessed again");

        Begin();
        sent = Bus.Sent.Count;
        Arm();
        var pending = Notices(sent);
        sent = Bus.Sent.Count;
        Bus.Inject(3, Choose(1));
        var miss = Notices(sent);
        Bus.Inject(3, Choose(2));
        Require(miss.Length == 2 && miss.All(p => p.Notice is { Result: GambleResult.Miss, Choice: 1, Bowl: 2 }) &&
            Notices(sent).Length == 2 && !Chef.HeldRat && !Fighter.IsHeldByChef && Fighter.pickup.grabs == 0,
            "a wrong guess cannot be replaced with the revealed answer");
        var chefFrame = Snapshot(Chef);
        AsGuest(Fighter, messages =>
        {
            messages.Inject(0, pending.Single(p => p.Id == 1).Bytes);
            Fighter.Velocity = new Vector3(1, -.125f, 1);
            Fighter.TapJump();
            Fighter.PhysicsTick();
            Require(!Fighter.CanControlCharacter() && Fighter.Velocity == new Vector3(0, -.125f) && !Fighter.IsSprinting &&
                Fighter.NativeJumps == 0, "the chosen guest cannot sprint or jump and keeps vertical velocity");
            messages.Inject(0, miss.Single(p => p.Id == 1).Bytes);
            Fighter.PhysicsTick();
            Require(Fighter.CanControlCharacter() && Fighter.NativeJumps == 0, "settlement releases the rat without replaying jump");
        });
        AsGuest(Chef, messages =>
        {
            messages.Inject(0, pending.Single(p => p.Id == 3).Bytes);
            Chef.Velocity = new Vector3(1, -.125f, 1);
            Chef.PhysicsTick();
            UiProbe.ChooseBowl(1, 1);
            Require(!Chef.CanControlCharacter() && Chef.Velocity == new Vector3(0, -.125f) &&
                messages.Sent.Single().Bytes.SequenceEqual(Choose(1)), "the chef sends a turn and bowl without a target or answer");
            messages.Inject(0, miss.Single(p => p.Id == 3).Bytes);
            Require(Chef.CanControlCharacter(), "the guest chef regains control on a miss");
        }, chefFrame);

        Begin();
        Arm();
        sent = Bus.Sent.Count;
        Time.time += 5;
        Bus.Inject(3, Choose(2));
        Tick(Time.time);
        Bus.Inject(3, Choose(2));
        result = Notices(sent);
        Require(result.Length == 2 && result.All(p => p.Notice is { Result: GambleResult.Timeout, Choice: 0, Bowl: 2 }) &&
            Fighter.pickup.grabs == 0 && Last(Chef).Wait == 25, "a guess at or after the deadline cannot grab the rat");
        Tick(Time.time + 25);
        Arm(2);
        sent = Bus.Sent.Count;
        Bus.Inject(3, Choose(2));
        Require(Bus.Sent.Count == sent && !Chef.HeldRat, "a late first guess cannot settle the next turn");
        RatLab.API.Capture.BlockGrabs(Chef, .25f);
        Bus.Inject(3, Choose(2, 2));
        result = Notices(sent);
        Require(result.Length == 2 && result.All(p => p.Notice.Result == GambleResult.Cancelled) &&
            !Chef.HeldRat && !Fighter.IsHeldByChef && Fighter.pickup.grabs == 0,
            "a correct answer cannot bypass the live grab ban or announce a successful grab");

        foreach (bool chef in new[] { true, false })
        {
            Begin();
            Arm();
            sent = Bus.Sent.Count;
            PlayerController replaced = chef ? Chef : Fighter;
            replaced.NetworkObjectId += 1000;
            Bus.Inject(3, Choose(2));
            Tick(Time.time + .5f);
            replaced.NetworkObjectId -= 1000;
            Bus.Inject(3, Choose(2));
            result = Notices(sent);
            Require(result.Length == 1 && result[0].Id != replaced.OwnerClientId &&
                result[0].Notice is { Result: GambleResult.Cancelled, Choice: 0, Bowl: 0 } && !Chef.HeldRat &&
                !Fighter.IsHeldByChef && Fighter.pickup.grabs == 0, $"replacing the {(chef ? "chef" : "rat")} body retires the old choice");
        }
    }
}
