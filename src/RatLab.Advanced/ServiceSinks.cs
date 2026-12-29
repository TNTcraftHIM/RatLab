using System.Collections.Generic;
using System.Reflection.Emit;
using HarmonyLib;
using RatLab.API;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.Advanced;

// 保留原生龙头、音效和开阀警报。原版水位同步两边同时放水的累计整秒数。
[HarmonyPatch]
internal static class ServiceSinks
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

    private static bool Selected
    {
        get
        {
            var game = GameManager.instance;
            return game && !game.InTestModeVar.Value && game.ChosenGoals != null && game.ChosenGoalsContains(Goal) &&
                !game.ChosenGoalsContains(GameGoal.OverflowSinkKitchen) && !game.ChosenGoalsContains(GameGoal.OverflowSinkToilet);
        }
    }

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

    private static Station Find(OpenFaucetInteractable tap) =>
        tap == _kitchen.Tap ? _kitchen : tap == _restroom.Tap ? _restroom : null;

    // 只绕开原生单侧累计。水面、出水动画和循环音效都在同一个 Update 中，仍要在房主端播放。
    [HarmonyTranspiler, HarmonyPatch(typeof(SinkOverflow), nameof(SinkOverflow.Update))]
    private static IEnumerable<CodeInstruction> Fill(IEnumerable<CodeInstruction> instructions) =>
        Transpilers.MethodReplacer(instructions, AccessTools.PropertyGetter(typeof(NetworkBehaviour), nameof(NetworkBehaviour.IsOwner)),
            AccessTools.Method(typeof(ServiceSinks), nameof(StockFill)));

    private static bool StockFill(NetworkBehaviour sink) =>
        sink.IsOwner && (_hold == null || sink != _kitchen.Sink && sink != _restroom.Sink);

    // 原版水槽一旦满了便允许任意角色开关。两边放水始终只允许鼠开，厨师能关。
    [HarmonyPrefix, HarmonyPatch(typeof(OpenFaucetInteractable), nameof(OpenFaucetInteractable.CanBeInteractedBy))]
    private static bool Offer(OpenFaucetInteractable __instance, PlayerController po, ref bool __result)
    {
        if (!Selected)
            return true;
        __result = Visible && Find(__instance) is Station station &&
            (po is RatController || po is ChefController && station.Open);
        return false;
    }

    // 先核对真实发送者和手柄，再让原版执行一次。关阀前先结算已经走满的时间。
    [HarmonyPrefix, HarmonyPatch(typeof(OpenFaucetInteractable), "__rpc_handler_1907421309")]
    private static bool BeforeToggle(NetworkBehaviour target, FastBufferReader reader, __RpcParams rpcParams,
        out (Station Station, PlayerController Actor, bool Open) __state)
    {
        __state = default;
        if (!Selected)
            return true;
        if (!Plugin.Active || _hold == null || !target.IsServer || GoalLock.Until > 0 || !Visible ||
            target is not OpenFaucetInteractable tap || Find(tap) is not Station station)
            return false;
        var actor = Round.ControlledPlayer(rpcParams.Server.Receive.SenderClientId);
        int position = reader.Position;
        if ((!station.Open && actor is not RatController) || !ServiceGoals.InReach(actor, station.Hit.bounds.center) ||
            !ServiceGoals.ReadAndMatchActor(reader, actor))
            return false;
        _hold.Observe(Now, BothOpen);
        if (_hold.Done)
            return false;
        reader.Seek(position);
        __state = (station, actor, station.Open);
        return true;
    }

    // 同一帧关了又开也须更新完成者，不能只在下一帧轮询两个开关。
    [HarmonyPostfix, HarmonyPatch(typeof(OpenFaucetInteractable), "__rpc_handler_1907421309")]
    private static void AfterToggle((Station Station, PlayerController Actor, bool Open) __state)
    {
        var (station, actor, before) = __state;
        if (station == null || _hold == null || !station.Current || station.Open == before)
            return;
        bool both = BothOpen;
        _last = both ? actor as RatController : null;
        _hold.Observe(Now, both, _last);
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
        // 主线划掉后不再提供交互，收掉两处水流及循环音效。
        if (_kitchen.Sink && _kitchen.Sink.IsSpawned)
            _kitchen.Sink.IsOpenVar.Value = false;
        if (_restroom.Sink && _restroom.Sink.IsSpawned)
            _restroom.Sink.IsOpenVar.Value = false;
        return true;
    }

    internal static void Reset()
    {
        _kitchen = _restroom = null;
        _hold = null;
        _last = null;
        _nextScan = 0;
    }
}
