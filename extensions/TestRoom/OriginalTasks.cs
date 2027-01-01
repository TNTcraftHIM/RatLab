using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RatLab.Advanced;
using RatLab.API;
using Unity.Netcode;
using UnityEngine;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

namespace RatLab.Practice;

// 每次进入或重来都由 TestTasks 重建餐厅。原版负责抽签、互斥、生成道具、揭晓、扣星和计分。
[HarmonyPatch]
internal static class OriginalTasks
{
    private static readonly TextTable Copy = new(typeof(OriginalTasks), "originaltasks");
    private static GameGoal? _first;

    // 原生池会排除 SetOffTraps。不要从枚举或上局的道具反推可以选什么。
    internal static GameGoal[] Goals => GameManager.instance.GetPickableGoals().ToArray();
    internal static string Id(GameGoal goal) => goal switch
    {
        GameGoal.HackComputer => "computer",
        GameGoal.StealRing => "ring",
        _ => "original-" + goal.ToString().ToLowerInvariant()
    };

    internal static string Title(GameGoal goal) => Copy["title." + Id(goal)];
    internal static string Hint(GameGoal goal) => Copy["hint." + Id(goal)];
    internal static string ActionFor(GameGoal goal) =>
        Copy.Prompt("use." + Id(goal), HudArt.Binding("Interact_Use"));

    internal static string Short(GameGoal goal) => GameManager.instance.GoalCompleted(goal)
        ? Copy.Format("done", Title(goal))
        : PlanElement.GetGoalText(goal, preferShort: true, addLocation: false);

    // PickGoals 第一次 Choose 紧接 GetPickableGoals。像联机任务探针一样，仅交换本轮
    // 候选的顺序，预读后归还随机状态。若后面抽到安眠药或录像带，原版仍会将它移到首位。
    [HarmonyPrefix, HarmonyPatch(typeof(GameManager), "PickGoals")]
    private static void BeginDraw(GameManager __instance)
    {
        if (Room.Changing && __instance == GameManager.instance && __instance.IsHost &&
            __instance.InTestModeVar.Value && __instance.CurrentLevel.Id == LevelId.Restaurant &&
            __instance.NetworkManagerReal.NetworkConfig.NetworkTransport is LocalOnly)
            _first = TestTasks.PendingGoal;
    }

    [HarmonyPostfix, HarmonyPriority(Priority.Last), HarmonyPatch(typeof(GameManager), nameof(GameManager.GetPickableGoals))]
    private static void FirstPick(GameManager __instance, List<GameGoal> __result)
    {
        if (_first is not { } goal || __instance != GameManager.instance)
            return;
        int index = __result.IndexOf(goal);
        if (index < 0)
            return;
        var state = Random.state;
        try
        {
            int first = Random.Range(0, __result.Count);
            (__result[index], __result[first]) = (__result[first], __result[index]);
        }
        finally
        {
            Random.state = state;
        }
    }

    [HarmonyFinalizer, HarmonyPatch(typeof(GameManager), "PickGoals")]
    private static void EndDraw() => _first = null;

    internal static bool Start(GameGoal goal)
    {
        var game = GameManager.instance;
        if (!TestTasks.IsCurrent(goal) || game.InTestModeVar.Value || !game.GoalIsActive(goal) ||
            game.GoalCompleted(goal))
            return false;

        // 核对 CheckWinConditions 实际读取的原版机关。测试模式中未选的机关也会响应，
        // 因此只在退出测试模式、首两项已确定后找实物。
        var stations = AccessTools.FieldRefAccess<GameManager, Dictionary<GameGoal, IGameGoalObject>>(game, "goalToObject");
        if (!stations.TryGetValue(goal, out var owner) || owner is not NetworkBehaviour station ||
            !Live(station) || owner.GameGoal != goal || owner.IsCompleted)
            return false;
        var target = FirstTarget(goal, station);
        if (!target)
        {
            Room.Trace($"Missing starting object for {goal}.");
            return false;
        }
        TestTasks.FaceTarget(target, kitchen: true);
        return true;
    }

    private static bool Live(NetworkBehaviour item) => item && item.IsSpawned && item.isActiveAndEnabled;

    private static bool Loose(PickUpInteractable item) => Live(item) && item.HoldableByRat && !item.HeldBy;

    // 有前置道具时先朝向道具，拾取和交付仍由玩家完成。找不到实物时不开这一课。
    private static Component FirstTarget(GameGoal goal, NetworkBehaviour station)
    {
        var settings = GameDifficultySettings.Current;
        switch (goal)
        {
            case GameGoal.ClogToiletMale:
            case GameGoal.ClogToiletFemale:
                var paper = Object.FindObjectsByType<PickUpInteractable>(FindObjectsSortMode.None)
                    .Where(item => Loose(item) && item.TryGetComponent<Cloggable>(out _))
                    .OrderBy(item => (item.transform.position - station.transform.position).sqrMagnitude).ToArray();
                return paper.Length >= settings.ToiletClogAmount ? paper[0] : null;
            case GameGoal.OpenSafe:
                var notes = Object.FindObjectsByType<PostIt>(FindObjectsSortMode.None).Where(Live).ToArray();
                return notes.Length == 2 && station is SafeInteractable safe && safe.WantedCodeVar.Value.Length == 4
                    ? notes[0] : null;
            case GameGoal.HackComputer:
                return station is Computer pc && pc.Puzzles.Count == settings.ComputerPuzzleCount ? pc : null;
            case GameGoal.StealRing:
            case GameGoal.StealReservedSign:
                return station is PickUpInteractable pickup && Loose(pickup) ? pickup : null;
            case GameGoal.PlayTape:
                return Pickup<HauntedTape>();
            case GameGoal.SleepingPill:
                return Pickup<SleepingPill>();
            case GameGoal.OverflowSinkKitchen:
            case GameGoal.OverflowSinkToilet:
                return station.GetComponentsInChildren<OpenFaucetInteractable>().FirstOrDefault(Live);
            case GameGoal.EmptyBeerTaps:
                return Object.FindObjectsByType<BeerTapInteractable>(FindObjectsSortMode.None).FirstOrDefault(Live);
            case GameGoal.GasLeak:
                return Object.FindObjectsByType<FurnaceDialInteractable>(FindObjectsSortMode.None).FirstOrDefault(Live);
            case GameGoal.ExtinguishCandles:
                var candles = Object.FindObjectsByType<CandleInteractable>(FindObjectsSortMode.None)
                    .Where(c => Live(c) && c.IsOnVar.Value).ToArray();
                return candles.Length >= settings.ExtinguishCandleCount ? candles[0] : null;
            default:
                return station;
        }
    }

    private static PickUpInteractable Pickup<T>() where T : Component
    {
        var marker = Object.FindAnyObjectByType<T>();
        return marker && marker.TryGetComponent<PickUpInteractable>(out var item) && Loose(item) ? item : null;
    }
}
