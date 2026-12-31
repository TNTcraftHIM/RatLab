using System.Collections.Generic;
using HarmonyLib;
using RatLab.API;
using Unity.Netcode;

namespace RatLab.Advanced;

[HarmonyPatch]
internal static class MoleResult
{
    // 不改全局鼠表和实体的 IsInCage。搬空笼仍要检查笼内所有身体。
    [HarmonyTranspiler, HarmonyPatch(typeof(GameManager), "CheckWinConditions")]
    private static IEnumerable<CodeInstruction> Opponents(IEnumerable<CodeInstruction> instructions)
    {
        var alive = AccessTools.Method(typeof(GameManager), "AnyRatAlive");
        var cage = AccessTools.Method(typeof(RatController), nameof(RatController.IsInCage));
        foreach (var instruction in instructions)
        {
            if (instruction.Calls(cage))
            {
                instruction.opcode = System.Reflection.Emit.OpCodes.Call;
                instruction.operand = AccessTools.Method(typeof(MoleResult), nameof(AccountedFor));
            }
            yield return instruction;
            if (instruction.Calls(alive))
                yield return CodeInstruction.Call(typeof(MoleResult), nameof(AnyOpponent));
        }
    }

    // 离体期间原身仍参与胜负。借尸成功后不再等待旧身体同步死亡。
    private static bool Opposing(RatController rat) =>
        RatStatus.CurrentBody(rat, includeProjection: true) && !Shepherd.IsMole(Plugin.Seat(rat));

    private static bool AnyOpponent(bool alive)
    {
        if (!alive || !Shepherd.Recruited || !Plugin.Active)
            return alive;
        foreach (var rat in GameManager.instance.RatControllers)
            if (Opposing(rat) && rat.RatStateVar.Value != RatController.RatState.Dead)
                return true;
        return false;
    }

    private static bool AccountedFor(RatController rat) =>
        (Shepherd.Recruited && Plugin.Active && !Opposing(rat)) || rat.IsInCage();

    // 只修正厨师原来的视察结果，不提前揭晓笼里发生的变化。
    [HarmonyPostfix, HarmonyPatch(typeof(GameScreen), nameof(GameScreen.UpdateRatStats))]
    private static void Counts(GameScreen __instance)
    {
        if (!Shepherd.Recruited || !LocalView.InMatch)
            return;
        foreach (var rat in GameManager.instance.RatControllers)
        {
            if (!rat || !rat.IsSpawned || !Shepherd.IsMole(Plugin.Seat(rat)))
                continue;
            if (rat.RatStateVar.Value == RatController.RatState.Dead)
                __instance.LatestRatReport.DeadCount--;
            else if (rat.IsInCage())
                __instance.LatestRatReport.CaughtCount--;
            else if (rat.RatStateVar.Value == RatController.RatState.Normal)
                __instance.LatestRatReport.FreeCount--;
        }
    }

    // 游戏先切到 GameEnd，再写结果，约五秒后才进入记分榜。只为这两幕保留身份。
    private static GameManager _game;
    private static ulong? _owner;
    private static bool _survived;

    // 旧会话可能在切换世界后才结束。不能把它的身份交给新世界的计分榜。
    internal static void Observe(GameManager game)
    {
        if (ReferenceEquals(_game, game))
            return;
        Clear();
        _game = game;
    }

    internal static void Finish(ulong? owner)
    {
        if (owner is not ulong id || !_game || _game != GameManager.instance || !AtEnd(_game.CurrentGameState.Value))
        {
            Clear();
            return;
        }
        _owner = id;
        _game.CurrentGameState.OnValueChanged -= Changed;
        _game.CurrentGameState.OnValueChanged += Changed;
    }

    private static bool AtEnd(GameState state) => state is GameState.GameEnd or GameState.ScoreScreen;

    private static void Changed(GameState previous, GameState current)
    {
        if (!AtEnd(current))
            Clear();
    }

    internal static void Clear()
    {
        if (_game)
            _game.CurrentGameState.OnValueChanged -= Changed;
        _game = null;
        _owner = null;
        _survived = false;
        MoleBoard.Clear();
    }

    private static bool Ending => _owner.HasValue && _game && _game == GameManager.instance && _game.IsSpawned &&
        _game.NetworkManager && _game.NetworkManager == NetworkManager.Singleton &&
        AtEnd(_game.CurrentGameState.Value);

    private static bool Scoring => Ending && _game.CurrentGameResult.Value != GameResult.None;

    private static bool Alive(PlayerController actor) => actor is RatController rat && rat && rat.IsSpawned &&
        rat.ControllingClientIdVar.Value == Plugin.Seat(rat) && rat.RatStateVar.Value != RatController.RatState.Dead;

    private static bool CanTranslate(GameResult result) => result == GameResult.RatsDead &&
        TextTable.Language is "Chinese (Simplified)" or "English";

    // 客机可能先收到局末横幅，再同步 GameEnd。此时身份还在牧羊人手里。
    [HarmonyPostfix, HarmonyPatch(typeof(GameScreen), nameof(GameScreen.ShowGameEndMessage))]
    private static void Message(GameScreen __instance, GameResult gameResult)
    {
        if (!CanTranslate(gameResult) || !(Ending || (LocalView.CurrentRound && Shepherd.Recruited)))
            return;
        foreach (var rat in GameManager.instance.RatControllers)
        {
            if (Alive(rat) && (_owner == Plugin.Seat(rat) || Shepherd.IsMole(Plugin.Seat(rat))))
            {
                __instance.GameEndSubtitle.text = MoleRole.Text["mole.survived"];
                return;
            }
        }
    }

    // 原版每帧重写记分榜副标题。只替换这一处取词，生死沿用进表时查到的本人。
    [HarmonyTranspiler, HarmonyPatch(typeof(ScoreScreen), "Update")]
    private static IEnumerable<CodeInstruction> Subtitle(IEnumerable<CodeInstruction> instructions) =>
        Transpilers.MethodReplacer(instructions,
            AccessTools.Method(typeof(Extensions), nameof(Extensions.TranslateEnum), generics: new[] { typeof(GameResult) }),
            AccessTools.Method(typeof(MoleResult), nameof(Summary)));

    private static string Summary(GameResult result) => _survived && Scoring && CanTranslate(result)
        ? MoleRole.Text["mole.survived"] : result.TranslateEnum();

    private static bool LostAsMole => Scoring && _game.NetworkManager.LocalClientId == _owner &&
        GameManager.IsRatWin(_game.CurrentGameResult.Value);

    // 原版按身体授予胜利奖励。内鬼不能因鼠胜获得这些奖励，也不代为解锁厨师成就。
    [HarmonyPrefix, HarmonyPatch(typeof(GameManager), nameof(GameManager.UnlockSteamAchievement))]
    private static bool Achievement(string achievementId) =>
        achievementId is not ("ACH_BEAT_CHEF" or "ACH_BEAT_ROBOT") || !LostAsMole;

    [HarmonyPrefix, HarmonyPatch(typeof(GameManager), nameof(GameManager.UnlockHat))]
    private static bool Hat(string hatName) => hatName != "bow" || !LostAsMole;

    [HarmonyPrefix, HarmonyPatch(typeof(ScoreScreen), "GetScore")]
    private static void Bonus(ScoreData score, ref bool hasBonus)
    {
        if (!score.IsChefData && Scoring && score.ClientId == _owner)
            hasBonus = !GameManager.IsRatWin(_game.CurrentGameResult.Value);
    }

    // 原版按成绩单的顺序给每只鼠加一行。数出内鬼后面还有几只，就知道哪一行是它。
    private static int RowsBelow()
    {
        int below = 0;
        foreach (var score in _game.ScoreDatas)
            if (!score.IsChefData)
                below = score.ClientId == _owner ? 0 : below + 1;
        return below;
    }

    [HarmonyPostfix, HarmonyPatch(typeof(ScoreScreen), nameof(ScoreScreen.EnterScreen))]
    private static void Present(ScoreScreen __instance)
    {
        MoleBoard.Clear();
        if (!Scoring)
            return;
        MoleBoard.Show(__instance, RowsBelow());
        var actor = _game.GetControlledPlayerControllerForClient(_owner.Value);
        _survived = Alive(actor);
        if (!actor || !actor.MyFakePlayer || !actor.MyFakePlayer.IsGameEndPlayer)
            return;
        if (GameManager.IsRatWin(_game.CurrentGameResult.Value))
            actor.MyFakePlayer.SetLoseAnimation();
        else
            actor.MyFakePlayer.SetWinAnimation();
    }
}
