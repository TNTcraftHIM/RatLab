using RatLab.API;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.Advanced;

// 保留原生龙头、音效和开阀警报。原版水位同步两边同时放水的累计整秒数。
internal static partial class ServiceSinks
{
    private const GameGoal Goal = ServiceTask.Sinks;
    private static Station _kitchen, _restroom;
    private static FaucetHold _hold;
    private static RatController _last;
    private static float _nextScan;
    private static double Now => NetworkManager.Singleton.ServerTime.Time;

    private sealed class Station
    {
        internal readonly SinkOverflow Sink;
        internal readonly OpenFaucetInteractable Tap;
        internal readonly Collider Hit;
        private readonly ulong _sinkId, _tapId;

        internal Station(SinkOverflow sink, OpenFaucetInteractable tap)
        {
            Sink = sink;
            Tap = tap;
            Hit = tap.GetComponent<Collider>();
            _sinkId = sink.NetworkObjectId;
            _tapId = tap.NetworkObjectId;
        }

        internal bool Current => Sink && Sink.IsSpawned && Sink.isActiveAndEnabled && Sink.NetworkObjectId == _sinkId &&
            Tap && Tap.IsSpawned && Tap.isActiveAndEnabled && Tap.NetworkObjectId == _tapId &&
            Hit && Hit.enabled && Hit.gameObject.activeInHierarchy;
        internal bool Open => Sink.IsOpenVar.Value;
    }

    // 原版在 InitializeWorld 之后才给 game.RatCage 赋值。此处读刚抽好的笼位。
    internal static bool TryPrepare(GameManager game)
    {
        if (!Round.Active || game.InTestModeVar.Value || game.CurrentLevel.Id != LevelId.Restaurant ||
            game.ChosenGoals.Count <= game.GoalCountVar.Value || game.ChosenGoalsContains(GameGoal.OverflowSinkKitchen) ||
            game.ChosenGoalsContains(GameGoal.OverflowSinkToilet) || game.ChosenGoalsContains(GameGoal.ClogToiletMale) ||
            game.ChosenGoalsContains(GameGoal.ClogToiletFemale) || game.ChosenGoalsContains(ServiceTask.Toilets) ||
            game.ChosenGoalsContains(GameGoal.SleepingPill))
            return false;
        if (game.ChosenGoalsContains(GameGoal.GasLeak))
        {
            var cage = Object.FindAnyObjectByType<TrapRatInteractable>();
            if (!cage || cage.LocationVar.Value is Location.None or Location.Kitchen)
                return false;
        }
        if (!Scan(true))
            return false;
        _hold = new FaucetHold();
        return true;
    }

    private static bool Scan(bool host)
    {
        var sinks = Object.FindObjectsByType<SinkOverflow>(FindObjectsSortMode.None);
        if (sinks.Length != 2)
            return false;
        Station kitchen = null, restroom = null;
        foreach (var sink in sinks)
        {
            if (!sink || !sink.IsSpawned || !sink.isActiveAndEnabled ||
                host && (!sink.IsOwner || sink.IsOpenVar.Value || sink.IsOverflownVar.Value || sink.FillAmountVar.Value != 0))
                return false;
            var taps = sink.GetComponentsInChildren<OpenFaucetInteractable>();
            if (taps.Length != 1 || !taps[0] || taps[0].GetComponentInParent<SinkOverflow>() != sink)
                return false;
            var station = new Station(sink, taps[0]);
            if (!station.Current)
                return false;
            if (sink.Location == Location.Kitchen)
                kitchen = station;
            if (sink.Location == Location.RestRoom)
                restroom = station;
        }
        if (kitchen == null || restroom == null || kitchen.Tap == restroom.Tap)
            return false;
        _kitchen = kitchen;
        _restroom = restroom;
        return true;
    }

    private static bool Selected => ServiceTask.Selected(Goal, GameGoal.OverflowSinkKitchen, GameGoal.OverflowSinkToilet);

    private static bool Ready => _kitchen != null && _kitchen.Current && _restroom.Current;
    private static bool Visible => ServiceTask.Revealed(Goal) &&
        (Ready || (!Round.Active && ServiceGoals.ScanDue(ref _nextScan) && Scan(false)));
    private static bool BothOpen => Ready && _kitchen.Open && _restroom.Open;
    internal static int Status => Visible ? ((int)(_kitchen.Sink.FillAmountVar.Value * FaucetHold.Seconds) << 2) |
        (_kitchen.Open ? 1 : 0) | (_restroom.Open ? 2 : 0) : 0;

    internal static Component Nearest(Vector3 origin)
    {
        if (!Visible || _kitchen.Sink.FillAmountVar.Value >= 1)
            return null;
        if (_kitchen.Open)
            return _restroom.Open ? null : _restroom.Tap;
        if (_restroom.Open)
            return _kitchen.Tap;
        return (_kitchen.Hit.bounds.center - origin).sqrMagnitude <= (_restroom.Hit.bounds.center - origin).sqrMagnitude
            ? _kitchen.Tap : _restroom.Tap;
    }

    internal static void Pause() => _hold?.Pause(Now, GoalLock.Until, BothOpen);

    internal static bool Tick(out PlayerController actor)
    {
        actor = null;
        if (_hold == null)
            return false;
        // 同一对机关暂时失效时不累计，恢复时只续接房主此前确认的双开。
        if (Ready && !BothOpen && !_hold.Done)
            _last = null;
        _hold.Observe(Now, BothOpen, _last is not null);
        if (Ready)
        {
            float level = (int)_hold.Elapsed / (float)FaucetHold.Seconds;
            if (_kitchen.Sink.FillAmountVar.Value != level)
            {
                _kitchen.Sink.FillAmountVar.Value = level;
                _restroom.Sink.FillAmountVar.Value = level;
            }
        }
        if (!_hold.Done)
            return false;
        actor = ServiceGoals.Current(_last);
        StopWater();
        return true;
    }

    // 自然完成和世界牌共用。完成后不再是明牌，逐侧检查原件，缺一侧也能关另一侧。
    internal static void StopWater()
    {
        if (_hold == null || !Round.Active || !Selected)
            return;
        Close(_kitchen);
        Close(_restroom);

        static void Close(Station station)
        {
            if (station != null && station.Current && station.Sink.IsOwner && station.Open)
                station.Sink.IsOpenVar.Value = false;
        }
    }

    internal static void Reset()
    {
        _kitchen = _restroom = null;
        _hold = null;
        _last = null;
        _nextScan = 0;
    }
}
