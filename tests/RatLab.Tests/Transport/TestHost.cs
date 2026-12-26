using System.Collections.Generic;

namespace RatLab.Advanced
{
    internal static class Plugin
    {
        public static bool Requested { get; set; }
    }

    internal static class LocalView
    {
        public static readonly List<Frame> Received = new();
        public static void Receive(Frame state) => Received.Add(state);
    }
}

public class TestVar<T> { public T Value { get; set; } }
public enum GameState { InLobby, InitializingGame, InGame }
public enum GameMode { Versus, Coop }
public sealed class GameManager : UnityEngine.TestObject
{
    public static GameManager instance { get; set; }
    public TestVar<GameState> CurrentGameState { get; } = new();
    public TestVar<GameMode> GameModeVar { get; } = new();
    public TestVar<bool> InTestModeVar { get; } = new();
}

public sealed class SteamNetworkManager
{
    public static SteamNetworkManager instance { get; set; }
    public Steamworks.Data.Lobby? CurrentLobby { get; set; }
}
