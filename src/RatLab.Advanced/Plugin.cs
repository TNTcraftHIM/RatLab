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
    private static float _nextFrame;

    internal static bool Requested => _requested.Value;
    internal static Assignment Mode => _balanced.Value ? Assignment.Balanced : Assignment.Choice;
    internal static bool Active => Round.Active && Session.Members.Running;

    private void Awake()
    {
        _requested = Config.Bind("Match", "Enabled", false, "所有人安装并确认后，下一局开启职业与反制。");
        _balanced = Config.Bind("Match", "Balanced", false, "关闭时自选，开启时开局只对老鼠随机均分职业。");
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
        if (!panel.Hosting)
        {
            panel.Note(balanced ? "选厨师后均分，开局揭晓" : "需全员安装 · 进大厅后按 F6");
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
        if (Session.Offered && InputController.instance && InputController.instance.GetKeyDown(Key.F6))
            Session.Cycle();
        if (LocalView.ActionPressed())
            Session.RequestAction();

        if (!Active)
        {
            if (Projection.Active)
                Projection.End(false);
            return;
        }
        var game = GameManager.instance;
        Session.Members.CheckMembership(game.NetworkManager.ConnectedClientsIds);
        if (!Session.Members.Running)
        {
            Projection.End(false);
            Panel.Notify("参与名单改变，本局停用进阶技能。");
            Broadcast(game);
        }
        else if (Jobs.Tick() || Time.unscaledTime >= _nextFrame)
            Broadcast(game);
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
        Jobs.Start(rats, Mode);
        _nextFrame = 0;
    }

    internal static void RequestAction(ulong sender)
    {
        if (!Active)
            return;
        var game = GameManager.instance;
        var player = game.GetControlledPlayerControllerForClient(sender);
        if (!player || player.OwnerClientId != sender)
            return;
        if ((player is ChefController chef && Listening.Begin(chef)) ||
            (player is GhostController && Jobs.Return(sender)))
            Broadcast(game);
    }

    private static void OnTaunt(RatController rat)
    {
        if (Active && Jobs.Use(rat))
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
