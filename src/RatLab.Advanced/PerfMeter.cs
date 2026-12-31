#if NETSTANDARD2_1 && !RATLAB_PRACTICE
using System;
using System.Collections;
using System.Diagnostics;
using System.Text;
using BepInEx.Logging;
using RatLab.API;
using UnityEngine;

namespace RatLab.Advanced;

// 只在指定 -ratlab-perf 时启动。记录整帧的实际间隔，不探测目标或重跑技能判定。
internal sealed class PerfMeter
{
    private struct Bucket
    {
        internal int Count;
        private int _slow;
        private double _sum, _peak;

        internal void Add(double ms)
        {
            Count++;
            _sum += ms;
            _peak = Math.Max(_peak, ms);
            if (ms >= 33)
                _slow++;
        }

        internal readonly string Summary() =>
            FormattableString.Invariant($"{Count}/{_sum / Count:F2}/{_peak:F2}/{_slow}");
    }

    private readonly string[] _labels = { "all", "off", "edge", "scan", "scan+edge", "after", "after+edge" };
    private readonly Bucket[] _bins = new Bucket[7];
    private long _start = -1, _last;
    private bool _used;

    // 跨过十秒边界仍区分首次开启前和收回后。换职业、失焦或退场时丢弃未满一段的样本。
    internal string Sample(long now, bool scan, bool edge)
    {
        if (_start < 0)
        {
            _start = _last = now;
            _used = scan;
            Array.Clear(_bins, 0, _bins.Length);
            return null;
        }
        double ms = (now - _last) * 1000d / Stopwatch.Frequency;
        _last = now;
        _used |= scan;
        _bins[0].Add(ms);
        _bins[(scan ? 3 : _used ? 5 : 1) + (edge ? 1 : 0)].Add(ms);
        long ticks = now - _start;
        if (ticks < 10 * Stopwatch.Frequency)
            return null;

        var line = new StringBuilder(FormattableString.Invariant($"s={(double)ticks / Stopwatch.Frequency:F2} n/avgMs/maxMs/ge33"));
        for (int i = 0; i < _bins.Length; i++)
            if (_bins[i].Count > 0)
                line.Append(' ').Append(_labels[i]).Append('=').Append(_bins[i].Summary());
        _start = now;
        Array.Clear(_bins, 0, _bins.Length);
        return line.ToString();
    }

    internal static IEnumerator Watch(ManualLogSource log)
    {
        var end = new WaitForEndOfFrame();
        var meter = new PerfMeter();
        (Job, ChefStyle, bool) previous = default;
        while (true)
        {
            yield return end;
            var game = GameManager.instance;
            var canvas = GameCanvas.instance;
            var actor = game && game.IsSpawned && game.CurrentGameState.Value == GameState.InGame &&
                game.CurrentGameResult.Value == GameResult.None ? game.GetControlledPlayerController() : null;
            if (!Application.isFocused || !actor || !canvas || canvas.ShowLoadingScreen || canvas.CurrentScreen is not GameScreen)
            {
                meter._start = -1;
                continue;
            }
            bool known = LocalView.TryGetActorFrame(actor, out var frame);
            Job job = known ? frame.Job : actor is RatController ? Job.None : actor is ChefController ? Job.Chef : Job.Ghost;
            var style = known && job == Job.Chef ? frame.Style : ChefStyle.None;
            bool wildcard = known && frame.RotationAt > 0;
            if (previous != (job, style, wildcard))
            {
                previous = (job, style, wildcard);
                meter._start = -1;
            }
            bool scout = job == Job.Scout;
            string sample = meter.Sample(Stopwatch.GetTimestamp(), scout && ScoutVision.Image &&
                ScoutVision.Image.isActiveAndEnabled, scout && ScoutAlert.Lit);
            if (sample != null)
            {
                string role = job == Job.Chef ? $"Chef/{style}" : wildcard ? $"Wildcard/{job}" : job.ToString();
                log.LogInfo($"[RatLab.Perf] v={Panel.Version} host={game.IsHost} map={Map(game)} role={role} {sample}");
            }
        }
    }

    // 仅读本端实际布局。隔断归入餐厅，两种独立挑战合并统计。
    private static string Map(GameManager game)
    {
        if (game.CurrentLevel.Id != LevelId.Restaurant)
            return "other";
        // 目标替换与餐厅改造各自生效。客机也要按实际挑战记录。
        foreach (var info in BepInEx.Bootstrap.Chainloader.PluginInfos.Values)
            if (info?.Instance is IGoalOverride goals && info.Instance && info.Instance.isActiveAndEnabled && goals.Active)
                return "challenge";
        if (RestaurantMap.Current is { } map)
        {
            if (map.ReorderLayout > 0)
                return $"reorder{map.ReorderLayout}";
            if (map.RoomName(Location.BackOffice) != null || map.RoomName(Location.StorageRoom) != null)
                return "annex";
        }
        return "restaurant";
    }
}
#endif
