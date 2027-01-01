using System;
using System.Collections.Generic;
using System.IO;
using Unity.Netcode;

namespace UnityEngine
{
    internal static class Debug
    {
        internal static readonly List<string> Warnings = new();
        public static void LogWarning(object message) => Warnings.Add(message.ToString());
        internal static Action<Exception> ExceptionLogged;
        public static void LogException(Exception error)
        {
            if (ExceptionLogged == null)
                throw new InvalidOperationException("Unexpected Unity exception", error);
            ExceptionLogged(error);
        }
    }
}

namespace RatLab.Advanced
{
    internal static class ServiceTask
    {
        internal static bool Experimental { get; set; }
    }

    internal static class FlourTask
    {
        public static readonly List<(ulong Sender, ulong Actor, int Index, ulong Held)> Requests = new();
        public static void Receive(ulong sender, ulong actor, int index, ulong held) =>
            Requests.Add((sender, actor, index, held));
    }

    internal static class NapkinTask
    {
        public static readonly List<(ulong Sender, ulong Actor, ulong Target, ulong Held)> Requests = new();
        public static void Receive(ulong sender, ulong actor, ulong target, ulong held) =>
            Requests.Add((sender, actor, target, held));
    }

    internal static class FieldEffects
    {
        public static readonly List<Cast> Events = new();
        public static void Play(Cast message) => Events.Add(message);
    }

    internal static class Jobs
    {
        public static readonly List<ulong> EndedStruggles = new();
        public static void EndStruggle(ulong id) => EndedStruggles.Add(id);
        // 身体控制权由游戏组件确认。测试为一次会话提供房主裁定的收件人。
        public static Func<ulong, ulong, ulong, ulong?> ScoutRoute;
        public static ulong? ScoutRecipient(ulong sender, ulong chefActor, ulong ratActor) =>
            ScoutRoute?.Invoke(sender, chefActor, ratActor);
    }

    internal static class ScoutAlert
    {
        public static readonly List<(ulong Chef, ulong Rat, double SampledAt, bool Seen)> Received = new();
        public static void Receive(ulong chefActor, ulong ratActor, double sampledAt, bool seen) =>
            Received.Add((chefActor, ratActor, sampledAt, seen));
    }

    internal static class TrapSnare
    {
        public static readonly List<(ulong Sender, CareRequest Request)> Requests = new();
        public static void Receive(ulong sender, CareRequest request) => Requests.Add((sender, request));
    }

    internal static class CaughtTrap
    {
        public static readonly List<(ulong Sender, ulong Actor, uint Turn, byte Direction)> Answers = new();
        public static void Answer(ulong sender, ulong actor, uint turn, byte direction) =>
            Answers.Add((sender, actor, turn, direction));
    }

    internal static class CageCheck
    {
        public static readonly List<(ulong Sender, ulong Actor, ulong Door, byte Result)> Reports = new();
        public static void Report(ulong sender, ulong actor, ulong door, byte result) =>
            Reports.Add((sender, actor, door, result));
    }

    internal static class CageSlip
    {
        public static readonly List<(ulong Sender, ulong Actor, SlipAction Action)> Requests = new();
        public static void Receive(ulong sender, ulong actor, SlipAction action) =>
            Requests.Add((sender, actor, action));
    }

    internal static class PaperTask
    {
        public static readonly List<(ulong Sender, ulong Actor)> Pulls = new();
        public static int Effects;
        public static void Receive(ulong sender, ulong actor) => Pulls.Add((sender, actor));
        public static void PullEffect() => Effects++;
    }

    internal static class KickAction
    {
        public static readonly List<(ulong Sender, byte Previous, ulong Target, UnityEngine.Vector3 Direction)> Requests = new();
        public static void Receive(ulong sender, byte previous, ulong target, UnityEngine.Vector3 direction) =>
            Requests.Add((sender, previous, target, direction));
    }

    internal static class TaskKick
    {
        // 只记录送达和清场。次数是否符合本局难度由正式任务检查。
        public static readonly List<(byte Bell, byte Computer, byte Paper)> Received = new();
        public static void Receive(byte bell, byte computer, byte paper) => Received.Add((bell, computer, paper));
        public static void Reset() => Received.Clear();
    }

    internal static class KickSound
    {
        public static readonly List<ulong> Played = new();
        public static void Play(ulong target) => Played.Add(target);
    }

    internal static class GambleView
    {
        public static readonly List<GambleNotice> Received = new();
        public static void Receive(GambleNotice notice) => Received.Add(notice);
    }

    internal static class Tarot
    {
        public static readonly List<TarotResult> Received = new();
        public static void Receive(TarotResult result) => Received.Add(result);
    }

    internal static class Plugin
    {
        // 记录传输层转交给房主的真实发送者。职业和持有权由正式插件另行判定。
        public static readonly List<(ulong Sender, byte Action)> ChoiceRequests = new();
        public static readonly List<(ulong Sender, MoleView View)> ReportRequests = new();
        public static readonly List<(ulong Sender, ExileReport Report)> ExileRequests = new();
        public static readonly List<(ulong Sender, uint Turn, ulong Actor)> GambleReadyRequests = new();
        public static int Exits;
        public static Exception ExitFailure;
        public static void Exit()
        {
            Exits++;
            if (ExitFailure != null)
                throw ExitFailure;
        }
        public static void RequestReport(ulong sender, MoleView view) => ReportRequests.Add((sender, view));
        public static void RequestExile(ulong sender, ExileReport report) => ExileRequests.Add((sender, report));
        public static void ReadyGamble(ulong sender, uint turn, ulong actor) =>
            GambleReadyRequests.Add((sender, turn, actor));
        public static void RequestChoice(ulong sender, byte action) => ChoiceRequests.Add((sender, action));
    }

    internal static class LocalView
    {
        public static bool ApplyWires() => true;
        public static bool PhoneReady;
        public static bool ApplyPhone() => PhoneReady;
        public static readonly List<Frame> Received = new();
        public static Action OnOff;
        public static (bool Roles, TaskFeatures Features) SettingsAtDelivery;
        public static void Receive(Frame state)
        {
            // The live HUD and task components consult both properties inside their receive callback.
            SettingsAtDelivery = (Session.Roles, Session.Features);
            // 与 LocalView.Receive 一致，散场后不留上一局的数值。
            if (state.Phase == Phase.Off)
                Tuning.Current = Tuning.Defaults;
            Received.Add(state);
            if (state.Phase == Phase.Off)
                OnOff?.Invoke();
        }
    }
}

public class TestVar<T>
{
    private T _value;
    public event Action<T, T> OnValueChanged;
    public int Subscribers => OnValueChanged?.GetInvocationList().Length ?? 0;
    public T Value
    {
        get => _value;
        set
        {
            T previous = _value;
            _value = value;
            if (!EqualityComparer<T>.Default.Equals(previous, value))
                OnValueChanged?.Invoke(previous, value);
        }
    }
}

public enum GameState { InLobby, InitializingGame, InGame, GameEnd }
public enum GameResult { None, Over }
public enum GameMode { Versus, Coop }

internal sealed class SokLoc
{
    public static SokLoc instance { get; set; }
    public string CurrentLanguage { get; set; }
}

public sealed partial class GameManager : UnityEngine.TestObject
{
    public static GameManager instance { get; set; }
    public bool IsSpawned { get; set; } = true;
    public NetworkManager NetworkManager { get; } = NetworkManager.Singleton;
    public bool IsHost => NetworkManager.IsHost;
    public TestVar<GameState> CurrentGameState { get; } = new();
    public TestVar<GameResult> CurrentGameResult { get; } = new();
    public TestVar<GameMode> GameModeVar { get; } = new();
    public TestVar<bool> InTestModeVar { get; } = new();
}

namespace RatLab.API
{
    public sealed partial class TextTable
    {
        internal TextTable(string name, params string[] lines)
        {
            Name = name;
            _languages = lines.Length > 0 ? lines[0].Split('\t') : Array.Empty<string>();
            _english = Array.IndexOf(_languages, "English");
            if (_english < 1 || _languages[0] != "key")
                throw new InvalidDataException($"Missing key or English column in {name}");
            _column = _english;
            for (int i = 1; i < lines.Length; i++)
            {
                if (lines[i].Length == 0)
                    continue;
                var cells = lines[i].Split('\t');
                if (cells.Length != _languages.Length || cells[_english].Length == 0)
                    throw new InvalidDataException($"Invalid row {cells[0]} in {name}");
                _rows.Add(cells[0], cells);
            }
        }
    }
}
