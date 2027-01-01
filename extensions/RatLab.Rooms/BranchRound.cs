using System;
using System.Collections.Generic;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;
using static RatLab.Rooms.RoomPlan;

namespace RatLab.Rooms;

/// <summary>协商完成后，房主在 InitializeWorld 前搭建本局地形，其他人收到确认后搭建。</summary>
[HarmonyPatch]
internal static class BranchRound
{
    private static GameManager _game;
    private static RoomPlan _plan;
    private static Transform _nest, _chef;
    private static int _spawn, _seed;
    private static int? _before;
    private static bool _picking, _placed;

    internal static int Shortcut { get; private set; }
    internal static bool Live => _placed && RoomsPlugin.Released && GameCanvas.instance != null &&
        !GameCanvas.instance.ShowLoadingScreen;
    internal static bool OwnsStations => _plan != null;
    internal static bool Enabled => OwnsStations || Shortcut != 0;
    internal static bool Passage => ShortcutRoute.Passage(Shortcut);
    internal static int ReorderLayout => ShortcutRoute.ReorderLayout(Shortcut);
    internal static int RoomNumber(GameGoal goal) =>
        _plan.Rooms[goal == GameGoal.RingBell ? _plan.Bell : _plan.Valve];

    internal static void Begin(int seed, byte shortcut, RoomPlan plan)
    {
        var game = GameManager.instance;
        var net = NetworkManager.Singleton;
        if (!game || !game.IsSpawned || !net || !ReferenceEquals(game.NetworkManager, net) ||
            !net.IsConnectedClient || net.ShutdownInProgress || game.InTestModeVar.Value ||
            game.GameModeVar.Value != GameMode.Versus || game.ChefClientIdVar.Value == GameManager.CHEF_BOT ||
            game.CurrentLevel.Id != LevelId.Restaurant || game.CurrentLevel.SceneName != SceneManager.GetActiveScene().name ||
            game.CurrentGameState.Value is not (GameState.InitializingGame or GameState.InGame) ||
            (shortcut == 0 ? plan == null || !RoomTemplates.IsHostCode(seed) || plan.Seed != seed :
                plan != null || !ShortcutRoute.Restaurant(shortcut) ||
                !ShortcutRoute.Fits(seed, game.LevelThemeVar.Value == LevelTheme.Regular,
                    game.LevelThemeVar.Value == LevelTheme.Holidays)) ||
            (game.IsHost && (game.CurrentGameState.Value != GameState.InitializingGame ||
                !ShortcutRoute.Supports(shortcut, net.ConnectedClientsIds.Count))))
            throw new InvalidOperationException("Rooms requires a loaded restaurant and a human versus match.");

        if (Enabled)
        {
            if (ReferenceEquals(game, _game) && Shortcut == shortcut && _seed == seed)
                return;
            throw new InvalidOperationException("A Rooms match is already active.");
        }

        _game = game;
        try
        {
            Shortcut = shortcut;
            _seed = seed;
            _plan = plan;
            if (OwnsStations)
            {
                RoomsGeometry.Build(plan);
                _nest = Spawn("Nest", RoomProps.RatSpawn, PrefabManager.instance.RatObject, 90f);
                _chef = Spawn("Chef", RoomProps.ChefSpawn, PrefabManager.instance.ChefObject, -90f);
            }
            // 碎屑和杂物会在 InitializeWorld 查询净空。先建隔断，原版抽点时就能看到它。
            if (ShortcutRoute.HasScreen(shortcut))
                DiningScreen.Build(ShortcutRoute.East(seed));
            if (ReorderLayout != 0)
                NativeReorder.Begin(ReorderLayout);
            else if (Passage)
                NativeAnnex.ReserveSupply();
            // 客机可能先处理了原版 LevelStart。只在本场的笼子已经绑定后补放机关。
            if (!game.IsHost && game.RatCage && game.RatCage.IsSpawned)
            {
                Place(game);
                if (_placed)
                    RoomHints.RefreshLocations();
            }
        }
        catch
        {
            Reset();
            throw;
        }
    }

    private static Transform Spawn(string name, Vector3 center, NetworkObject prefab, float yaw)
    {
        var body = prefab.GetComponent<PlayerController>().CharacterController;
        float feet = (body.height * .5f - body.center.y) * body.transform.lossyScale.y;
        var anchor = new GameObject("Rooms · " + name).transform;
        anchor.SetParent(RoomsGeometry.Root.transform, false);
        anchor.SetPositionAndRotation(center + Vector3.up * (feet + .04f), Quaternion.Euler(0, yaw, 0));
        return anchor;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(GameManager), nameof(GameManager.GetRatSpawnPoint))]
    private static bool RatSpawn(GameManager __instance, ref Transform __result)
    {
        if (!_nest || !Current(__instance))
            return true;
        // 原版逐只读取位置，脱困和掉出场地也用这个入口。
        float offset = (_spawn++ % 3) switch { 1 => -.35f, 2 => .35f, _ => 0f };
        var center = RoomProps.RatSpawn;
        _nest.position = new Vector3(center.x, _nest.position.y, center.z + offset);
        __result = _nest;
        return false;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(GameManager), nameof(GameManager.GetChefSpawnPoint))]
    private static bool ChefSpawn(GameManager __instance, ref Transform __result)
    {
        if (!_chef || !Current(__instance))
            return true;
        __result = _chef;
        return false;
    }

    private static bool Current(GameManager game) => Enabled && ReferenceEquals(game, _game) &&
        game.CurrentGameState.Value is GameState.InitializingGame or GameState.InGame;

    [HarmonyPrefix, HarmonyPatch(typeof(GameManager), "PickGoals")]
    private static void BeforePick(GameManager __instance)
    {
        if (!OwnsStations || !Current(__instance) || !__instance.IsHost ||
            __instance.CurrentGameState.Value != GameState.InitializingGame)
            return;
        _before ??= __instance.GoalCountVar.Value;
        __instance.GoalCountVar.Value = 2;
        _picking = true;
    }

    [HarmonyPostfix, HarmonyPatch(typeof(GameManager), nameof(GameManager.GetPickableGoals))]
    private static void Candidates(GameManager __instance, List<GameGoal> __result)
    {
        // 原版额外抽一张备用，候选用完就停。同步、计分和胜负仍由原版处理。
        if (_picking && ReferenceEquals(__instance, _game))
            __result.RemoveAll(goal => goal is not (GameGoal.RingBell or GameGoal.OverflowSinkKitchen));
    }

    [HarmonyFinalizer, HarmonyPatch(typeof(GameManager), "PickGoals")]
    private static void AfterPick() => _picking = false;

    [HarmonyPostfix, HarmonyPatch(typeof(GameManager), "InitLevel")]
    private static void Place(GameManager __instance)
    {
        if (_placed || !Current(__instance))
            return;
        try
        {
            // 首次进场的 InitLevel 已完成原版主题切换、笼子绑定和任务初始化。
            if (OwnsStations)
            {
                RoomStations.Place(_plan);
                RoomProps.Place();
                BranchMap.Place(_plan);
            }
            else if (ReorderLayout != 0)
                NativeReorder.Place();
            else if (Passage)
                NativeAnnex.BuildPassage(ShortcutRoute.Room(Shortcut));
            if (ShortcutRoute.HasScreen(Shortcut))
                DiningScreen.Place();
            _placed = true;
            RoomsPlugin.Built();
        }
        catch (Exception error)
        {
            RoomsPlugin.Abort(error.ToString());
        }
    }

    [HarmonyPostfix, HarmonyPatch(typeof(PlayerController), nameof(PlayerController.Update))]
    private static void KeepInside(PlayerController __instance)
    {
        // 客机厨师可能在地图确认前就已生成。只由本人把越界的身体送回出生点。
        if (!OwnsStations || !_placed || !_game || _game.CurrentGameState.Value != GameState.InGame ||
            !__instance.IsSpawned || !__instance.IsOwner || !__instance.IsControlled || !__instance.CharacterController)
            return;
        var p = __instance.CharacterController.transform.position;
        if (Mathf.Abs(p.x - CenterX) <= Width * Step * .5f && Mathf.Abs(p.z - CenterZ) <= Height * Step * .5f &&
            p.y >= FloorY - .35f && p.y <= FloorY + WallHeight + .35f)
            return;
        var anchor = __instance is ChefController ? _chef : _nest;
        if (anchor)
            __instance.TeleportTo(anchor.position, anchor.rotation);
    }

    [HarmonyPostfix, HarmonyPatch(typeof(PlayerController), nameof(PlayerController.CanControlCharacter))]
    private static void WaitForMap(ref bool __result)
    {
        // FinishLoadLevelClientRpc 放行之后，原版仍要等过场结束才移除加载遮罩。
        if (Enabled && !Live)
            __result = false;
    }

    // 原版转入 ScoreScreen 后才写胜利成就和帽子。返厅前一直保持保护。
    [HarmonyPrefix, HarmonyPatch(typeof(GameManager), nameof(GameManager.UnlockSteamAchievement))]
    private static bool AllowAchievement() => !Enabled;

    [HarmonyPrefix, HarmonyPatch(typeof(GameManager), nameof(GameManager.UnlockHat))]
    private static bool AllowHat() => !Enabled;

    internal static void Reset()
    {
        if (_game is null)
            return;
        var game = _game;
        _game = null;
        bool custom = OwnsStations;
        bool wasReordered = ReorderLayout != 0;
        bool wasPassage = Passage;
        bool hadScreen = ShortcutRoute.HasScreen(Shortcut);
        _plan = null;
        _nest = _chef = null;
        Shortcut = 0;
        _seed = _spawn = 0;
        _picking = _placed = false;
        if (custom)
        {
            RestoreDrawing(game);
            return;
        }
        if (wasReordered)
        {
            NativeReorder.Reset();
            return;
        }
        if (hadScreen)
            DiningScreen.Clear();
        if (wasPassage)
        {
            try
            {
                NativeAnnex.Clear();
            }
            finally
            {
                NativeAnnex.RestoreSupply();
            }
        }
    }

    private static void RestoreDrawing(GameManager game)
    {
        int? before = _before;
        _before = null;
        // 返厅通知也可能来自正在关闭的连接。此时原版变量不能再写，场景仍须清理。
        if (before.HasValue && game && game.IsHost && game.IsSpawned && game.NetworkManager &&
            !game.NetworkManager.ShutdownInProgress && ReferenceEquals(game.NetworkManager, NetworkManager.Singleton))
        {
            try
            {
                game.GoalCountVar.Value = before.Value;
            }
            catch (Exception error)
            {
                Debug.LogWarning($"[RatLab.Rooms] GoalCountVar restore skipped during teardown: {error}");
            }
        }
        try
        {
            BranchMap.Clear();
            RoomProps.Restore();
        }
        finally
        {
            try
            {
                RoomStations.Restore();
            }
            finally
            {
                RoomsGeometry.Clear();
            }
        }
    }
}
