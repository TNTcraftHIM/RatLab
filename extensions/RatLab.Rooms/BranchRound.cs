using System;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine.SceneManagement;

namespace RatLab.Rooms;

/// <summary>联机餐厅地形变更。协商完成后，房主在 InitializeWorld 前调用 Begin，其他人收到确认后调用。</summary>
[HarmonyPatch]
internal static class BranchRound
{
    private static GameManager _game;
    private static int _seed;
    private static bool _placed;

    internal static int Shortcut { get; private set; }
    internal static bool Live => _placed && RoomsPlugin.Released && GameCanvas.instance != null &&
        !GameCanvas.instance.ShowLoadingScreen;
    internal static bool Enabled => Shortcut != 0;
    internal static bool Passage => ShortcutRoute.Passage(Shortcut);
    internal static int ReorderLayout => ShortcutRoute.ReorderLayout(Shortcut);

    internal static void Begin(int seed, byte shortcut)
    {
        var game = GameManager.instance;
        var net = NetworkManager.Singleton;
        if (!game || !game.IsSpawned || !net || !ReferenceEquals(game.NetworkManager, net) ||
            !net.IsConnectedClient || net.ShutdownInProgress || game.InTestModeVar.Value ||
            game.GameModeVar.Value != GameMode.Versus || game.ChefClientIdVar.Value == GameManager.CHEF_BOT ||
            game.CurrentLevel.Id != LevelId.Restaurant || game.CurrentLevel.SceneName != SceneManager.GetActiveScene().name ||
            game.CurrentGameState.Value is not (GameState.InitializingGame or GameState.InGame) ||
            !ShortcutRoute.Restaurant(shortcut) ||
            !ShortcutRoute.Fits(seed, game.LevelThemeVar.Value == LevelTheme.Regular,
                game.LevelThemeVar.Value == LevelTheme.Holidays) ||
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

    private static bool Current(GameManager game) => Enabled && ReferenceEquals(game, _game) &&
        game.CurrentGameState.Value is GameState.InitializingGame or GameState.InGame;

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
        _game = null;
        bool wasReordered = ReorderLayout != 0;
        bool wasPassage = Passage;
        bool hadScreen = ShortcutRoute.HasScreen(Shortcut);
        Shortcut = 0;
        _seed = 0;
        _placed = false;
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
}
