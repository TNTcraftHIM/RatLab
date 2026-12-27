using System.Collections.Generic;
using BepInEx;
using HarmonyLib;
using RatLab.API;
using UnityEngine;

namespace RatLab.Advanced;

[BepInPlugin(Id, "Rat Lab Advanced", Panel.Version)]
[BepInDependency(Panel.Id, Panel.Version)]
public sealed class Plugin : BaseUnityPlugin
{
    private const string Id = "ratlab.advanced";
    private HostOptions _settings;
    private static float _nextFrame;
    internal static bool MovingCage { get; private set; }
    internal static bool BreathEnabled { get; private set; }
    internal static bool ExtraTasks { get; private set; }
    internal static bool Active => Round.Active && Session.Epoch != 0;

    private void Awake()
    {
        _settings = new HostOptions(Config);
        Panel.GameOptions += _settings.Draw;
        Round.Started += StartMatch;
        Round.Ended += Session.EndHostMatch;
        Round.Taunted += OnTaunt;
        new Harmony(Id).PatchAll(typeof(Plugin).Assembly);
    }

    private void OnDestroy()
    {
        Round.Taunted -= OnTaunt;
        Round.Ended -= Session.EndHostMatch;
        Round.Started -= StartMatch;
        Panel.GameOptions -= _settings.Draw;
        Harmony.UnpatchID(Id);
        Session.Close();
    }

    private void Update()
    {
        Session.Poll();
        if (LocalView.ActionPressed())
            Session.RequestAction();

        if (!Active)
            return;
        if (Jobs.Tick() || Time.unscaledTime >= _nextFrame)
            Broadcast(GameManager.instance);
    }

    private void StartMatch(GameManager game)
    {
        if (!Session.BeginMatch(_settings.Requested))
            return;

        Tuning.Current = _settings.Skills;
        MovingCage = _settings.MovingCage;
        BreathEnabled = _settings.Breath;
        ExtraTasks = _settings.ExtraTasks;
        Capture.GuardThisRound();
        var rats = new List<ulong>();
        var chefs = new List<ulong>();
        foreach (ulong id in game.NetworkManager.ConnectedClientsIds)
        {
            var player = Controlled(game, id);
            if (player is RatController)
                rats.Add(id);
            else if (player is ChefController)
                chefs.Add(id);
        }
        int Pick(int count) => Random.Range(0, count);
        Jobs.Start(JobDraw.Rats(rats, Pick, _settings.Allows, _settings.Slots, _settings.Fill), JobDraw.Chefs(chefs, Pick, _settings.Allows),
            Restaurant.Draw(_settings.Shuffle, _settings.Ritual), _settings.Allows, _settings.QuickCarry);
    }

    internal static void Exit()
    {
        Jobs.End();
        MovingCage = BreathEnabled = ExtraTasks = false;
        _nextFrame = 0;
    }

    private static PlayerController Controlled(GameManager game, ulong id)
    {
        var player = game.GetControlledPlayerControllerForClient(id);
        return player && player.IsSpawned && player.OwnerClientId == id ? player : null;
    }

    internal static void RequestAction(ulong sender)
    {
        if (!Active)
            return;
        var game = GameManager.instance;
        bool used = Controlled(game, sender) switch
        {
            ChefController chef => ChefSkills.Begin(chef),
            GhostController => Jobs.Return(sender),
            _ => false
        };
        if (used)
            Broadcast(game);
    }

    internal static void RequestDecoy(ulong sender, float yaw)
    {
        if (!Active)
            return;
        var game = GameManager.instance;
        if (Controlled(game, sender) is RatController rat && !rat.IsOwner && !rat.IsStunnedOrDead() && Jobs.Use(rat, yaw))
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
            var player = Controlled(game, id);
            if (player)
                Session.Send(id, Jobs.State(player));
        }
    }

    private void LateUpdate()
    {
        Springboard.Tick();
        LocalView.SendDecoy();
        LocalView.Draw();
    }
}
