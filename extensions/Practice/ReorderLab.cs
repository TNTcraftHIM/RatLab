using System;
using System.Linq;
using HarmonyLib;
using RatLab.Advanced;
using RatLab.API;
using RatLab.Rooms;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RatLab.Practice;

/// <summary>整厅练习沿用原版出生、笼位、管道和物品抽签。仅第九课指定任务牌序。</summary>
[HarmonyPatch]
internal static class ReorderLab
{
    internal static int Choice { get; set; } = Room.Hub ? 0 : ReadLayout(Environment.GetCommandLineArgs());
    internal static bool Requested => Choice != 0;
    internal static bool Scoring => Requested && !Room.LegacyChecks && NativeReorder.Active;
    private static bool FixedDeck => NativeReorder.Layout == 9;

    private static int ReadLayout(string[] args)
    {
        int i = Array.IndexOf(args, "-ratlab-reorder");
        if (i == -1)
            return 0;
        if (++i == args.Length || args[i].StartsWith("-", StringComparison.Ordinal))
            return 1;
        return int.TryParse(args[i], out int number) && NativeReorder.Supports(number) ? number : -1;
    }

    internal static void Theme(GameManager game)
    {
        if (Room.HasArg("-ratlab-regular"))
            game.LevelThemeVar.Value = LevelTheme.Regular;
        else if (Room.HasArg("-ratlab-holidays"))
            game.LevelThemeVar.Value = LevelTheme.Holidays;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(GameManager), "InitializeWorld")]
    private static void Begin(GameManager __instance)
    {
        if (!Requested || !Room.Enabled || !__instance.InTestModeVar.Value || !__instance.IsHost ||
            __instance.NetworkManagerReal.NetworkConfig.NetworkTransport is not LocalOnly)
            return;
        try
        {
            NativeReorder.Begin(Choice);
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
                PracticeGoals.Replace((int)GameGoal.HackComputer, (int)GameGoal.ChewCables,
                    (int)GameGoal.ExtinguishCandles, (int)GameGoal.StealReservedSign);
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
            NativeReorder.Reset();
        }
    }

    // 练习房未编入联机 RoomHints。仅改本图上原版已经写出的地点，不提前揭晓目标。
    private static string AnnexLocation(GameGoal goal, Location room) =>
        room == Location.StorageRoom && NativeAnnex.IsAnnexOven(goal)
            ? NativeAnnex.AnnexOvenRoomName : AnnexNames.Resolve(NativeAnnex.Room, room);

    [HarmonyPostfix, HarmonyPatch(typeof(PlanElement), nameof(PlanElement.GetGoalText))]
    private static void Describe(GameGoal goal, bool addLocation, ref string __result)
    {
        if (!NativeReorder.WithPantry || !addLocation)
            return;
        var room = goal.GetGoalLocation();
        if (AnnexLocation(goal, room) is string name)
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
        if (!NativeReorder.WithPantry || !__state || !___textCreated)
            return;
        var goal = __instance.MyGoal;
        string place = AnnexLocation(goal, goal.GetGoalLocation());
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
        Room.Trace($"Reorder bound layout={NativeReorder.Layout} theme={game.LevelThemeVar.Value}.");
    }

    internal static void Tick()
    {
        if (InputController.instance && InputController.instance.GetKeyDown(Key.V))
            SwitchSide();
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
