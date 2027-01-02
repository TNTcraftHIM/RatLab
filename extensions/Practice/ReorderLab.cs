using System;
using System.Linq;
using HarmonyLib;
using RatLab.Advanced;
using RatLab.API;
using RatLab.Rooms;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RatLab.Practice;

/// <summary>同一张图可有不同开局。只在这里将练习选择转成场景布局。</summary>
[HarmonyPatch]
internal static class ReorderLab
{
#if RATLAB_TEST_ROOM
    // 原图也要走整厅换场流程。0 留给不换场的普通课程，-1 是非法启动参数。
    internal const int Original = -2;
#endif
    internal const int Delivery = 10, Circuit = 11, Dispatch = 12, East = 13;
    // 14、15 不作练习入口。16 和 22 在联机归入「每晚都不一样」，练习仍按原编号直达。
    internal const int OpenKitchen = 16, GravityAnomaly = 17, Storm = 18,
        Mirror = 20, Flooded = 21, ClosingTime = 22, Unfinished = 23;
#if RATLAB_TRIALS
    internal const int Loft = 24;
    private const int LastChoice = Loft;
#else
    private const int LastChoice = Unfinished;
#endif
#if RATLAB_TRIALS
    // 跃层餐厅的戒指在楼上：固定发这项任务，地点写「二楼」。
    private static bool OnLoft => NativeReorder.Layout == NativeLoft.Layout;
#else
    private static bool OnLoft => false;
#endif
    private static GameManager _circuit;
    internal static int Choice { get; set; } = Room.Hub ? 0 : ReadChoice(Environment.GetCommandLineArgs());
    internal static int ActiveLayout => LayoutFor(Choice);
    internal static int LayoutFor(int choice) => choice switch
    {
#if RATLAB_TEST_ROOM
        Original => 0,
#elif RATLAB_TRIALS
        // 灰模，只在练习房里走，还没有联机编号。
        Loft => NativeLoft.Layout,
#endif
        Delivery => 9,
        Circuit => 10,
        Dispatch => NativeDispatch.Layout,
        East => NativeEastLoop.Layout,
        >= OpenKitchen => ShortcutRoute.ReorderLayout(ShortcutRoute.Encode(choice)),
        _ => choice
    };
    internal static bool Requested => Choice != 0;
    internal static bool CircuitActive => _circuit && _circuit == GameManager.instance;
#if RATLAB_TEST_ROOM
    // 自由漫游保留原生开局，完成任务也不结束观察。
    internal static bool Scoring => false;
    private static bool FixedDeck => false;
#else
    // 前九课的重排专项暂停计分。双廊餐厅等实物和任务都就绪后才放行原版结算。
    internal static bool Scoring => Requested && NativeReorder.Active &&
        (Choice == Circuit ? CircuitActive : !Room.LegacyChecks || Choice == Delivery);
    private static bool FixedDeck => NativeReorder.Layout == 9 || OnLoft;
#endif

    private static int ReadChoice(string[] args)
    {
        int i = Array.IndexOf(args, "-ratlab-reorder");
        if (i == -1)
            return 0;
        if (++i == args.Length || args[i].StartsWith("-", StringComparison.Ordinal))
            return 1;
        return int.TryParse(args[i], out int number) &&
            (number is (>= 1 and <= East) or (>= OpenKitchen and <= LastChoice)) && number != 19 ? number : -1;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(GameManager), "InitializeWorld")]
    private static void Begin(GameManager __instance)
    {
        if (!Requested || !Room.Enabled || !__instance.InTestModeVar.Value || !__instance.IsHost ||
            __instance.NetworkManagerReal.NetworkConfig.NetworkTransport is not LocalOnly)
            return;
#if RATLAB_TEST_ROOM
        if (Choice == Original)
            return;
#endif
        try
        {
            NativeReorder.Begin(ActiveLayout);
        }
        catch (Exception error)
        {
            Room.Trace("Reorder preparation failed: " + error);
        }
    }

    [HarmonyPostfix, HarmonyPatch(typeof(GameManager), "InitLevel")]
    private static void Place()
    {
        if (!Requested || !NativeReorder.Active)
            return;
        try
        {
            NativeReorder.Place();
            // 四个机关已由 InitGoals 初始化。换牌会重建任务书和短清单，换课开新局时重新抽签。
            if (FixedDeck)
            {
                var first = Choice == Delivery || OnLoft ? GameGoal.StealRing : GameGoal.HackComputer;
                PracticeGoals.Replace((int)first, (int)GameGoal.ChewCables,
                    (int)GameGoal.ExtinguishCandles, (int)GameGoal.StealReservedSign);
            }
            else if (NativeReorder.WithPantry && GameCanvas.instance &&
                GameCanvas.instance.GetScreen<GameScreen>() is GameScreen screen && screen)
            {
                screen.InitializePlanElements();
                screen.UpdateTodo();
            }
        }
        catch (Exception error)
        {
            Room.Trace("Reorder initialization failed: " + error);
            Reset();
        }
    }

    // 练习房未编入联机 RoomHints。仅改本图上原版已经写出的地点，不提前揭晓目标。
    [HarmonyPostfix, HarmonyPatch(typeof(PlanElement), nameof(PlanElement.GetGoalText))]
    private static void Describe(GameGoal goal, bool addLocation, ref string __result)
    {
        if (!addLocation)
            return;
        // 戒指在楼上，原版只会写办公室。
        if (OnLoft && goal == GameGoal.StealRing)
            __result = __result.Replace($"({goal.GetGoalLocation().TranslateEnum()})", $"({PracticeCatalog.Copy["loft.upstairs"]})");
        if (!NativeReorder.WithPantry)
            return;
        var room = goal.GetGoalLocation();
        if (NativeAnnex.AnnexLocation(goal, room) is string name)
            __result = __result.Replace($" <size=70%>({room.TranslateEnum()})</size>", $" <size=70%>({name})</size>");
    }

    [HarmonyPrefix, HarmonyPriority(Priority.Last), HarmonyPatch(typeof(PlanElement), "Update")]
    private static bool PrepareCard(PlanElement __instance, bool ___textCreated, out bool __state)
    {
        __state = !___textCreated;
        // 测试模式开放全部机关。任务书跟随短清单和计分，未揭晓的卡保留 TaskBook 写入的问号。
        return !FixedDeck || GameManager.instance.GoalCompleted(__instance.MyGoal) ||
            ServiceTask.Revealed(__instance.MyGoal);
    }

    [HarmonyPostfix, HarmonyPatch(typeof(PlanElement), "Update")]
    private static void LocationLine(PlanElement __instance, bool ___textCreated, bool __state)
    {
        bool upstairs = OnLoft && __instance.MyGoal == GameGoal.StealRing;
        if (!__state || !___textCreated || (!NativeReorder.WithPantry && !NativeDispatch.HasAlternateStations && !upstairs))
            return;
        var goal = __instance.MyGoal;
        var room = goal.GetGoalLocation();
        string place = upstairs ? PracticeCatalog.Copy["loft.upstairs"] : NativeDispatch.AlternateStation(goal, room, out _) ?? NativeAnnex.AnnexLocation(goal, room);
        if (place == null)
            return;
        __instance.GoalText.text = PlanElement.GetGoalText(goal) + "\n<i>" +
            "label_location".Translate(LocParam.Create("location", place));
    }

    internal static void Bind(GameManager game)
    {
        // Exercises.Bind 会把笼子搬回厨房。在整张餐厅只登记原版已经生成的身体。
        Exercises.Mice = game.RatControllers.Where(r => r && r.IsSpawned)
            .OrderByDescending(r => r.IsControlled).Take(4).ToArray();
        Exercises.Chef = game.ChefControllers.First(c => c && c.IsSpawned);
        if (Choice == Circuit && NativeReorder.Active)
            BeginCircuit(game);
        Room.Trace($"Reorder bound layout={NativeReorder.Layout} theme={game.LevelThemeVar.Value}.");
    }

    // 等本机进入对局、身体和联网实物都就绪，再让正式任务接管。
    private static void BeginCircuit(GameManager game)
    {
        int[] original = null;
        try
        {
            if (!Round.Active || game != GameManager.instance || !game.InTestModeVar.Value ||
                game.GoalCountVar.Value != 3 || game.RestaurantRatingVar.Value != 3)
                throw new InvalidOperationException("Circuit requires a fresh three-star practice restaurant.");

            // 测试模式下两侧马桶都会直接吞纸，隐藏的戒指和预订牌也能提前拿走。
            original = PracticeGoals.Snapshot();
            _circuit = game;
            game.InTestModeVar.Value = false;
            // 只放三张，完成双炉或双厕才揭晓两件同窝。多放一张就能跳过其中一项。
            PracticeGoals.Replace((int)ServiceTask.Ovens, (int)ServiceTask.Toilets, (int)ServiceTask.Heist);
            ServiceTask.Draw(game);
            ServiceTask.Tick();
            // 已经指定的牌不会再抽签递补。缺实物或补纸失败时退回普通练习。
            if (ServiceTask.Status(ServiceTask.Ovens) == (int)OvenProgress.Off ||
                ToiletPair.Find(requireNearby: true) == null || !ServiceHeist.TryPrepare(game))
                throw new InvalidOperationException("Circuit requires both ovens, eight papers, the ring and the sign.");
        }
        catch (Exception error)
        {
            Room.Trace("Circuit initialization failed: " + error);
            Reset();
            if (original != null)
                PracticeGoals.Replace(original);
        }
    }

    internal static void Reset()
    {
        try
        {
            // 正式任务要在本局仍有效时收回自己补出的纸团。
            if (_circuit is not null)
                ServiceTask.Reset();
        }
        finally
        {
            if (CircuitActive && _circuit.IsSpawned && _circuit.IsHost && _circuit.NetworkManagerReal &&
                _circuit.NetworkManagerReal.NetworkConfig.NetworkTransport is LocalOnly)
                _circuit.InTestModeVar.Value = true;
            _circuit = null;
            NativeReorder.Reset();
        }
    }

    internal static void Tick()
    {
#if RATLAB_TEST_ROOM
        MapTour.Tick();
#else
        if (InputController.instance && InputController.instance.GetKeyDown(Key.V))
            SwitchSide();
#endif
    }

    internal static void SwitchSide()
    {
        if (!Requested || !Round.Active || !GameCamera.instance || GameCamera.instance.InFreeModeOrEndOfGame)
            return;
        var game = GameManager.instance;
        var from = game.GetControlledPlayerController();
        PlayerController next = from is ChefController
            ? Exercises.Mice.FirstOrDefault(r => r && r.IsSpawned && r.RatStateVar.Value != RatController.RatState.Dead)
            : Exercises.Chef;
        if (!from || !next || !next.IsSpawned || !next.IsOwner || next.IsControlled)
            return;
        foreach (var interaction in from.LastInteractedInteractables)
            if (interaction && interaction.IsSpawned && interaction.InteractingPlayer == from)
                interaction.StopInteract(from);
        from.LastInteractedInteractables.Clear();
        if (from is RatController previous)
            previous.IsSprinting = false;
        from.ControllingClientIdVar.Value = GameManager.CHEF_RANDOM;
        next.ControllingClientIdVar.Value = game.NetworkManagerReal.LocalClientId;
        Exercises.SnapView();
    }
}
