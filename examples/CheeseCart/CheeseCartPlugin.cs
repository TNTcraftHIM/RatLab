using System;
using BepInEx;
using BepInEx.Configuration;
using Example.VehicleBase;
using RatLab.API;

namespace Example.CheeseCart;

/// <summary>外部载具扩展示例。注册一辆奶酪车，并将 F8 设置页挂在载具基座下方。</summary>
[BepInPlugin(Id, "Cheese Cart", Version)]
[BepInDependency(Panel.Id, Panel.Version)]
[BepInDependency(VehicleBasePlugin.Id, VehicleBasePlugin.Version)]
[LobbyModule]
public sealed class CheeseCartPlugin : BaseUnityPlugin
{
    public const string Id = "example.cheesecart";
    public const string Version = "1.0.0";
    public const string VehicleId = "cheese-cart";
    private const int MinRideSeconds = 3;
    private const int MaxRideSeconds = 20;
    private const int DefaultRideSeconds = 6;

    private static readonly TextTable Text = new(typeof(CheeseCartPlugin), "cheesecart");

    private IDisposable _vehicle;
    private IDisposable _page;
    private ConfigEntry<bool> _enabled;
    private ConfigEntry<int> _rideSeconds;

    private void Awake()
    {
        Config.BindOptions(config =>
        {
            _enabled = config.Bind("CheeseCart", "Enabled", true, ConfigDescription.Empty);
            _rideSeconds = config.Bind("CheeseCart", "RideSeconds", DefaultRideSeconds,
                new ConfigDescription(string.Empty, new AcceptableValueRange<int>(MinRideSeconds, MaxRideSeconds)));
        });
    }

    private void OnEnable()
    {
        Cleanup();
        _vehicle = Vehicles.Register(this, new VehicleSpec(VehicleId, () => Text["title"],
            () => _enabled.Value, () => _rideSeconds.Value));
        _page = Panel.RegisterOptions(Id, Text, "title", DrawPage, VehicleBasePlugin.Id);
        Round.Started += CheckVersions;
    }

    private void OnDisable() => Cleanup();

    private void OnDestroy() => Cleanup();

    private void Cleanup()
    {
        Round.Started -= CheckVersions;
        _vehicle?.Dispose();
        _vehicle = null;
        _page?.Dispose();
        _page = null;
    }

    private void CheckVersions(GameManager _)
    {
        string issue = Panel.MatchVersionIssue(Id, Version);
        Logger.LogInfo(issue == null
            ? Text.Format("version.match", Panel.Id, Panel.RuntimeVersion, Id, Version)
            : Text.Format("version.issue", issue));
    }

    private void DrawPage(Panel panel)
    {
        bool enabled = panel.Toggle(Text.Label("option.enabled"), _enabled.Value);
        if (enabled != _enabled.Value)
            _enabled.Value = enabled;
        int rideSeconds = panel.Step(Text.Label("option.ride-seconds"), _rideSeconds.Value, MinRideSeconds, MaxRideSeconds);
        if (rideSeconds != _rideSeconds.Value)
            _rideSeconds.Value = rideSeconds;
        panel.Note(Text.Label("note"));
    }
}
