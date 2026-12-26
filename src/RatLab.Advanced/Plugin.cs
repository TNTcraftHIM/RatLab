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
    private static float _nextFrame;

    internal static bool Requested => _requested.Value;
    internal static bool Active => Round.Active && Session.Members.Running;

    private void Awake()
    {
        _requested = Config.Bind("Match", "Enabled", false, "所有人安装并确认后，下一局开启职业与反制。");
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
        if (!panel.Hosting)
        {
            panel.Note("需全员安装 · 进大厅后按 F6");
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

        if (!Active)
            return;
        var game = GameManager.instance;
        Session.Members.CheckMembership(game.NetworkManager.ConnectedClientsIds);
        if (!Session.Members.Running)
        {
            Panel.Notify("参与名单改变，本局停用进阶技能。");
            Broadcast(game);
        }
        else if (Time.unscaledTime >= _nextFrame)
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
        Jobs.Start(game.ChefControllers.Count);
        ComputerCounter.Reset();
        _nextFrame = 0;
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

    private void OnGUI() => LocalView.Draw();
}
