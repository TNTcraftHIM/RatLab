using System;
using System.Collections.Generic;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using HarmonyLib;
using RatLab.API;
using RatLab.MapLoader;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.Rooms;

[BepInPlugin(Id, "Rat Lab Maps & Rooms", Version)]
[BepInDependency(Panel.Id, Panel.Version)]
[BepInDependency(Map.Id, Map.Version)]
[HarmonyPatch]
public sealed class RoomsPlugin : BaseUnityPlugin, IGoalOverride, IRestaurantLayout
{
    public const string Id = "ratlab.rooms";
    public const string Version = Panel.Version;
    private const string LateJoin = "Rat Lab Maps & Rooms · Match in progress. Please join in the lobby.";
    internal static readonly TextTable Words = new(typeof(RoomsPlugin), "rooms");
    // 地图来源和餐厅布局都从原有配置反推。客机浏览、后台采集和旧预设载入都不改配置。
    private const int Restaurant = 0, Shortcut = 1, Shuffle = 2, Remix = 3;
    private const string AdvancedId = "ratlab.advanced";
    private enum Variant { Original, Random, Manual, Annex, Remix }
    private static readonly string[] Modes = { "rooms.original", "rooms.title" };
    private static readonly string[] Variants = { "rooms.off", "rooms.random-reorder", "rooms.manual", "rooms.expansion", "rooms.remix" };
    // Shortcuts 按配置号 + 1 排列，同时供开局提示和两个手选列表查名。
    private static readonly string[] Shortcuts = { "rooms.off", "rooms.random", "rooms.store", "rooms.office",
        "rooms.sorting", "rooms.turned-store", "rooms.turned-office", "rooms.pantry",
        "rooms.swap", "rooms.dining", "rooms.swap-dining", "rooms.central", "rooms.random-reorder",
        "rooms.tables", "rooms.cross", "rooms.dispatch-layout", "rooms.east-layout",
        "rooms.open-kitchen-layout", "rooms.gravity-layout" };
    private static readonly int[] ManualRooms = { 16, 17, 14, 15, 7, 8, 9, 10, 12, 13 };
    private static readonly string[] Maps = Array.ConvertAll(ManualRooms, room => Shortcuts[room + 1]);
    private static readonly string[] Annexes = Shortcuts[1..(ShortcutRoute.Pantry + 2)];
    private static readonly string[] Screens = { "rooms.no-screen", "rooms.random", "rooms.screen-west", "rooms.screen-east" };
    private static readonly string[] Drawings = { "rooms.generated", "rooms.quayside", "rooms.twin-locks", "rooms.switchback",
        "rooms.host-drawing" };
    private static readonly string[] Layouts = { "rooms.random", "rooms.layout-1", "rooms.layout-2", "rooms.layout-3",
        "rooms.layout-4", "rooms.layout-5", "rooms.layout-6" };
    private static ConfigEntry<int> _mode, _room, _layout, _drawing, _screen;
    private IDisposable _options;
    internal static int LayoutChoice => _layout.Value;
    internal static int DrawingChoice => _drawing.Value;
    internal static bool Released => _sync?.Released == true;
    // 重排不叠加隔断，保留房主原来的开洞选择。切回其他餐厅时自动沿用。
    private static bool ReorderSelected => _mode.Value == Shortcut && _room.Value >= ShortcutRoute.FirstReorder;
    internal static int ScreenChoice => ReorderSelected ? 0 : _screen.Value;
    private static int ExpansionChoice => _mode.Value == Shortcut ? _room.Value + 1 : 0;
    private static bool WantsMap => _mode.Value != Restaurant || ScreenChoice != 0;
    private static bool FullGame => _mode.Value is Restaurant or Shortcut;

    internal static string ShortcutName(int mode)
    {
        int room = ShortcutRoute.Room(mode);
        string annex = room == 0 ? "" : Words[Shortcuts[room + 1]];
        if (!ShortcutRoute.HasScreen(mode))
            return annex;
        string divider = Words["rooms.screen"] + " · " + Words[Screens[ShortcutRoute.East(_sync.Seed) ? 3 : 2]];
        return room == 0 ? divider : annex + " · " + divider;
    }

    internal static byte NextRoom() => _mode.Value switch
    {
        Shuffle => 0,
        Restaurant when ScreenChoice != 0 => ShortcutRoute.Encode(0, true),
        Shortcut => ShortcutRoute.Choose(_room.Value, ScreenChoice != 0, UnityEngine.Random.Range),
        Remix => RemixPlan.Mode,
        _ => throw new InvalidOperationException("The original restaurant does not negotiate a map.")
    };

    internal static bool StillSelected(byte room, int code) => _mode.Value switch
    {
        Shuffle => room == 0 && DrawingChoice == RoomCatalog.Choice(code),
        Restaurant or Shortcut => ShortcutRoute.Selected(ExpansionChoice, ScreenChoice, room, code),
        Remix => room == RemixPlan.Mode,
        _ => false
    };

    private static RoomSync _sync;
    private static bool _return, _returnSent;
    private static string _fallback;
    private static uint _loadTicket;
    private static GameCanvas _loadingCanvas;

    private void Awake()
    {
        Config.BindOptions(BindSettings);
        _options = Panel.RegisterOptions(Id, Words, "rooms.menu", Options);
        new Harmony(Id).PatchAll(typeof(RoomsPlugin).Assembly);
    }

    private static void BindSettings(ConfigFile config)
    {
        _mode = config.Bind("Match", "Mode", Restaurant,
            new ConfigDescription(Words["rooms.mode"], new AcceptableValueRange<int>(Restaurant, Remix)));
        _room = config.Bind("Match", "Room", 0,
            new ConfigDescription(Words["rooms.variants"], new AcceptableValueRange<int>(0, ShortcutRoute.LastRoom)));
        _screen = config.Bind("Match", "Screen", 0,
            new ConfigDescription(Words["rooms.screens"], new AcceptableValueRange<int>(0, Screens.Length - 1)));
        _layout = config.Bind("Match", "Layout", 0,
            new ConfigDescription(Words["rooms.remix-layouts"], new AcceptableValueRange<int>(0, RemixPlan.Layouts)));
        _drawing = config.Bind("Match", "Drawing", 0,
            new ConfigDescription(Words["rooms.drawings"], new AcceptableValueRange<int>(0, RoomCatalog.HostDrawing)));
    }

    private void OnDestroy()
    {
        _options?.Dispose();
        Harmony.UnpatchID(Id);
        Leave();
    }

    bool IGoalOverride.Selected => _mode?.Value is Remix or Shuffle;
    bool IGoalOverride.Active => BranchRound.OwnsStations;
    int IRestaurantLayout.ReorderLayout => BranchRound.ReorderLayout;
    string IRestaurantLayout.RoomName(Location location) => AnnexNames.Resolve(NativeAnnex.Room, location);
    string IRestaurantLayout.AlternateStation(GameGoal goal, Location room, out Vector3 point) =>
        NativeDispatch.AlternateStation(goal, room, out point);
    string IRestaurantLayout.AnnexOvenRoomName => BranchRound.Passage
        ? NativeAnnex.OvenRoomName(ShortcutRoute.Room(BranchRound.Shortcut)) : null;
    event Action IRestaurantLayout.AnnexReady
    {
        add => NativeAnnex.AnnexReady += value;
        remove => NativeAnnex.AnnexReady -= value;
    }
    bool IRestaurantLayout.MoveAnnexOven(GameGoal goal, Action<Transform, Vector3, Quaternion> move) =>
        NativeAnnex.MoveAnnexOven(goal, move);
    event Action IRestaurantLayout.Restoring
    {
        add => SwapSlots.Restoring += value;
        remove => SwapSlots.Restoring -= value;
    }

    // 未安装 Advanced 时地图可独立使用。已登记但缺实例、缺接口或版本不符时保留原图。
    private static bool CompatibleRules => !Chainloader.PluginInfos.TryGetValue(AdvancedId, out var info) ||
        info?.Instance is IRestaurantRules rules && info.Instance && info.Metadata?.GUID == AdvancedId &&
        info.Metadata.Version?.ToString() == Version && rules.AllowsLayoutChanges;

    private static int Choice(Panel panel, int value, string title, string[] keys) =>
        panel.Choice(Words, title, value, keys);

    private static int Select(Panel panel, ConfigEntry<int> setting, string title, string[] keys)
    {
        int selected = Choice(panel, setting.Value, title, keys);
        if (selected != setting.Value)
            setting.Value = selected;
        return selected;
    }

    private static Variant CurrentVariant => _mode.Value switch
    {
        Remix => Variant.Remix,
        Shortcut when _room.Value == ShortcutRoute.RandomReorder => Variant.Random,
        Shortcut when ReorderSelected => Variant.Manual,
        Shortcut => Variant.Annex,
        _ => Variant.Original
    };

    private static void ChangeVariant(Variant selected)
    {
        if (selected is Variant.Original or Variant.Remix)
        {
            _mode.Value = selected == Variant.Original ? Restaurant : Remix;
            return;
        }
        int room = selected switch
        {
            Variant.Random => ShortcutRoute.RandomReorder,
            Variant.Manual => ManualRooms[0],
            _ => 0
        };
        if (_room.Value != room)
            _room.Value = room;
        if (_mode.Value != Shortcut)
            _mode.Value = Shortcut;
    }

    private static void Options(Panel panel)
    {
        int current = _mode.Value == Shuffle ? 1 : 0;
        int source = Choice(panel, current, "rooms.select", Modes);
        if (source != current)
            _mode.Value = source == 1 ? Shuffle : Restaurant;
        if (source == 1)
        {
            panel.Note(Words.Label("rooms.challenge"));
            int drawing = Select(panel, _drawing, "rooms.drawing", Drawings);
            panel.Note(Words.Label("rooms.drawing-" + drawing));
            if (drawing == RoomCatalog.HostDrawing)
                panel.Note(Words.Label("rooms.host-folder"));
            panel.Note(Words.Label("rooms.note"));
            return;
        }

        var variant = CurrentVariant;
        var selected = (Variant)Choice(panel, (int)variant, "rooms.choose", Variants);
        if (selected != variant)
            ChangeVariant(selected);
        if (selected == Variant.Remix)
        {
            panel.Note(Words.Label("rooms.challenge"));
            int layout = Select(panel, _layout, "rooms.remix-layout", Layouts);
            panel.Note(Words.Label(layout == 0 ? "rooms.random-note" : "rooms.route-" + layout));
            panel.Note(Words.Label("rooms.remix-note"));
            return;
        }
        if (selected == Variant.Manual)
        {
            int index = Array.IndexOf(ManualRooms, _room.Value);
            int map = Choice(panel, index, "rooms.map", Maps);
            if (map != index)
                _room.Value = ManualRooms[map];
        }
        if (ReorderSelected)
        {
            panel.Note(Words.Label(Shortcuts[ExpansionChoice] + "-note"));
            panel.Note(Words.Label("rooms.reorder-rules"));
            panel.Note(Words.Label("rooms.reorder-settings"));
            return;
        }
        Expansion(panel, selected == Variant.Annex);
    }

    private static void Expansion(Panel panel, bool annex)
    {
        int room = annex ? Select(panel, _room, "rooms.annex", Annexes) : 0;
        int screen = Select(panel, _screen, "rooms.screen", Screens);
        if (annex)
            panel.Note(Words.Label(room switch
            {
                0 => "rooms.passage-random",
                ShortcutRoute.Pantry => "rooms.pantry-note",
                _ => "rooms.passage"
            }));
        if (screen > 0)
            panel.Note(Words.Label("rooms.screen-note"));
        panel.Note(Words.Label(screen > 0 ? "rooms.screen-requirements" :
            annex ? "rooms.passage-requirements" : "rooms.default"));
    }

    private static bool Eligible(GameManager game) => WantsMap &&
        (!FullGame || CompatibleRules) &&
        (_mode.Value == Shuffle || game.LevelThemeVar.Value is LevelTheme.Regular or LevelTheme.Holidays) &&
        game.CurrentGameState.Value == GameState.InitializingGame && game.GameModeVar.Value == GameMode.Versus &&
        !game.InTestModeVar.Value && game.ChefClientIdVar.Value != GameManager.CHEF_BOT &&
        game.CurrentLevel.Id == LevelId.Restaurant && game.NetworkManager.ConnectedClientsIds.Count >= 2 &&
        game.NetworkManager.ConnectedClientsIds.Count <= (FullGame ? 16 : 4);

    // 房主本机执行同一 RPC 时会嵌套回调。一次原版过场只发一个提议。
    [HarmonyPostfix, HarmonyPatch(typeof(GameManager), nameof(GameManager.StartLoadLevelClientRpc))]
    private static void OnLoadRequested(GameManager __instance)
    {
        if (!ReferenceEquals(GameManager.instance, __instance) || !__instance.IsSpawned ||
            (__instance.IsHost && _sync != null && _sync.SameLoad(__instance)))
            return;
        Close();
        if (__instance.IsHost && (__instance.WaitingForClientsEvent == null || !Eligible(__instance)))
        {
            if (WantsMap)
                _fallback = "rooms.fallback";
            return;
        }
        _sync = new RoomSync(__instance);
        _sync.Open();
    }

    [HarmonyPrefix, HarmonyPatch(typeof(GameManager), "SceneManager_HostLoadCompleted")]
    private static void Loaded(GameManager __instance, List<ulong> clientsCompleted, List<ulong> clientsTimedOut)
    {
        // 过场回执只说明能开始加载。仍在线但没加载完的客机可能不在 NGO 的超时名单中。
        if (!BranchRound.Enabled && _sync != null && _sync.Current(__instance) &&
            __instance.CurrentGameState.Value == GameState.InitializingGame &&
            (clientsTimedOut?.Count > 0 || !_sync.AllLoaded(clientsCompleted)))
            Fallback();
    }

    [HarmonyPrefix, HarmonyPriority(Priority.First), HarmonyPatch(typeof(GameManager), "InitializeWorld")]
    private static void Decide(GameManager __instance)
    {
        // Start 发出后重入初始化回调时，不再协商，也不能单方面撤回已确认的地形。
        if (_sync == null || BranchRound.Enabled || _return || !__instance.IsHost ||
            !ReferenceEquals(__instance, GameManager.instance))
            return;
        if (!_sync.Current(__instance) || !Eligible(__instance) || !_sync.Commit())
            Fallback();
        else
            Map.Changed += Ready;
    }

    // 如果已发确认的地图局在抽题或绑定时失败，记录完整异常并返厅。NGO 只有在加载回调
    // 正常返回后才撤销超时协程与掉线监听，直接抛出会再次触发同一场景的初始化。
    [HarmonyFinalizer, HarmonyPatch(typeof(GameManager), "SceneManager_HostLoadCompleted")]
    private static Exception WorldFailed(GameManager __instance, Exception __exception)
    {
        if (__exception == null || !BranchRound.Enabled || _sync == null || !_sync.Current(__instance))
            return __exception;
        Abort(__exception.ToString());
        return null;
    }

    [HarmonyFinalizer, HarmonyPatch(typeof(GameManager), nameof(GameManager.LevelStartClientRpc))]
    private static Exception LevelFailed(GameManager __instance, Exception __exception) => WorldFailed(__instance, __exception);

    // 只包装开局与计分这两处原生过场，不干扰断开连接和其他 UI 的过场。
    [HarmonyTranspiler, HarmonyPatch(typeof(GameManager), nameof(GameManager.StartLoadLevelClientRpc))]
    private static IEnumerable<CodeInstruction> LoadingTransition(IEnumerable<CodeInstruction> instructions) =>
        ReplaceTransition(instructions, nameof(ShowLoading));

    [HarmonyTranspiler, HarmonyPatch(typeof(GameManager), nameof(GameManager.GoToScoreScreenClientRpc))]
    private static IEnumerable<CodeInstruction> ScoreTransition(IEnumerable<CodeInstruction> instructions) =>
        ReplaceTransition(instructions, nameof(ShowScore));

    private static IEnumerable<CodeInstruction> ReplaceTransition(IEnumerable<CodeInstruction> instructions, string replacement) =>
        Transpilers.MethodReplacer(instructions,
            AccessTools.Method(typeof(TransitionScreen), nameof(TransitionScreen.StartTransition),
                new[] { typeof(Action), typeof(float), typeof(bool), typeof(bool) }),
            AccessTools.Method(typeof(RoomsPlugin), replacement));

    private static void ShowLoading(TransitionScreen screen, Action show, float hold, bool startSound, bool endSound)
    {
        // 这里早于协商。到原版回调实际显示加载画面时，再记下本次使用的画布。
        uint ticket = ++_loadTicket;
        screen.StartTransition(() =>
        {
            if (ticket != _loadTicket)
                return;
            if (_sync != null && _sync.Current(GameManager.instance) &&
                GameCanvas.instance != null && !GameCanvas.instance.ShowLoadingScreen)
                _loadingCanvas = GameCanvas.instance;
            show();
        }, hold, startSound, endSound);
    }

    // 分数画面和奖励都在过场结束后才写入。房主先返厅时，慢端不得再执行上一局的回调。
    private static void ShowScore(TransitionScreen screen, Action show, float hold, bool startSound, bool endSound)
    {
        var match = _sync;
        if (match == null || !BranchRound.Enabled)
        {
            screen.StartTransition(show, hold, startSound, endSound);
            return;
        }
        screen.StartTransition(() =>
        {
            if (ReferenceEquals(match, _sync) && match.Current(GameManager.instance) && BranchRound.Enabled)
                show();
        }, hold, startSound, endSound);
    }

    private static void Ready(MapSnapshot map)
    {
        if (map == null || map.RoundId != Round.Id || !BranchRound.Enabled || _sync == null || _return)
            return;
        Map.Changed -= Ready;
        int drawing = BranchRound.Shortcut == 0 ? RoomCatalog.Choice(_sync.Seed) : 0;
        Panel.Notify(BranchRound.Remix != null ? Words.Format("rooms.remix-ready", BranchRound.Remix.Layout + 1) :
            drawing > 0 ? Words.Format("rooms.drawing-ready", Words[Drawings[drawing]]) :
            BranchRound.Shortcut == 0 ? Words.Format("rooms.ready", _sync.Seed) :
            ShortcutName(BranchRound.Shortcut));
    }

    private static void Fallback()
    {
        string note = _sync?.InvalidHostMap == true ? "rooms.host-invalid" : "rooms.fallback";
        Close();
        _fallback = note;
    }

    // 原版发送 LevelStart 之前已决定用哪张地图。没有生效包的客机在这里丢弃暂存种子。
    [HarmonyPrefix, HarmonyPatch(typeof(GameManager), nameof(GameManager.LevelStartClientRpc))]
    private static void Started(GameManager __instance)
    {
        if (!ReferenceEquals(__instance, GameManager.instance))
            return;
        if (__instance.IsHost && WantsMap && _fallback != null && !BranchRound.Enabled && !_return)
            Panel.Notify(Words[_fallback]);
        if (!BranchRound.Enabled && !_return)
            Close();
    }

    // 原版会为中途加入者创建可复活的幽灵。只在拼房生效后拒绝尚未通过审批的新连接。
    [HarmonyPrefix, HarmonyPatch(typeof(NetworkConnectionManager), "HandleConnectionApproval")]
    private static void CheckJoin(NetworkManager ___NetworkManager, ulong ownerClientId,
        NetworkManager.ConnectionApprovalResponse response, out bool __state)
    {
        __state = false;
        var net = ___NetworkManager;
        if (!BranchRound.Enabled || _sync == null || !_sync.Current(GameManager.instance) ||
            !ReferenceEquals(net, NetworkManager.Singleton) || !net.IsHost || ownerClientId == net.LocalClientId ||
            net.ConnectedClients.ContainsKey(ownerClientId) || !response.Approved)
            return;
        __state = net.IsApproved;
        response.Approved = false;
        response.Reason = LateJoin;
    }

    [HarmonyPostfix, HarmonyPatch(typeof(NetworkConnectionManager), "HandleConnectionApproval")]
    private static void KeepHostApproval(NetworkManager ___NetworkManager, bool __state)
    {
        // 当前 NGO 也把远端的审批结果写进 LocalClient。拒绝新申请不能改变本机的状态。
        if (__state && ___NetworkManager.IsHost && !___NetworkManager.IsApproved)
            AccessTools.PropertySetter(typeof(NetworkManager), nameof(NetworkManager.IsApproved))
                .Invoke(___NetworkManager, new object[] { true });
    }

    [HarmonyPostfix, HarmonyPatch(typeof(GameCanvas), nameof(GameCanvas.ShowDisconnectedModal))]
    private static void Explain(GameCanvas __instance)
    {
        var net = NetworkManager.Singleton;
        if (net && net.DisconnectReason == LateJoin)
            __instance.ModalScreen.SetLabel(Words["rooms.late"]);
    }

    internal static void Abort(string reason)
    {
        if (_sync == null || _return)
            return;
        Debug.LogWarning("[RatLab.Rooms] " + reason);
        _return = true;
    }

    internal static void Built() => _sync?.LocalBuilt();

    // 已协商建图回执的模式等全员确认，仍由原版 RPC 负责放下过场遮罩。
    [HarmonyPrefix, HarmonyPatch(typeof(GameManager), nameof(GameManager.FinishLoadLevelClientRpc))]
    private static bool AllowRelease(GameManager __instance)
    {
        if (_sync == null || !_sync.Current(__instance) || !_sync.Building)
            return true;
        return !_return && _sync.AllowRelease();
    }

    private void LateUpdate()
    {
        if (_sync == null)
            return;
        var game = GameManager.instance;
        // 房主由地图快照提示。客机揭开本局遮罩时提示实际布局或桌间洞口。
        if (_loadingCanvas != null && !_loadingCanvas.ShowLoadingScreen)
        {
            int code = BranchRound.Shortcut;
            if (!_return && ReferenceEquals(_loadingCanvas, GameCanvas.instance) && _sync.Current(game) && !game.IsHost &&
                BranchRound.Live && (BranchRound.ReorderLayout != 0 || ShortcutRoute.HasScreen(code) ||
                    code == ShortcutRoute.Encode(ShortcutRoute.Pantry)))
                Panel.Notify(ShortcutName(code));
            _loadingCanvas = null;
        }
        if (!_sync.Current(game))
            Leave();
        else if (_return && !_returnSent)
        {
            // 请求发出后，保留本轮标记直到收到返厅通知。迟到的 LevelStart 不能提前清理遮罩。
            _returnSent = true;
            game.ReturnToLobbyServerRpc();
        }
        else if (!_return)
            _sync.PollBuild();
    }

    // 仅在重组局已决定退回主菜单时处理旧场景。原生过场先关闭 NGO，
    // 后卸载餐厅。这段时间管道的路牌不能再从旧的 SpawnManager 查询对端。
    [HarmonyPrefix, HarmonyPatch(typeof(GameManager), nameof(GameManager.DisconnectAndRestart))]
    private static void LeavingRemix(GameManager __instance)
    {
        if (BranchRound.Remix == null || !ReferenceEquals(__instance, GameManager.instance) ||
            __instance.CurrentGameState.Value != GameState.InGame)
            return;
        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        foreach (var tube in UnityEngine.Object.FindObjectsByType<TeleportTube>(FindObjectsSortMode.None))
            if (tube.gameObject.scene == scene && tube.MyPostit)
                tube.MyPostit = null;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(GameManager), nameof(GameManager.ReturnToLobby))]
    private static void Returning(GameManager __instance)
    {
        if (ReferenceEquals(__instance, GameManager.instance))
            Leave();
    }

    [HarmonyPrefix, HarmonyPatch(typeof(GameManager), nameof(GameManager.ReturnToLobbyClientRpc))]
    private static void Returned(GameManager __instance) => Returning(__instance);

    private static void Leave()
    {
        // 异常加载会跳过原版 FinishLoadLevelClientRpc，跨场景保留的画布仍遮着大厅。
        bool ownsMask = _loadingCanvas != null && ReferenceEquals(_loadingCanvas, GameCanvas.instance) &&
            _loadingCanvas.ShowLoadingScreen;
        if (_sync?.CancelLoad(ownsMask) == true)
        {
            _loadTicket++;
            if (ownsMask)
                _loadingCanvas.ShowLoadingScreen = false;
        }
        Close();
    }

    private static void Close()
    {
        Map.Changed -= Ready;
        _sync?.Dispose();
        _sync = null;
        _loadingCanvas = null;
        _returnSent = _return = false;
        _fallback = null;
        BranchRound.Reset();
    }
}
