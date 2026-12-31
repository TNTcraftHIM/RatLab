using System;
using System.Collections.Generic;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;
using static RatLab.Rooms.RoomPlan;

namespace RatLab.Rooms;

/// <summary>独立联机分店。协商完成后，房主在 InitializeWorld 前调用 Begin，其他人收到确认后调用。</summary>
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
    internal static RemixPlan Remix { get; private set; }
    internal static bool Live => _placed && RoomsPlugin.Released && GameCanvas.instance != null &&
        !GameCanvas.instance.ShowLoadingScreen;
    internal static bool Enabled => _plan != null || Shortcut != 0;
    internal static bool Passage => ShortcutRoute.Passage(Shortcut);
    internal static int ReorderLayout => ShortcutRoute.ReorderLayout(Shortcut);
    private static bool Restaurant => ShortcutRoute.Restaurant(Shortcut);
    internal static bool OwnsStations => _plan != null || Remix != null;
    private static bool Drawing => _plan != null && _plan.LayoutName.Length != 0;
    internal static int RoomNumber(GameGoal goal) =>
        _plan.Rooms[goal == GameGoal.RingBell ? _plan.Bell : _plan.Valve];

    internal static void Begin(int seed, byte shortcut, RoomPlan plan)
    {
        var game = GameManager.instance;
        var net = NetworkManager.Singleton;
        var remix = shortcut == RemixPlan.Mode ? new RemixPlan(seed) : null;
        if (!game || !game.IsSpawned || !net || !ReferenceEquals(game.NetworkManager, net) ||
            !net.IsConnectedClient || net.ShutdownInProgress || game.InTestModeVar.Value ||
            game.GameModeVar.Value != GameMode.Versus || game.ChefClientIdVar.Value == GameManager.CHEF_BOT ||
            game.CurrentLevel.Id != LevelId.Restaurant || game.CurrentLevel.SceneName != SceneManager.GetActiveScene().name ||
            game.CurrentGameState.Value is not (GameState.InitializingGame or GameState.InGame) ||
            !ShortcutRoute.Known(shortcut) ||
            (ShortcutRoute.Restaurant(shortcut) && !ShortcutRoute.Fits(seed,
                game.LevelThemeVar.Value == LevelTheme.Regular, game.LevelThemeVar.Value == LevelTheme.Holidays)) ||
            (shortcut == 0 ? plan == null || plan.Seed != seed : plan != null) ||
            (remix != null && remix.Theme != game.LevelThemeVar.Value) ||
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
            Remix = remix;
            // 碎屑和杂物会在 InitializeWorld 查询净空。先建隔断，原版抽点时就能看到它。
            if (ShortcutRoute.HasScreen(shortcut))
                DiningScreen.Build(ShortcutRoute.East(seed));
            if (ReorderLayout != 0)
                NativeReorder.Begin(ReorderLayout);
            else if (Passage)
                NativeAnnex.ReserveSupply();
            if (Remix != null)
            {
                RemixStage.Prepare(Remix);
                _nest = Spawn("Nest", RemixStage.RatSpawn, PrefabManager.instance.RatObject, 0f);
                _chef = Spawn("Chef", RemixStage.ChefSpawn, PrefabManager.instance.ChefObject, 180f);
            }
            else if (shortcut == 0)
            {
                _plan = plan;
                RoomsGeometry.Build(_plan);
                _nest = Spawn("Nest", RoomProps.RatSpawn, PrefabManager.instance.RatObject, 90f);
                _chef = Spawn("Chef", RoomProps.ChefSpawn, PrefabManager.instance.ChefObject, -90f);
            }
            // 客机可能先处理了原版 LevelStart。只在本场的笼子已经绑定后补放机关。
            if (!game.IsHost && game.RatCage && game.RatCage.IsSpawned)
            {
                Place(game);
                if (_placed && (OwnsStations || Passage))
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
        anchor.SetParent(Remix != null ? RemixStage.Anchors : RoomsGeometry.Root.transform, false);
        anchor.SetPositionAndRotation(center + Vector3.up * (feet + .04f), Quaternion.Euler(0, yaw, 0));
        return anchor;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(GameManager), nameof(GameManager.GetRatSpawnPoint))]
    private static bool RatSpawn(GameManager __instance, ref Transform __result)
    {
        if (!Current(__instance) || !_nest)
            return true;
        // 原版逐只读取位置，脱困和掉出场地也用这个入口。
        float offset = (_spawn++ % 3) switch { 1 => -.35f, 2 => .35f, _ => 0f };
        var center = Remix != null ? RemixStage.RatSpawn : RoomProps.RatSpawn;
        _nest.position = new Vector3(center.x, _nest.position.y, center.z + offset);
        __result = _nest;
        return false;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(GameManager), nameof(GameManager.GetChefSpawnPoint))]
    private static bool ChefSpawn(GameManager __instance, ref Transform __result)
    {
        if (!Current(__instance) || !_chef)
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
        // PickGoals 多抽一次作备选，池空时会跳过。保留原版抽取、同步、计分和胜负判断。
        if (_picking && ReferenceEquals(__instance, _game))
        {
            var second = Remix != null ? GameGoal.TriggerAlarm : GameGoal.OverflowSinkKitchen;
            __result.RemoveAll(goal => goal != GameGoal.RingBell && goal != second);
        }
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
            if (ReorderLayout != 0)
                NativeReorder.Place();
            else if (Remix != null)
                RemixStage.Place(Remix);
            else if (Passage)
                NativeAnnex.BuildPassage(ShortcutRoute.Room(Shortcut));
            else if (_plan != null)
            {
                RoomStations.Place(_plan);
                RoomProps.Place();
            }
            if (OwnsStations)
                BranchMap.Place(_plan, Remix);
            if (ShortcutRoute.HasScreen(Shortcut))
                DiningScreen.Place();
            _placed = true;
            if (Remix != null || Drawing || Restaurant)
                RoomsPlugin.Built();
        }
        catch (Exception error)
        {
            RoomsPlugin.Abort(error.ToString());
        }
    }

    [HarmonyPostfix, HarmonyPatch(typeof(PlayerController), nameof(PlayerController.CanControlCharacter))]
    private static void WaitForMap(ref bool __result)
    {
        // FinishLoadLevelClientRpc 放行之后，原版仍要等过场结束才移除加载遮罩。
        if ((Remix != null || Drawing || Restaurant) && !Live)
            __result = false;
    }

    [HarmonyPostfix, HarmonyPatch(typeof(PlayerController), nameof(PlayerController.Update))]
    private static void KeepInside(PlayerController __instance)
    {
        // 客机的厨师可能早于分店确认生成。只有控制身体的本人才可把越界角色送回，含新复活的身体。
        if (!_placed || !_nest || !_chef || !_game || _game.CurrentGameState.Value != GameState.InGame ||
            !__instance.IsSpawned || !__instance.IsOwner || !__instance.IsControlled || !__instance.CharacterController)
            return;
        var p = __instance.CharacterController.transform.position;
        if (Remix != null ? RemixStage.Contains(p) :
            Mathf.Abs(p.x - CenterX) <= Width * Step * .5f && Mathf.Abs(p.z - CenterZ) <= Height * Step * .5f &&
            p.y >= FloorY - .35f && p.y <= FloorY + WallHeight + .35f)
            return;
        var anchor = __instance is ChefController ? _chef : _nest;
        __instance.TeleportTo(anchor.position, anchor.rotation);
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
        int? before = _before;
        _game = null;
        bool wasReordered = ReorderLayout != 0;
        bool wasRemix = Remix != null;
        bool wasPassage = Passage;
        bool hadScreen = ShortcutRoute.HasScreen(Shortcut);
        Remix = null;
        _plan = null;
        Shortcut = 0;
        _nest = _chef = null;
        _spawn = 0;
        _seed = 0;
        _before = null;
        _picking = _placed = false;
        if (before.HasValue && game && game.IsHost && game.IsSpawned && game.NetworkManager &&
            !game.NetworkManager.ShutdownInProgress &&
            ReferenceEquals(game.NetworkManager, NetworkManager.Singleton) &&
            game.GoalCountVar != null)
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
        // 重排直接还原本局移动的原件，不经过短局的机关和出生点清理。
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
            return;
        }
        if (hadScreen)
            return;
        try
        {
            BranchMap.Clear();
            if (wasRemix)
                RemixStage.Clear();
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
