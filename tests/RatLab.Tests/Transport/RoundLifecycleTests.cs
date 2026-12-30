using System;
using System.Reflection;
using RatLab.API;
using Unity.Netcode;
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
        Round.Shutdown();
        GameManager.instance = null;
        NetworkManager.Singleton = null;
    }

    private static void Start() =>
        typeof(Round).GetMethod("Begin", BindingFlags.NonPublic | BindingFlags.Static)
            .Invoke(null, [GameManager.instance]);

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
