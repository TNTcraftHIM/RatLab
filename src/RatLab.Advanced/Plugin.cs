using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using RatLab.API;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RatLab.Advanced;

[BepInPlugin(Id, "Rat Lab Advanced", "0.0.0")]
[BepInDependency(Panel.Id)]
public sealed class Plugin : BaseUnityPlugin
{
    private const string Id = "ratlab.advanced";
    private static ConfigEntry<bool> _requested;
    private static ConfigEntry<bool> _balanced;
    private static ConfigEntry<bool> _shuffle, _ritual, _move;
    internal static bool MovingCage => _move.Value;
    private static float _nextFrame;

    internal static bool Requested => _requested.Value;
    internal static Assignment Mode => _balanced.Value ? Assignment.Balanced : Assignment.Choice;
    internal static bool Active => Round.Active && Session.Members.Running;

    private void Awake()
    {
        _requested = Config.Bind("Match", "Enabled", false, "所有人安装并确认后，下一局开启职业与反制。");
        _balanced = Config.Bind("Match", "Balanced", false, "关闭时自选，开启时开局只对老鼠随机均分职业。");
        _shuffle = Config.Bind("Match", "ShuffleGoals", true, "每局重排电脑、电话、服务铃和戒指的位置。");
        _ritual = Config.Bind("Match", "ShuffleRitual", true, "随机放置复活法阵与五根蜡烛。");
        _move = Config.Bind("Match", "MoveEmptyCage", false, "空手在关好的空笼旁按 G 搬笼。厨师共用 60 秒冷却。");
        Panel.GameOptions += Draw;
        Round.Started += StartMatch;
        Round.Taunted += OnTaunt;
        new Harmony(Id).PatchAll(typeof(Plugin).Assembly);
    }

    private static void Draw(Panel panel)
    {
        bool value = panel.Toggle("进阶对抗", Requested);
        if (value != Requested)
            _requested.Value = value;
        if (!value)
            return;
        bool balanced = panel.Toggle("随机均分职业", _balanced.Value);
        if (balanced != _balanced.Value)
            _balanced.Value = balanced;
        bool shuffle = panel.Toggle("随机任务点", _shuffle.Value);
        bool ritual = panel.Toggle("随机复活法阵", _ritual.Value);
        bool move = panel.Toggle("厨师可搬空笼", MovingCage);
        if (move != MovingCage)
            _move.Value = move;
        if (ritual != _ritual.Value)
            _ritual.Value = ritual;
        if (shuffle != _shuffle.Value)
            _shuffle.Value = shuffle;
        if (!panel.Hosting)
        {
            panel.Note(balanced ? "开局均分鼠职 · F7 选厨师" : "F6 选鼠职 · F7 选厨师流派");
            return;
        }
        var players = GameManager.instance.NetworkManager.ConnectedClientsIds;
        int count = Session.Members.Confirmed(players);
        panel.Note(Session.Members.Ready(players)
            ? $"全部确认 {count}/{players.Count} · 可开局"
            : $"已确认 {count}/{players.Count} · 暂不开职业");
    }

    private void Update()
    {
        Session.Poll();
        if (Session.Offered && InputController.instance)
        {
            if (InputController.instance.GetKeyDown(Key.F6))
                Session.Cycle();
            if (InputController.instance.GetKeyDown(Key.F7))
                Session.Cycle(chef: true);
        }
        bool running = CheckPlayers();
        if (LocalView.ActionPressed())
            Session.RequestAction();
        if (LocalView.UtilityPressed())
            Session.RequestAction(utility: true);

        if (!running)
        {
            if (Projection.Active)
                Projection.End(false);
            return;
        }
        if (Jobs.Tick() || Time.unscaledTime >= _nextFrame)
            Broadcast(GameManager.instance);
    }

    // 原版 RPC 和自定义消息都可能在本帧 Update 之前抵达。
    private static bool CheckPlayers()
    {
        if (!Active)
            return false;
        var game = GameManager.instance;
        Session.Members.CheckMembership(game.NetworkManager.ConnectedClientsIds);
        if (Session.Members.Running)
            return true;
        Projection.End(false);
        Panel.Notify("参与名单改变，本局停用进阶技能。");
        Broadcast(game);
        return false;
    }

    private static void StartMatch(GameManager game)
    {
        if (!Requested || !Session.Members.Start(game.NetworkManager.ConnectedClientsIds))
        {
            if (Requested)
            {
                Panel.Notify("全员确认未完成，本局不启用职业和反制。");
                Broadcast(game);
            }
            return;
        }

        Capture.GuardThisRound();
        var rats = new System.Collections.Generic.List<ulong>();
        foreach (ulong id in game.NetworkManager.ConnectedClientsIds)
            if (game.GetControlledPlayerControllerForClient(id) is RatController)
                rats.Add(id);
        Jobs.Start(rats, Mode, Restaurant.Draw(_shuffle.Value, _ritual.Value));
        _nextFrame = 0;
    }

    internal static void RequestAction(ulong sender, bool utility = false)
    {
        if (!CheckPlayers())
            return;
        var game = GameManager.instance;
        var player = game.GetControlledPlayerControllerForClient(sender);
        if (!player || player.OwnerClientId != sender)
            return;
        bool used = player switch
        {
            ChefController chef when !utility => Listening.Begin(chef),
            ChefController chef when Bait.HoldingCheese(chef) => Bait.TryPlace(chef),
            ChefController chef => CageMove.TryMove(chef),
            GhostController when !utility => Jobs.Return(sender),
            _ => false
        };
        if (used)
            Broadcast(game);
    }

    private static void OnTaunt(RatController rat)
    {
        if (CheckPlayers() && Jobs.Use(rat))
            Broadcast(GameManager.instance);
    }

    private static void Broadcast(GameManager game)
    {
        _nextFrame = Time.unscaledTime + 0.4f;
        foreach (ulong id in game.NetworkManager.ConnectedClientsIds)
        {
            if (Session.Members.Choice(id) == Job.None)
                continue;
            if (!Active)
            {
                Session.Send(id, default);
                continue;
            }
            var player = game.GetControlledPlayerControllerForClient(id);
            if (player && player.IsSpawned)
                Session.Send(id, Jobs.State(player));
        }
    }

    private void LateUpdate() => LocalView.Draw();
}
