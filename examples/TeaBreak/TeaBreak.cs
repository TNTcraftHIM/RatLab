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
    private static readonly string[] Positions = { "屏幕上方", "屏幕下方" };
    private IDisposable _page;
    private ConfigEntry<bool> _active, _sound;
    private ConfigEntry<int> _seconds, _position;

    private void Awake()
    {
        Config.BindOptions(config =>
        {
            _active = config.Bind("Timer", "Enabled", false, "开启茶歇提醒");
            _sound = config.Bind("Timer", "Sound", true, "结束时播放提示音");
            _seconds = config.Bind("Timer", "Seconds", 10,
                new ConfigDescription("提醒间隔（秒）", new AcceptableValueRange<int>(5, 60)));
            _position = config.Bind("Timer", "Position", 0,
                new ConfigDescription("提示位置", new AcceptableValueRange<int>(0, Positions.Length - 1)));
        });
    }

    private void OnEnable()
    {
        _page = Panel.RegisterOptions(Id, "茶歇示例", MainPage);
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
        Logger.LogInfo(issue ?? $"All players reported {Panel.Id} {Panel.Version} and {Id} {Version}.");
    }

    private void MainPage(Panel panel)
    {
        bool active = panel.Feature("茶歇提醒", _active.Value, Options);
        if (active != _active.Value)
            _active.Value = active;
        panel.Note("示例只同步设置并在开局核对版本，不实际计时。");
    }

    private void Options(Panel panel)
    {
        bool sound = panel.Toggle("结束提示音", _sound.Value);
        if (sound != _sound.Value)
            _sound.Value = sound;
        panel.Page("提醒参数", Details);
    }

    private void Details(Panel panel)
    {
        int seconds = panel.Step("间隔（秒）", _seconds.Value, 5, 60);
        if (seconds != _seconds.Value)
            _seconds.Value = seconds;
        int position = panel.Choice("提示位置", _position.Value, Positions);
        if (position != _position.Value)
            _position.Value = position;
    }
}
