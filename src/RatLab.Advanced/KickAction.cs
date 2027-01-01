#if !RATLAB_PRACTICE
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
        if (Station(aimed, out ulong station) && station == target)
            CounterKick.TryKick(aimed, previous);
    }
}
#endif
