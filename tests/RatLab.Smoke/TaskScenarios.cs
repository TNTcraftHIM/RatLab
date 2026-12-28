using System;
using System.Linq;
using BepInEx.Configuration;
using RatLab.Advanced;
using UnityEngine;

internal static partial class Scenarios
{
    private static ConfigEntry<bool> MatchOption(string name) =>
        (ConfigEntry<bool>)_advanced.Config.Items[("Match", name)];

    private static void CheckOriginalQuestions()
    {
        var computer = new Computer();
        computer.GeneratePuzzles();
        Require(computer.Puzzles.Count == 4 && computer.Puzzles.All(p => p.GetText() == "3+12 = ?" && p.Result == 15),
            "the original computer keeps both its native question cache and its addition result");
    }

    private static void CheckTaskVariants()
    {
        EnterLobby(Time.time + 1);
        SeatPlayers(3, 3);
        var puzzles = MatchOption("Puzzles");
        var traps = MatchOption("Traps");
        var extras = MatchOption("ExtraTasks");
        Require(puzzles.Value && traps.Value && !extras.Value, "map switches have independent defaults without Config");
        CheckOriginalQuestions();
        UnityEngine.Random.PickLast = true;
        StartRound(Time.time + 1);
        UnityEngine.Random.PickLast = false;
        puzzles.Value = traps.Value = false;
        Require(Last(Chef).Layout == 262 && Last(Runner).Layout == 262 && Last(Chef).TrapMeters == 0,
            "the last wall combination and altar open on both teams with traps enabled");

        var computer = new Computer();
        computer.GeneratePuzzles();
        static bool IsProduct(ComputerPuzzle p) => p.InputA is >= 2 and <= 9 && p.InputB is >= 2 and <= 9 &&
            p.GetText() == $"{p.InputA}x{p.InputB} = ?" && p.Result == p.InputA * p.InputB;
        var expected = new[] { ("3+12 = ?", 15), ("12-3 = ?", 9), ("?+3 = 12", 9) };
        Require(computer.Puzzles.Count == 4 && computer.Puzzles.Count(IsProduct) == 1 &&
            expected.All(pair => computer.Puzzles.Count(p => p.GetText() == pair.Item1 && p.Result == pair.Item2) == 1),
            "all four displayed expressions agree with their server answers after the stored switch changes");
        computer.Count = 1;
        computer.GeneratePuzzles();
        var only = computer.Puzzles.Single();
        Require(IsProduct(only),
            "one-question difficulty still gets a solvable multiplication and drops the old questions");
        AsGuest(Fighter, messages =>
        {
            CheckOriginalQuestions();
            Require(Decode<Frame>(UiProbe.LocalFrame).Layout == 262, "a late guest can display the largest legal layout");
        });

        EnterLobby(Time.time + 1);
        StartRound(Time.time + 1);
        puzzles.Value = traps.Value = true;
        CheckOriginalQuestions();
        var trap = new Mousetrap();
        int before = Bus.Sent.Count;
        trap.Hit(Fighter);
        Tick(Time.time + .5f);
        Require(Last(Chef).TrapMeters == -1 && Last(Fighter).TrapMeters == -1 &&
            Fighter.IsStunnedOrDead() && trap.HasTriggeredVar.Value && Effects(before, EffectKind.Trap).Length == 0,
            "the disabled trap feature leaves native stun and activation intact until the next opening draw");

        CheckToiletTask();
    }

    private static void CheckToiletTask()
    {
        EnterLobby(Time.time + 1);
        SeatPlayers(3, 3);
        var extras = MatchOption("ExtraTasks");
        extras.Value = true;
        var male = new ClogToiletInteractable();
        var female = new ClogToiletInteractable { IsMaleToilet = false };
        TaskScene.Bowls = new[] { female, male };
        var first = new Cloggable(3801);
        var second = new Cloggable(3802);
        TaskScene.Paper = new[] { first, second };
        Game.SetGoals(GameGoal.RingBell, GameGoal.PlayTape, GameGoal.ClogToiletMale);
        UnityEngine.Random.PickLast = true;
        StartRound(Time.time + 1);
        Require(Last(Chef).Ovens == OvenProgress.Idle, "even an unrevealed native toilet goal reserves its paper");
        EnterLobby(Time.time + 1);
        Game.SetGoals(GameGoal.RingBell, GameGoal.PlayTape);
        second.Item.transform.position.x = 7;
        StartRound(Time.time + 1);
        Require(Last(Chef).Ovens == OvenProgress.Idle, "one nearby paper ball is insufficient for both toilets");
        EnterLobby(Time.time + 1);
        second.Item.transform.position.x = 0;
        StartRound(Time.time + 1);
        UnityEngine.Random.PickLast = false;
        extras.Value = false;
        int stars = Game.RestaurantRatingVar.Value;
        Require(Last(Runner).Ovens == OvenProgress.Toilets && Last(Chef).Ovens == OvenProgress.Toilets,
            "a paper task is chosen once when both rooms have working bowls and enough paper");
        var open = Snapshot(Fighter);
        first.Item.PickupServerRpc(new(Runner), Runner.OwnerClientId);
        male.ClogCheckCollider.Contacts = new[] { first.Hit };
        first.Item.LastHeldBy = Fighter;
        Tick(Time.time + .5f);
        Require(first.Item.IsSpawned && Last(Chef).Ovens == OvenProgress.Toilets, "held paper cannot count as a drop");
        first.Item.DropServerRpc(new(Runner));
        first.Item.IsOwner = false;
        Tick(Time.time + .5f);
        Require(first.Item.IsSpawned && Last(Chef).Ovens == OvenProgress.Toilets,
            "even a released ball must return to the host before consumption");
        first.Item.IsOwner = true;
        Tick(Time.time + .125f);
        Require(!first.Item.IsSpawned && Last(Chef).Ovens == OvenProgress.Male && Last(Runner).Ovens == OvenProgress.Male,
            "the host consumes precisely the dropped item and publishes the completed side immediately");
        second.Item.PickupServerRpc(new(Fighter), Fighter.OwnerClientId);
        second.Item.DropServerRpc(new(Fighter));
        male.ClogCheckCollider.Contacts = new[] { second.Hit };
        Tick(Time.time + .5f);
        Require(second.Item.IsSpawned && Last(Fighter).Ovens == OvenProgress.Male, "a repeat drop on one side keeps the paper");
        female.ClogCheckCollider.Contacts = new[] { second.Hit };
        Tick(Time.time + .125f);
        Require(!second.Item.IsSpawned && Last(Chef).Ovens == OvenProgress.ToiletsDone &&
            Last(Runner).Ovens == OvenProgress.ToiletsDone && Game.RestaurantRatingVar.Value == stars &&
            male.ClogAmountVar.Value == 0 && female.ClogAmountVar.Value == 0,
            "the second side completes only the bonus task, leaving native progress and restaurant stars intact");
        var done = Snapshot(Fighter);
        AsGuest(Fighter, messages =>
        {
            Require(UiProbe.Ovens == (int)OvenProgress.Toilets, "a guest starts with both sides remaining");
            messages.Inject(Chef.OwnerClientId, done);
            Draw();
            Require(UiProbe.Ovens == (int)OvenProgress.Toilets, "a peer cannot finish the bonus for another player");
            messages.Inject(0, done);
            Draw();
            Require(UiProbe.Ovens == (int)OvenProgress.ToiletsDone,
                "the newest host snapshot recovers completion after a lost intermediate frame");
        }, open);
        TaskScene.Bowls = Array.Empty<ClogToiletInteractable>();
        TaskScene.Paper = Array.Empty<Cloggable>();
        Game.SetGoals();
    }
}
