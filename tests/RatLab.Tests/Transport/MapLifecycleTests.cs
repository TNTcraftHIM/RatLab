using System;
using System.Collections.Generic;
using System.Reflection;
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
        NetworkManager.Singleton = new NetworkManager { IsHost = true };
        GameManager.instance = new GameManager();
    }

    public void Dispose()
    {
        Hook(typeof(Map), "OnDestroy", _map);
        Round.Shutdown();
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
