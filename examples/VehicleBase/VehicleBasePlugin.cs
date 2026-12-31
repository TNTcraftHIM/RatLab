using System;
using BepInEx;
using BepInEx.Configuration;
using RatLab.API;

namespace Example.VehicleBase;

/// <summary>外部载具基座示例。演示非职业插件如何提供公共扩展接口、F8 设置页与 Round.Occupy 占用。</summary>
[BepInPlugin(Id, "Vehicle Base", Version)]
[BepInDependency(Panel.Id, Panel.Version)]
[LobbyModule]
public sealed class VehicleBasePlugin : BaseUnityPlugin
{
    public const string Id = "example.vehiclebase";
    public const string Version = "1.0.0";
    internal const int MinRideSeconds = 3;
    internal const int MaxRideSeconds = 20;
    internal const int DefaultMaxRideSeconds = 8;

    private static readonly TextTable Text = new(typeof(VehicleBasePlugin), "vehiclebase");

    private IDisposable _page;
    private ConfigEntry<bool> _enabled;
    private ConfigEntry<int> _maxRideSeconds;
    private ConfigEntry<bool> _tauntBoard;

    private void Awake()
    {
        Config.BindOptions(config =>
        {
            _enabled = config.Bind("Vehicles", "Enabled", true, ConfigDescription.Empty);
            _maxRideSeconds = config.Bind("Vehicles", "MaxRideSeconds", DefaultMaxRideSeconds,
                new ConfigDescription(string.Empty, new AcceptableValueRange<int>(MinRideSeconds, MaxRideSeconds)));
            _tauntBoard = config.Bind("Vehicles", "TauntBoard", true, ConfigDescription.Empty);
        });
    }

    private void OnEnable()
    {
        Cleanup();
        Vehicles.Attach(this, () => _enabled.Value, () => _maxRideSeconds.Value, message => Logger.LogInfo(message));
        _page = Panel.RegisterOptions(Id, Text, "title", DrawPage);
        Round.Started += OnRoundStarted;
        Round.Ended += OnRoundEnded;
        Round.Taunted += OnRatTaunted;
    }

    private void Update()
    {
        if (Round.Active)
            Vehicles.Tick();
    }

    private void OnDisable() => Cleanup();

    private void OnDestroy() => Cleanup();

    internal static string FormatBoard(ulong clientId, string title, float seconds) =>
        Text.Format("log.board", clientId, title, seconds);

    internal static string FormatDismount(ulong clientId, string vehicleId) =>
        Text.Format("log.dismount", clientId, vehicleId);

    private void Cleanup()
    {
        Round.Taunted -= OnRatTaunted;
        Round.Ended -= OnRoundEnded;
        Round.Started -= OnRoundStarted;
        Vehicles.DismountAll();
        Vehicles.Detach(this);
        _page?.Dispose();
        _page = null;
    }

    private void OnRoundStarted(GameManager _)
    {
        Vehicles.DismountAll();
        string issue = Panel.MatchVersionIssue(Id, Version);
        Logger.LogInfo(issue == null
            ? Text.Format("version.match", Panel.Id, Panel.RuntimeVersion, Id, Version)
            : Text.Format("version.issue", issue));
    }

    private void OnRoundEnded() => Vehicles.DismountAll();

    private void OnRatTaunted(RatController rat)
    {
        if (!Round.Active || !_enabled.Value || !_tauntBoard.Value || !rat || !rat.IsSpawned)
            return;
        if (Vehicles.IsSeated(rat))
        {
            Vehicles.Dismount(rat);
            return;
        }
        VehicleSpec vehicle = Vehicles.FirstEnabled();
        if (vehicle != null)
            Vehicles.TryBoard(rat, vehicle.Id);
    }

    private void DrawPage(Panel panel)
    {
        bool enabled = panel.Toggle(Text.Label("option.enabled"), _enabled.Value);
        if (enabled != _enabled.Value)
            _enabled.Value = enabled;
        int maxRideSeconds = panel.Step(Text.Label("option.max-ride"), _maxRideSeconds.Value, MinRideSeconds, MaxRideSeconds);
        if (maxRideSeconds != _maxRideSeconds.Value)
            _maxRideSeconds.Value = maxRideSeconds;
        bool tauntBoard = panel.Toggle(Text.Label("option.taunt-board"), _tauntBoard.Value);
        if (tauntBoard != _tauntBoard.Value)
            _tauntBoard.Value = tauntBoard;
        panel.Note(Text.Label("note"));
        int registered = Vehicles.Count;
        panel.Note(registered == 0
            ? Text.Label("status.none")
            : Text.Label("status.registered", registered));
    }
}
