using System;
using BepInEx;
using BepInEx.Configuration;
using RatLab.API;

namespace Example;

/// <summary>演示大厅设置和开局版本核对。示例只记录结果，不启动计时器。</summary>
[BepInPlugin(Id, "Tea Break", Version)]
[BepInDependency(Panel.Id, Panel.Version)]
[LobbyModule]
public sealed class TeaBreak : BaseUnityPlugin
{
    public const string Id = "example.teabreak";
    private const string Version = "1.1.0";
    private static readonly TextTable Text = new(typeof(TeaBreak), "teabreak");
    private static readonly string[] Positions = { "position.top", "position.bottom" };
    private IDisposable _page;
    private ConfigEntry<bool> _active, _sound;
    private ConfigEntry<int> _seconds, _position;

    private void Awake()
    {
        // 游戏语言可能还没就绪。这里只绑定稳定的配置键、默认值和范围。
        Config.BindOptions(config =>
        {
            _active = config.Bind("Timer", "Enabled", false, ConfigDescription.Empty);
            _sound = config.Bind("Timer", "Sound", true, ConfigDescription.Empty);
            _seconds = config.Bind("Timer", "Seconds", 10,
                new ConfigDescription(string.Empty, new AcceptableValueRange<int>(5, 60)));
            _position = config.Bind("Timer", "Position", 0,
                new ConfigDescription(string.Empty, new AcceptableValueRange<int>(0, Positions.Length - 1)));
        });
    }

    private void OnEnable()
    {
        _page = Panel.RegisterOptions(Id, Text, "title", MainPage);
        Round.Started += CheckVersions;
    }

    private void OnDisable()
    {
        Round.Started -= CheckVersions;
        _page?.Dispose();
        _page = null;
    }

    private void CheckVersions(GameManager _)
    {
        string issue = Panel.MatchVersionIssue(Id, Version);
        Logger.LogInfo(issue == null ? Text.Format("version.match", Panel.Id, Panel.RuntimeVersion, Id, Version)
            : Text.Format("version.issue", issue));
    }

    private void MainPage(Panel panel)
    {
        bool active = panel.Feature(Text, "reminder", _active.Value, Options);
        if (active != _active.Value)
            _active.Value = active;
        panel.Note(Text.Label("note"));
    }

    private void Options(Panel panel)
    {
        bool sound = panel.Toggle(Text.Label("sound"), _sound.Value);
        if (sound != _sound.Value)
            _sound.Value = sound;
        panel.Page(Text, "details", Details);
    }

    private void Details(Panel panel)
    {
        int seconds = panel.Step(Text.Label("interval"), _seconds.Value, 5, 60);
        if (seconds != _seconds.Value)
            _seconds.Value = seconds;
        int position = panel.Choice(Text, "position", _position.Value, Positions);
        if (position != _position.Value)
            _position.Value = position;
    }
}
