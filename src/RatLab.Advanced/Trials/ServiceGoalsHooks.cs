using HarmonyLib;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.Advanced;

internal sealed partial class ServiceGoals
{
    private static readonly Vector3[] Hinges = { new(2, 1.45f, -4.6f), new(-2.4f, 1.45f, 3), new(-5.983f, 1.45f, -4.6f) };
    private BigRotatingDoorInteractable[] _doors;
    private PlayerController _doorActor, _thirdActor;
    private int _pair;
    private bool _doorsDone;
    private double _remaining;
    private float _nextDoorScan;

    public int DoorCount { get; private set; }
    public double DoorUntil { get; private set; }
    public double DoorRemaining => DoorUntil > 0 ? System.Math.Max(0, DoorUntil - Now) : _remaining;
    public bool DoorRearm { get; private set; }

    private static double Now => NetworkManager.Singleton.ServerTime.Time;
    public static bool CanUseDoors() => Restaurant && FindDoors() != null;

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

    partial void TickTrial(GameGoal goal, ref PlayerController finishedBy, ref bool done)
    {
        switch (goal)
        {
            case ServiceTask.Candles:
                finishedBy = Current(TableCandles.Last);
                done = TableCandles.Done;
                break;
            case ServiceTask.Pour:
                done = ServicePour.Tick(out finishedBy);
                break;
            case ServiceTask.Sinks:
                done = ServiceSinks.Tick(out finishedBy);
                break;
            case ServiceTask.Doors:
                if (_doors == null && ScanDue(ref _nextDoorScan))
                    _doors = FindDoors();
                if (_doors == null)
                    return;
                ReadDoors(null);
                if (!_doorsDone)
                    return;
                finishedBy = Current(_doorActor);
                done = true;
                break;
        }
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
    partial void PauseTrials()
    {
        ServicePour.Pause();
        ServiceSinks.Pause();
        if (DoorUntil > 0 && !_doorsDone)
        {
            _remaining = DoorRemaining;
            _doorsDone = _remaining == 0;
            DoorUntil = 0;
        }
    }
}
