using BepInEx;
using HarmonyLib;
using RatLab.API;
using UnityEngine;
using System.Collections.Generic;

namespace RatLab.Advanced;

[BepInPlugin(Id, "Rat Lab Advanced", Panel.Version)]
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
    internal static bool Active => Round.Active && Session.Epoch != 0;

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
        if (LocalView.ActionPressed())
            Session.RequestAction();

        if (!Active)
        {
            if (Projection.Active)
                Projection.End(false);
            return;
        }
        if (Jobs.Tick() || Time.unscaledTime >= _nextFrame)
            Broadcast(GameManager.instance);
    }

    private static void StartMatch(GameManager game)
    {
        if (!Session.BeginMatch(Requested))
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
            var player = game.GetControlledPlayerControllerForClient(id);
            if (player is RatController)
                rats.Add(id);
            else if (player is ChefController)
                chefs.Add(id);
        }
        int Pick(int count) => Random.Range(0, count);
        Jobs.Start(JobDraw.Rats(rats, Pick, _settings.Allows, _settings.Slots, _settings.Fill), JobDraw.Chefs(chefs, Pick, _settings.Allows),
            Restaurant.Draw(_settings.Shuffle, _settings.Ritual), _settings.Allows, _settings.QuickCarry);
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
        bool used = player switch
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
        if (game.GetControlledPlayerControllerForClient(sender) is RatController rat && rat && rat.IsSpawned &&
            rat.OwnerClientId == sender && !rat.IsOwner && !rat.IsStunnedOrDead() && Jobs.Use(rat, yaw))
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
            var player = game.GetControlledPlayerControllerForClient(id);
            if (player && player.IsSpawned)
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
