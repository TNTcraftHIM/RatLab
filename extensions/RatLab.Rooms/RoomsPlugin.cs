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

[BepInPlugin(Id, "Rat Lab Rooms", Version)]
[BepInDependency(Panel.Id, Panel.Version)]
[BepInDependency(Map.Id, Map.Version)]
[HarmonyPatch]
public sealed class RoomsPlugin : BaseUnityPlugin
{
    public const string Id = "ratlab.rooms";
    public const string Version = Panel.Version;
    private const string LateJoin = "Rat Lab Rooms: Match in progress. Please join in the lobby.";
    internal static readonly TextTable Words = new(typeof(RoomsPlugin), "rooms");
    private static ConfigEntry<bool> _enabled, _shortcut;
    private static ConfigEntry<int> _room;
    internal static byte NextRoom() => !_shortcut.Value ? (byte)0 :
        (byte)(_room.Value == 0 ? UnityEngine.Random.Range(1, 3) : _room.Value);
    internal static bool StillSelected(byte room) => _shortcut.Value
        ? room != 0 && (_room.Value == 0 || room == _room.Value)
        : _enabled.Value && room == 0;
    private static RoomSync _sync;
    private static bool _fallback, _return;
    private static uint _cancelledLoads;

    private void Awake()
    {
        _enabled = Config.Bind("Match", "Enabled", false, Words["rooms.note"]);
        _shortcut = Config.Bind("Match", "Shortcut", false, Words["rooms.loop"]);
        _room = Config.Bind("Match", "Room", 0,
            new ConfigDescription(Words["rooms.variants"], new AcceptableValueRange<int>(0, 2)));
        Panel.GameOptions += Draw;
        new Harmony(Id).PatchAll(typeof(RoomsPlugin).Assembly);
    }

    private void OnDestroy()
    {
        Panel.GameOptions -= Draw;
        Harmony.UnpatchID(Id);
        Leave();
    }

    // 只读房主已加载的插件。进阶的任务换位、搬笼等会与本图冲突。
    private static bool Advanced => Chainloader.PluginInfos.TryGetValue("ratlab.advanced", out var info) &&
        (!info.Instance || !info.Instance.Config.TryGetEntry<bool>("Match", "Enabled", out var enabled) || enabled.Value);

    private static void Draw(Panel panel)
    {
        panel.Page(Words, "rooms.menu", Options);
    }

    private static void Options(Panel panel)
    {
        bool loop = panel.Toggle(Words["rooms.loop"], _shortcut.Value);
        if (loop != _shortcut.Value)
        {
            _shortcut.Value = loop;
            // 若手改配置把两项都打开，关掉捷径时也不要暗中切成拼房。
            _enabled.Value = false;
        }
        if (loop)
        {
            int choice = panel.Step(Words["rooms.choose"], _room.Value, 0, 2);
            if (choice != _room.Value)
                _room.Value = choice;
            panel.Note(Words["rooms.variants"]);
            panel.Note(Words["rooms.shortcut"]);
        }
        bool active = _enabled.Value && !loop;
        bool challenge = panel.Toggle(Words["rooms.title"], active);
        if (challenge != active)
        {
            _enabled.Value = challenge;
            if (challenge)
                _shortcut.Value = false;
        }
        if (challenge)
            panel.Note(Words["rooms.note"]);
        if (Advanced && (loop || challenge))
            panel.Note(Words["rooms.blocked"]);
    }

    private static bool Eligible(GameManager game) => (_shortcut.Value || _enabled.Value) && !Advanced &&
        game.CurrentGameState.Value == GameState.InitializingGame && game.GameModeVar.Value == GameMode.Versus &&
        !game.InTestModeVar.Value && game.ChefClientIdVar.Value != GameManager.CHEF_BOT &&
        game.CurrentLevel.Id == LevelId.Restaurant && game.NetworkManager.ConnectedClientsIds.Count >= 2 &&
        game.NetworkManager.ConnectedClientsIds.Count <= (_shortcut.Value ? 16 : 4);

    // 房主本机执行同一 RPC 时会嵌套回调。一次原版过场只发一个提议。
    [HarmonyPostfix, HarmonyPatch(typeof(GameManager), nameof(GameManager.StartLoadLevelClientRpc))]
    private static void OnLoadRequested(GameManager __instance)
    {
        if (!ReferenceEquals(GameManager.instance, __instance) || !__instance.IsSpawned ||
            (__instance.IsHost && _sync != null && _sync.SameLoad(__instance)))
            return;
        Close();
        if (__instance.IsHost && (__instance.WaitingForClientsEvent == null || !Eligible(__instance)))
            return;
        _sync = new RoomSync(__instance);
        _sync.Open();
    }

    [HarmonyPrefix, HarmonyPatch(typeof(GameManager), "SceneManager_HostLoadCompleted")]
    private static void Loaded(GameManager __instance, List<ulong> clientsCompleted, List<ulong> clientsTimedOut)
    {
        // 过场回执只说明能开始加载。仍在线但没加载完的客机可能不在 NGO 的超时名单中。
        if (_sync != null && _sync.Current(__instance) && __instance.CurrentGameState.Value == GameState.InitializingGame &&
            (clientsTimedOut?.Count > 0 || !_sync.AllLoaded(clientsCompleted)))
            Fallback();
    }

    [HarmonyPrefix, HarmonyPriority(Priority.First), HarmonyPatch(typeof(GameManager), "InitializeWorld")]
    private static void Decide(GameManager __instance)
    {
        if (_sync == null || !__instance.IsHost || !ReferenceEquals(__instance, GameManager.instance))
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
        // 这里早于协商。仅收到提议后又离房的客户端需要丢弃过期的遮罩与加载回执。
        uint cancelled = _cancelledLoads;
        screen.StartTransition(() =>
        {
            if (cancelled == _cancelledLoads)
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
        Panel.Notify(BranchRound.Shortcut == 0 ? Words.Format("rooms.ready", _sync.Seed) :
            Words[BranchRound.Shortcut == 1 ? "rooms.store" : "rooms.office"]);
    }

    private static void Fallback()
    {
        Close();
        _fallback = true;
    }

    // 原版发送 LevelStart 之前已决定用哪张地图。没有生效包的客机在这里丢弃暂存种子。
    [HarmonyPrefix, HarmonyPatch(typeof(GameManager), nameof(GameManager.LevelStartClientRpc))]
    private static void Started(GameManager __instance)
    {
        if (!ReferenceEquals(__instance, GameManager.instance))
            return;
        if (_fallback && __instance.IsHost)
            Panel.Notify(Words["rooms.fallback"]);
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

    private void LateUpdate()
    {
        if (_sync == null)
            return;
        var game = GameManager.instance;
        if (!_sync.Current(game))
            Leave();
        else if (_return)
        {
            // 发布后某一端无法建图，不能单独回退。在原版初始化退出后请求整房返厅。
            _return = false;
            game.ReturnToLobbyServerRpc();
        }
    }

    [HarmonyPrefix, HarmonyPatch(typeof(GameManager), nameof(GameManager.ReturnToLobby))]
    private static void Returning() => Leave();

    [HarmonyPrefix, HarmonyPatch(typeof(GameManager), nameof(GameManager.ReturnToLobbyClientRpc))]
    private static void Leave()
    {
        // 异常加载会跳过原版 FinishLoadLevelClientRpc，跨场景保留的画布仍遮着大厅。
        if (_sync != null && _sync.Offered)
        {
            _cancelledLoads++;
            _sync.CancelLoad();
            if (GameCanvas.instance != null)
                GameCanvas.instance.ShowLoadingScreen = false;
        }
        Close();
    }

    private static void Close()
    {
        Map.Changed -= Ready;
        _sync?.Dispose();
        _sync = null;
        _return = _fallback = false;
        BranchRound.Reset();
    }
}
