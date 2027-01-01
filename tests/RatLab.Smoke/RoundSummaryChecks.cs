using RatLab.Advanced;
using UnityEngine;

internal static partial class Scenarios
{
    private static void CheckRoundSummary()
    {
        EnterLobby(Time.time + 1);
        var entries = _advanced.Logger.Entries;
        int before = entries.Count;
        string header = $"[RatLab.Round] v={RatLab.API.Panel.Version}";
        var door = Game.RatCage.CageDoorInteractable;
        door.IsOpenVar.Value = false;
        Game.SetGoals();
        Game.ScoreDatas.Clear();
        SeatPlayers(3, 3);
        float start = Time.time;
        StartRound(start + 1, new Job[3], ChefStyle.Hunter);
        Runner.UserNameVar.Value = new("PrivateMouse");
        Chef.UserNameVar.Value = new("PrivateChef");

        Runner.Grab(Chef);
        Runner.Grab(Chef);
        Fighter.Grab(Chef);
        Require(Chef.HeldRat == Runner && Runner.pickup.grabs == 1 && Fighter.pickup.grabs == 0,
            "duplicate and occupied-hand requests cannot add a second grip");
        Runner.pickup.DropRatServerRpc(new(Runner), new(Chef));
        Deliver(Runner, Game.RatCage.RatTargetTransform.position);
        Runner.caged = true;
        Deliver(Fighter, Game.RatCage.RatTargetTransform.position);
        Fighter.caged = true;
        Require(Runner.pickup.grabs == 2 && Fighter.pickup.grabs == 1 && door.CanBeInteractedBy(Scout),
            "three successful grips including a regrab led to two deliveries");
        door.StartInteract(Scout);
        door.CompleteStatusInteraction(Scout);
        Require(door.IsOpenVar.Value && Runner.IsInCage() && Fighter.IsInCage(),
            "one door opening frees two prisoners");
        // The fixture opens the door but does not award points. Supply the native RatsFreed row at unlock.
        Game.ScoreDatas.Add(new ScoreData { ClientId = Chef.OwnerClientId, IsChefData = true, Value1 = 9 });
        Game.ScoreDatas.Add(new ScoreData { ClientId = Runner.OwnerClientId, Value4 = 1 });
        Game.ScoreDatas.Add(new ScoreData { ClientId = Fighter.OwnerClientId, Value4 = 1 });
        Game.ScoreDatas.Add(new ScoreData { ClientId = Scout.OwnerClientId, Value1 = 2 });
        Runner.caged = Fighter.caged = false;
        door.IsOpenVar.Value = false;

        Game.SetGoals(GameGoal.RingBell, GameGoal.PlayTape);
        Tick(start + 12.5f);
        Require(entries.Count == before, "no running match is logged as a result");
        Game.CheckResults = true;
        Game.SettleGoals(GameGoal.RingBell);
        Game.CheckResults = false;
        Require(Game.CurrentGameResult.Value == GameResult.RatsCompletedGoals && Game.GoalCredits.Count == 0,
            "a goal without an owner still earns the last star");
        Draw();
        Game.CurrentGameState.Value = GameState.ScoreScreen;
        Draw();
        // Compare the entire line so names, seat IDs and other per-player fields cannot slip through.
        Require(entries.Count == before + 1 && Equals(entries[before],
            $"{header} rats=3 chef=Hunter map=restaurant winner=rats seconds=12.5 goals=1 grabs=3 rescues=2"),
            "the result and scoreboard produce one anonymous host summary");

        Game.CurrentGameResult.Value = GameResult.None;
        EnterLobby(Time.time + 1);
        SeatPlayers(2, 0);
        Game.SetGoals();
        Game.ScoreDatas.Clear();
        Game.ScoreDatas.Add(new ScoreData { ClientId = Runner.OwnerClientId, Value1 = 7 });
        StartRound(Time.time + 2, new Job[2], ChefStyle.Listen);
        Game.EndGame(GameResult.RatsDead);
        Draw();
        Require(entries.Count == before + 2 && Equals(entries[before + 1],
            $"{header} rats=2 chef=Listen map=restaurant winner=chef seconds=2.0 goals=? grabs=0 rescues=?"),
            "a new match clears grips and reports a missing deck and incomplete score table as unknown");
        Game.CurrentGameResult.Value = GameResult.None;
        Game.ScoreDatas.Clear();
        EnterLobby(Time.time + 1);
        StartRound(Time.time + 1, new Job[2], ChefStyle.Listen);
        EnterLobby(Time.time + 1);
        Require(entries.Count == before + 2, "leaving without a result adds no match summary");
    }
}
