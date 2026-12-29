using HarmonyLib;
using RatLab.API;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.Advanced;

// 吧台的三只把手共用一杯。原生开关仍负责酒流和动画，杯量只由房主按服务器时钟累计。
[HarmonyPatch]
internal static class ServicePour
{
    private const GameGoal Goal = ServiceTask.Pour;
    private static readonly TextTable Copy = new(typeof(ServicePour), "pour");
    private static BeerTapGoal _bar;
    private static Station[] _stations;
    private static float _nextScan;
    private static MeteredPour _cup;
    private static RatController _last;
    private static long _unlock;
    private static bool _writing, _rearm;

    // 同一个网络物件下可能有多个交互组件，不能只按网络编号区分三个把手。
    private sealed class Station
    {
        internal readonly BeerTapInteractable Tap;
        internal readonly AlcoholInteractable Stream;
        internal RatController Opener;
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

    private static bool Selected
    {
        get
        {
            var game = GameManager.instance;
            return game && !game.InTestModeVar.Value && game.ChosenGoals != null &&
                game.ChosenGoalsContains(Goal) && !game.ChosenGoalsContains(GameGoal.EmptyBeerTaps);
        }
    }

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

    private static int Index(Interactable target)
    {
        for (int i = 0; i < _stations.Length; i++)
        {
            var station = _stations[i];
            if ((target == station.Tap || target == station.Stream) && station.Current)
                return i;
        }
        return -1;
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

    [HarmonyPrefix, HarmonyPatch(typeof(BeerTapInteractable), nameof(BeerTapInteractable.CanBeInteractedBy))]
    private static bool Offer(BeerTapInteractable __instance, PlayerController po, ref bool __result)
    {
        if (!Selected)
            return true;
        __result = Visible && Index(__instance) >= 0 &&
            (__instance.IsOpenVar.Value ? po is RatController or ChefController :
                po is RatController && ServiceTask.Status(Goal) < MeteredPour.OverflowCode);
        return false;
    }

    private static bool Reach(PlayerController actor, Interactable target) => actor switch
    {
        RatController rat => RatStatus.CanLocate(rat) && rat.CharacterController &&
            Vector3.Distance(rat.CharacterController.transform.position, target.transform.position) <= RatStatus.Reach,
        ChefController chef => !Cloak.IsActive(chef) && chef.CameraPositionTransform &&
            Vector3.Distance(chef.CameraPositionTransform.position, target.transform.position) <= chef.MaxGrabDistance + .2f,
        _ => false
    };

    // 原生开关 RPC 还会无条件重写放空酒桶的完成者。只在本卡独占把手时复用原开关、警报和音效。
    [HarmonyPrefix, HarmonyPatch(typeof(BeerTapInteractable), "__rpc_handler_3004362759")]
    private static bool Toggle(NetworkBehaviour target, FastBufferReader reader, __RpcParams rpcParams)
    {
        if (!Selected)
            return true;
        if (!Plugin.Active || _writing || _cup == null || _cup.Done || target is not BeerTapInteractable tap ||
            !tap.IsServer || GoalLock.Until > 0 || !Visible)
            return false;
        int index = Index(tap);
        var actor = Round.ControlledPlayer(rpcParams.Server.Receive.SenderClientId);
        bool open = !tap.IsOpenVar.Value;
        if (index < 0 || (open && actor is not RatController) || !Reach(actor, tap) ||
            !ServiceGoals.ReadAndMatchActor(reader, actor))
            return false;
        long now = Now;
        if (!Advance(now) || _cup.Locked || (open && (_rearm || _cup.Overflow)))
            return false;
        _writing = true;
        try
        {
            tap.IsOpenVar.Value = open;
            if (tap.IsOpenVar.Value != open)
                return false;
            var rat = actor as RatController;
            if (_rearm)
                Advance(now);
            else if (_cup.ConfirmTap(now, index, open, rat?.NetworkObjectId))
            {
                if (open)
                    _stations[index].Opener = rat;
                else if (_cup.Done)
                    _last = rat ? rat : _stations[index].Opener;
            }
            if (open)
                GameManager.instance.ShowAlertWithIdClientRpc(tap.transform.position, new FixedString64Bytes("beer_tap"));
            tap.PlaySoundClientRpc(open);
        }
        finally
        {
            _writing = false;
        }
        return false;
    }

    // 一次原生接收对应一次醉意变化。关阀、锁定或酒洼不影响原版喝酒，只是不从杯里扣量。
    [HarmonyPrefix, HarmonyPatch(typeof(AlcoholInteractable), "__rpc_handler_1264822390")]
    private static bool BeforeSip(NetworkBehaviour target, FastBufferReader reader, __RpcParams rpcParams,
        out (RatController Rat, int Index, float Before) __state)
    {
        __state = default;
        if (_cup == null || _cup.Done || !Plugin.Active || _writing || !target.IsServer ||
            target is not AlcoholInteractable stream || GoalLock.Until > 0 || !Visible)
            return true;
        int index = Index(stream);
        if (index < 0 || !_stations[index].Tap.IsOpenVar.Value)
            return true;
        var rat = Round.ControlledPlayer(rpcParams.Server.Receive.SenderClientId) as RatController;
        int position = reader.Position;
        if (!rat || !Reach(rat, stream) || !ServiceGoals.ReadAndMatchActor(reader, rat))
            return false;
        reader.Seek(position);
        __state = (rat, index, rat.DrunkAmountVar.Value);
        return true;
    }

    [HarmonyPostfix, HarmonyPatch(typeof(AlcoholInteractable), "__rpc_handler_1264822390")]
    private static void AfterSip((RatController Rat, int Index, float Before) __state)
    {
        var (rat, index, before) = __state;
        if (!rat || !Plugin.Active || _cup == null || GoalLock.Until > 0)
            return;
        long now = Now;
        if (Advance(now) && !_rearm)
            _cup.ConfirmSip(now, index, before, rat.DrunkAmountVar.Value);
    }

    [HarmonyPostfix, HarmonyPatch(typeof(BeerTapInteractable), nameof(BeerTapInteractable.GetText))]
    private static void TapHint(BeerTapInteractable __instance, PlayerController po, ref string __result)
    {
        if (!Visible || Index(__instance) < 0)
            return;
        int marks = ServiceTask.Status(Goal);
        if (marks == MeteredPour.Complete)
            return;
        string key = !__instance.IsOpenVar.Value ? "open" :
            marks < MeteredPour.MinMarks ? "close" :
            marks <= MeteredPour.MaxMarks ? po is ChefController ? "help" : "serve" :
            po is ChefController ? "waste" : marks == MeteredPour.OverflowCode ? "retry" :
            po is RatController rat && rat.DrunkAmountVar.Value >= 1 ? "reset" : "save";
        __result = Copy.Format(key, marks, MeteredPour.MinMarks, MeteredPour.MaxMarks);
    }

    [HarmonyPostfix, HarmonyPatch(typeof(AlcoholInteractable), nameof(AlcoholInteractable.GetText))]
    private static void SipHint(AlcoholInteractable __instance, PlayerController po, ref string __result)
    {
        if (po is not RatController rat || !Visible || GoalLock.Remaining > 0)
            return;
        int index = Index(__instance);
        if (index < 0 || !_stations[index].Tap.IsOpenVar.Value)
            return;
        int marks = ServiceTask.Status(Goal);
        if (marks is >= MeteredPour.MinMarks and <= MeteredPour.MaxMarks)
            __result = Copy.Format("aim", marks);
        else if (marks > MeteredPour.MaxMarks && marks < MeteredPour.OverflowCode)
            __result = Copy.Format(rat.DrunkAmountVar.Value >= 1 ? "full" : "drink", marks, MeteredPour.SipMarks);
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
