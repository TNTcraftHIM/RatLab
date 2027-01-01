#if !RATLAB_PRACTICE
using System;
using System.Globalization;
using BepInEx.Logging;
using HarmonyLib;
using RatLab.API;
using Unity.Netcode;

namespace RatLab.Advanced;

// 普通对抗局只由房主记一行。只留整局合计，不收集个人战绩、名字或连接编号。
[HarmonyPatch(typeof(RatPickupInteractable), nameof(RatPickupInteractable.PickUpRatServerRpc))]
internal sealed class RoundSummary
{
    private static RoundSummary _current;
    private readonly GameManager _game;
    private readonly ManualLogSource _log;
    private readonly double _start;
    private readonly int _rats;
    private readonly string _map;
    private string _chef;
    private int _grabs;

    private RoundSummary(GameManager game, ManualLogSource log)
    {
        _game = game;
        _log = log;
        _start = game.NetworkManager.ServerTime.Time;
        _rats = game.RatControllers.Count;
        _chef = Session.Roles ? "?" : "none";
        _map = Map(game);
    }

    internal static void Start(GameManager game, ManualLogSource log) => _current = new RoundSummary(game, log);

    internal static void Clear() => _current = null;

    private static string Map(GameManager game)
    {
        if (game.CurrentLevel.Id != LevelId.Restaurant)
            return "other";
        if (Round.GoalsReplaced(preview: false))
            return "challenge";
        var map = RestaurantMap.Current;
        if (map == null)
            return "restaurant";
        if (map.ReorderLayout > 0)
            return $"reorder{map.ReorderLayout}";
        return map.RoomName(Location.BackOffice) != null || map.RoomName(Location.StorageRoom) != null
            ? "annex" : "modified";
    }

    // 原版先切 GameEnd，再写胜负。此时先取三选一后的实际流派，Jobs.End 随后会清空它。
    internal static void CaptureStyle()
    {
        var round = _current;
        if (round == null || round._chef != "?" || !round._game || round._game.ChefControllers.Count != 1)
            return;
        var chef = round._game.ChefControllers[0];
        if (!chef || !chef.IsSpawned)
            return;
        var style = ChefSkills.Assigned(chef.OwnerClientId);
        round._chef = style == ChefStyle.None ? "none" :
            Enum.IsDefined(typeof(ChefStyle), style) ? style.ToString() : "external";
    }

    // 送笼得分不能代替抓取。房主本机的 RPC 可能先发送再同步执行，内层已计过就不重复记。
    [HarmonyPrefix, HarmonyPriority(Priority.Last)]
    private static void Before(RatPickupInteractable __instance, out (RoundSummary Round, int Grabs) __state)
    {
        var round = _current;
        __state = round != null && __instance.IsServer && __instance.IsSpawned && Round.Active &&
            __instance.Rat && !__instance.Rat.IsHeldByChef
            ? (round, round._grabs) : default;
    }

    [HarmonyPostfix]
    private static void After(RatPickupInteractable __instance, NetworkBehaviourReference chef, bool __runOriginal,
        (RoundSummary Round, int Grabs) __state)
    {
        var round = __state.Round;
        if (!__runOriginal || round == null || round != _current || round._grabs != __state.Grabs)
            return;
        var rat = __instance.Rat;
        if (rat && chef.TryGet(out ChefController holder) && holder && holder.HeldRat == rat &&
            rat.HeldByVar.Value.TryGet(out ChefController confirmed) && confirmed == holder)
            round._grabs++;
    }

    // 没有署名的任务也能扣星。GoalCompleted 只读原版完成记录，不从玩家得分或剩余星数反推。
    private static string Goals(GameManager game)
    {
        if (game.ChosenGoals == null || game.ChosenGoals.Count == 0)
            return "?";
        int count = 0;
        foreach (int code in game.ChosenGoals)
            if (game.GoalCompleted((GameGoal)code))
                count++;
        return count.ToString(CultureInfo.InvariantCulture);
    }

    internal static void End()
    {
        var round = _current;
        Clear();
        if (round == null || !round._game || !ReferenceEquals(round._game, GameManager.instance))
            return;
        var game = round._game;
        if (!game.IsSpawned || !game.IsHost || game.CurrentGameResult.Value == GameResult.None)
            return;

        int rows = 0, rescued = 0;
        foreach (var score in game.ScoreDatas)
        {
            if (score.IsChefData)
                continue;
            rows++;
            rescued += score.GetValue(ScoreDataField_Rat.RatsFreed);
        }
        // 原版救援分按开门时笼里的鼠数累计。成绩单缺行时不报部分合计。
        string rescues = rows > 0 && rows == round._rats ? rescued.ToString(CultureInfo.InvariantCulture) : "?";
        string winner = GameManager.IsRatWin(game.CurrentGameResult.Value) ? "rats" : "chef";
        double elapsed = game.NetworkManager.ServerTime.Time - round._start;
        string seconds = elapsed >= 0 ? elapsed.ToString("F1", CultureInfo.InvariantCulture) : "?";
        round._log.LogInfo($"[RatLab.Round] v={Panel.Version} rats={round._rats} chef={round._chef} map={round._map} " +
            $"winner={winner} seconds={seconds} goals={Goals(game)} grabs={round._grabs} rescues={rescues}");
    }
}
#endif
