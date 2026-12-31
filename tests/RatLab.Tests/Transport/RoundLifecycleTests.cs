using System;
using System.Collections.Generic;
using System.Reflection;
using RatLab.API;
using Unity.Netcode;
using UnityEngine;
using Xunit;

namespace RatLab.Tests.Transport;

[Collection("Network transport")]
public sealed class RoundLifecycleTests : IDisposable
{
    private readonly NetworkManager _network = new() { IsHost = true };

    public RoundLifecycleTests()
    {
        NetworkManager.Singleton = _network;
        GameManager.instance = new GameManager();
        GameManager.instance.CurrentGameState.Value = GameState.InGame;
    }

    public void Dispose()
    {
        try
        {
            Round.Shutdown();
        }
        finally
        {
            Debug.ExceptionLogged = null;
            LobbySync.Close();
            GameManager.instance = null;
            NetworkManager.Singleton = null;
        }
    }

    private static void Start() =>
        typeof(Round).GetMethod("Begin", BindingFlags.NonPublic | BindingFlags.Static)
            .Invoke(null, [GameManager.instance]);

    private static void Taunt(RatController rat) =>
        typeof(Round).GetMethod("OnTaunt", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, [rat]);

    private RatController SeatRat()
    {
        var rat = new RatController();
        _network.ConnectedClients.Add(rat.OwnerClientId, new object());
        GameManager.instance.ControlledPlayer = rat;
        return rat;
    }

    private sealed class Subscriber
    {
        internal readonly Exception Error = new InvalidOperationException("subscriber failed");
        internal void Open(GameManager game) => throw Error;
        internal void Press(RatController rat) => throw Error;
        internal void Close() => throw Error;
    }

    private static List<Exception> CaptureLogs()
    {
        var logs = new List<Exception>();
        Debug.ExceptionLogged = logs.Add;
        return logs;
    }

    private static void CheckLog(Exception logged, Subscriber listener, string signal, string method)
    {
        Assert.Contains("Round." + signal, logged.Message);
        Assert.Contains(typeof(Subscriber).FullName + "." + method, logged.Message);
        Assert.Same(listener.Error, logged.InnerException);
    }

    [Fact]
    public void SubscriberFailuresAreLoggedIndividuallyAndDoNotEscapeTheGameCallbacks()
    {
        var logs = CaptureLogs();
        var first = new Subscriber();
        var second = new Subscriber();
        var rat = SeatRat();
        var game = GameManager.instance;
        game.CurrentGameState.Value = GameState.InitializingGame;
        LobbySync.Poll(game);
        game.CurrentGameState.Value = GameState.InGame;
        Assert.Equal(1, game.CurrentGameState.Subscribers);
        int starts = 0, taunts = 0, ends = 0;
        Round.Started += first.Open;
        Round.Started += second.Open;
        Round.Started += _ => starts++;
        Round.Taunted += first.Press;
        Round.Taunted += _ => taunts++;
        Round.Ended += second.Close;
        Round.Ended += () => ends++;

        Start();
        Assert.True(Round.Active);
        Assert.Equal(0, game.CurrentGameState.Subscribers);
        Assert.False(_network.CustomMessagingManager.Registered(TestProtocol.Lobby));
        Taunt(new RatController());
        Assert.Equal(0, taunts);
        Taunt(rat);
        Taunt(rat);
        _network.StopServer();
        Assert.False(Round.Active);
        Assert.Equal((1, 1, 1), (starts, taunts, ends));
        Assert.Collection(logs,
            entry => CheckLog(entry, first, nameof(Round.Started), nameof(Subscriber.Open)),
            entry => CheckLog(entry, second, nameof(Round.Started), nameof(Subscriber.Open)),
            entry => CheckLog(entry, first, nameof(Round.Taunted), nameof(Subscriber.Press)),
            entry => CheckLog(entry, second, nameof(Round.Ended), nameof(Subscriber.Close)));
    }

    [Fact]
    public void FailedEndNotificationStillAllowsDirectRestartPollingAndShutdown()
    {
        var logs = CaptureLogs();
        var subscriber = new Subscriber();
        int ended = 0;
        Round.Ended += subscriber.Close;
        Round.Ended += () => ended++;
        Start();
        int first = Round.Id;
        Start();
        Assert.True(Round.Active);
        Assert.Equal(first + 1, Round.Id);
        var game = GameManager.instance;
        game.CurrentGameState.Value = GameState.InLobby;
        Round.Poll(game);
        Round.Poll(game);
        Assert.False(Round.Active);
        game.CurrentGameState.Value = GameState.InGame;
        Start();
        Round.Shutdown();
        Start();
        Round.Shutdown();
        Assert.Equal(3, ended);
        Assert.Equal(3, logs.Count);
        Assert.All(logs, entry => CheckLog(entry, subscriber, nameof(Round.Ended), nameof(Subscriber.Close)));
    }

    [Fact]
    public void RestartInsideFailingTauntStopsTheOldDispatch()
    {
        var logs = CaptureLogs();
        var rat = SeatRat();
        var error = new InvalidOperationException("restart");
        void Restart(RatController actor)
        {
            Round.Taunted -= Restart;
            Start();
            throw error;
        }
        var delivered = new List<int>();
        Round.Taunted += Restart;
        Round.Taunted += _ => delivered.Add(Round.Id);
        Start();
        int first = Round.Id;
        Taunt(rat);
        Assert.True(Round.Active);
        Assert.Equal(first + 1, Round.Id);
        Assert.Empty(delivered);
        Assert.Same(error, Assert.Single(logs).InnerException);
        // The next round can use the same seat and frame, but only once.
        Taunt(rat);
        Taunt(rat);
        Assert.Equal(first + 1, Assert.Single(delivered));
    }

    [Fact]
    public void OutOfMemoryStillStopsDispatchAndEscapesWithItsOriginalIdentity()
    {
        var logs = CaptureLogs();
        var failure = new OutOfMemoryException("simulated");
        bool reached = false;
        Round.Started += _ => throw failure;
        Round.Started += _ => reached = true;
        Assert.Same(failure, Assert.Throws<TargetInvocationException>(Start).InnerException);
        Assert.False(reached);
        Assert.Empty(logs);
    }

    [Fact]
    public void APreviousStopCannotEndTheNextRoundOnTheSameManager()
    {
        int ended = 0;
        Round.Ended += () => ended++;
        void Rehost(bool wasHost)
        {
            _network.OnServerStopped -= Rehost;
            _network.IsHost = true;
            Start();
        }
        _network.OnServerStopped += Rehost;
        Start();
        int first = Round.Id;
        _network.StopServer();
        Assert.Equal(first + 1, Round.Id);
        Assert.True(Round.Active);
        Assert.Equal(1, ended);
        _network.StopServer();
        Assert.False(Round.Active);
        Assert.Equal(2, ended);
    }
}
