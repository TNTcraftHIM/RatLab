using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using RatLab.Advanced;
using Unity.Netcode;
using UnityEngine;

internal static partial class Scenarios
{
    private static void CheckChefChoice()
    {
        var options = JobDraw.Styles.ToDictionary(style => style, StyleOption);
        var old = options.ToDictionary(pair => pair.Key, pair => pair.Value.Value);
        UnityEngine.Random.Pick = null;
        UnityEngine.Random.PickLast = false;
        try
        {
            CheckChefChoiceCases(options);
        }
        finally
        {
            UnityEngine.Random.Pick = null;
            UnityEngine.Random.PickLast = false;
            UiProbe.ChefSlot = 0;
            if (InputController.instance != null)
                InputController.instance.sprint = false;
            GunRange.Objects = null;
            GunInteractable.InScene = Array.Empty<GunInteractable>();
            foreach (var pair in old)
                options[pair.Key].Value = pair.Value;
        }
    }

    private static void CheckChefChoiceCases(Dictionary<ChefStyle, ConfigEntry<bool>> options)
    {
        void Pool(params ChefStyle[] enabled)
        {
            foreach (var pair in options)
                pair.Value.Value = enabled.Contains(pair.Key);
        }
        void Begin(ulong id = 4, ulong rats = 4, bool bot = false)
        {
            SeatPlayers(rats, id);
            ReportTaskVersions(RatLab.API.Panel.Version);
            Chef.IsBotVar.Value = bot;
            StartSession(Time.time, Phase.Match);
        }
        Pool(ChefStyle.Scarecrow, ChefStyle.Gambler);
        SeatPlayers(4, 4);
        ReportTaskVersions("0.0.49");
        StartRejectedRound(Time.time);
        Begin(bot: true);
        Require(Last(Chef).Style == ChefStyle.None, "a bot cannot receive either shared-scene chef style");
        // Use the normal opening draw, never the drill override. The fixture picks the first available entry.
        Pool(ChefStyle.Listen, ChefStyle.Scarecrow, ChefStyle.Cloak, ChefStyle.Shepherd, ChefStyle.Hunter);
        Begin();
        var opening = Snapshot(Chef);
        int before = Bus.Sent.Count;
        Require(Last(Chef).Style == ChefStyle.Listen && Last(Chef).Wait == 0,
            "the matched room starts with the host's draw before the chef requests a choice");
        Request(1, 4);
        Request(1, 2);
        Request(4, 2);
        Require(Bus.Sent.Count == before, "neither a rat nor an early selection can open or change the chef's offer");
        Request(4, 4);
        var packet = Effects(before, EffectKind.ChefChoice).Single();
        var offer = packet.Cast;
        Require(Bus.Sent.Count == before + 1 && packet.Id == 4 && offer.Actor == Chef.NetworkObjectId &&
            offer.Start == Time.time + 8 && offer.X == (int)ChefStyle.Listen && offer.Y == (int)ChefStyle.Scarecrow &&
            offer.Z == (int)ChefStyle.Cloak && offer.Yaw == 0, "three options and the deadline reach only the chef");
        Request(4, 4);
        Request(1, 3);
        Request(4, 99);
        Require(Bus.Sent.Count == before + 1, "duplicate readiness and wrong-role requests cannot extend or redraw");
        Request(4, 2);
        Require(Bus.Sent.Count == before + 2 && Last(Chef).Style == ChefStyle.Scarecrow && Last(Chef).Wait == 0,
            "one private confirmation updates the chosen style without spending a cooldown");
        var confirmed = Snapshot(Chef);
        Request(4, 3);
        Request(4, 4);
        Require(Bus.Sent.Count == before + 2, "a confirmed choice cannot be replaced or reopened");
        PressChefSkill(4, ChefStyle.Scarecrow);
        Require(Last(Chef).Style == ChefStyle.Scarecrow && Last(Chef).Wait == 30 &&
            Effects(before, EffectKind.Scarecrow).Length == 4, "the chosen style is usable immediately");
        CheckGuestChoice(opening, packet.Bytes, confirmed, ChefStyle.Scarecrow);

        Begin(0);
        Tick(Time.time);
        UiProbe.ChefSlot = 3;
        Tick(Time.time);
        Require(UiProbe.ChefSlot == 0 && Last(Chef).Style == ChefStyle.Cloak && Last(Chef).Wait == 0,
            "the host chef can take the third option through the local input path");
        Begin(0);
        PressShift();
        Require(Last(Chef).Style == ChefStyle.Listen && Last(Chef).Cue == Cue.Windup && Last(Chef).Wait == 30,
            "a primary skill on the first playable tick takes priority over opening the chooser");

        Begin();
        Request(4, 4);
        Request(4, 1);
        before = Bus.Sent.Count;
        Request(4, 2);
        Require(Bus.Sent.Count == before && Last(Chef).Style == ChefStyle.Listen,
            "explicitly keeping the first option also locks the choice");
        Begin();
        opening = Snapshot(Chef);
        before = Bus.Sent.Count;
        Request(4, 4);
        var echoOffer = Effects(before, EffectKind.ChefChoice).Single().Bytes;
        PressListen(4);
        before = Bus.Sent.Count;
        Request(4, 3);
        Request(4, 4);
        Require(Bus.Sent.Count == before && Last(Chef).Style == ChefStyle.Listen && Last(Chef).Cue == Cue.Windup &&
            Last(Chef).Wait == 30, "using the default skill while choosing locks it without a second cast or refund");
        var listening = Snapshot(Chef);
        AsGuest(Chef, messages =>
        {
            messages.Inject(0, echoOffer);
            PressShift();
            messages.Inject(0, listening);
            UiProbe.ChefSlot = 2;
            Tick(Time.time);
            Require(messages.Sent.Count == 1 && UiProbe.ChefSlot == 2,
                "a successful opening cast closes the guest prompt without changing style");
            UiProbe.ChefSlot = 0;
        }, opening);
        Begin();
        Request(4, 4);
        Time.time += 8;
        before = Bus.Sent.Count;
        Request(4, 2);
        Request(4, 4);
        Require(Bus.Sent.Count == before, "the exact eight-second deadline rejects late choices without waiting for a tick");
        PressListen(4);
        Require(Last(Chef).Style == ChefStyle.Listen && Last(Chef).Cue == Cue.Windup,
            "timing out keeps the original draw ready to cast");
        Begin();
        Time.time += 19;
        before = Bus.Sent.Count;
        Request(4, 4);
        Require(Effects(before, EffectKind.ChefChoice).Single().Cast.Start == Time.time + 1,
            "late readiness cannot extend the opening window");
        Time.time += .875f;
        Request(4, 2);
        Require(Last(Chef).Style == ChefStyle.Scarecrow, "the last fraction before the cutoff is playable");
        Begin();
        Time.time += 20;
        before = Bus.Sent.Count;
        Request(4, 4);
        Request(4, 2);
        Require(Bus.Sent.Count == before && Last(Chef).Style == ChefStyle.Listen,
            "an unmodified chef sees the usual draw and cannot reopen it later in the round");

        Begin(bot: true);
        before = Bus.Sent.Count;
        Request(4, 4);
        Request(4, 2);
        Require(Bus.Sent.Count == before && Last(Chef).Style == ChefStyle.Listen,
            "a non-owned bot is excluded even if its remote connection requests an offer");
        Begin();
        Request(4, 4);
        before = Bus.Sent.Count;
        Net.Disconnect(4);
        Net.ConnectedClients.Add(4, new object());
        Request(4, 2);
        Request(4, 4);
        Require(Bus.Sent.Count == before, "a new connection cannot inherit the former chef's options");
        Begin();
        Request(4, 4);
        before = Bus.Sent.Count;
        SeatPlayers(4, 4);
        Request(4, 2);
        Require(Bus.Sent.Count == before, "a replacement chef body cannot inherit the previous offer");

        Pool(ChefStyle.Cloak, ChefStyle.Gambler);
        UnityEngine.Random.PickLast = true;
        try
        {
            Begin(3, 3);
        }
        finally { UnityEngine.Random.PickLast = false; }
        Request(3, 4);
        foreach (var rat in Game.RatControllers)
            rat.CharacterController.transform.position = Chef.CharacterController.transform.position + new Vector3(20);
        before = Bus.Sent.Count;
        Bus.Inject(3, PressPacket(RoleKeys.Of(ChefStyle.Gambler), Net.ServerTime.Time, default, Vector3.forward));
        Request(3, 4);
        Request(3, 2);
        Require(Effects(before, EffectKind.GambleRing).Any(m => m.Cast.Yaw == ExileRingSignal.Lit) &&
            Effects(before, EffectKind.ChefChoice).Length == 0 && Last(Chef) is { Style: ChefStyle.Gambler, Wait: 0 },
            "lighting the gambler ring locks the opening choice before a rat is picked");
        Tick(Time.time + .5f);
        Request(3, 2);
        Require(Effects(before, EffectKind.GambleRing).Any(m => m.Cast.Yaw == ExileRingSignal.Empty) &&
            Last(Chef) is { Style: ChefStyle.Gambler, Wait: 5 },
            "an empty ring starts a short cooldown without reopening the style choice");

        Begin(0, 3);
        Tick(Time.time);
        PressShift();
        UiProbe.ChefSlot = 2;
        Tick(Time.time);
        Require(Last(Chef) is { Style: ChefStyle.Cloak, Cloak: CloakPhase.Entering, Wait: 0 } && UiProbe.ChefSlot == 2,
            "starting to cloak closes the local prompt even before cooldown starts");
        UiProbe.ChefSlot = 0;

        Pool(ChefStyle.Exile, ChefStyle.Gambler);
        StartDuelRound(3);
        opening = Snapshot(Chef);
        before = Bus.Sent.Count;
        Request(3, 4);
        var aimOffer = Effects(before, EffectKind.ChefChoice).Single().Bytes;
        var aim = DuelPacket(0, style: ChefStyle.Exile);
        var target = GunRange.Objects;
        GunRange.Objects = Array.Empty<Collider>();
        Bus.Inject(3, aim);
        Request(3, 2);
        Require(Last(Chef).Style == ChefStyle.Gambler && Last(Chef).Wait == 0 && Last(Chef).Exile.Empty,
            "a spot the host cannot find leaves the Exiler offer open");
        GunRange.Objects = target;
        AsGuest(Chef, messages =>
        {
            messages.Inject(0, aimOffer);
            InputController.instance.sprint = true;
            Tick(Time.time);
            Invoke(_advanced, "LateUpdate");
            InputController.instance.sprint = false;
            Require(messages.Sent.Single().Bytes.SequenceEqual(aim), "the guest sees a valid spot before the host rechecks");
            messages.Inject(0, opening);
            UiProbe.ChefSlot = 2;
            Tick(Time.time);
            Require(messages.Sent.Count == 2 && messages.Sent[1].Bytes.SequenceEqual(
                Command(2)), "a rejected aim keeps the guest's original offer");
        }, opening);
        StartDuelRound(3);
        Request(3, 4);
        Bus.Inject(3, DuelPacket(0, style: ChefStyle.Exile));
        Request(3, 2);
        Require(Last(Chef).Style == ChefStyle.Exile && Last(Chef).Wait > 0 && !Last(Chef).Exile.Empty,
            "a valid remote Exiler aim during ChefChoice locks the opening style and banishes the rat");
        GunRange.Objects = null;
        GunInteractable.InScene = Array.Empty<GunInteractable>();

        Pool(ChefStyle.Shepherd, ChefStyle.Hunter);
        foreach (bool canRecruit in new[] { false, true })
        {
            Begin(0, 3);
            Tick(Time.time);
            Runner.Grab(Chef);
            Fighter.caged = true;
            Scout.caged = !canRecruit;
            PressShift();
            Require(Chef.HeldRat == Runner && Last(Chef).MoleOwnerPlusOne == (canRecruit ? Runner.OwnerClientId + 1 : 0),
                "the host adjudicates recruitment before confirming the opening style");
            UiProbe.ChefSlot = 2;
            Tick(Time.time);
            Require(Last(Chef).Style == (canRecruit ? ChefStyle.Shepherd : ChefStyle.Hunter) &&
                UiProbe.ChefSlot == (canRecruit ? 2 : 0),
                "a failed recruitment keeps the other style selectable, a successful one closes the offer");
            UiProbe.ChefSlot = 0;
        }
        foreach (bool timeout in new[] { false, true })
        {
            Begin(0, 3);
            Tick(Time.time);
            Require(Last(Chef).Style == ChefStyle.Shepherd && !Chef.HeldRat && Last(Chef).MoleOwnerPlusOne == 0,
                "the local chef opens with Shepherd and no recruit or ping");
            int denials = UiProbe.Denials;
            PressShift();
            Require(UiProbe.Denials == denials + 1 && Last(Chef).Wait == 0,
                "empty-handed Shift without a ping cannot confirm the first style");
            if (timeout)
            {
                for (int i = 0; i < 8; i++)
                    Tick(Time.time + 1);
            }
            UiProbe.ChefSlot = 2;
            Tick(Time.time);
            Require(Last(Chef).Style == (timeout ? ChefStyle.Shepherd : ChefStyle.Hunter) &&
                UiProbe.ChefSlot == (timeout ? 2 : 0), "slot two remains available only until the original offer expires");
            UiProbe.ChefSlot = 0;
        }

        Pool(ChefStyle.Listen, ChefStyle.Shepherd, ChefStyle.Hunter);
        Begin(3, 3);
        before = Bus.Sent.Count;
        Request(3, 4);
        var three = Effects(before, EffectKind.ChefChoice).Single().Cast;
        Require(three.X == (int)ChefStyle.Listen && three.Y == (int)ChefStyle.Shepherd && three.Z == (int)ChefStyle.Hunter,
            "at three rats the full offer includes Shepherd and Hunter as distinct alternatives");
        Request(3, 2);
        Require(Last(Chef).Style == ChefStyle.Shepherd, "the second slot selects Shepherd at the opening minimum");
        Begin(2, 2);
        before = Bus.Sent.Count;
        Request(2, 4);
        var twoRats = Effects(before, EffectKind.ChefChoice).Single().Cast;
        Require(twoRats.X == (int)ChefStyle.Listen && twoRats.Y == (int)ChefStyle.Hunter && twoRats.Z == (int)ChefStyle.None,
            "at two rats the offer excludes Shepherd and keeps the other two styles");
        Request(2, 2);
        Require(Last(Chef).Style == ChefStyle.Hunter, "the second slot now selects Hunter");
        Begin(1, 1);
        opening = Snapshot(Chef);
        before = Bus.Sent.Count;
        Request(1, 4);
        var two = Effects(before, EffectKind.ChefChoice).Single();
        Require(two.Cast.X == (int)ChefStyle.Listen && two.Cast.Y == (int)ChefStyle.Hunter && two.Cast.Z == (int)ChefStyle.None,
            "a solo rat removes shepherd before drawing two distinct options");
        Request(1, 3);
        Require(Bus.Sent.Count == before + 1, "an empty third slot cannot consume the choice");
        Request(1, 2);
        Require(Last(Chef).Style == ChefStyle.Hunter, "a valid second slot still works after an invalid third slot");
        CheckGuestChoice(opening, two.Bytes, Snapshot(Chef), ChefStyle.Hunter);
        Pool(ChefStyle.Hunter, ChefStyle.Gambler);
        Begin(2, 2);
        Request(2, 4);
        var heldCheese = Chef.HoldCheese(4209);
        PressHunter(2);
        heldCheese.Drop(Chef);
        Require(Last(Chef).Style == ChefStyle.Hunter && Last(Chef).HuntUntil == 0 && Last(Chef).Wait == 0,
            "a full-handed Hunter press cannot lock ChefChoice");
        PressHunter(2);
        Request(2, 2);
        Require(Last(Chef).Style == ChefStyle.Hunter && Last(Chef).HuntUntil > Time.time && Last(Chef).Wait > 0,
            "a valid remote Hunter press during ChefChoice locks the opening style and starts the hunt");
        foreach (var style in new[] { ChefStyle.Listen, ChefStyle.None })
        {
            Pool(style);
            Begin();
            before = Bus.Sent.Count;
            Request(4, 4);
            Request(4, 1);
            Require(Bus.Sent.Count == before && Last(Chef).Style == style,
                "zero or one available style retains the original assignment with no offer");
        }
    }

    private static void CheckGuestChoice(byte[] opening, byte[] offer, byte[] confirmed, ChefStyle second)
    {
        AsGuest(Chef, messages =>
        {
            void SendSlot(byte slot)
            {
                UiProbe.ChefSlot = slot;
                Tick(Time.time);
                UiProbe.ChefSlot = 0;
            }
            messages.Inject(1, offer);
            var wrong = (byte[])offer.Clone();
            BitConverter.GetBytes(Chef.NetworkObjectId + 1).CopyTo(wrong, At<Cast>(nameof(Cast.Actor)));
            messages.Inject(0, wrong);
            foreach (double until in new[] { double.NaN, double.PositiveInfinity, Time.time, Time.time + 90d })
            {
                var invalid = (byte[])offer.Clone();
                BitConverter.GetBytes(until).CopyTo(invalid, At<Cast>(nameof(Cast.Start)));
                messages.Inject(0, invalid);
            }
            var unknown = (byte[])offer.Clone();
            BitConverter.GetBytes((float)ChefStyle.Gambler + 1).CopyTo(unknown, At<Cast>(nameof(Cast.Z)));
            messages.Inject(0, unknown);
            SendSlot(2);
            Require(messages.Sent.Count == 0, "a peer, wrong body, invalid deadline or unknown style cannot enable the guest's number keys");
            messages.Inject(0, offer);
            SendSlot(2);
            var selection = messages.Sent.Single();
            Require(selection.Channel == TestProtocol.Channel && selection.Id == NetworkManager.ServerClientId &&
                selection.Bytes.SequenceEqual(Command(2)),
                "the guest submits the slot to the server without a client-supplied identity or style");
            Draw();
            Require(UiProbe.Style == (int)ChefStyle.Listen, "the guest waits for the authoritative style change");
            messages.Inject(0, offer);
            SendSlot(3);
            messages.Inject(0, confirmed);
            messages.Inject(0, offer);
            SendSlot(1);
            Draw();
            Require(messages.Sent.Count == 1 && UiProbe.Style == (int)second,
                "duplicate offers cannot resubmit a choice before or after confirmation");
        }, opening);
        AsGuest(Chef, messages =>
        {
            Time.time += 1.625f;
            messages.Inject(0, opening);
            messages.Inject(0, offer);
            UiProbe.ChefSlot = 2;
            Tick(Time.time);
            UiProbe.ChefSlot = 0;
            Require(messages.Sent.Count == 0, "a late offer cannot reopen a prompt after the response timeout");
            PressShift();
            var cast = messages.Sent.Single();
            Require(cast.Id == NetworkManager.ServerClientId &&
                cast.Bytes.SequenceEqual(ListenPacket()),
                "a guest whose server did not answer still has the normal primary action");
        }, opening);
    }
}
