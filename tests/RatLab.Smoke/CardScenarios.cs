using System;
using System.Linq;
using BepInEx.Configuration;
using RatLab.Advanced;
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
            Bus.Inject(Fighter.OwnerClientId, ActionPacket(request));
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
        var packet = ActionPacket(request);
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
        Bus.Inject(Fighter.OwnerClientId, ActionPacket(request));
        UnityEngine.Random.Pick = null;
        Require(Runner.ReviveRequests == 1 && Runner.RatStateVar.Value == State.Normal && Runner.HungerAmountVar.Value == .375f &&
            Last(Fighter).Wait == 30 && UiProbe.Tarot?.Card == (byte)TarotCard.Judgement,
            "a valid remote reading wakes the local owner without healing or feeding it");
        Tick(Time.time + 30);
        request.At = Net.ServerTime.Time - .125;
        sent = Bus.Sent.Count;
        Bus.Inject(Fighter.OwnerClientId, ActionPacket(request));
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
            Require(sent.Id == 0 && sent.Channel == TestProtocol.Channel && sent.Bytes.SequenceEqual(ActionPacket(request)) &&
                !UiProbe.Tarot.HasValue, "the guest sends only the chosen identities and sample time before any result");
        });
    }

    private static void CheckGamble()
    {
        // The host watches from outside the circle. Only the two remote seats should get a preparation notice.
        void Begin()
        {
            SeatPlayers(3, 3);
            ReportTaskVersions(RatLab.API.Panel.Version);
            StartRound((float)Math.Ceiling(Time.time + 1));
            Runner.CharacterController.transform.position = new Vector3(-7);
            Fighter.CharacterController.transform.position = new Vector3(6);
            Scout.CharacterController.transform.position = new Vector3(7);
            Chef.CharacterController.WorldExtents = new Vector3(.3f, .9f, .3f);
            Chef.CharacterController.transform.position = Vector3.zero;
        }

        static byte[] Ready(PlayerController actor, uint turn = 1) =>
            ActionPacket(new GambleReady { Turn = turn, Actor = actor.NetworkObjectId });
        static (ulong Id, byte[] Bytes, GambleNotice Notice)[] Notices(int start) => Bus.Sent.Skip(start)
            .Where(m => m.Bytes.Length == 54).Select(m => (m.Id, m.Bytes, Decode<GambleNotice>(m.Bytes))).ToArray();
        int cursor = 0;
        uint turn = 0;
        RatEnterable[] bowls = null;
        (byte[] Chef, byte[] Rat) Pair(GambleResult phase, double? deadline = null)
        {
            var pair = Notices(cursor);
            cursor = Bus.Sent.Count;
            Require(pair.Length == 2 && pair.All(p => p.Notice.Valid && p.Notice.Turn == turn &&
                p.Notice.Result == phase && (deadline == null || p.Notice.Until == deadline)) &&
                pair.Single(p => p.Id == 3).Notice is { Side: GambleSide.Chef, Bowl: 0 } chef && chef.Actor == Chef.NetworkObjectId &&
                pair.Single(p => p.Id == 1).Notice is { Side: GambleSide.Rat } rat && rat.Actor == Fighter.NetworkObjectId &&
                (phase == GambleResult.Preparing ? rat.Bowl == 2 && rat.Left == chef.Left && rat.Middle == chef.Middle &&
                    rat.Right == chef.Right : pair.All(p => p.Notice.Bowl == 0 && p.Notice.Left == 0 &&
                        p.Notice.Middle == 0 && p.Notice.Right == 0)),
                $"only both original participants get {phase}, with the answer only for the rat during preparation");
            return (pair.Single(p => p.Id == 3).Bytes, pair.Single(p => p.Id == 1).Bytes);
        }
        (byte[] Chef, byte[] Rat) Arm(uint number = 1)
        {
            turn = number;
            cursor = Bus.Sent.Count;
            UnityEngine.Random.Pick = (low, high) => low == 1 && high == 4 ? 2 : null;
            Request(Chef.OwnerClientId, 0);
            UnityEngine.Random.Pick = null;
            var pair = Pair(GambleResult.Preparing);
            var notice = Decode<GambleNotice>(pair.Chef);
            bowls = new[] { notice.Left, notice.Middle, notice.Right }
                .Select(id => (RatEnterable)Net.SpawnManager.SpawnedObjects[id].Child).ToArray();
            Require(bowls.All(b => b.IsSpawned && b.NetworkObjectId == b.Pickup.NetworkObjectId) &&
                Last(Chef).Wait == 30 && Runner.CanControlCharacter(), "three distinct native bowls spawn while the host keeps playing");
            return pair;
        }
        (byte[] Chef, byte[] Rat) Enter(bool ratFirst = false)
        {
            // Simulate the two owner transforms reaching the host, then the full native enter RPC.
            var table = bowls[1].transform.position;
            Chef.CharacterController.transform.position = table + new Vector3(0, -1.05f, -1.3f);
            Fighter.CharacterController.transform.position = table + Vector3.up * .01f;
            Bus.Inject(1, Ready(Fighter, turn));
            Bus.Inject(3, Ready(Chef, turn));
            Tick(Time.time + .125f);
            Require(Fighter.EnteredObject == bowls[1] && bowls[1].EnteredBy == Fighter && bowls[1].OwnerClientId == 1,
                "the host enters the matched body only after arrival at its own bowl");
            PlayerController first = ratFirst ? Fighter : Chef;
            PlayerController last = ratFirst ? Chef : Fighter;
            Bus.Inject(first.OwnerClientId, Ready(first, turn));
            Bus.Inject(first.OwnerClientId, Ready(first, turn));
            Bus.Inject(2, Ready(last, turn));
            Bus.Inject(last.OwnerClientId, Ready(last, turn + 1));
            Bus.Inject(last.OwnerClientId, Ready(last, turn), TestProtocol.PreviousChannel);
            Tick(Time.time + .125f);
            Require(Notices(cursor).Length == 0, "premature, duplicate, foreign and outdated readiness cannot open the table");
            Bus.Inject(last.OwnerClientId, Ready(last, turn));
            Tick(Time.time + .125f);
            return Pair(GambleResult.Pending, Net.ServerTime.Time + Tuning.Current.GambleSeconds);
        }
        void Face(Vector3 point)
        {
            var eye = Chef.CameraPositionTransform;
            eye.position = Chef.CharacterController.bounds.center;
            eye.forward = (point - eye.position).normalized;
        }
        void Lift(int index)
        {
            var item = bowls[index].Pickup;
            Face(item.transform.position);
            double lift = Net.ServerTime.Time;
            item.CompleteInstantInteraction(Chef);
            Fighter.Grab(Chef);
            Tick(Time.time + .0625f);
            Pair(GambleResult.Lifting, lift + .15);
            item.Drop(Chef);
            Tick(Time.time + .0625f);
            Require(Chef.HeldObject == item && item.HeldBy == Chef && item.Pickups == 1 && item.Drops == 0 &&
                !Chef.HeldRat && Fighter.pickup.grabs == 0 && Notices(cursor).Length == 0,
                "a native lift cannot be rushed by dropping the bowl or grabbing the rat early");
            Tick(Time.time + .03125f);
            Require(!Chef.HeldObject && !item.HeldBy && !item.IsSpawned && item.Drops == 1,
                "the server releases and removes the lifted bowl after 150 ms");
        }
        void Chase()
        {
            Lift(1);
            Pair(GambleResult.Chasing, Net.ServerTime.Time + 1.4);
            Face(Fighter.CharacterController.bounds.center);
            Require(!Fighter.EnteredObject && !Chef.IsHoldingItem && Fighter.pickup.grabs == 0,
                "revealing the rat opens the chase without awarding a capture");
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
        Require(Bus.Sent.Count == sent && Last(Chef).Wait == 0, "range, a wall, held cargo and an active timer each prevent a wager");
        var sign = CarryForMove(Fighter, 9361, sign: true);
        Arm();
        Fighter.Grab(Chef);
        sign.StartInteract(Fighter);
        timer.StartInteract(Chef);
        bowls[0].LetRatEnterServerRpc(new(Scout));
        Require(!Chef.HeldRat && Fighter.pickup.grabs == 0 && !Fighter.HeldObject &&
            !timer.IsTimingVar.Value && sign.Drops == 1 && sign.Pickups == 1 && !Scout.EnteredObject,
            "preparation drops cargo once and blocks stale grabs, timers and an outsider entering a stage bowl");
        Enter();
        bowls[1].LetRatLeaveServerRpc();
        Face(bowls[1].transform.position);
        Physics.Wall = true;
        bowls[1].Pickup.CompleteInstantInteraction(Chef);
        Physics.Wall = false;
        Require(!Chef.HeldObject && Fighter.EnteredObject == bowls[1], "cover survives a manual exit and a lift through a wall");
        Chase();
        Scout.Grab(Chef);
        Physics.Wall = true;
        Fighter.Grab(Chef);
        Physics.Wall = false;
        Require(!Chef.IsHoldingItem && Fighter.pickup.grabs == 0 && Scout.pickup.grabs == 0,
            "the chase rejects bystanders and grabs through walls");
        Fighter.Grab(Chef);
        Fighter.Grab(Chef);
        Tick(Time.time + .125f);
        Pair(GambleResult.Hit);
        Require(Chef.HeldRat == Fighter && Fighter.IsHeldByChef && Fighter.pickup.grabs == 1 &&
            bowls.All(b => !b.IsSpawned), "one legal second interaction preserves both native grip links through cleanup");

        Begin();
        var opening = Arm();
        var pending = Enter(ratFirst: true);
        Chef.PossibleInteractables.Add(bowls[0].Pickup);
        Fighter.LastInteractedInteractables.Add(bowls[1]);
        Lift(0);
        var miss = Pair(GambleResult.Miss);
        Require(!Chef.IsHoldingItem && !Fighter.EnteredObject && Fighter.pickup.grabs == 0 && bowls.All(b => !b.IsSpawned) &&
            !Chef.PossibleInteractables.Contains(bowls[0].Pickup) && !Fighter.LastInteractedInteractables.Contains(bowls[1]),
            "a wrong lift releases the rat, removes every bowl and clears pending and previous interaction references");
        var points = bowls.Select(b => b.transform.position).ToArray();
        var chefFrame = Snapshot(Chef);
        var ratFrame = Snapshot(Fighter);
        foreach (bool cook in new[] { false, true })
        {
            PlayerController local = cook ? Chef : Fighter;
            var home = local.CharacterController.transform.position = new Vector3(cook ? 0 : 6);
            Chef.CameraPositionTransform.position = Chef.CharacterController.bounds.center;
            AsGuest(local, messages =>
            {
                var preparation = cook ? opening.Chef : opening.Rat;
                messages.Inject(0, preparation);
                Draw();
                Require(!local.CanControlCharacter() && local.CharacterController.transform.position == home &&
                    messages.Sent.Count == 0, "a delayed bowl spawn keeps the guest at home without a ready packet");
                var replicas = bowls.Select((b, i) => RatEnterable.Spawn(b.NetworkObjectId, points[i])).ToArray();
                Draw();
                Require(local.CharacterController.transform.position != home && messages.Sent.Count == 0,
                    "arrival alone cannot acknowledge a table before both occupation links arrive");
                if (!cook)
                {
                    Fighter.Velocity = new Vector3(1, -.125f, 1);
                    Fighter.TapJump();
                    Fighter.PhysicsTick();
                    Require(Fighter.Velocity == new Vector3(0, -.125f) && !Fighter.IsSprinting &&
                        Fighter.NativeJumps == 0, "preparation stops horizontal movement and buffered jumping");
                }
                Fighter.CharacterController.transform.position = points[1] + Vector3.up * .01f;
                Fighter.EnteredObject = replicas[1];
                Draw();
                Require(messages.Sent.Count == 0, "a one-sided occupancy update cannot release the preparation screen");
                replicas[1].EnteredBy = Fighter;
                replicas[1].OwnerClientId = Fighter.OwnerClientId;
                Draw();
                Draw();
                Require(messages.Sent.Single().Bytes.SequenceEqual(Ready(local)),
                    "the guest sends only one 16-byte ready packet with the original turn and actor");
                messages.Inject(0, cook ? pending.Chef : pending.Rat);
                Draw();
                Require(local.CanControlCharacter() && UiProbe.BowlAnswer == (cook ? 0 : 2),
                    "the eight-second choice opens normal control while only the rat sees its slot");
                if (cook)
                {
                    Chef.PossibleInteractables.AddRange(new Interactable[] { replicas[0].Pickup, Fighter.pickup, sign });
                    Chef.Interact();
                    Require(Chef.PossibleInteractables.SequenceEqual(new[] { replicas[0].Pickup }),
                        "the chef can interact only with a real bowl already under the crosshair");
                }
                else
                {
                    Fighter.TapJump();
                    Fighter.IsSprinting = true;
                    Fighter.PhysicsTick();
                    Require(Fighter.NativeJumps == 1 && Fighter.IsSprinting && Fighter.MoveDuringStep == InputController.instance.Move,
                        "after preparation the rat retains native movement, jumping and sprinting");
                }
                Fighter.EnteredObject = null;
                replicas[1].EnteredBy = null;
                messages.Inject(0, cook ? miss.Chef : miss.Rat);
                messages.Inject(0, preparation);
                Draw();
                Require(local.CanControlCharacter() && local.CharacterController.transform.position == home &&
                    messages.Sent.Count == 1, "a miss returns the owner once and ignores delayed preparation");
            }, cook ? chefFrame : ratFrame);
        }

        Begin();
        Arm();
        Enter();
        Time.time += Tuning.Current.GambleSeconds;
        Face(bowls[1].transform.position);
        bowls[1].Pickup.CompleteInstantInteraction(Chef);
        Tick(Time.time);
        Pair(GambleResult.Timeout);
        Require(!Chef.HeldRat && bowls[1].Pickup.Pickups == 0 && !Fighter.EnteredObject,
            "a lift at the eight-second deadline is rejected and the timeout leaves no occupant");
        Fighter.Grab(Chef);
        Chef.CharacterController.transform.position = Vector3.zero;
        Fighter.Grab(Chef);
        Require(Fighter.pickup.grabs == 0 && !Chef.HeldRat, "the old grab stays blocked while either body is still on stage");
        Fighter.CharacterController.transform.position = new Vector3(6);
        Tick(Time.time + Tuning.Current.GambleCooldown - Tuning.Current.GambleSeconds);
        Arm(2);
        Bus.Inject(3, Ready(Chef));
        Bus.Inject(1, Ready(Fighter));
        Tick(Time.time + 5);
        Pair(GambleResult.Cancelled);

        Begin();
        Arm();
        Enter();
        Chase();
        RatLab.API.Capture.BlockGrabs(Chef, .25f);
        Fighter.Grab(Chef);
        Time.time += 1.41f;
        Fighter.Grab(Chef);
        Tick(Time.time);
        Pair(GambleResult.Escaped);
        Require(!Chef.HeldRat && !Fighter.IsHeldByChef && Fighter.pickup.grabs == 0,
            "neither a live grab ban nor a grab after the chase deadline can award a catch");
        Fighter.CharacterController.transform.position = Vector3.zero;
        Fighter.Grab(Chef);
        Require(Fighter.pickup.grabs == 0, "a chef still on stage cannot grab a rat already back in the restaurant");
        Chef.CharacterController.transform.position = Vector3.zero;
        Fighter.Grab(Chef);
        Require(Chef.HeldRat == Fighter && Fighter.IsHeldByChef, "ordinary captures resume once both players return");

        foreach (bool chef in new[] { true, false })
        {
            Begin();
            Arm();
            Enter();
            PlayerController replaced = chef ? Chef : Fighter;
            replaced.NetworkObjectId += 1000;
            Tick(Time.time + .5f);
            replaced.NetworkObjectId -= 1000;
            var result = Notices(cursor);
            Require(result.Length == 1 && result[0].Id != replaced.OwnerClientId &&
                result[0].Notice.Result == GambleResult.Cancelled && !Chef.HeldRat &&
                !Fighter.IsHeldByChef && Fighter.pickup.grabs == 0 && bowls.All(b => !b.IsSpawned),
                $"replacing the {(chef ? "chef" : "rat")} body cancels only the original turn");
        }
    }
}
