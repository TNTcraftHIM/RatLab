using System;
using System.Linq;
using BepInEx.Configuration;
using RatLab.Advanced;
using UnityEngine;
using State = RatController.RatState;

internal static partial class Scenarios
{
    private static readonly TarotCard[] Tickets = new[]
    {
        (TarotCard.Hierophant, 2), (TarotCard.Death, 2), (TarotCard.Fool, 4), (TarotCard.Angel, 2), (TarotCard.World, 2),
        (TarotCard.Sun, 6), (TarotCard.Moon, 6), (TarotCard.WheelUp, 12), (TarotCard.WheelDown, 10),
        (TarotCard.Tower, 3), (TarotCard.HangedMan, 8), (TarotCard.Lovers, 12), (TarotCard.Devil, 3),
        (TarotCard.Magician, 16), (TarotCard.Star, 12)
    }.SelectMany(pair => Enumerable.Repeat(pair.Item1, pair.Item2)).ToArray();

    private static int TarotTicket(TarotCard card) => Array.IndexOf(Tickets, card);
    private static readonly TarotCard[] Cards = Tickets.Distinct().ToArray();
    private static ConfigEntry<int> Chance(TarotCard card) => (ConfigEntry<int>)_advanced.Config.Items[("Tarot", card.ToString())];

    // At 5% Angel and 0% Death, Magician has the smallest remainder of the automatic cards.
    private static int CustomChance(TarotCard card) => card switch
    {
        TarotCard.Angel => 5,
        TarotCard.Death => 0,
        TarotCard.Magician => 15,
        _ => Tickets.Count(t => t == card)
    };

    private static void CheckTarotWeights()
    {
        var tickets = Enumerable.Range(0, 100);
        var draw = tickets.Select(ticket =>
            TarotRules.Draw(limit => limit == 100 ? ticket : throw new InvalidOperationException("Expected 100 tickets.")));
        Require(draw.SequenceEqual(Tickets) &&
            tickets.Select(TarotOdds.Default.CardAt).SequenceEqual(Tickets),
            "the default deck maps all 100 tickets to the v53 weights in order");
        var custom = Enumerable.Repeat(-1, 15).ToArray();
        custom[(int)TarotCard.Angel - 1] = 5;
        custom[(int)TarotCard.Death - 1] = 0;
        Require(TarotOdds.TryCreate(custom, out var odds) && Cards.All(card => odds[card] == CustomChance(card)) &&
            tickets.Select(odds.CardAt).SequenceEqual(Cards.SelectMany(card => Enumerable.Repeat(card, CustomChance(card)))),
            "the fixed five and zero leave 95 tickets to the original weights with a deterministic remainder");
        foreach (var (deck, angels) in new[] { (TarotOdds.Default, 2), (odds, 5) })
        {
            int rolls = 0;
            var final = tickets.Select(ticket => TarotRules.LastDraw(limit =>
            {
                rolls++;
                return limit == 100 ? ticket : throw new InvalidOperationException("Expected 100 first-death tickets.");
            }, deck)).ToArray();
            Require(rolls == 100 && final.Count(c => c == TarotCard.Angel) == angels &&
                final.Count(c => c == TarotCard.Fool) == 100 - angels,
                $"first death keeps exactly {angels} Angel tickets and converts every other draw to Fool");
        }
        var faces = Enumerable.Range(0, 14).Select(index =>
            TarotRules.Reveal(TarotCard.Fool, limit => limit == 14 ? index : throw new InvalidOperationException("Expected 14 faces.")));
        Require(faces.SequenceEqual(Enum.GetValues(typeof(TarotCard)).Cast<TarotCard>()
            .Where(card => card is not (TarotCard.None or TarotCard.Fool))), "each non-Fool face appears once as a decoy");
        foreach (var card in new[] { TarotCard.Star, TarotCard.Magician, TarotCard.Angel })
        {
            var result = new TarotResult { Card = card, Reveal = card, Target = 1, Partner = 0, Until = 4 };
            Require(result.Valid, $"{card} accepts a paired body with network ID zero");
            result.Partner = result.Target;
            Require(!result.Valid, $"{card} cannot name its own recipient as the other body");
            result.Partner = 2;
            result.ShareDelta = 1;
            Require(!result.Valid, $"{card} cannot carry a Lovers percentage");
        }
    }

    private static void CheckCards()
    {
        var jobs = JobDraw.Roles.ToDictionary(job => job, job => JobSwitch(job).Value);
        var styles = JobDraw.Styles.ToDictionary(style => style, style => StyleOption(style).Value);
        var fill = MatchOption("FillRoles");
        var saved = (fill.Value, UnityEngine.Random.Pick, UnityEngine.Random.PickLast, Physics.Wall, GunRange.Objects, UiProbe.Interactables);
        try
        {
            foreach (var job in JobDraw.Roles)
                JobSwitch(job).Value = JobSwitch(job).DefaultValue;
            foreach (var style in JobDraw.Styles)
                StyleOption(style).Value = StyleOption(style).DefaultValue;
            Require(jobs.Count == 11 && styles.Count == 8 && jobs.Keys.All(job => JobSwitch(job).Value) &&
                styles.Keys.All(style => StyleOption(style).Value), "all eleven rat jobs and eight chef styles default on");
            fill.Value = true;
            SeatPlayers(12, 12);
            ReportTaskVersions(RatLab.API.Panel.Version);
            UnityEngine.Random.PickLast = true;
            StartSession(Time.time + 1, Phase.Match);
            var frames = Game.RatControllers.Select(r => Last(r)).ToArray();
            Require(frames.Count(f => f.Job == Job.None) == 0 && frames.Count(f => f.Job == Job.Tarot) == 1 &&
                JobDraw.CanRepeat(frames.Single(f => f.RotationAt > 0).Job) &&
                Last(Chef) is { Style: ChefStyle.Gambler, Cooldown: 30 },
                "fill roles fits all eleven jobs and Gambler keeps its own cooldown in a large room");

            UnityEngine.Random.PickLast = false;
            fill.Value = false;
            foreach (var job in JobDraw.Roles)
                JobSwitch(job).Value = job == Job.Tarot;
            foreach (var style in JobDraw.Styles)
                StyleOption(style).Value = style == ChefStyle.Gambler;
            SeatPlayers(4, 4);
            ReportTaskVersions("0.0.54");
            StartRejectedRound(Time.time + 1);
            Require(!Chef.HeldObject && UiProbe.LocalFrame == null,
                "an older peer prevents the entire card round from opening");
            ReportTaskVersions(RatLab.API.Panel.Version);
            StartSession((float)Math.Ceiling(Time.time + 1), Phase.Match);
            Require(Last(Chef).Style == ChefStyle.Gambler && Last(Runner).Job == Job.Tarot &&
                Game.RatControllers.Skip(1).All(r => Last(r).Job == Job.None),
                "a matched lobby draws Gambler and exactly one Tarot Reader");
            CheckTarotWeights();
            CheckTarotDraws();
            CheckOpeningOdds();
            CheckTarotEffects();
            CheckAngelDelivery(Job.None);
            CheckAngelDelivery(Job.Medium, deferDestroy: true);
            CheckMoleTarot();
            CheckCagedTarot();
            CheckRemoteTarot();
            CheckProjectedTarot();
            CheckGamble();
        }
        finally
        {
            (fill.Value, UnityEngine.Random.Pick, UnityEngine.Random.PickLast, Physics.Wall, GunRange.Objects, UiProbe.Interactables) = saved;
            foreach (var pair in jobs)
                JobSwitch(pair.Key).Value = pair.Value;
            foreach (var pair in styles)
                StyleOption(pair.Key).Value = pair.Value;
            EnterLobby(Time.time + 1);
        }
    }

    private static void CheckOpeningOdds()
    {
        var saved = Cards.ToDictionary(card => card, card => Chance(card).Value);
        var scene = (UiProbe.AllowSceneEffect, GunRange.Objects, UnityEngine.Random.Pick);
        void Begin(ulong players = 3)
        {
            SeatPlayers(players, players);
            ReportTaskVersions(RatLab.API.Panel.Version);
            StartSession(Time.time + 1, Phase.Match);
            Require(Last(Runner).Job == Job.Tarot && Snapshot(Chef).Length == FrameBytes,
                "the real opening draw selects a reader without extending the personal frame");
        }
        void Roll(int ticket, TarotCard expected, int? retry = null)
        {
            Tick(Time.time + 30);
            int rolls = 0, faces = 0, redraws = 0, shows = UiProbe.TarotShows;
            UnityEngine.Random.Pick = (low, high) =>
            {
                if (low == 0 && high == 14)
                {
                    faces++;
                    return 7; // Death is still a possible Fool face even with zero direct tickets.
                }
                if (low == 0 && high == 20 && retry.HasValue)
                {
                    redraws++;
                    return retry.Value;
                }
                if (low != 0 || high != 100)
                    return low;
                rolls++;
                return ticket;
            };
            InputController.instance.taunt = true;
            Draw();
            UnityEngine.Random.Pick = null;
            Require(rolls == 1 && redraws == (retry.HasValue ? 1 : 0) && faces == (expected == TarotCard.Fool ? 1 : 0) &&
                UiProbe.TarotShows == shows + 1 && UiProbe.Tarot?.Card == (byte)expected &&
                UiProbe.Tarot?.Reveal == (byte)(expected == TarotCard.Fool ? TarotCard.Death : expected) &&
                Last(Runner).Wait == 30, $"ticket {ticket} produces one {expected} and spends one cooldown");
        }
        void Deck(params (TarotCard Card, int Percent)[] weights)
        {
            foreach (var card in Cards)
                Chance(card).Value = TarotOdds.Auto;
            foreach (var pair in weights)
                Chance(pair.Card).Value = pair.Percent;
        }
        try
        {
            UiProbe.AllowSceneEffect = true;
            GunRange.Objects = null;
            Chance(TarotCard.Angel).Value = 5;
            Chance(TarotCard.Death).Value = 0;
            Begin();
            // Changes in the running world apply to the next opening only.
            Chance(TarotCard.Angel).Value = Chance(TarotCard.Death).Value = TarotOdds.Auto;
            Chance(TarotCard.Sun).Value = 100;
            Roll(2, TarotCard.Fool);
            Require(UiProbe.Tarot?.Reveal == (byte)TarotCard.Death && !Runner.IsStunnedOrDead(),
                "a disabled Death can appear as a false face but has no effect");
            Roll(3, TarotCard.Fool);
            Roll(5, TarotCard.Fool);
            for (int ticket = 6; ticket <= 10; ticket++)
            {
                var body = (RatController)Game.GetControlledPlayerControllerForClient(1);
                var ghost = DieAndSpawn(body);
                Roll(ticket, TarotCard.Angel);
                Require(!ghost.IsSpawned && Game.GetControlledPlayerControllerForClient(1) is RatController living &&
                    living.NetworkObjectId == UiProbe.Tarot?.Partner, "each Angel ticket revives the available teammate");
            }
            Roll(13, TarotCard.Sun);
            Begin();
            Runner.HungerAmountVar.Value = .25f;
            Roll(0, TarotCard.Sun);
            Require(Runner.HungerAmountVar.Value == 1, "the next opening applies the one-card preset");
            Roll(99, TarotCard.Sun);

            Chance(TarotCard.Moon).Value = 1;
            Begin();
            Roll(20, TarotCard.Moon);
            Require(Runner.HungerAmountVar.Value == 0 && Chance(TarotCard.Sun).Value == 100 && Chance(TarotCard.Moon).Value == 1,
                "an overfull file uses the original deck for play without rewriting either setting");

            Deck((TarotCard.Angel, 70), (TarotCard.Fool, 10), (TarotCard.Sun, 5), (TarotCard.Moon, 15));
            Begin();
            Roll(10, TarotCard.Sun, 4);
            Require(Runner.HungerAmountVar.Value == 1, "the fifth remaining ticket still selects Sun");
            Roll(79, TarotCard.Moon, 5);
            Require(Runner.HungerAmountVar.Value == 0, "the sixth remaining ticket selects Moon without rolling another Fool");

            foreach (var card in new[] { TarotCard.Lovers, TarotCard.Star, TarotCard.Magician })
            {
                Deck((card, 80), (TarotCard.Fool, 0), (TarotCard.Sun, 20));
                Begin(1);
                Runner.HungerAmountVar.Value = .25f;
                Roll(99, TarotCard.Sun, 0);
                Require(Runner.HungerAmountVar.Value == 1 && Runner.Teleports == 0,
                    $"a solo {card} draw excludes the missing partner and applies the sole valid effect");
            }
            Deck((TarotCard.Fool, 100));
            Begin();
            Roll(99, TarotCard.Fool);
            Require(!Runner.IsStunnedOrDead(), "a guaranteed Fool can display Death without killing its recipient");

            foreach (int fool in new[] { 0, 99 })
            {
                Deck((TarotCard.Angel, 100 - fool), (TarotCard.Fool, fool));
                Begin();
                AimTarotAtFighter();
                var item = CarryForMove(Fighter, 9359);
                int sent = Bus.Sent.Count, shows = UiProbe.TarotShows, rolls = 0;
                UnityEngine.Random.Pick = (low, high) =>
                {
                    Require(low == 0 && high == 100 && ++rolls == 1,
                        "an exhausted redraw pool has no second ticket or fake face");
                    return 99;
                };
                InputController.instance.taunt = true;
                Draw();
                UnityEngine.Random.Pick = null;
                Require(rolls == 1 && Last(Runner).Wait == 0 && UiProbe.TarotShows == shows &&
                    !Bus.Sent.Skip(sent).Any(m => Is<TarotResult>(m.Bytes)) && item.HeldBy == Fighter &&
                    Fighter.HeldObject == item && item.Drops == 0,
                    $"no valid Angel costs nothing and leaves the item held even with {fool}% Fool available");
                GunRange.Objects = null;
            }
        }
        finally
        {
            foreach (var pair in saved)
                Chance(pair.Key).Value = pair.Value;
            (UiProbe.AllowSceneEffect, GunRange.Objects, UnityEngine.Random.Pick) = scene;
        }
    }

    private static void AimTarotAtFighter()
    {
        Runner.FirstPersonCameraPosition.position = Runner.CharacterController.bounds.center;
        Runner.FirstPersonCameraPosition.forward = new Vector3(1);
        Fighter.CharacterController.transform.position = Runner.CharacterController.transform.position + new Vector3(.25f);
        GunRange.Objects = new[] { GunTarget(Fighter) };
    }

    private static void CheckTarotDraws()
    {
        Runner.CharacterController.transform.position = Vector3.zero;
        Runner.FirstPersonCameraPosition.position = Runner.CharacterController.bounds.center;
        Runner.FirstPersonCameraPosition.forward = new Vector3(1);
        var front = new Vector3(.2f);
        Fighter.CharacterController.transform.position = front;
        Scout.CharacterController.transform.position = new Vector3(.25f);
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
        var rats = new[] { GunTarget(Scout), GunTarget(Fighter) };
        GunRange.Objects = rats;
        int picks = 0;
        var card = TarotCard.Sun;
        UnityEngine.Random.Pick = (low, high) =>
        {
            if (low != 0 || high != 100)
                return high == 2 ? 1 : 0;
            picks++;
            return TarotTicket(card);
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
        var post = new Collider
        {
            bounds = new Bounds(Runner.FirstPersonCameraPosition.position + new Vector3(.05f), Vector3.one * .02f)
        };
        GunRange.Objects = new[] { GunTarget(Fighter), post };
        Read();
        Require(picks == 0 && Last(Runner).Wait == 0 && !UiProbe.Tarot.HasValue,
            "a solid obstruction across the sight line blocks a close rat even when the floor path is clear");
        GunRange.Objects = rats;

        for (int number = 1; number <= (int)TarotCard.Lovers; number++)
        {
            card = (TarotCard)number;
            Tick(Time.time + 30);
            Runner.HungerAmountVar.Value = .25f;
            Fighter.HungerAmountVar.Value = .625f;
            Scout.HungerAmountVar.Value = .875f;
            Other.HungerAmountVar.Value = .5f;
            Fighter.StarvedFor = 2;
            Fighter.CharacterController.transform.position = front;
            Fighter.RatStateVar.Value = State.Normal;
            var item = card == TarotCard.Tower ? CarryForMove(Fighter, 9330, sign: true) : null;
            int sent = Bus.Sent.Count, alerts = Game.alerts.Count, shows = UiProbe.TarotShows;
            Read();
            var result = UiProbe.Tarot;
            var received = Bus.Sent.Skip(sent).Where(m => Is<TarotResult>(m.Bytes)).ToArray();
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
                TarotCard.Tower => !Fighter.HeldObject && !item.HeldBy && item.Drops == 1 && Game.alerts.Last() == front.x,
                TarotCard.HangedMan => Fighter.Teleports == 1 &&
                    Fighter.CharacterController.transform.position == Game.RatCage.RatTargetTransform.position &&
                    Fighter.pickup.boxes == 0 && Fighter.ReviveRequests == 0,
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
        card = TarotCard.Sun;
        void SelfDraw(string aim, params Collider[] hits)
        {
            Tick(Time.time + 30);
            GunRange.Objects = hits;
            Runner.HungerAmountVar.Value = Fighter.HungerAmountVar.Value = .25f;
            int shows = UiProbe.TarotShows;
            Read();
            Require(UiProbe.TarotShows == shows + 1 && UiProbe.Tarot?.Target == Runner.NetworkObjectId &&
                Runner.HungerAmountVar.Value == 1 && Fighter.HungerAmountVar.Value == .25f && Last(Runner).Wait == 30,
                $"{aim} still draws one card for the reader");
        }
        Fighter.CharacterController.transform.position = new Vector3(.5f);
        SelfDraw("aiming directly at a rat half a metre away", GunTarget(Fighter));
        Fighter.CharacterController.transform.position = new Vector3(.22f);
        Runner.EmoteIndexVar.Value = 1;
        SelfDraw("an emote with no crosshair and a stale first-person aim", GunTarget(Fighter));
        Runner.EmoteIndexVar.Value = -1;
        Fighter.CharacterController.transform.position = new Vector3(.251f);
        SelfDraw("aiming 1 mm beyond the quarter-metre limit", GunTarget(Fighter));
        Fighter.CharacterController.transform.position = new Vector3(.24f);
        var extents = Fighter.CharacterController.WorldExtents;
        Fighter.CharacterController.WorldExtents.y += .08f;
        SelfDraw("hitting a rat whose feet are close but whose centre is too high", GunTarget(Fighter));
        Fighter.CharacterController.WorldExtents = extents;
        // The centre ray misses the 10 cm body but intersects its larger pickup trigger.
        Fighter.CharacterController.transform.position = new Vector3(.2f, 0, .12f);
        var grab = GunTarget(Fighter);
        grab.Tag = "Untagged";
        grab.gameObject.transform.name = "GrabSize";
        grab.bounds.extents = Vector3.one * .15f;
        SelfDraw("clipping only GrabSize", grab, GunTarget(Fighter));
        SelfDraw("an empty aim");
        GunRange.Objects = null;
        UnityEngine.Random.Pick = null;

        // Replay the same valid rat event after each recipient's own frame, including a deliberately misrouted copy.
        var shown = Bus.Sent.Last(m => m.Id == ghost.OwnerClientId && Is<TarotResult>(m.Bytes)).Bytes;
        foreach (var viewer in new PlayerController[] { Chef, Scout, ghost })
        {
            AsGuest(viewer, messages =>
            {
                int shows = UiProbe.TarotShows;
                var frame = Snapshot(viewer);
                messages.Inject(0, frame);
                messages.Inject(0, shown, TestProtocol.PreviousChannel);
                Require(UiProbe.TarotShows == shows, "a state refresh and the previous channel cannot reveal an old card");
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

    private static void CheckTarotEffects()
    {
        var saved = (Game.RatCage, UiProbe.AllowSceneEffect, Physics.LandingZones, Time.deltaTime);
        var goalLock = MatchOption("GoalLock");
        bool previousLock = goalLock.Value;
        void Begin(TarotCard unavailable = TarotCard.None)
        {
            EnterLobby(Time.time + 1);
            SeatPlayers(3, 3);
            Game.RatCage = new TrapRatInteractable();
            Game.RatCage.transform.position = new Vector3(12);
            Game.RatCage.RatTargetTransform.position = new Vector3(12, .1f);
            if (unavailable != TarotCard.None)
            {
                Chance(unavailable).Value = 80;
                Chance(TarotCard.Sun).Value = 20;
            }
            StartRound(Time.time + 1, new[] { Job.Tarot, Job.None, Job.None }, ChefStyle.Listen);
            if (unavailable != TarotCard.None)
                Chance(unavailable).Value = Chance(TarotCard.Sun).Value = TarotOdds.Auto;
            AimTarotAtFighter();
            Fighter.HungerAmountVar.Value = .375f;
            Scout.CharacterController.transform.position = new Vector3(-6);
            Scout.FirstPersonCameraPosition.position = Scout.CharacterController.bounds.center;
            Chef.CharacterController.WorldExtents = new Vector3(.35f, .9f, .35f);
            Chef.CharacterController.transform.position = new Vector3(6);
            Chef.CameraPositionTransform.position = new Vector3(6, 1.5f);
            UiProbe.AllowSceneEffect = true;
            Physics.LandingZones = Array.Empty<Collider>();
        }
        TarotResult Deal(TarotCard card, bool redraw = false)
        {
            int rolls = 0, retries = 0, sent = Bus.Sent.Count, shows = UiProbe.TarotShows;
            UnityEngine.Random.Pick = (low, high) =>
            {
                if (low == 0 && high == 100)
                {
                    rolls++;
                    return redraw ? 50 : TarotTicket(card);
                }
                if (low == 0 && high == 20)
                    retries++;
                // When testing a natural Fool, deliberately reveal Death as its false face.
                return card == TarotCard.Fool && high == 14 ? 7 : low;
            };
            InputController.instance.taunt = true;
            Draw();
            UnityEngine.Random.Pick = null;
            var results = Bus.Sent.Skip(sent).Where(m => Is<TarotResult>(m.Bytes)).ToArray();
            Require(rolls == 1 && retries == (redraw ? 1 : 0) && Last(Runner).Wait == 30 && UiProbe.TarotShows == shows + 1 &&
                results.Select(m => m.Id).OrderBy(id => id).SequenceEqual(new ulong[] { 1, 2 }) &&
                results[0].Bytes.SequenceEqual(results[1].Bytes),
                $"{card} uses one draw and sends one result per rat");
            var wire = Decode<TarotResult>(results[0].Bytes);
            var actual = redraw ? TarotCard.Sun : card;
            Require(wire.Valid && wire.Caster == Runner.NetworkObjectId && wire.Target == Fighter.NetworkObjectId &&
                wire.Card == actual && wire.Reveal == (actual == TarotCard.Fool ? TarotCard.Death : actual) &&
                UiProbe.Tarot?.Card == (byte)wire.Card && UiProbe.Tarot?.Reveal == (byte)wire.Reveal &&
                UiProbe.Tarot?.Partner == wire.Partner && wire.ShareDelta == 0 &&
                (!redraw || wire.Partner == 0 && Fighter.HungerAmountVar.Value == 1),
                $"{card} publishes only the resolved {actual} at both ends");
            return wire;
        }

        try
        {
            Begin();
            var cargo = CarryForMove(Fighter, 9350);
            Deal(TarotCard.Death);
            Require(Fighter.RatStateVar.Value == State.Dead && Runner.RatStateVar.Value == State.Normal &&
                cargo.Drops == 1 && !Fighter.HeldObject && !cargo.HeldBy && Fighter.IsSpawned,
                "Death kills only the chosen rat and leaves its original body and dropped cargo");
            var victim = Fighter;
            Game.CreateGhostRatServerRpc(victim.OwnerClientId, victim.OwnerClientId, victim.CharacterController.transform.position);
            var ghost = Game.Ghosts.Single();
            Game.ReviveGhostRatServerRpc(new(ghost));
            Require(!ghost.IsSpawned && Game.GetControlledPlayerControllerForClient(victim.OwnerClientId) is RatController revived &&
                revived != victim && !revived.IsStunnedOrDead(), "Death still allows the native circle to revive the original seat");

            Begin();
            var teammate = Scout;
            var spirit = DieAndSpawn(teammate);
            var ghostFrame = Snapshot(spirit);
            var angel = Deal(TarotCard.Angel);
            var living = Game.GetControlledPlayerControllerForClient(teammate.OwnerClientId) as RatController;
            Require(!spirit.IsSpawned && living &&
                living != teammate && !living.IsStunnedOrDead() && living.OwnerClientId == teammate.OwnerClientId &&
                angel.Partner == living.NetworkObjectId && angel.Partner != spirit.NetworkObjectId &&
                angel.Partner != teammate.NetworkObjectId &&
                Game.RatControllers.Count(r => r.ControllingClientIdVar.Value == teammate.OwnerClientId) == 1,
                "Angel identifies the revived teammate's new body and restores exactly one controller");
            var packet = Bus.Sent.Last(m => m.Id == living.OwnerClientId && Is<TarotResult>(m.Bytes)).Bytes;
            CheckAngelGuest(spirit, ghostFrame, living, packet);
            CheckAngelGuest(spirit, ghostFrame, living, packet, deferDestroy: true);
            AsGuest(Chef, messages =>
            {
                int shows = UiProbe.TarotShows;
                messages.Inject(0, packet);
                Require(UiProbe.TarotShows == shows, "a misrouted Angel cannot display on the chef");
            });

            Begin();
            Deal(TarotCard.Devil);
            Require(Fighter.Teleports == 1 && Vector3.Distance(Fighter.CharacterController.bounds.center,
                Chef.CameraPositionTransform.position) <= Chef.MaxGrabDistance && !Chef.HeldRat,
                "Devil lands within the chef's reach without making a grab");

            Begin();
            Game.SetGoals(GameGoal.RingBell, GameGoal.OpenSafe, GameGoal.PlayTape, GameGoal.TriggerAlarm);
            Game.InitGoals();
            var choices = Game.GetCurrentGoals().ToArray();
            int stars = Game.RestaurantRatingVar.Value;
            Deal(TarotCard.World);
            Game.SettleGoals();
            Require(choices.Count(Game.GoalCompleted) == 1 && Game.RestaurantRatingVar.Value == stars - 1 &&
                Game.GoalCredits.Single() == (choices.Single(Game.GoalCompleted), Fighter.OwnerClientId) &&
                !Game.GoalCompleted(GameGoal.PlayTape) && !Game.GoalCompleted(GameGoal.TriggerAlarm),
                "World credits the recipient for exactly one revealed goal and the next tick cannot count it twice");
            Begin();
            Game.SetGoals(GameGoal.RingBell, GameGoal.OpenSafe);
            Game.InitGoals();
            Deal(TarotCard.World);
            Require(Game.RestaurantRatingVar.Value == 0 && Game.GoalCredits.Single().Owner == Fighter.OwnerClientId,
                "World can settle the last star without also clearing the spare goal");
            Begin(TarotCard.World);
            Game.SetGoals(GameGoal.RingBell, GameGoal.OpenSafe, GameGoal.PlayTape);
            Game.InitGoals();
            Game.MarkReady(GameGoal.OpenSafe);
            Deal(TarotCard.World, redraw: true);
            Require(Game.RestaurantRatingVar.Value == 2, "an already completed device keeps its pending native settlement");
            Game.SettleGoals();
            Require(Game.RestaurantRatingVar.Value == 1 && Game.GoalCompleted(GameGoal.OpenSafe) && Game.GoalCredits.Count == 0,
                "the pending native goal settles once and the card recipient receives no extra credit");
            goalLock.Value = true;
            Begin(TarotCard.World);
            Game.SetGoals(GameGoal.RingBell, GameGoal.OpenSafe, GameGoal.PlayTape);
            Game.InitGoals();
            Game.SettleGoals(GameGoal.RingBell);
            Tick(Time.time + .5f);
            Require(Last(Runner).GoalLockUntil > Net.ServerTime.Time, "the first task starts a real lock");
            Deal(TarotCard.World, redraw: true);
            Require(Game.RestaurantRatingVar.Value == 1 && Game.GoalCredits.Count == 0,
                "the locked pair cannot be completed by World");
            goalLock.Value = previousLock;
            Game.SetGoals();

            foreach (ulong partner in new ulong[] { 0, 4711 })
            {
                // Exclude the caster from both draws, leaving a teammate distinct from both other identities.
                Begin();
                Scout.NetworkObjectId = partner;
                Runner.caged = Fighter.caged = true;
                var origin = Fighter.CharacterController.transform.position;
                var destination = Scout.CharacterController.transform.position;
                var swap = Deal(TarotCard.Magician);
                Require(swap.Partner == partner && Scout.CharacterController.transform.position == origin &&
                    Fighter.CharacterController.transform.position == destination && Fighter.HungerAmountVar.Value == .375f &&
                    Runner.Teleports == 0, $"Magician identifies the exact swap partner ({partner}) without charging hunger");

                Begin();
                Scout.NetworkObjectId = partner;
                Runner.caged = true;
                var star = Deal(TarotCard.Star);
                Require(star.Partner == partner && Fighter.Teleports == 1 &&
                    Vector3.Distance(Fighter.CharacterController.bounds.center, Scout.FirstPersonCameraPosition.position) <= Scout.MaxInteractDistance &&
                    Vector3.Distance(Fighter.CharacterController.transform.position, Scout.CharacterController.transform.position) > .2f,
                    $"Star identifies the actual landing partner ({partner}) with room for both bodies");
            }

            Begin();
            Fighter.caged = true;
            int beforeHangedMan = Bus.Sent.Count;
            Deal(TarotCard.HangedMan);
            Require(Fighter.Teleports == 1 && Almost(Fighter.CharacterController.transform.position.x, 10.7f) &&
                !Game.RatCage.CageDoorInteractable.IsOpenVar.Value && !Effects(beforeHangedMan, EffectKind.LuckySlip).Any(),
                "Hanged Man moves a prisoner through the door without opening it or claiming a lucky slip");

            foreach (bool inside in new[] { true, false })
            {
                Begin();
                var gate = Game.RatCage.CageDoorInteractable;
                Fighter.caged = inside;
                Scout.caged = !inside;
                gate.StartInteract(inside ? Scout : Fighter);
                gate.Advance(.5f);
                Require(gate.IsTimingVar.Value && gate.FillAmountVar.Value > 0, "a free rat has begun opening the closed door");
                Deal(TarotCard.Hierophant);
                Require(gate.IsOpenVar.Value && gate.opens == 1 && !gate.IsTimingVar.Value && gate.FillAmountVar.Value == 0 &&
                    Fighter.Teleports == 0 && Scout.Teleports == 0,
                    $"Hierophant opens once for a living prisoner and cancels the pending rescue (recipient inside={inside})");
                Time.deltaTime = .5f;
                for (int i = 0; i < 9; i++)
                    gate.Update();
                Require(gate.IsOpenVar.Value, "the cage is still open at four and a half seconds");
                gate.Update();
                Require(!gate.IsOpenVar.Value && gate.opens == 1, "the original five-second timer closes the door");
                Time.deltaTime = saved.deltaTime;
            }
            Begin(TarotCard.Hierophant);
            Fighter.caged = true;
            var door = Game.RatCage.CageDoorInteractable;
            door.IsOpenVar.Value = true;
            Deal(TarotCard.Hierophant, redraw: true);
            Require(door.opens == 0 && door.IsOpenVar.Value, "a previously opened door cannot be reopened or extended by the card");
            Begin(TarotCard.Hierophant);
            Scout.caged = true;
            DieAndSpawn(Scout);
            Deal(TarotCard.Hierophant, redraw: true);
            Require(!Game.RatCage.CageDoorInteractable.IsOpenVar.Value && Game.RatCage.CageDoorInteractable.opens == 0,
                "a corpse alone in the cage cannot trigger a rescue");

            foreach (var card in new[] { TarotCard.Fool, TarotCard.HangedMan, TarotCard.Death, TarotCard.Devil, TarotCard.World,
                TarotCard.Magician, TarotCard.Star, TarotCard.Hierophant, TarotCard.Angel })
            {
                Begin(card == TarotCard.Fool ? TarotCard.None : card);
                if (card == TarotCard.HangedMan)
                    Fighter.caged = true;
                if (card == TarotCard.Magician)
                    Runner.caged = Fighter.caged = Scout.caged = true;
                if (card == TarotCard.Hierophant)
                {
                    door = Game.RatCage.CageDoorInteractable;
                    door.IsTimingVar.Value = true;
                    door.FillAmountVar.Value = .25f;
                }
                if (card == TarotCard.World)
                {
                    Game.SetGoals();
                    Game.InitGoals();
                }
                UiProbe.AllowSceneEffect = false;
                cargo = CarryForMove(Fighter, 9351);
                var original = Fighter.RatStateVar.Value = card == TarotCard.Death ? State.Stunned : State.Normal;
                int alerts = Game.alerts.Count;
                Deal(card, redraw: card != TarotCard.Fool);
                if (card == TarotCard.Hierophant)
                    Require(door.opens == 0 && door.IsTimingVar.Value && door.FillAmountVar.Value == .25f,
                        "an empty cage cannot trigger an unlock or cancel a pending manual opening");
                Require(Fighter.RatStateVar.Value == original && Fighter.Teleports == 0 &&
                    Fighter.HeldObject == cargo && cargo.Drops == 0 && !Game.RatCage.CageDoorInteractable.IsOpenVar.Value &&
                    Fighter.HungerAmountVar.Value == (card == TarotCard.Fool ? .375f : 1) && Game.alerts.Count == alerts,
                    $"the initial {card} cannot kill the rat, move it, drop its item or open a door");
            }
        }
        finally
        {
            (Game.RatCage, UiProbe.AllowSceneEffect, Physics.LandingZones, Time.deltaTime) = saved;
            goalLock.Value = previousLock;
            GunRange.Objects = null;
            UnityEngine.Random.Pick = null;
        }
    }

    private static void CheckAngelGuest(GhostController ghost, byte[] ghostFrame, RatController living, byte[] packet,
        bool deferDestroy = false)
    {
        // Replay native control transfer before the next personal frame, using both actors from the real host action.
        Game.RatControllers.Remove(living);
        ghost.IsSpawned = true;
        Game.Ghosts.Add(ghost);
        AsGuest(ghost, messages =>
        {
            Game.DeferGhostDestroy = deferDestroy;
            living.IsOwner = true;
            Game.RatControllers.Add(living);
            ghost.NetworkObject.Despawn();
            Require(!ghost.IsSpawned && living.IsSpawned && living.IsControlled &&
                Game.GetControlledPlayerController() == (deferDestroy ? (PlayerController)ghost : living),
                $"the guest roster reflects native control before OnDestroy (deferred={deferDestroy})");
            var result = Decode<TarotResult>(packet);
            int shows = UiProbe.TarotShows;
            var stale = result;
            stale.Card = stale.Reveal = TarotCard.Star;
            messages.Inject(0, ActionPacket(stale));
            stale = result;
            stale.Partner = ghost.NetworkObjectId;
            messages.Inject(0, ActionPacket(stale));
            stale = result;
            stale.Until -= 4;
            messages.Inject(0, ActionPacket(stale));
            living.IsOwner = false;
            messages.Inject(0, packet);
            living.IsOwner = true;
            living.ControllingClientIdVar.Value = 999;
            messages.Inject(0, packet);
            living.ControllingClientIdVar.Value = living.OwnerClientId;
            Require(UiProbe.TarotShows == shows,
                "a stale frame cannot admit other cards, a different body, an expired Angel or a rat without ownership and control");
            messages.Inject(0, packet);
            Require(UiProbe.TarotShows == shows + 1 && UiProbe.Tarot?.Partner == living.NetworkObjectId &&
                UiProbe.Tarot?.Until == result.Until && messages.Sent.Count == 0,
                $"the guest receives its own Angel with the original deadline (deferred={deferDestroy})");
            Game.FinishGhostDestroy();
            Require(Game.GetControlledPlayerController() == living && !Game.AllPlayerControllers.Contains(ghost),
                "OnDestroy removes the stale ghost and restores native lookup");
        }, ghostFrame);
    }

    private static void CheckAngelDelivery(Job job, bool deferDestroy = false)
    {
        EnterLobby(Time.time + 1);
        SeatPlayers(3, 3);
        StartRound(Time.time + 1, new[] { job, Job.Tarot, Job.None }, ChefStyle.Listen);
        var old = Runner;
        var ghost = DieAndSpawn(old);
        var prior = Last(ghost);
        Require(prior.Job == (job == Job.Medium ? Job.Medium : Job.Ghost) && prior.BoostUntil == 0 &&
            prior.Actor == ghost.NetworkObjectId, $"the local {job} ghost has its original personal frame before Angel");
        int shows = UiProbe.TarotShows;
        UnityEngine.Random.Pick = (low, high) => high == 100 ? TarotTicket(TarotCard.Angel) : 0;
        Game.DeferGhostDestroy = deferDestroy;
        Bus.Inject(Fighter.OwnerClientId, DrawPacket(Fighter, Net.ServerTime.Time));
        UnityEngine.Random.Pick = null;
        var result = Decode<TarotResult>(Bus.Sent.Last(p => p.Id == Fighter.OwnerClientId && Is<TarotResult>(p.Bytes)).Bytes);
        var rat = Game.RatControllers.Single(r => r.IsControlled && r.IsOwner && r.IsSpawned);
        Require(!ghost.IsSpawned && Game.GetControlledPlayerController() == (deferDestroy ? (PlayerController)ghost : rat) &&
            rat != old && result.Card == TarotCard.Angel && result.Partner == rat.NetworkObjectId,
            "the guest's Angel revives the local owner and sends the new body ID to the guest");
        Require(UiProbe.TarotShows == shows + 1 && UiProbe.Tarot?.Partner == result.Partner &&
            UiProbe.Tarot?.Until == result.Until, $"the newly revived host receives Angel before the next personal frame ({job})");
        Game.FinishGhostDestroy();
        Require(Game.GetControlledPlayerController() == rat && !Game.AllPlayerControllers.Contains(ghost),
            "the revived host keeps control when the old ghost leaves the roster");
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
            Fighter.HungerAmountVar.Value = .25f;
            Scout.HungerAmountVar.Value = .5f;
            // The first living partner in scene order is the mole until its owner becomes a ghost.
            UnityEngine.Random.Pick = (low, high) => high == 100 ? TarotTicket(TarotCard.Lovers) : 0;
            Bus.Inject(Fighter.OwnerClientId, DrawPacket(Fighter, Net.ServerTime.Time));
            UnityEngine.Random.Pick = null;
            var notices = Bus.Sent.Skip(sent).Where(m => Is<TarotResult>(m.Bytes)).ToArray();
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
        AimTarotAtFighter();
        void DrawForMole(TarotCard card)
        {
            UnityEngine.Random.Pick = (low, high) => high == 100 ? TarotTicket(card) : null;
            int sent = Bus.Sent.Count;
            InputController.instance.taunt = true;
            Draw();
            UnityEngine.Random.Pick = null;
            Require(UiProbe.Tarot?.Target == Fighter.NetworkObjectId && UiProbe.Tarot?.Card == (byte)card &&
                Last(Fighter).Job == Job.Mole && Last(Runner).Wait == 30 &&
                Bus.Sent.Skip(sent).Where(m => Is<TarotResult>(m.Bytes)).Select(m => m.Id).OrderBy(id => id)
                    .SequenceEqual(new[] { Fighter.OwnerClientId, Scout.OwnerClientId }),
                $"{card} can directly target the recruited rat without sending the chef a card");
        }
        int alerts = Game.alerts.Count;
        var sign = CarryForMove(Fighter, 9343, sign: true);
        DrawForMole(TarotCard.Tower);
        Require(!Fighter.HeldObject && !sign.HeldBy && sign.Drops == 1 && Game.alerts.Count == alerts + 1 &&
            Game.alerts.Last() == Fighter.CharacterController.transform.position.x,
            "the mole drops cargo and the original Tower alarm still fires once at its location");
        Tick(Time.time + 30);
        Fighter.RatStateVar.Value = State.Stunned;
        DrawForMole(TarotCard.Sun);
        Require(Fighter.HungerAmountVar.Value == 1 && Fighter.RatStateVar.Value == State.Stunned && Fighter.ReviveRequests == 0,
            "a stunned mole receives the card without an unrelated wake-up");
        Fighter.RatStateVar.Value = State.Normal;
        Tick(Time.time + 30);
        Fighter.HungerAmountVar.Value = .875f;
        DrawForMole(TarotCard.WheelDown);
        Tick(Time.time + .5f);
        Require(Fighter.HungerAmountVar.Value == .625f, "the mole shares the team's Wheel penalty");
        GunRange.Objects = null;
    }

    private static void CheckCagedTarot()
    {
        foreach (var (wildcard, self) in new[] { (false, false), (false, true), (true, false), (true, true) })
        {
            SeatPlayers(2, 2);
            JobSwitch(Job.Wildcard).Value = wildcard;
            ReportTaskVersions(RatLab.API.Panel.Version);
            StartSession(Time.time + 1, Phase.Match);
            Runner.caged = Fighter.caged = true;
            Runner.HungerAmountVar.Value = Fighter.HungerAmountVar.Value = .25f;
            AimTarotAtFighter();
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
            UnityEngine.Random.Pick = (low, high) => high == 100 ? TarotTicket(TarotCard.Sun) : null;
            Press();
            Press();
            UnityEngine.Random.Pick = null;
            Require(UiProbe.TarotShows == shows + 1 && Last(Runner).Wait == 30 &&
                UiProbe.Tarot?.Target == (self ? Runner : Fighter).NetworkObjectId &&
                Runner.HungerAmountVar.Value == (self ? 1 : .25f) && Fighter.HungerAmountVar.Value == (self ? .25f : 1),
                $"a caged reader draws once for the chosen body (wildcard={wildcard}, self={self})");
            GunRange.Objects = null;
        }
        JobSwitch(Job.Wildcard).Value = false;
    }

    private static void CheckRemoteTarot()
    {
        SeatPlayers(3, 3);
        EnterLobby(Time.time + 1);
        StartRound(Time.time + 1, new[] { Job.None, Job.Tarot, Job.None }, ChefStyle.Gambler);
        Fighter.caged = true;
        Runner.RatStateVar.Value = State.Stunned;
        Runner.HungerAmountVar.Value = .375f;
        var selected = Vector3.forward * .25f;
        var outside = Vector3.forward * .251f;
        Fighter.FirstPersonCameraPosition.position = Fighter.CharacterController.bounds.center;
        Fighter.FirstPersonCameraPosition.forward = Vector3.forward;
        Runner.CharacterController.transform.position = selected;
        int sent = Bus.Sent.Count;
        var packet = DrawPacket(Runner, Net.ServerTime.Time);
        Bus.Inject(Scout.OwnerClientId, packet);
        Bus.Inject(Fighter.OwnerClientId, packet, TestProtocol.PreviousChannel);
        // A new body has a new id, and the list of spawned objects no longer knows the old one.
        var spawned = Net.SpawnManager.SpawnedObjects;
        spawned.Remove(Runner.NetworkObjectId);
        Runner.NetworkObjectId += 1000;
        Bus.Inject(Fighter.OwnerClientId, packet);
        Runner.NetworkObjectId -= 1000;
        spawned.Add(Runner.NetworkObjectId, Runner.NetworkObject);
        // The guest selected Runner at the limit. Scout steps into that spot before the host processes the press.
        Runner.CharacterController.transform.position = outside;
        Scout.CharacterController.transform.position = selected;
        GunRange.Objects = new[] { GunTarget(Scout), GunTarget(Runner) };
        Bus.Inject(Fighter.OwnerClientId, packet);
        GunRange.Objects = null;
        Require(Bus.Sent.Count == sent && Last(Fighter).Wait == 0 && !UiProbe.Tarot.HasValue,
            "a rat moving 1 mm out of reach cannot redirect the pending draw to the reader or a replacement");
        Runner.CharacterController.transform.position = new Vector3(.24f, .08f);
        Bus.Inject(Fighter.OwnerClientId, packet);
        Runner.CharacterController.transform.position = selected;
        Physics.Wall = true;
        Bus.Inject(Fighter.OwnerClientId, packet);
        Physics.Wall = false;
        var timer = new EmergencyInteractable();
        UiProbe.Interactables = new Interactable[] { timer };
        timer.StartInteract(Fighter);
        Bus.Inject(Fighter.OwnerClientId, packet);
        timer.StopInteract(Fighter);
        UiProbe.Interactables = Array.Empty<Interactable>();
        Require(Bus.Sent.Count == sent && Last(Fighter).Wait == 0,
            "a wrong sender, old channel, replaced body, height difference, wall or active timer cannot consume a draw");
        Time.time += 1.025f;
        Bus.Inject(Fighter.OwnerClientId, packet);
        Require(Bus.Sent.Count == sent && Last(Fighter).Wait == 0,
            "the same valid bodies cannot spend an out-of-date reading");
        UnityEngine.Random.Pick = (low, high) => high == 100 ? TarotTicket(TarotCard.Sun) : null;
        Bus.Inject(Fighter.OwnerClientId, DrawPacket(Runner, Net.ServerTime.Time));
        UnityEngine.Random.Pick = null;
        Require(Runner.ReviveRequests == 0 && Runner.RatStateVar.Value == State.Stunned && Runner.HungerAmountVar.Value == 1 &&
            Last(Fighter).Wait == 30 && UiProbe.Tarot?.Card == (byte)TarotCard.Sun,
            "a remote reading at exactly 0.25 m feeds the local owner without clearing a stun");
        Tick(Time.time + 30);
        sent = Bus.Sent.Count;
        Bus.Inject(Fighter.OwnerClientId, DrawPacket(Runner, Net.ServerTime.Time - .125));
        Require(Bus.Sent.Count == sent && Last(Fighter).Wait == 0 && Runner.ReviveRequests == 0,
            "an input sampled during cooldown cannot be spent after the deadline");

        // WorldExtents is independent of scale in the fixture. Keep the mock capsule and its hitbox in sync.
        var shape = Runner.CharacterController.WorldExtents / Runner.CharacterController.WorldExtents.x;
        void Size(RatController rat, float radius)
        {
            var body = rat.CharacterController;
            body.transform.localScale = Vector3.one * (radius / body.radius);
            body.WorldExtents = shape * radius;
        }
        void LineUp(float reader, float ally, float distance)
        {
            Size(Fighter, reader);
            Size(Runner, ally);
            var eye = Fighter.FirstPersonCameraPosition.position = Fighter.CharacterController.bounds.center;
            Runner.CharacterController.transform.position = eye + Vector3.forward * distance -
                Vector3.up * Runner.CharacterController.WorldExtents.y;
        }
        // Only these two radii count, even with a much larger third rat in the scene.
        Size(Scout, .3f);
        Scout.CharacterController.transform.position = new Vector3(2);
        var samples = new (float Reader, float Ally, float Distance, bool Reaches)[]
        {
            (.10f, .10f, .25f, true), (.10f, .10f, .251f, false),
            (.10f, .15f, .30f, true), (.10f, .15f, .301f, false),
            (.10f, .05f, .20f, true), (.10f, .05f, .201f, false), (.10f, .05f, .24f, false),
            (.25f, .10f, .40f, true), (.25f, .10f, .401f, false),
            (.05f, .10f, .20f, true), (.05f, .10f, .201f, false)
        };
        // Give the host an explicit ally request even for a miss, as if the gap had widened in transit.
        foreach (var sample in samples)
        {
            LineUp(sample.Reader, sample.Ally, sample.Distance);
            int shows = UiProbe.TarotShows;
            sent = Bus.Sent.Count;
            Runner.HungerAmountVar.Value = .375f;
            UnityEngine.Random.Pick = (low, high) => high == 100 ? TarotTicket(TarotCard.Sun) : null;
            Bus.Inject(Fighter.OwnerClientId, DrawPacket(Runner, Net.ServerTime.Time));
            UnityEngine.Random.Pick = null;
            Require(sample.Reaches
                ? Last(Fighter).Wait == 30 && UiProbe.TarotShows == shows + 1 && UiProbe.Tarot?.Target == Runner.NetworkObjectId &&
                    Runner.HungerAmountVar.Value == 1
                : Last(Fighter).Wait == 0 && UiProbe.TarotShows == shows && Bus.Sent.Count == sent && Runner.HungerAmountVar.Value == .375f,
                $"the host rechecks the two body radii and 5 cm gap for {sample}");
            if (sample.Reaches)
                Tick(Time.time + 30);
        }
        foreach (var sample in samples)
        {
            AsGuest(Fighter, messages =>
            {
                LineUp(sample.Reader, sample.Ally, sample.Distance);
                var target = sample.Reaches ? Runner : Fighter;
                GunRange.Objects = new[] { GunTarget(Runner) };
                InputController.instance.taunt = true;
                Draw();
                GunRange.Objects = null;
                var lens = GameCamera.instance.Cam.transform;
                var sent = messages.Sent.Single();
                Require(sent.Id == 0 && sent.Channel == TestProtocol.Channel && sent.Bytes.SequenceEqual(
                    PressPacket(RoleKeys.Of(Job.Tarot), Fighter.NetworkManager.ServerTime.Time, lens.position, lens.forward, target.NetworkObjectId + 1)) &&
                    !UiProbe.Tarot.HasValue, $"the guest sends the chosen body and sample time before any result for {sample}");
            });
        }
    }

    private static void CheckProjectedTarot()
    {
        SeatPlayers(3, 0);
        EnterLobby(Time.time + 1);
        StartRound(Time.time + 1, new[] { Job.Tarot, Job.Medium, Job.None }, ChefStyle.Gambler);
        AimTarotAtFighter();
        bool allow = UiProbe.AllowSceneEffect;
        UiProbe.AllowSceneEffect = true;
        PressMedium(Fighter.OwnerClientId);
        UiProbe.AllowSceneEffect = allow;
        var ready = Snapshot(Runner);
        Fighter.HungerAmountVar.Value = .25f;
        UnityEngine.Random.Pick = (low, high) => high == 100 ? TarotTicket(TarotCard.Sun) : null;
        Bus.Inject(Runner.OwnerClientId, DrawPacket(Fighter, Net.ServerTime.Time));
        UnityEngine.Random.Pick = null;
        Require(Fighter.HungerAmountVar.Value == 1 && Last(Runner).Wait == 30,
            "the host accepts a reading for the Medium's living body during projection");

        AsGuest(Runner, messages =>
        {
            Require(Fighter.ControllingClientIdVar.Value == 999 &&
                Game.GetControlledPlayerControllerForClient(Fighter.OwnerClientId) is GhostController,
                "the guest sees the Medium controlling a ghost while the original body is parked");
            ulong Target()
            {
                InputController.instance.taunt = true;
                Draw();
                return Decode<PressMessage>(messages.Sent.Last().Bytes).Read().TargetPlusOne;
            }
            Require(Target() == Fighter.NetworkObjectId + 1, "the guest targets the same living body during projection");
            Fighter.RatStateVar.Value = State.Dead;
            Require(Target() == 0, "the guest cannot give the card to the corpse or redirect it to the reader");
        }, ready);
        GunRange.Objects = null;
    }

    private static void CheckGamble()
    {
        // The host watches from outside the circle. Only the two remote seats should get a preparation notice.
        void Begin()
        {
            SeatPlayers(3, 3);
            ReportTaskVersions(RatLab.API.Panel.Version);
            StartSession((float)Math.Ceiling(Time.time + 1), Phase.Match);
            Runner.CharacterController.transform.position = new Vector3(-7);
            Fighter.CharacterController.transform.position = new Vector3(6);
            Scout.CharacterController.transform.position = new Vector3(7);
            Chef.CharacterController.WorldExtents = new Vector3(.3f, .9f, .3f);
            Chef.CharacterController.transform.position = Vector3.zero;
        }

        static void Cast()
        {
            if (Chef.IsOwner)
            {
                int rings = UiProbe.GambleRings.Count;
                HoldShift();
                Require(UiProbe.BigRingAimed && UiProbe.GambleRings.Count == rings, "holding the key shows only the chef the circle");
                ReleaseShift();
                Require(!UiProbe.BigRingAimed, "the circle around the chef goes when the key is released");
            }
            else
                Bus.Inject(Chef.OwnerClientId,
                    PressPacket(RoleKeys.Of(ChefStyle.Gambler), Net.ServerTime.Time, default, Vector3.forward));
        }
        static byte[] Ready(PlayerController actor, uint turn = 1) =>
            ActionPacket(new GambleReady { Turn = turn, Actor = actor.NetworkObjectId });
        static (ulong Id, byte[] Bytes, GambleNotice Notice)[] Notices(int start) => Bus.Sent.Skip(start)
            .Where(m => Is<GambleNotice>(m.Bytes)).Select(m => (m.Id, m.Bytes, Decode<GambleNotice>(m.Bytes))).ToArray();
        static bool NoRefresh(int start) => !Bus.Sent.Skip(start)
            .Any(m => m.Channel == TestProtocol.Channel && Is<StateMessage>(m.Bytes));
        int cursor = 0;
        uint turn = 0;
        RatEnterable[] bowls = null;
        Vector3 chefHome = default, ratHome = default;
        static void Ring(int since, float signal, Vector3 point, double at)
        {
            var effects = Effects(since, EffectKind.GambleRing);
            Require(effects.Select(e => e.Id).OrderBy(id => id).SequenceEqual(
                    Net.ConnectedClientsIds.Where(id => id != Net.LocalClientId).OrderBy(id => id)) &&
                effects.All(e => e.Cast.Actor == Chef.NetworkObjectId && e.Cast.Start == at &&
                    e.Cast.Yaw == signal && new Vector3(e.Cast.X, e.Cast.Y, e.Cast.Z) == point) &&
                UiProbe.GambleRings.Last() == (Chef.NetworkObjectId, at, point, signal),
                $"the host and each connected peer get the same gambler ring signal {signal} at {point}");
            int subscriptions = signal == ExileRingSignal.Lit ? 1 : 0;
            Require(Chef.HeldRatVar.Subscribers == subscriptions && Chef.HeldObjectVar.Subscribers == subscriptions,
                $"a wager watches both hands only while the warning is active ({signal})");
        }
        static int Warn()
        {
            int before = Bus.Sent.Count;
            var center = Chef.CharacterController.transform.position;
            double deadline = Net.ServerTime.Time + .5;
            Cast();
            Ring(before, ExileRingSignal.Lit, center, deadline);
            Require(Notices(before).Length == 0 && Last(Chef).Wait == 0 &&
                Effects(before, EffectKind.Away).Length == 0 &&
                (RatLab.API.Round.SituationOf(Chef) & RatLab.API.Situation.Away) == 0,
                "the warning does not pick a rat, occupy a body or spend a cooldown");
            return Bus.Sent.Count;
        }
        static Frame Empty(string reason, Action duringWarning = null)
        {
            var center = Chef.CharacterController.transform.position;
            int before = Warn();
            duringWarning?.Invoke();
            Require(!Game.RatControllers.Any(UiProbe.Hunted), $"{reason} tells no rat to hide");
            Tick(Time.time + .5f);
            Ring(before, ExileRingSignal.Empty, center, Net.ServerTime.Time);
            var closed = Last(Chef);
            float penalty = closed.Cooldown / 6f;
            float ready = Time.time + penalty;
            Tick(ready - .5f);
            Time.time = ready - .125f;
            int retry = Bus.Sent.Count;
            Cast();
            Require(closed.Wait == penalty && Effects(retry, EffectKind.GambleRing).Length == 0 &&
                Notices(before).Length == 0 && Effects(before, EffectKind.Away).Length == 0 &&
                Bus.Sent.Skip(before).Count(m => m.Id == Chef.OwnerClientId &&
                    m.Channel == TestProtocol.Channel && m.Bytes[4] == (byte)Message.Refuse) == 1,
                $"{reason} charges one sixth at ring closure, blocks a second cast and explains the miss once");
            Tick(ready);
            Require(Last(Chef).Wait == 0, $"{reason} allows the next wager exactly {penalty}s after closure");
            return closed;
        }
        void Invite(RatController rat)
        {
            cursor = Warn();
            var point = rat.CharacterController.transform.position;
            Require(UiProbe.Hunted(rat), "a rat the draw can take is told to hide");
            Tick(Time.time + .5f);
            Require(!UiProbe.Hunted(rat), "the prompt goes with the ring");
            Ring(cursor, ExileRingSignal.Taken, point, Net.ServerTime.Time);
        }
        (byte[] Chef, byte[] Rat) Pair(GambleResult phase, double? deadline = null, bool refresh = true)
        {
            var pair = Notices(cursor);
            Require(refresh ? RefreshedAllPeers(cursor) : NoRefresh(cursor),
                $"{phase} expects {(refresh ? "one public refresh" : "only private notices")}");
            cursor = Bus.Sent.Count;
            Require(pair.Length == 2 && pair.All(p => p.Notice.Valid && p.Notice.Turn == turn &&
                p.Notice.Result == phase && (deadline == null || p.Notice.Until == deadline)) &&
                pair.Single(p => p.Id == 3).Notice is { Side: GambleSide.Chef, Bowl: 0 } chef && chef.Actor == Chef.NetworkObjectId &&
                pair.Single(p => p.Id == 1).Notice is { Side: GambleSide.Rat } rat && rat.Actor == Fighter.NetworkObjectId &&
                (phase == GambleResult.Preparing ? rat.Bowl == 2 && rat.Left == chef.Left && rat.Middle == chef.Middle &&
                    rat.Right == chef.Right : pair.All(p => p.Notice.Bowl == 0 && p.Notice.Left == 0 &&
                        p.Notice.Middle == 0 && p.Notice.Right == 0)),
                $"only both original participants get {phase}, with the answer only for the rat during preparation");
            Draw();
            bool away = phase is GambleResult.Preparing or GambleResult.Pending or GambleResult.Lifting or GambleResult.Chasing;
            Require((RatLab.API.Round.SituationOf(Chef) & RatLab.API.Situation.Away) != 0 == away &&
                (RatLab.API.Round.SituationOf(Fighter) & RatLab.API.Situation.Away) != 0 == away,
                $"both bodies report Situation.Away via Occupy iff in the room ({phase})");
            Require(away ? UiProbe.AwaySigns.Count == 2 && UiProbe.AwaySigns.All(s => s.Icon == "style.gambler") &&
                Away(chefHome).Chef && !Away(ratHome).Chef : UiProbe.AwaySigns.Count == 0,
                $"a bystander sees both signs until the players return ({phase})");
            return (pair.Single(p => p.Id == 3).Bytes, pair.Single(p => p.Id == 1).Bytes);
        }
        (byte[] Chef, byte[] Rat) Arm(uint number = 1)
        {
            turn = number;
            chefHome = Chef.CharacterController.transform.position;
            ratHome = Fighter.CharacterController.transform.position;
            UnityEngine.Random.Pick = (low, high) => low == 1 && high == 4 ? 2 : null;
            Invite(Fighter);
            UnityEngine.Random.Pick = null;
            var pair = Pair(GambleResult.Preparing, Net.ServerTime.Time + 5);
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
            // Three 125 ms ticks leave the regular 400 ms refresh just ahead.
            return Pair(GambleResult.Pending, Net.ServerTime.Time + 6, refresh: false);
        }
        void Face(Vector3 point)
        {
            var eye = Chef.CameraPositionTransform;
            eye.position = Chef.CharacterController.bounds.center;
            eye.forward = (point - eye.position).normalized;
        }
        void Lift(int index, bool refreshDue = true)
        {
            var item = bowls[index].Pickup;
            Face(item.transform.position);
            double lift = Net.ServerTime.Time;
            item.CompleteInstantInteraction(Chef);
            Fighter.Grab(Chef);
            Tick(Time.time + .0625f);
            Pair(GambleResult.Lifting, lift + .15, refreshDue);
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
            Pair(GambleResult.Chasing, Net.ServerTime.Time + 2, refresh: false);
            Face(Fighter.CharacterController.bounds.center);
            Require(!Fighter.EnteredObject && !Chef.IsHoldingItem && Fighter.pickup.grabs == 0,
                "revealing the rat opens the chase without awarding a capture");
        }

        Begin();
        int firstWarning = Bus.Sent.Count;
        Warn();
        var lit = Effects(firstWarning, EffectKind.GambleRing).Single(e => e.Id == Chef.OwnerClientId).Bytes;
        var oldChef = Chef;
        AsGuest(Chef, messages =>
        {
            int count = UiProbe.GambleRings.Count;
            messages.Inject(Scout.OwnerClientId, lit);
            Require(UiProbe.GambleRings.Count == count, "a bystander cannot light a gambler ring");
            messages.Inject(0, lit);
            PressShift(Time.time + .25f);
            Require(UiProbe.GambleRings.Count == count + 1 && messages.Sent.Count == 0,
                "the guest chef sees the host's warning and cannot send another press while it is lit");
            PressShift(Time.time + .25f);
            Require(messages.Sent.Count == 1 && Is<PressMessage>(messages.Sent[0].Bytes),
                "a warning that has expired no longer blocks the guest's input");
        });
        Require(oldChef.HeldRatVar.Subscribers == 0 && oldChef.HeldObjectVar.Subscribers == 0,
            "ending the host session during a warning removes both listeners");

        Begin();
        Fighter.CharacterController.transform.position = new Vector3(7);
        int empty = Warn();
        Tick(Time.time + .5f);
        Ring(empty, ExileRingSignal.Empty, Vector3.zero, Net.ServerTime.Time);
        Require(Last(Chef) is { Cooldown: 30, Wait: 5 }, "an empty ring charges one sixth of the 30-second wager at closure");
        // Replay a real periodic update. LocalView stops accepting input after 1.6 s without a fresh frame.
        float availableAt = Time.time + 5f;
        Tick(availableAt - 1);
        Require(Last(Chef).Wait == 1, "the miss timer counts down from the moment the ring closes");
        AsGuest(Chef, messages =>
        {
            PressShift(availableAt - .125f);
            Require(messages.Sent.Count == 0, "the guest chef waits out the server's empty-ring cooldown");
            PressShift(availableAt);
            Require(messages.Sent.Count == 1 && Is<PressMessage>(messages.Sent[0].Bytes),
                "the guest chef can send the next wager exactly five seconds after the miss");
        });

        SeatPlayers(3, 0);
        ReportTaskVersions(RatLab.API.Panel.Version);
        StartSession((float)Math.Ceiling(Time.time + 1), Phase.Match);
        int previews = UiProbe.GambleRings.Count;
        HoldShift();
        Require(UiProbe.BigRingAimed, "the host chef sees the wager preview");
        var heldDuringPreview = Chef.HoldCheese(9356);
        KeepHolding();
        heldDuringPreview.Drop(Chef);
        ReleaseShift();
        Require(!UiProbe.BigRingAimed && UiProbe.GambleRings.Count == previews && Last(Chef).Wait == 0,
            "picking up an item during preview cancels the wager without placing a ring or charging a cooldown");

        foreach (var (seconds, penalty) in new[] { (15, 2.5f), (120, 20f) })
        {
            OpenWithSkills(Begin, ("gambler.cooldown", seconds));
            Fighter.CharacterController.transform.position = new Vector3(7);
            var closed = Empty($"an empty ring with a {seconds}s wager");
            Require(closed.Cooldown == seconds && closed.Wait == penalty,
                $"a {seconds}s wager costs {penalty}s when empty");

            Fighter.CharacterController.transform.position = new Vector3(1);
            int placed = Warn();
            Tick(Time.time + .125f);
            Chef.HoldCheese(9357).Drop(Chef);
            Tick(Time.time);
            Ring(placed, ExileRingSignal.Empty, Vector3.zero, Net.ServerTime.Time);
            Require(Notices(placed).Length == 0 && Last(Chef).Wait == penalty,
                $"interrupting a {seconds}s wager charges the same {penalty}s at early closure");
            Tick(Time.time + penalty);
            Invite(Fighter);
            Require(Last(Chef).Wait == seconds, $"entering preparation still charges the full {seconds}s");
        }

        // Only the final position relative to the original circle counts. After the chef moves,
        // the host rat is close to the chef but outside the ring, and the opposite is true for Fighter.
        Begin();
        Fighter.CharacterController.transform.position = new Vector3(7);
        float start = Time.time;
        int warning = Warn();
        Tick(start + .25f);
        Chef.CharacterController.transform.position = new Vector3(-8);
        Cast();
        Fighter.CharacterController.transform.position = new Vector3(6);
        Tick(start + .4375f);
        Require(Effects(warning, EffectKind.GambleRing).Length == 0 && Notices(warning).Length == 0 &&
            Last(Chef).Wait == 0 && !UiProbe.AwaySigns.Any() && UiProbe.Hunted(Fighter) && !UiProbe.Hunted(Runner),
            "only the rat entering the original circle is eligible after the chef moves and tries to recast");
        Tick(start + .5f);
        Ring(warning, ExileRingSignal.Taken, new Vector3(6), Net.ServerTime.Time);
        Require(Notices(warning).Single(n => n.Id == Fighter.OwnerClientId).Notice.Result == GambleResult.Preparing &&
            Last(Chef).Wait == 30, "the rat that entered the original circle is picked exactly at the deadline");

        Begin();
        Empty("walking out of the circle", () => Fighter.CharacterController.transform.position = new Vector3(6.01f));
        Fighter.CharacterController.transform.position = new Vector3(4, 0, 4);
        Empty("crossing the curved edge inside the bounding square",
            () => Fighter.CharacterController.transform.position = new Vector3(4.25f, 0, 4.25f));
        Fighter.CharacterController.transform.position = new Vector3(1);
        Empty("entering a tube", () => Fighter.Teleport = new TeleportTube());
        Fighter.Teleport = null;
        var hiding = new RatEnterable();
        Empty("hiding under a bowl", () => hiding.LetRatEnterServerRpc(new(Fighter)));
        Require(Fighter.EnteredObject == hiding && hiding.EnteredBy == Fighter,
            "the empty wager leaves the hiding rat in its original bowl");
        hiding.LetRatLeaveServerRpc();
        Arm();

        // A host playing chef has no native trigger under the hidden mesh. Only a live, two-way
        // tube protects the rat, and only along the short segment at this end of the tube.
        static TeleportTube Mouth(float z)
        {
            var tube = new TeleportTube();
            tube.StartPoint.position = new Vector3(0, .12f, z);
            tube.EndPoint.position = new Vector3(0, .12f, z + .18f);
            tube.Visuals.gameObject.SetActive(false);
            return tube;
        }
        static void HostTube(string reason, Vector3 position, bool protectedRat, Action<TeleportTube> adjust = null)
        {
            var near = Mouth(0);
            var far = Mouth(3);
            near.LinkedTeleporter = far;
            far.LinkedTeleporter = near;
            adjust?.Invoke(near);
            TeleportTube.InScene = new[] { near, far };
            SeatPlayers(3, 0);
            ReportTaskVersions(RatLab.API.Panel.Version);
            StartSession((float)Math.Ceiling(Time.time + 1), Phase.Match);
            Chef.CharacterController.transform.position = new Vector3(-2);
            Fighter.CharacterController.transform.position = new Vector3(7);
            Scout.CharacterController.transform.position = new Vector3(8);
            Runner.CharacterController.transform.position = position;
            Require(Game.GetControlledPlayerController() == Chef && !Runner.GetCurrentTeleport(),
                $"the chef hosts without a native tube trigger ({reason})");
            int afterLight = Warn();
            Tick(Time.time + .5f);
            var invitations = Notices(afterLight);
            Require(protectedRat
                    ? invitations.Length == 0 && Last(Chef).Wait == 5
                    : invitations.Length == 1 && invitations[0].Id == Runner.OwnerClientId &&
                      invitations[0].Notice.Result == GambleResult.Preparing && Last(Chef).Wait == 30,
                $"the host chef checks the actual tube mouth before taking the only nearby rat ({reason})");
            Ring(afterLight, protectedRat ? ExileRingSignal.Empty : ExileRingSignal.Taken,
                protectedRat ? new Vector3(-2) : position, Net.ServerTime.Time);
        }
        var previousTubes = TeleportTube.InScene;
        try
        {
            var middle = new Vector3(0, 0, .09f);
            HostTube("hidden linked mouth", middle, true);
            HostTube("one-way link", middle, false, tube => tube.LinkedTeleporter.LinkedTeleporter = null);
            HostTube("unused mouth", middle, false, tube => tube.LinkedTeleporter = null);
            HostTube("despawned entrance", middle, false, tube => tube.IsSpawned = false);
            HostTube("despawned exit", middle, false, tube => tube.LinkedTeleporter.IsSpawned = false);
            HostTube("active visuals without a native overlap", middle, false, tube => tube.Visuals.gameObject.SetActive(true));
            HostTube("beside the mouth", new Vector3(.11f, 0, .09f), false);
            HostTube("between the two mouths", new Vector3(0, 0, .4f), false);
            // The rat extends 10 cm either way along Z. Its center is outside the segment in all four cases.
            HostTube("body overlaps the start by 1 cm", new Vector3(0, 0, -.09f), true);
            HostTube("body stops 1 cm before the start", new Vector3(0, 0, -.11f), false);
            HostTube("body overlaps the end by 1 cm", new Vector3(0, 0, .27f), true);
            HostTube("body clears the end by 1 cm", new Vector3(0, 0, .29f), false);
        }
        finally { TeleportTube.InScene = previousTubes; }

        // Exercise both branches of the actual two-candidate draw without relying on a frequency estimate.
        foreach (int pick in new[] { 0, 1 })
        {
            Begin();
            Fighter.CharacterController.transform.position = new Vector3(2);
            Scout.CharacterController.transform.position = new Vector3(3);
            var selected = pick == 0 ? Scout : Fighter;
            int draws = 0;
            UnityEngine.Random.Pick = (low, high) =>
            {
                if (low != 0 || high != 2)
                    return null;
                draws++;
                return pick;
            };
            try
            {
                warning = Warn();
                Require(draws == 0, "the warning does not reserve either eligible rat");
                Tick(Time.time + .5f);
            }
            finally { UnityEngine.Random.Pick = null; }
            Ring(warning, ExileRingSignal.Taken, selected.CharacterController.transform.position, Net.ServerTime.Time);
            var offers = Notices(warning);
            Require(draws == 1 && offers.Length == 2 && offers.All(p => p.Notice.Result == GambleResult.Preparing) &&
                offers.Single(p => p.Id == Chef.OwnerClientId).Notice.Bowl == 0 &&
                offers.Single(p => p.Id == selected.OwnerClientId).Notice.Bowl is >= 1 and <= 3,
                "either eligible rat can win the draw and only the selected rat learns its bowl");
        }

        foreach (var cause in new[] { "stun", "hold", "grab and release", "item and release", "disconnect" })
        {
            Begin();
            Fighter.CharacterController.transform.position = new Vector3(1);
            int warned = Warn();
            Tick(Time.time + .125f);
            double interrupted = Net.ServerTime.Time;
            if (cause == "stun")
                _advanced.GetType().Assembly.GetType("RatLab.Advanced.ChefStun", true)
                    .GetMethod("Apply", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)
                    .Invoke(null, new object[] { Chef, interrupted, 1f, "chef.stunned" });
            else if (cause == "disconnect")
                Net.Disconnect(Chef.OwnerClientId);
            else if (cause == "item and release")
                Chef.HoldCheese(9357).Drop(Chef);
            else
            {
                Fighter.Grab(Chef);
                Require(Chef.HeldRat == Fighter && Fighter.IsHeldByChef, "the chef can grab during the warning");
                if (cause != "hold")
                    Fighter.pickup.DropRatServerRpc(new(Fighter), new(Chef));
            }
            Tick(Time.time);
            var interruptedWait = Last(Chef).Wait;
            Tick(Time.time + .375f);
            Ring(warned, ExileRingSignal.Empty, Vector3.zero, interrupted);
            Require(Notices(warned).Length == 0 && Effects(warned, EffectKind.Away).Length == 0 &&
                interruptedWait == (cause == "disconnect" ? 0 : 5) && Chef.IsHoldingItem == (cause == "hold"),
                $"{cause} closes once without an invitation or forced release and charges only a connected chef");
        }

        Begin();
        var cargo = CarryForMove(Fighter, 9358);
        var trap = new Mousetrap { NetworkObjectId = 9359 };
        trap.Hit(Fighter);
        Tick(Time.time + .5f);
        Fighter.RatStateVar.Value = State.Normal;
        float awake = Time.time;
        Tick(awake + .125f);
        Require(UiProbe.Held(Fighter) && UiProbe.Locked(trap) && !Fighter.IsStunnedOrDead() &&
            !Fighter.Revive.IsTimingVar.Value && !Fighter.GetCurrentInteractable() && cargo.HeldBy == Fighter,
            "the sole in-range rat has woken in the trap and is not receiving help");
        int sent = Bus.Sent.Count;
        var afterRequest = Empty("a rat still trapped after waking");
        Require(Notices(sent).Length == 0 && afterRequest.Wait == 5 && UiProbe.Held(Fighter) &&
            Fighter.HeldObject == cargo && cargo.HeldBy == Fighter && cargo.Drops == 0,
            $"an awake captive cannot enter Three Bowls (notices={Notices(sent).Length}, wait={afterRequest.Wait}, drops={cargo.Drops})");
        Tick(awake + 30);
        Require(!UiProbe.Held(Fighter) && !UiProbe.Locked(trap) && DecodeSnapshot(Snapshot(Fighter)).TrapMeters == 12,
            "timing out frees the same rat but leaves its injury");
        Arm();
        Require(cargo.Drops == 1 && !cargo.HeldBy && !Fighter.HeldObject,
            "the same injured rat can enter once free and drops its cargo exactly once");

        Begin();
        Fighter.CharacterController.transform.position = new Vector3(6.01f);
        Empty("a rat just beyond the default radius");
        Fighter.CharacterController.transform.position = new Vector3(6);
        Physics.Wall = true;
        Empty("a wall across the radius");
        Physics.Wall = false;
        var cheese = Chef.HoldCheese(9360);
        sent = Bus.Sent.Count;
        Cast();
        Require(Effects(sent, EffectKind.GambleRing).Length == 0 && Last(Chef).Wait == 0,
            "a chef carrying food cannot start the warning");
        cheese.Drop(Chef);
        var timer = new EmergencyInteractable();
        UiProbe.Interactables = new Interactable[] { timer };
        timer.StartInteract(Fighter);
        // 本机的交互列表与房主可见的场景列表分别提供读条证据。
        Require(timer.IsTimingVar.Value && timer.InteractingPlayer == Fighter, "the native hold has started");
        Fighter.CurrentInteractable = timer;
        Empty("the only rat still holding an interaction");
        timer.StopInteract(Fighter);
        Fighter.CurrentInteractable = null;
        UiProbe.Interactables = Array.Empty<Interactable>();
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
        Time.time += 1.9375f;
        Fighter.Grab(Chef);
        Fighter.Grab(Chef);
        Tick(Time.time + .125f);
        Pair(GambleResult.Hit);
        Require(Chef.HeldRat == Fighter && Fighter.IsHeldByChef && Fighter.pickup.grabs == 1 &&
            bowls.All(b => !b.IsSpawned), "one legal second interaction preserves both native grip links through cleanup");

        Begin();
        Fighter.AllVisuals.eulerAngles = new Vector3(0, 90);
        int table = Bus.Sent.Count;
        var witness = Snapshot(Scout);
        var opening = Arm();
        var pending = Enter(ratFirst: true);
        Tick(Time.time + .0625f);
        Require(RefreshedAllPeers(cursor) && Notices(cursor).Length == 0,
            "opening the choice preserves the next scheduled refresh without replaying either notice");
        cursor = Bus.Sent.Count;
        Chef.PossibleInteractables.Add(bowls[0].Pickup);
        Fighter.LastInteractedInteractables.Add(bowls[1]);
        Lift(0, refreshDue: false);
        var miss = Pair(GambleResult.Miss);
        Require(!Chef.IsHoldingItem && !Fighter.EnteredObject && Fighter.pickup.grabs == 0 && bowls.All(b => !b.IsSpawned) &&
            !Chef.PossibleInteractables.Contains(bowls[0].Pickup) && !Fighter.LastInteractedInteractables.Contains(bowls[1]),
            "a wrong lift releases the rat, removes every bowl and clears pending and previous interaction references");
        var points = bowls.Select(b => b.transform.position).ToArray();
        var chefFrame = Snapshot(Chef);
        var ratFrame = Snapshot(Fighter);
        var previousMove = InputController.instance.Move;
        foreach (string input in new[] { "held", "stick", "neutral", "lift", "cancel", "chef" })
        {
            bool cook = input == "chef";
            int jumps = Fighter.NativeJumps;
            var direction = input == "stick" ? new Vector3(.3f, 0, -.4f) : Vector3.forward;
            InputController.instance.Move = direction;
            PlayerController local = cook ? Chef : Fighter;
            var home = local.CharacterController.transform.position = new Vector3(cook ? 0 : 6);
            Chef.CameraPositionTransform.position = Chef.CharacterController.bounds.center;
            AsGuest(local, messages =>
            {
                var preparation = cook ? opening.Chef : opening.Rat;
                var entering = WarpCheckpoint();
                messages.Inject(0, preparation);
                Draw();
                Require(!local.CanControlCharacter() && local.CharacterController.transform.position == home &&
                    messages.Sent.Count == 0, "a delayed bowl spawn keeps the guest at home without a ready packet");
                CheckWarp(entering, $"waiting for bowl replicas is silent ({input})");
                var replicas = bowls.Select((b, i) => RatEnterable.Spawn(b.NetworkObjectId, points[i])).ToArray();
                Draw();
                Require(!UiProbe.BowlInBounds(home) && UiProbe.BowlInBounds(local.CharacterController.transform.position) &&
                    messages.Sent.Count == 0,
                    "arrival alone cannot acknowledge a table before both occupation links arrive");
                CheckWarp(entering, $"entering the table reveals only the restaurant departure ({input})", home);
                messages.Inject(0, preparation);
                Draw();
                if (!cook)
                {
                    Fighter.Velocity = new Vector3(1, -.125f, 1);
                    Fighter.TapJump();
                    Fighter.PhysicsTick();
                    Require(Fighter.Velocity == new Vector3(0, -.125f) && !Fighter.IsSprinting &&
                        Fighter.NativeJumps == jumps, "preparation stops horizontal movement and buffered jumping");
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
                if (input == "neutral")
                    InputController.instance.Move = Vector3.zero;
                var choice = cook ? pending.Chef : pending.Rat;
                messages.Inject(0, choice);
                Draw();
                messages.Inject(0, choice);
                Draw();
                Require(local.CanControlCharacter() && UiProbe.BowlAnswer == (cook ? 0 : 2),
                    "the six-second choice opens normal control while only the rat sees its slot");
                CheckWarp(entering, $"replayed preparation and choice do not repeat the departure ({input})", home);
                var returning = WarpCheckpoint();
                void ReturnToRestaurant(byte[] result)
                {
                    // The result arrives on a later frame. Keep duplicate deliveries in that frame.
                    Tick(Time.time + .03125f);
                    Require(UiProbe.BowlInBounds(local.CharacterController.transform.position), "return starts inside the kitchen");
                    // A late result can arrive after the temporary stage has already disappeared.
                    if (input == "lift")
                        UiProbe.ClearBowlStage();
                    messages.Inject(0, result);
                    CheckWarp(returning, $"only the restaurant arrival plays on return ({input})", home);
                    messages.Inject(0, result);
                    messages.Inject(0, preparation);
                    Draw();
                    CheckWarp(returning, $"replayed result and late preparation cannot replay the return ({input})", home);
                    Require(!UiProbe.WarpSmoke.Skip(entering.Smoke).Any(UiProbe.BowlInBounds) &&
                        !AudioProbe.WarpSounds.Skip(entering.Sound).Any(UiProbe.BowlInBounds),
                        $"no smoke or SmokePuff can identify a position inside the bowl kitchen ({input})");
                }
                if (cook)
                {
                    Chef.PossibleInteractables.AddRange(new Interactable[] { replicas[0].Pickup, Fighter.pickup, sign });
                    Chef.Interact();
                    Require(Chef.PossibleInteractables.SequenceEqual(new[] { replicas[0].Pickup }),
                        "the chef can interact only with a real bowl already under the crosshair");
                }
                else
                {
                    if (input != "neutral")
                    {
                        Fighter.TapJump();
                        Fighter.IsSprinting = true;
                        Fighter.PhysicsTick();
                        Require(Fighter.MoveDuringStep == Vector3.zero && Fighter.NativeJumps == jumps &&
                            !Fighter.IsSprinting && Fighter.CanControlCharacter(),
                            "holding movement through entry leaves the camera free but the bowl still");
                        if (input == "cancel")
                        {
                            var cancelled = Decode<GambleNotice>(miss.Rat);
                            cancelled.Result = GambleResult.Cancelled;
                            ReturnToRestaurant(ActionPacket(cancelled));
                            Fighter.EnteredObject = null;
                            replicas[1].EnteredBy = null;
                            Fighter.PhysicsTick();
                            Require(Fighter.CharacterController.transform.position == home && Fighter.CanControlCharacter() &&
                                Fighter.MoveDuringStep == direction && messages.Sent.Count == 1,
                                "cancellation restores held movement at home even without a neutral frame");
                            return;
                        }
                        if (input == "lift")
                        {
                            Fighter.EnteredObject = null;
                            replicas[1].EnteredBy = null;
                        }
                        else
                        {
                            InputController.instance.Move = Vector3.zero;
                            Fighter.PhysicsTick();
                        }
                    }
                    InputController.instance.Move = direction;
                    Fighter.TapJump();
                    Fighter.IsSprinting = true;
                    Fighter.PhysicsTick();
                    Require(Fighter.NativeJumps == jumps + 1 && Fighter.IsSprinting && Fighter.MoveDuringStep == direction,
                        $"normal movement, jumping and sprinting resume after neutral input or uncovering ({input})");
                }
                Fighter.EnteredObject = null;
                replicas[1].EnteredBy = null;
                ReturnToRestaurant(cook ? miss.Chef : miss.Rat);
                Require(local.CanControlCharacter() && local.CharacterController.transform.position == home &&
                    messages.Sent.Count == 1, "a miss returns the owner once and ignores delayed preparation");
            }, cook ? chefFrame : ratFrame);
        }
        InputController.instance.Move = previousMove;
        CheckAwayFromTable(table, witness);

        Begin();
        Arm();
        Enter();
        int gambleSeconds = Skill("gambler.time").Value;
        int gambleCooldown = Skill("gambler.cooldown").Value;
        Time.time += gambleSeconds;
        Face(bowls[1].transform.position);
        bowls[1].Pickup.CompleteInstantInteraction(Chef);
        Tick(Time.time);
        Pair(GambleResult.Timeout);
        Require(!Chef.HeldRat && bowls[1].Pickup.Pickups == 0 && !Fighter.EnteredObject,
            "a lift at the six-second deadline is rejected and the timeout leaves no occupant");
        Fighter.Grab(Chef);
        Chef.CharacterController.transform.position = Vector3.zero;
        Fighter.Grab(Chef);
        Require(Fighter.pickup.grabs == 0 && !Chef.HeldRat, "the old grab stays blocked while either body is still on stage");
        Fighter.CharacterController.transform.position = new Vector3(6);
        Tick(Time.time + gambleCooldown - gambleSeconds);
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
        Time.time += 2;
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
                !Fighter.IsHeldByChef && Fighter.pickup.grabs == 0 && bowls.All(b => !b.IsSpawned) &&
                (RatLab.API.Round.SituationOf(Chef) & RatLab.API.Situation.Away) == 0 &&
                (RatLab.API.Round.SituationOf(Fighter) & RatLab.API.Situation.Away) == 0,
                $"replacing the {(chef ? "chef" : "rat")} body cancels only the original turn and releases both occupations");
        }

        // Disconnecting the chef mid-gamble cancels the room and releases both bodies via OnEnd -> Gamble.Reset.
        Begin();
        Arm();
        Enter();
        Net.Disconnect(Chef.OwnerClientId);
        Tick(Time.time + .125f);
        var dropped = Notices(cursor);
        Require(dropped.Length == 1 && dropped[0].Id == Fighter.OwnerClientId &&
            dropped[0].Notice.Result == GambleResult.Cancelled && bowls.All(b => !b.IsSpawned) &&
            (RatLab.API.Round.SituationOf(Chef) & RatLab.API.Situation.Away) == 0 &&
            (RatLab.API.Round.SituationOf(Fighter) & RatLab.API.Situation.Away) == 0,
            "disconnecting the chef mid-gamble sends Cancelled to the rat and releases both bodies");

        // Custom Role API numbers drive selection range, choice duration and personal cooldown without touching Tuning.
        OpenWithSkills(Begin, ("gambler.range", 4), ("gambler.time", 4), ("gambler.cooldown", 45));
        Fighter.CharacterController.transform.position = new Vector3(4.01f);
        Empty("a rat at 4.01m with a custom 4m range");
        Fighter.CharacterController.transform.position = new Vector3(4);
        chefHome = Chef.CharacterController.transform.position;
        ratHome = Fighter.CharacterController.transform.position;
        UnityEngine.Random.Pick = (low, high) => low == 1 && high == 4 ? 2 : null;
        Invite(Fighter);
        UnityEngine.Random.Pick = null;
        turn = 1;
        var customOpening = Pair(GambleResult.Preparing, Net.ServerTime.Time + 5);
        bowls = new[] { Decode<GambleNotice>(customOpening.Chef).Left, Decode<GambleNotice>(customOpening.Chef).Middle,
            Decode<GambleNotice>(customOpening.Chef).Right }.Select(id => (RatEnterable)Net.SpawnManager.SpawnedObjects[id].Child).ToArray();
        Require(Last(Chef) is { Cooldown: 45, Wait: 45 }, "custom gambler.cooldown sets both frame Cooldown and Wait");
        Chef.CharacterController.transform.position = bowls[1].transform.position + new Vector3(0, -1.05f, -1.3f);
        Fighter.CharacterController.transform.position = bowls[1].transform.position + Vector3.up * .01f;
        Tick(Time.time + .125f);
        Bus.Inject(3, Ready(Chef, 1));
        Bus.Inject(1, Ready(Fighter, 1));
        Tick(Time.time + .125f);
        Pair(GambleResult.Pending, Net.ServerTime.Time + 4, refresh: false);
        Tick(Time.time + 2);
        Draw();
        Require(UiProbe.AwaySigns.All(sign => Almost(sign.Ring.Value, .5f)),
            "AwaySign ring uses custom gambler.time (4s -> 50% at +2s) instead of Tuning.Current");
        cursor = Bus.Sent.Count;
        Time.time += 2;
        Tick(Time.time);
        Pair(GambleResult.Timeout);

        // The host now owns the rat. Only the remote chef should need a wire notice.
        Begin();
        var localHome = Runner.CharacterController.transform.position = new Vector3(6);
        Fighter.CharacterController.transform.position = new Vector3(7);
        Invite(Runner);
        var setup = Notices(cursor).Single();
        Require(setup.Id == 3 && setup.Notice is { Result: GambleResult.Preparing, Bowl: 0 } && RefreshedAllPeers(cursor),
            "the local rat gets a direct invitation while everyone receives the opening cooldown");
        cursor = Bus.Sent.Count;
        Draw();
        Tick(Time.time + .0625f);
        Draw();
        var cover = Runner.EnteredObject;
        Require(cover && cover.EnteredBy == Runner, "the local rat enters before acknowledging its bowl");
        Chef.CharacterController.transform.position = cover.transform.position + new Vector3(0, -1.05f, -1.3f);
        Bus.Inject(3, Ready(Chef, setup.Notice.Turn));
        Tick(Time.time + .0625f);
        Draw();
        var choice = Notices(cursor).Single();
        Require(choice.Id == 3 && choice.Notice is { Result: GambleResult.Pending, Bowl: 0 } &&
            UiProbe.BowlAnswer is >= 1 and <= 3 && NoRefresh(cursor),
            "the host learns its own slot and the chef gets a blind choice without a public frame");
        cursor = Bus.Sent.Count;
        Face(cover.transform.position);
        cover.Pickup.CompleteInstantInteraction(Chef);
        Scout.RatStateVar.Value = State.Stunned;
        Tick(Time.time + .0625f);
        Require(Notices(cursor).Single().Notice.Result == GambleResult.Lifting && RefreshedAllPeers(cursor) &&
            Last(Scout).TrapMeters == 12, "a private lift cannot suppress a simultaneous injury refresh");
        cursor = Bus.Sent.Count;
        Tick(Time.time + .125f);
        Require(Notices(cursor).Single().Notice.Result == GambleResult.Chasing && NoRefresh(cursor),
            "the chase begins privately before the next periodic refresh");
        Tick(Time.time + 2);
        Require(Runner.CharacterController.transform.position == localHome && !Runner.EnteredObject,
            "the host returns the local rat after the chase");
    }
    // Replay only the public packets. The third rat never learns a slot, yet sees where both stood and when they are due back.
    private static void CheckAwayFromTable(int start, byte[] snapshot)
    {
        var packets = Effects(start, EffectKind.Away).Where(m => m.Id == Scout.OwnerClientId).ToArray();
        Require(packets.Length == 6 && packets.Take(4).All(m => m.Cast.Start > 0) && packets.Skip(4).All(m => m.Cast.Start == 0) &&
            packets.Select(m => m.Cast.Actor).Distinct().Count() == 2, "departure, the open choice and the return are announced once per body");
        AsGuest(Scout, messages =>
        {
            var chefHome = Vector3.zero;
            var ratHome = new Vector3(6);
            var before = WarpCheckpoint();
            messages.Inject(0, packets[0].Bytes);
            messages.Inject(0, packets[1].Bytes);
            Draw();
            CheckWarp(before, "a bystander sees both players leave for the table", chefHome, ratHome);
            Require(UiProbe.AwaySigns.Count == 2 && Away(chefHome) is { Chef: true, Icon: "style.gambler", Ring: 1, Soon: false } &&
                Away(ratHome) is { Chef: false, Icon: "style.gambler", Ring: 1, Soon: false },
                "the clock stays full while the table is being set");
            Require(Away(ratHome).Yaw == 90, "the rat's sign faces the way the rat was seen facing");
            messages.Inject(0, packets[2].Bytes);
            messages.Inject(0, packets[3].Bytes);
            float until = (float)packets[2].Cast.Start;
            Tick(until - 3);
            Draw();
            Require(UiProbe.AwaySigns.All(sign => Almost(sign.Ring.Value, .5f) && !sign.Soon), "half of the six-second choice is left");
            Tick(until - 1);
            Draw();
            Require(UiProbe.AwaySigns.All(sign => sign.Soon), "both signs warn before the choice runs out");
            before = WarpCheckpoint();
            messages.Inject(0, packets[4].Bytes);
            messages.Inject(0, packets[5].Bytes);
            messages.Inject(0, packets[5].Bytes);
            CheckWarp(before, "both returns puff once", chefHome, ratHome);
            Require(UiProbe.AwaySigns.Count == 0, "the wrong lift sends both players home early");
        }, snapshot);
    }
}
