using RatLab.API;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.Advanced;

// 吧台的三只把手共用一杯。原生开关仍负责酒流和动画，杯量只由房主按服务器时钟累计。
internal static partial class ServicePour
{
    private const GameGoal Goal = ServiceTask.Pour;
    private static BeerTapGoal _bar;
    private static Station[] _stations;
    private static float _nextScan;
    private static MeteredPour _cup;
    private static RatController _last;
    private static long _unlock;
    private static bool _writing, _rearm;

    // 同一个网络物件下可能有多个交互组件，不能只按网络编号区分三个把手。
    private sealed partial class Station
    {
        internal readonly BeerTapInteractable Tap;
        internal readonly AlcoholInteractable Stream;
        private readonly ulong _tapId, _streamId;

        internal Station(BeerTapInteractable tap, AlcoholInteractable stream)
        {
            Tap = tap;
            Stream = stream;
            _tapId = tap.NetworkObjectId;
            _streamId = stream.NetworkObjectId;
        }

        internal bool Current => Tap && Tap.isActiveAndEnabled && Tap.IsSpawned && Tap.NetworkObjectId == _tapId &&
            Stream && Stream.isActiveAndEnabled && Stream.IsSpawned && Stream.NetworkObjectId == _streamId;
    }

    private static bool Selected => ServiceTask.Selected(Goal, GameGoal.EmptyBeerTaps);

    internal static bool Owns(BeerTapGoal bar) => _cup != null && bar == _bar && Plugin.Active && Selected;

    private static bool Scan(bool host)
    {
        var bars = Object.FindObjectsByType<BeerTapGoal>(FindObjectsSortMode.None);
        if (bars.Length != 1 || !bars[0] || !bars[0].isActiveAndEnabled || !bars[0].IsSpawned || bars[0].IsCompleted)
            return false;
        var taps = bars[0].GetComponentsInChildren<BeerTapInteractable>();
        if (taps.Length != 3)
            return false;
        var stations = new Station[taps.Length];
        for (int i = 0; i < taps.Length; i++)
        {
            var tap = taps[i];
            if (!tap || !tap.IsSpawned || !tap.isActiveAndEnabled || (host && tap.IsOpenVar.Value))
                return false;
            var stream = tap.GetComponentInChildren<AlcoholInteractable>();
            if (!stream || !stream.IsSpawned || !stream.isActiveAndEnabled)
                return false;
            stations[i] = new Station(tap, stream);
            for (int j = 0; j < i; j++)
                if (tap == stations[j].Tap || stream == stations[j].Stream)
                    return false;
        }
        _bar = bars[0];
        _stations = stations;
        return true;
    }

    internal static bool TryPrepare(GameManager game)
    {
        if (!Round.Active || game.InTestModeVar.Value || game.CurrentLevel.Id != LevelId.Restaurant ||
            game.ChosenGoalsContains(GameGoal.EmptyBeerTaps) || !Scan(true))
            return false;
        _cup = new MeteredPour();
        return _cup.Reveal(Now, 0);
    }

    private static bool Visible => Selected && ServiceTask.Revealed(Goal) &&
        (_stations != null || (!Round.Active && ServiceGoals.ScanDue(ref _nextScan) && Scan(false)));

    internal static int OpenCount
    {
        get
        {
            if (!Visible)
                return 0;
            int count = 0;
            foreach (var station in _stations)
                if (station.Current && station.Tap.IsOpenVar.Value)
                    count++;
            return count;
        }
    }

    internal static Component Nearest(Vector3 origin)
    {
        if (!Visible || ServiceTask.Status(Goal) == MeteredPour.Complete)
            return null;
        bool closing = OpenCount > 0;
        float best = float.PositiveInfinity;
        BeerTapInteractable nearest = null;
        foreach (var station in _stations)
        {
            if (!station.Current || closing != station.Tap.IsOpenVar.Value)
                continue;
            float distance = (station.Tap.transform.position - origin).sqrMagnitude;
            if (distance < best)
            {
                best = distance;
                nearest = station.Tap;
            }
        }
        return nearest;
    }

    internal static int Status => _rearm ? MeteredPour.OverflowCode : _cup?.Status ?? 0;
    private static long Now => (long)System.Math.Round(NetworkManager.Singleton.ServerTime.Time * 1000);

    // 即便两帧跨过解锁点，也从真正的截止时刻接续锁前的流量或保留期。
    internal static void Pause()
    {
        if (_cup == null || _cup.Done || GoalLock.Until <= 0)
            return;
        long now = Now;
        Resume(now);
        if (!_cup.Locked && _cup.SetLock(now, true))
            _unlock = (long)System.Math.Round(GoalLock.Until * 1000);
    }

    private static void Resume(long now)
    {
        if (_cup.Locked && now >= _unlock)
            _cup.SetLock(_unlock, false);
    }

    private static bool Advance(long now)
    {
        Resume(now);
        if (!_cup.Advance(now))
            return false;
        int mask = 0;
        for (int i = 0; i < _stations.Length; i++)
        {
            var station = _stations[i];
            if (!station.Current)
                return false;
            if (station.Tap.IsOpenVar.Value)
                mask |= 1 << i;
        }
        // 揭晓时已有开阀或出现未经确认的变化，不能据此交单。全关后从空杯开始。
        if (mask != _cup.Taps || _rearm)
        {
            _rearm = mask != 0;
            if (!_rearm)
            {
                _cup = new MeteredPour();
                _cup.Reveal(now, 0);
            }
        }
        return true;
    }

    internal static bool Tick(out PlayerController finishedBy)
    {
        finishedBy = null;
        if (_cup == null || _writing)
            return false;
        if (!_cup.Done)
        {
            Advance(Now);
            return false;
        }
        if (_last && _last.IsSpawned && _last.NetworkObjectId == _cup.Winner)
            finishedBy = ServiceGoals.Current(_last);
        return true;
    }

    internal static void Reset()
    {
        _bar = null;
        _stations = null;
        _cup = null;
        _last = null;
        _unlock = 0;
        _nextScan = 0;
        _writing = _rearm = false;
    }
}
