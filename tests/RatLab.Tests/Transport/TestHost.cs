using System.Collections.Generic;

namespace RatLab.Advanced
{
    internal static class FieldEffects
    {
        public static void Clear() { }
        public static readonly List<Cast> Events = new();
        public static void Play(Cast message) => Events.Add(message);
    }

    internal static class Plugin
    {
        public static bool Requested { get; set; }
        // 记录传输层转交给房主的真实发送者。职业和持有权由正式插件另行判定。
        public static readonly List<(ulong Sender, bool Utility)> ActionRequests = new();
        public static readonly List<(ulong Sender, float Yaw)> DecoyRequests = new();
        public static void RequestDecoy(ulong sender, float yaw) => DecoyRequests.Add((sender, yaw));
        public static void RequestAction(ulong sender, bool utility = false) => ActionRequests.Add((sender, utility));
    }

    internal static class LocalView
    {
        public static readonly List<Frame> Received = new();
        public static void Receive(Frame state) => Received.Add(state);
    }
}

public class TestVar<T> { public T Value { get; set; } }
public enum GameState { InLobby, InitializingGame, InGame, GameEnd }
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
