using System;
using System.Linq;
using RatLab.Advanced;
using UnityEngine;

internal static partial class Scenarios
{
    private static bool StockPhone(PhoneInteractable phone) =>
        phone.WantedNumber == PhoneInteractable.StockNumber && phone.SecretNumber == PhoneInteractable.StockSecret &&
        TaskScene.PhoneLabel.Phone == null && TaskScene.PhoneLabel.Number == null;

    private static bool PhoneMatches(PhoneInteractable phone, string number) =>
        number is { Length: 10 } && number != PhoneInteractable.StockNumber && number != PhoneInteractable.StockSecret &&
        phone.WantedNumber == number && phone.SecretNumber == PhoneInteractable.StockSecret &&
        TaskScene.PhoneLabel == (phone, number);

    private static void CheckPhoneReplay(PhoneInteractable host, bool late)
    {
        string number = host.WantedNumber;
        Require(PhoneMatches(host, number), "the host sends the exact dial target to the note and preserves the secret");
        var packet = Snapshot(Fighter);
        var guest = new PhoneInteractable();
        // The guest starts with a different local preset and its own, untouched scene object.
        MatchOption("RandomPhone").Value = false;
        AsGuest(Fighter, messages =>
        {
            if (late)
            {
                Require(StockPhone(guest), "a frame before the phone spawns leaves the native target alone");
                TaskScene.Phones = new[] { guest };
                TaskScene.PhonePaperReady = false;
                messages.Inject(0, packet);
                Require(StockPhone(guest), "a missing guest note cannot leave a changed target without a clue");
                TaskScene.PhonePaperReady = true;
                messages.Inject(0, packet);
            }
            Require(PhoneMatches(guest, number), "a fresh guest derives the host's exact note and target from its own frame");
            int shows = TaskScene.PhoneShows;
            messages.Inject(0, packet);
            var changed = (byte[])packet.Clone();
            changed[changed.Length == TaskFrameBytes ? TaskFeaturesByte : At<Frame>(nameof(Frame.Features))] = 0;
            messages.Inject(0, changed);
            Draw();
            Require(PhoneMatches(guest, number) && TaskScene.PhoneShows == shows && messages.Sent.Count == 0 &&
                Decode<Frame>(UiProbe.LocalFrame).Features == (packet.Length == TaskFrameBytes
                    ? TaskFeatures.Phone : TaskFeatures.Phone | TaskFeatures.CageCheck | TaskFeatures.FastPoison),
                "neither a duplicate nor an attempted mid-round switch redraws the number or sends a request");
            Game.CurrentGameState.Value = GameState.InLobby;
            Require(StockPhone(guest), "leaving restores the guest's native target and removes the label");
            Game.CurrentGameState.Value = GameState.InGame;
            messages.Inject(0, packet);
            Require(StockPhone(guest) && TaskScene.PhoneShows == shows, "a retired frame cannot change the next phone");
        }, packet, _ =>
        {
            Require(StockPhone(host), "switching network instances restores the previous phone before the first frame");
            TaskScene.Phones = late ? Array.Empty<PhoneInteractable>() : new[] { guest };
        });
        TaskScene.Phones = new[] { host };
        MatchOption("RandomPhone").Value = true;
    }

    private static void CheckPhoneOptions(PhoneInteractable phone)
    {
        var random = MatchOption("RandomPhone");
        var sites = MatchOption("ShuffleGoals");
        var ritual = MatchOption("ShuffleRitual");
        var pool = MatchOption("ExpandedGoals");
        var goals = new[] { GameGoal.PrankCall, GameGoal.RingBell, GameGoal.PlayTape, GameGoal.OpenSafe };
        try
        {
            pool.Value = random.Value = false;
            int shows = TaskScene.PhoneShows;
            BeginServiceRound(goals);
            Require(Last(Fighter).Layout >> 3 != 0 && Last(Fighter).Features == (TaskFeatures.CageCheck | TaskFeatures.FastPoison) &&
                StockPhone(phone) && TaskScene.PhoneShows == shows, "random placement works without random dialing");
            sites.Value = ritual.Value = false;
            random.Value = true;
            BeginServiceRound(goals);
            Require(Last(Fighter).Layout == 0 && Last(Fighter).Features == (TaskFeatures.Phone | TaskFeatures.CageCheck | TaskFeatures.FastPoison) &&
                Game.GoalIsActive(GameGoal.PrankCall) && PhoneMatches(phone, phone.WantedNumber),
                "the native phone uses the displayed number even when all placement and expansion options are off");

            random.Value = false;
            Require(PhoneMatches(phone, phone.WantedNumber), "editing the preset cannot change a live number");
            StartRejectedRound(Time.time + 1);
            Require(StockPhone(phone),
                "a direct restart without fresh reports ends the session and restores the original number");

            random.Value = true;
            TaskScene.PhonePaperReady = false;
            shows = TaskScene.PhoneShows;
            int sent = Bus.Sent.Count;
            BeginServiceRound(goals);
            TaskScene.PhonePaperReady = true;
            Tick(Time.time + 1);
            Require(StockPhone(phone) && TaskScene.PhoneShows == shows + 1 && Last(Runner).Features == (TaskFeatures.CageCheck | TaskFeatures.FastPoison) &&
                StatePackets(sent, MatchOption("Enabled").Value).All(packet => DecodeSnapshot(packet).Features == (TaskFeatures.CageCheck | TaskFeatures.FastPoison)),
                "an unavailable host note keeps every recipient on stock dialing from the first frame through recovery");
            TaskScene.Phones = new[] { phone, new PhoneInteractable() };
            BeginServiceRound(goals);
            Require(StockPhone(phone) && StockPhone(TaskScene.Phones[1]) && Last(Chef).Features == (TaskFeatures.CageCheck | TaskFeatures.FastPoison),
                "an ambiguous host scene cannot select an arbitrary phone");
            TaskScene.Phones = new[] { phone };
            BeginServiceRound(goals);
            Require(PhoneMatches(phone, phone.WantedNumber), "a later healthy round can display a number again");
            EnterLobby(Time.time + 1);
            Require(StockPhone(phone), "leaving restores the original phone for the next host round");
        }
        finally
        {
            random.Value = sites.Value = ritual.Value = pool.Value = true;
            TaskScene.PhonePaperReady = true;
            TaskScene.Phones = Array.Empty<PhoneInteractable>();
        }
    }
}
