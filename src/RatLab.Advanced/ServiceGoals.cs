using HarmonyLib;
using RatLab.API;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.Advanced;

// 每局一个实例。只在原版首次检查已揭晓的任务时开始观察对应机关。
[HarmonyPatch]
internal sealed class ServiceGoals : System.IDisposable
{
    private static readonly Vector3[] Hinges = { new(2, 1.45f, -4.6f), new(-2.4f, 1.45f, 3), new(-5.983f, 1.45f, -4.6f) };
    private static ServiceGoals _current;
    private MicrowaveTimerInteractable[] _ovens;
    private ToiletPair _toilets;
    private BigRotatingDoorInteractable[] _doors;
    private PlayerController _ovenActor, _doorActor, _thirdActor;
    private int _pair;
    private bool _paused, _doorsDone;
    private double _remaining;
    private float _nextToiletScan, _nextDoorScan;

    public OvenProgress OvenState { get; private set; }
    public bool OvenRearm { get; private set; }
    public int ToiletState => _toilets?.Status ?? 0;
    public int DoorCount { get; private set; }
    public double DoorUntil { get; private set; }
    public double DoorRemaining => DoorUntil > 0 ? System.Math.Max(0, DoorUntil - Now) : _remaining;
    public bool DoorRearm { get; private set; }

    private static double Now => NetworkManager.Singleton.ServerTime.Time;
    private static bool Restaurant => Round.Active && GameManager.instance.CurrentLevel.Id == LevelId.Restaurant;
    public static bool CanCook() => Restaurant && Ready(OvenPair.Find());
    public static bool CanClog() => Restaurant && ToiletPair.CanOffer();
    public static bool CanUseDoors() => Restaurant && FindDoors() != null;

    // 揭晓时纸团可能已不足，门也可能暂时不可用。只限频重新找场景对象，不延迟已找到的机关判定。
    internal static bool ScanDue(ref float next)
    {
        float now = Time.unscaledTime;
        if (now < next)
            return false;
        next = now + .25f;
        return true;
    }

    private static bool Ready(MicrowaveTimerInteractable[] ovens) => OvenPair.Ready(ovens) &&
        ovens[0].isActiveAndEnabled && ovens[1].isActiveAndEnabled &&
        ovens[0].MicrowaveDoor.isActiveAndEnabled && ovens[1].MicrowaveDoor.isActiveAndEnabled;

    private static bool Ready(BigRotatingDoorInteractable door) =>
        door && door.IsSpawned && door.isActiveAndEnabled && door.SmallOpenAmount > 0 &&
        door.NormalOpenAmount > door.SmallOpenAmount && door.CanBeInteractedBy(null);

    // 厨师推开小缝时 IsOpenVar 仍为真，角度才区分大开与留缝。
    internal static bool Gap(BigRotatingDoorInteractable door) =>
        door.IsOpenVar.Value && System.Math.Abs(door.OpenAmountVar.Value) == door.SmallOpenAmount;

    // 与练习房共用东、北、西三处门轴。不能把洗手间门或地图扩展的门算进去。
    internal static BigRotatingDoorInteractable[] FindDoors()
    {
        var all = Object.FindObjectsByType<BigRotatingDoorInteractable>(FindObjectsSortMode.None);
        var doors = new BigRotatingDoorInteractable[Hinges.Length];
        for (int i = 0; i < doors.Length; i++)
        {
            foreach (var door in all)
            {
                if (!Ready(door) || Vector3.Distance(Hinges[i], door.transform.position) >= .12f)
                    continue;
                doors[i] = door;
                break;
            }
            if (!doors[i])
                return null;
        }
        return doors;
    }

    public bool Tick(GameGoal goal, out PlayerController finishedBy)
    {
        finishedBy = null;
        if (!Restaurant)
            return false;
        _current = this;
        _paused = false;
        switch (goal)
        {
            case ServiceTask.Ovens:
                _ovens ??= OvenPair.Find();
                ReadOvens(null);
                if (OvenState != OvenProgress.Done)
                    return false;
                finishedBy = Current(_ovenActor);
                return true;
            case ServiceTask.Toilets:
                if (_toilets == null && ScanDue(ref _nextToiletScan))
                {
                    _toilets = ToiletPair.Find(requireNearby: false);
                    if (_toilets != null)
                        _toilets.Delivered = Delivered;
                }
                if (_toilets == null || !_toilets.TryTick() || ToiletState != TaskProgress.ToiletsDone)
                    return false;
                finishedBy = Current(_toilets.LastDropper);
                return true;
            case ServiceTask.Candles:
                finishedBy = Current(TableCandles.Last);
                return TableCandles.Done;
            case ServiceTask.Relight:
                finishedBy = Current(Relight.Last);
                return Relight.Done;
            case ServiceTask.Pour:
                return ServicePour.Tick(out finishedBy);
            case ServiceTask.Sinks:
                return ServiceSinks.Tick(out finishedBy);
            case ServiceTask.Heist:
                return ServiceHeist.Tick(out finishedBy);
            case ServiceTask.Doors:
                if (_doors == null && ScanDue(ref _nextDoorScan))
                    _doors = FindDoors();
                if (_doors == null)
                    return false;
                ReadDoors(null);
                if (!_doorsDone)
                    return false;
                finishedBy = Current(_doorActor);
                return true;
            default:
                return false;
        }
    }

    private void Delivered(ClogToiletInteractable bowl) =>
        ServiceAlerts.Report(ServiceTask.Toilets, bowl.IsMaleToilet ? ServiceAlerts.Male : ServiceAlerts.Female,
            bowl.ClogCheckCollider.bounds.center, ToiletState == TaskProgress.ToiletsDone);

    // 原版两种即时交互没有 InteractingPlayer。只有接收端生成的处理器保留发送连接，
    // 房主自己的操作也走这里。等原版写完开关与角度再读，避免发送端和执行端重复计数。
    [HarmonyPostfix, HarmonyPatch(typeof(MicrowaveTimerInteractable), "__rpc_handler_2804497390")]
    private static void Turned(NetworkBehaviour target, __RpcParams rpcParams)
    {
        if (_current?._ovens is not { Length: 2 } ovens || _current._paused || !target.IsServer ||
            (target != ovens[0] && target != ovens[1]) || !Restaurant || _current.OvenState == OvenProgress.Done)
            return;
        var actor = Sender(rpcParams);
        _current.ReadOvens(actor);
        if (actor && _current.OvenState != OvenProgress.Off && OvenPair.Running((MicrowaveTimerInteractable)target))
            ServiceAlerts.Report(ServiceTask.Ovens, target == ovens[0] ? ServiceAlerts.Kitchen : ServiceAlerts.Storage,
                target.transform.position, _current.OvenState == OvenProgress.Done);
    }

    [HarmonyPostfix, HarmonyPatch(typeof(BigRotatingDoorInteractable), "__rpc_handler_1837078540")]
    private static void Pushed(NetworkBehaviour target, __RpcParams rpcParams)
    {
        if (_current?._doors is not { } doors || !target.IsServer ||
            (target != doors[0] && target != doors[1] && target != doors[2]) || !Restaurant)
            return;
        var actor = Sender(rpcParams);
        int before = _current.DoorCount;
        _current.ReadDoors(Gap((BigRotatingDoorInteractable)target) ? actor : null);
        if (!actor || _current._paused || _current._doorsDone || _current.DoorRearm ||
            _current.DoorCount <= before || _current.DoorCount > 2 || !Gap((BigRotatingDoorInteractable)target))
            return;
        string station = target == doors[0] ? ServiceAlerts.East : target == doors[1] ? ServiceAlerts.North : ServiceAlerts.West;
        ServiceAlerts.Report(ServiceTask.Doors, station, target.transform.position, complete: false);
    }

    private static PlayerController Sender(__RpcParams rpcParams)
    {
        var player = Round.ControlledPlayer(rpcParams.Server.Receive.SenderClientId);
        return player is RatController or GhostController ? player : null;
    }

    internal static bool InReach(PlayerController actor, Vector3 point) => actor switch
    {
        RatController rat => RatStatus.CanLocate(rat) && rat.CharacterController &&
            Vector3.Distance(rat.CharacterController.transform.position, point) <= RatStatus.Reach,
        ChefController chef => !Cloak.IsActive(chef) && chef.CameraPositionTransform &&
            Vector3.Distance(chef.CameraPositionTransform.position, point) <= chef.MaxGrabDistance + .2f,
        _ => false
    };

    // 吹烛、酒头、喝酒和水龙头的原生请求只带一个角色引用。继续执行原版时由调用者恢复读取位置。
    internal static bool ReadAndMatchActor(FastBufferReader reader, PlayerController actor)
    {
        try
        {
            reader.ReadValueSafe(out NetworkBehaviourReference body);
            return reader.Position == reader.Length && body.Equals(new NetworkBehaviourReference(actor));
        }
        catch (System.OverflowException)
        {
            return false;
        }
    }

    // 保留队伍已完成的结果。离场、换身体后不把个人分数给其他人。
    internal static PlayerController Current(PlayerController actor) =>
        actor && Round.ControlledPlayer(actor.OwnerClientId) == actor ? actor : null;

    private void ReadOvens(PlayerController actor)
    {
        if (OvenState == OvenProgress.Done)
            return;
        if (!Ready(_ovens))
        {
            OvenRearm = false;
            OvenState = OvenProgress.Off;
            return;
        }
        bool kitchen = OvenPair.Running(_ovens[0]);
        bool storage = OvenPair.Running(_ovens[1]);
        OvenRearm = kitchen && storage && !actor;
        if (kitchen && storage && actor)
        {
            OvenState = OvenProgress.Done;
            _ovenActor = actor;
        }
        else
        {
            OvenState = kitchen && !storage ? OvenProgress.Kitchen :
                storage && !kitchen ? OvenProgress.Storage : OvenProgress.Idle;
        }
    }

    internal static int ReadGaps(BigRotatingDoorInteractable[] doors, out int mask)
    {
        mask = 0;
        int gaps = 0;
        for (int i = 0; i < doors.Length; i++)
        {
            var door = doors[i];
            if (!Ready(door))
                return -1;
            if (Gap(door))
            {
                gaps++;
                mask |= 1 << i;
            }
        }
        return gaps;
    }

    private void ReadDoors(PlayerController actor)
    {
        if (_doorsDone)
            return;
        int gaps = ReadGaps(_doors, out int mask);
        if (gaps < 0)
        {
            DoorCount = 0;
            CancelHold();
            return;
        }
        double now = Now;
        // 在判断截止时刻之前检查原来那两扇门。第三扇门不能接续已经中断的时间。
        if (_pair != 0 && (mask & _pair) != _pair)
        {
            // 三扇变两扇时，应记开第三扇的鼠，不能把分给刚关门的人。
            actor = _thirdActor;
            CancelHold();
        }
        if (gaps == 3 && DoorCount == 2 && _pair != 0)
            _thirdActor = _paused ? null : actor;
        else if (gaps < 3)
            _thirdActor = null;
        DoorCount = gaps;
        if (gaps < 2)
            CancelHold();
        else if (DoorUntil > 0 && now >= DoorUntil)
            _doorsDone = true;
        else if (!_paused && _remaining > 0)
        {
            DoorUntil = now + _remaining;
            _remaining = 0;
        }
        else if (DoorUntil == 0 && _remaining == 0 && !DoorRearm)
        {
            // 揭晓时或锁定期间已有两条缝，先降到不足两条再由鼠补足。
            DoorRearm = _paused || !actor || gaps != 2;
            if (!DoorRearm)
            {
                _pair = mask;
                _doorActor = actor;
                DoorUntil = now + TaskProgress.DoorSeconds;
            }
        }
    }

    private void CancelHold()
    {
        DoorRearm = false;
        _pair = 0;
        DoorUntil = _remaining = 0;
        _doorActor = _thirdActor = null;
    }

    // 锁期不累计时间。原来两扇门中有任何一扇不再留缝，就丢弃锁前进度。
    public void Pause()
    {
        _paused = true;
        ServicePour.Pause();
        ServiceSinks.Pause();
        if (DoorUntil > 0 && !_doorsDone)
        {
            _remaining = DoorRemaining;
            _doorsDone = _remaining == 0;
            DoorUntil = 0;
        }
    }

    public void Dispose()
    {
        if (ReferenceEquals(_current, this))
            _current = null;
    }
}
