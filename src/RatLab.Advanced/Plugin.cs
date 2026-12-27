using BepInEx;
using HarmonyLib;
using RatLab.API;
using UnityEngine;
using System.Collections.Generic;

namespace RatLab.Advanced;

[BepInPlugin(Id, "Rat Lab Advanced", "0.0.0")]
[BepInDependency(Panel.Id)]
public sealed class Plugin : BaseUnityPlugin
{
    private const string Id = "ratlab.advanced";
    private static HostOptions _settings;
    private static float _nextFrame;
    internal static bool Requested => _settings.Requested;
    internal static bool MovingCage { get; private set; }
    internal static bool BreathEnabled { get; private set; }
    internal static bool ExtraTasks { get; private set; }
    internal static bool Active => Round.Active && Session.Members.Running;

    private void Awake()
    {
        _settings = new HostOptions(Config);
        Panel.GameOptions += _settings.Draw;
        Round.Started += StartMatch;
        Round.Taunted += OnTaunt;
        new Harmony(Id).PatchAll(typeof(Plugin).Assembly);
    }

    private void Update()
    {
        Session.Poll();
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

        Tuning.Current = _settings.Skills;
        MovingCage = _settings.MovingCage;
        BreathEnabled = _settings.Breath;
        ExtraTasks = _settings.ExtraTasks;
        Capture.GuardThisRound();
        var rats = new List<ulong>();
        var chefs = new List<ulong>();
        foreach (ulong id in game.NetworkManager.ConnectedClientsIds)
        {
            var player = game.GetControlledPlayerControllerForClient(id);
            if (player is RatController)
                rats.Add(id);
            else if (player is ChefController)
                chefs.Add(id);
        }
        int Pick(int count) => Random.Range(0, count);
        Jobs.Start(JobDraw.Rats(rats, Pick, _settings.Allows, _settings.Slots, _settings.Fill), JobDraw.Chefs(chefs, Pick, _settings.Allows),
            Restaurant.Draw(_settings.Shuffle, _settings.Ritual));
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
            ChefController chef => utility ? CageMove.TryMove(chef) : Listening.Begin(chef),
            GhostController when !utility => Jobs.Return(sender),
            _ => false
        };
        if (used)
            Broadcast(game);
    }

    internal static void RequestDecoy(ulong sender, float yaw)
    {
        if (!CheckPlayers())
            return;
        var game = GameManager.instance;
        if (game.GetControlledPlayerControllerForClient(sender) is RatController rat && rat && rat.IsSpawned &&
            rat.OwnerClientId == sender && !rat.IsOwner && !rat.IsStunnedOrDead() && Jobs.Use(rat, yaw))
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
            if (!Session.Members.Contains(id))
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

    private void LateUpdate()
    {
        LocalView.SendDecoy();
        LocalView.Draw();
    }
}
