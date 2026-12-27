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
        // 记录传输层转交给房主的真实发送者。职业和持有权由正式插件另行判定。
        public static readonly List<ulong> ActionRequests = new();
        public static readonly List<(ulong Sender, float Yaw)> DecoyRequests = new();
        public static void RequestDecoy(ulong sender, float yaw) => DecoyRequests.Add((sender, yaw));
        public static void RequestAction(ulong sender) => ActionRequests.Add(sender);
    }

    internal static class LocalView
    {
        public static readonly List<Frame> Received = new();
        public static void Receive(Frame state) => Received.Add(state);
    }
}

public class TestVar<T> { public T Value { get; set; } }
public enum GameState { InLobby, InitializingGame, InGame, GameEnd }
public enum GameResult { None, Over }
public enum GameMode { Versus, Coop }
public sealed class GameManager : UnityEngine.TestObject
{
    public static GameManager instance { get; set; }
    public TestVar<GameState> CurrentGameState { get; } = new();
    public TestVar<GameResult> CurrentGameResult { get; } = new();
    public TestVar<GameMode> GameModeVar { get; } = new();
    public TestVar<bool> InTestModeVar { get; } = new();
}
