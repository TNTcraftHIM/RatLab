using HarmonyLib;
using Unity.Netcode;

namespace RatLab.Advanced;

internal sealed partial class ServiceGoals
{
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
}
