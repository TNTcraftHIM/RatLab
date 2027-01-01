using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using UnityEngine;

public struct RatReport { public int CaughtCount, DeadCount, FreeCount; }
public enum ScoreDataField_Rat { RatsFreed, FoodEaten, GoalsCompleted, TimesTrapped }
public struct ScoreData
{
    public bool IsChefData;
    public ulong ClientId;
    public int Value1, Value2, Value3, Value4;
    public int GetValue(ScoreDataField_Rat field) => field switch
    {
        ScoreDataField_Rat.RatsFreed => Value1,
        ScoreDataField_Rat.FoodEaten => Value2,
        ScoreDataField_Rat.GoalsCompleted => Value3,
        ScoreDataField_Rat.TimesTrapped => Value4,
        _ => -1
    };
}

public class FakePlayer : Component
{
    public bool IsGameEndPlayer = true;
    public bool? Win;
    public void SetWinAnimation() => Win = true;
    public void SetLoseAnimation() => Win = false;
}

// ContractCheck verifies both native writes. The RPC supplies the first result, then the board reads it each frame.
public partial class GameScreen
{
    public GameMessageElement.Label GameEndSubtitle = new();
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void ShowGameEndMessage(GameResult gameResult) => GameEndSubtitle.text = gameResult.TranslateEnum();
}

public class ScoreScreen
{
    public GameMessageElement.Label GameEndSubtitle = new();
    [MethodImpl(MethodImplOptions.NoInlining)]
    protected virtual void Update() => GameEndSubtitle.text = GameManager.instance.CurrentGameResult.Value.TranslateEnum();
    public void Refresh() => Update();

    [MethodImpl(MethodImplOptions.NoInlining)]
    private string GetScore(ScoreData score, bool hasBonus) => hasBonus ? "bonus" : "none";
    public string Score(ScoreData score, bool hasBonus) => GetScore(score, hasBonus);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public void EnterScreen()
    {
        var game = GameManager.instance;
        foreach (var player in game.AllPlayerControllers)
            player.MyFakePlayer.Win = GameManager.IsRatWin(game.CurrentGameResult.Value) != (player is ChefController);
    }
}

public partial class GameManager
{
    public bool CheckResults;
    public float AllCaught;
    public readonly List<ScoreData> ScoreDatas = new();
    public readonly List<string> Hats = new();
    public static readonly List<string> Achievements = new();
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void UnlockSteamAchievement(string achievementId) => Achievements.Add(achievementId);
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void UnlockHat(string hatName) => Hats.Add(hatName);
    [MethodImpl(MethodImplOptions.NoInlining)]
    public string GetNameForScoreData(ScoreData scoreData) => "player" + scoreData.ClientId;
    public static bool IsRatWin(GameResult result) => result is GameResult.ChefsDead or GameResult.RatsCompletedGoals;
    [MethodImpl(MethodImplOptions.NoInlining)]
    private bool AnyRatAlive() => RatControllers.Any(rat => rat && rat.RatStateVar.Value != RatController.RatState.Dead);

    public void EndGame(GameResult result)
    {
        CurrentGameState.Value = GameState.GameEnd;
        CurrentGameResult.Value = result;
    }
}
