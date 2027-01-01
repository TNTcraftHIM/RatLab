using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx;
using BepInEx.Bootstrap;
using HarmonyLib;
using RatLab.API;
using RatLab.MapLoader;
using Unity.Netcode;
using Xunit;

namespace RatLab.Tests.Transport;

[Collection("Network transport")]
public sealed class MapLifecycleTests : IDisposable
{
    private readonly Map _map = new();
    private static GameManager Game => GameManager.instance;

    public MapLifecycleTests()
    {
        Chainloader.PluginInfos[Panel.Id] = new PluginInfo { Instance = new BaseUnityPlugin() };
        Chainloader.PluginInfos[Map.Id] = new PluginInfo
        {
            Metadata = new BepInPlugin(Map.Id, "", Map.Version),
            Instance = _map
        };
        Harmony.Installed.Add(Panel.Id);
        NetworkManager.Singleton = new NetworkManager { IsHost = true };
        GameManager.instance = new GameManager();
    }

    public void Dispose()
    {
        Hook(typeof(Map), "OnDestroy", _map);
        Round.Shutdown();
        Chainloader.PluginInfos.Clear();
        Harmony.Installed.Clear();
        Harmony.Failure = null;
        UnityEngine.Debug.ExceptionLogged = null;
        GameManager.instance = null;
        NetworkManager.Singleton = null;
    }

    private static void Hook(Type type, string method, object instance, params object[] args) =>
        type.GetMethod(method, BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance).Invoke(instance, args);

    private static void Start()
    {
        Game.CurrentGameState.Value = GameState.InGame;
        Hook(typeof(Round), "Begin", null, Game);
    }

    private void InitLevel()
    {
        Hook(typeof(Map), "Ready", null, Game);
        Hook(typeof(Map), "LateUpdate", _map);
    }

    private static void CheckSubscriptions(GameManager game, int expected)
    {
        Assert.Equal(expected, game.ChosenGoals.Subscribers);
        Assert.Equal(expected, game.RestaurantRatingVar.Subscribers);
        Assert.Equal(expected, game.RatCage.LocationVar.Subscribers);
    }

    [Fact]
    public void FailedPatchRemovesOnlyItsOwnerBeforeAnyRoundSubscriptions()
    {
        Harmony.Failure = new MissingMethodException("Map patch target");
        var errors = new List<Exception>();
        UnityEngine.Debug.ExceptionLogged = errors.Add;
        Hook(typeof(Map), "Awake", _map);
        var logged = Assert.IsType<InvalidOperationException>(Assert.Single(errors));
        Assert.Contains(Map.Id, logged.Message);
        Assert.Same(Harmony.Failure, logged.InnerException);
        Assert.False(_map.enabled);
        Assert.Equal(Panel.Id, Assert.Single(Harmony.Installed));
        Start();
        InitLevel();
        CheckSubscriptions(Game, 0);
        Assert.Null(Map.Current);
    }

    [Fact]
    public void ClientsNeverSubscribeOrPublishSnapshots()
    {
        NetworkManager.Singleton.IsHost = false;
        Hook(typeof(Map), "Awake", _map);
        var received = new List<MapSnapshot>();
        Map.Changed += received.Add;
        Start();
        InitLevel();
        CheckSubscriptions(Game, 0);
        Assert.Empty(received);
        Assert.Null(Map.Current);
        Assert.False(Map.RequestRefresh());
    }

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(false, true, false)]
    [InlineData(true, false, false)]
    [InlineData(true, true, false)]
    [InlineData(true, false, true)]
    public void RestartRetiresOldMapAndObservesOnlyTheNewWorld(bool nested, bool replace, bool restartOnClear)
    {
        var previous = Game;
        var snapshots = new List<int?>();
        void Restart()
        {
            Round.Ended -= Restart;
            Start();
        }
        if (nested)
            Round.Ended += Restart;
        // A consumer can run before Map.Begin, including when the host reuses the same scene.
        Round.Started += _ => Assert.Null(Map.Current);
        Hook(typeof(Map), "Awake", _map);
        Map.Changed += snapshot =>
        {
            snapshots.Add(snapshot?.RoundId);
            if (restartOnClear && snapshot == null)
            {
                restartOnClear = false;
                GameManager.instance = new GameManager();
                Start();
            }
        };
        Start();
        InitLevel();
        int first = Round.Id;
        int last = first + (restartOnClear ? 2 : 1);
        CheckSubscriptions(previous, 1);
        Assert.Equal(first, Map.Current.RoundId);
        Assert.True(Map.RequestRefresh());
        if (replace)
            GameManager.instance = new GameManager();
        Start();
        Assert.Equal(last, Round.Id);
        CheckSubscriptions(previous, 0);
        Assert.False(Map.RequestRefresh());
        InitLevel();
        CheckSubscriptions(Game, 1);
        Assert.Equal(Round.Id, Map.Current.RoundId);
        Game.RatCage.LocationVar.Value = Location.StorageRoom;
        Hook(typeof(Map), "LateUpdate", _map);
        Assert.Equal(Location.StorageRoom, Map.Current.CageLocation);
        NetworkManager.Singleton.StopServer();
        CheckSubscriptions(Game, 0);
        Assert.Null(Map.Current);
        Assert.Equal(new int?[] { first, null, last, last, null }, snapshots);
    }

    [Fact]
    public void ReturningToLobbyInsideChangedStopsDeliveryOfTheInvalidSnapshot()
    {
        Hook(typeof(Map), "Awake", _map);
        Map.Changed += snapshot =>
        {
            if (snapshot != null)
                Game.CurrentGameState.Value = GameState.InLobby;
        };
        var received = new List<MapSnapshot>();
        Map.Changed += received.Add;
        Start();
        InitLevel();
        Assert.Empty(received);
        Hook(typeof(Map), "LateUpdate", _map);
        Assert.Null(Assert.Single(received));
        CheckSubscriptions(Game, 0);
    }
}
