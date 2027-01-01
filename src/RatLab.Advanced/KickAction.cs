#if !RATLAB_PRACTICE || RATLAB_TEST_ROOM
using RatLab.API;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.Advanced;

// 厨师本人读完条只发一次。房主用本局该任务已成功的次数识别过期或重复的请求。
internal static class KickAction
{
    internal const float Duration = 1f;

    internal static bool Eligible(ChefController chef) =>
        Plugin.TaskKickEnabled && chef && chef.IsSpawned && !chef.IsBotVar.Value &&
        chef.ControllingClientIdVar.Value == chef.OwnerClientId && chef.CameraPositionTransform &&
        chef.CharacterController && chef.CharacterController.enabled && (!chef.IsOwner || chef.CanControlCharacter()) &&
        (Round.SituationOf(chef) & (Situation.Busy | Situation.Carrying | Situation.Away)) == 0 &&
        !ChefStun.Active(chef) && !Duel.Stunned(chef) && !Duel.Contains(chef) && !Gamble.Contains(chef) &&
        !(chef.IsServer ? Cloak.IsActive(chef) : LocalView.Cloaked(chef));

    internal static void Finish(ChefController chef, Component target)
    {
        if (!Eligible(chef) || !chef.IsOwner || !Station(target, out ulong id) ||
            !CounterKick.CanKick(target, out byte previous))
            return;
        Session.RequestKick(previous, id, chef.CameraPositionTransform.forward);
    }

    // 唯一的纸架是本地组件。其他机关用网络编号加一，仍须射线命中对应实体。
    private static bool Station(Component target, out ulong id)
    {
        id = 0;
        if (!target)
            return false;
        if (target is PaperDispenser)
            return true;
        if (target is not NetworkBehaviour station || !station.IsSpawned || station.NetworkObjectId == ulong.MaxValue)
            return false;
        id = station.NetworkObjectId + 1;
        return true;
    }

    internal static void Receive(ulong sender, byte previous, ulong target, Vector3 direction)
    {
        if (!Plugin.Active || Round.ControlledPlayer(sender) is not ChefController chef || !Eligible(chef))
            return;

        var eye = chef.CameraPositionTransform;
        if (!DuelAim.ValidView(chef.CharacterController, eye, eye.position, direction, 1f))
            return;
        var aimed = CounterKick.Aim(chef, direction);
        if (Station(aimed, out ulong station) && station == target && CounterKick.TryKick(aimed, previous))
            Session.SabotageSound(station);
    }
}

// 各端在自己的机关位置播放原版开关声，沿用游戏的距离衰减和遮挡。
internal static class KickSound
{
    internal static void Play(ulong target)
    {
        var station = Resolve(target);
        if (!station)
            return;
        var sound = FMODUnity.RuntimeManager.PathToEventReference("event:/Interactions/LightSwitch/LightSwitch_Off");
        if (!sound.IsNull)
            sound.Play(station.transform.position);
    }

    private static Component Resolve(ulong target)
    {
        if (target == 0)
            return PaperTask.Nearest();
        var net = NetworkManager.Singleton;
        if (!net || !net.SpawnManager.SpawnedObjects.TryGetValue(target - 1, out var obj) || !obj)
            return null;
        NetworkBehaviour station = obj.GetComponentInChildren<BellInteractable>();
        if (!station)
            station = obj.GetComponentInChildren<Computer>();
        return station && station.IsSpawned && station.NetworkObjectId == target - 1 ? station : null;
    }
}
#endif
