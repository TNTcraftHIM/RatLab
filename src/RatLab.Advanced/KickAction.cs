#if !RATLAB_PRACTICE
using System.Collections.Generic;
using RatLab.API;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.Advanced;

// 按键由厨师本人读取。房主只认同一条连接、同一具身体对同一机关的完整读条。
internal static class KickAction
{
    internal const float Duration = 1f;
    private const byte Start = 1, Stop = 2, Complete = 3;
    private static readonly Dictionary<ulong, (uint Epoch, object Client, ChefController Chef, ulong Actor,
        Component Target, ulong Station, double At)> Holds = new();

    internal static bool Eligible(ChefController chef) =>
        Plugin.TaskKickEnabled && chef && chef.IsSpawned && !chef.IsBotVar.Value &&
        chef.ControllingClientIdVar.Value == chef.OwnerClientId && chef.CameraPositionTransform &&
        chef.CharacterController && chef.CharacterController.enabled && (!chef.IsOwner || chef.CanControlCharacter()) &&
        (Round.SituationOf(chef) & (Situation.Busy | Situation.Carrying | Situation.Away)) == 0 &&
        !ChefStun.Active(chef) && !Duel.Stunned(chef) && !Duel.Contains(chef) && !Gamble.Contains(chef) &&
        !(chef.IsServer ? Cloak.IsActive(chef) : LocalView.Cloaked(chef));

    internal static void Begin(ChefController chef, Component target) => Request(chef, target, Start);
    internal static void Finish(ChefController chef, Component target) => Request(chef, target, Complete);

    internal static void Cancel(ChefController chef)
    {
        if (chef && chef.IsOwner)
            Session.RequestKick(Stop, 0, default);
    }

    private static void Request(ChefController chef, Component target, byte action)
    {
        if (!Eligible(chef) || !chef.IsOwner || !Station(target, out ulong id))
        {
            Cancel(chef);
            return;
        }
        Session.RequestKick(action, id, chef.CameraPositionTransform.forward);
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

    internal static void Receive(ulong sender, byte action, ulong target, Vector3 direction)
    {
        // 松手、重按和提前完成都会终止上一次读条。机关回调即使重入也不能再踹一次。
        bool held = Holds.TryGetValue(sender, out var start);
        Holds.Remove(sender);
        if (action == Stop || (action == Complete && !held) || !Plugin.Active ||
            Round.ControlledPlayer(sender) is not ChefController chef || !Eligible(chef) ||
            !chef.NetworkManager.ConnectedClients.TryGetValue(sender, out var client))
            return;
        double now = chef.NetworkManager.ServerTime.Time;
        if (action == Complete && (start.Epoch != Session.Epoch || !ReferenceEquals(start.Client, client) ||
            start.Chef != chef || start.Actor != chef.NetworkObjectId || start.Station != target ||
            !(now >= start.At + Duration)))
            return;

        var eye = chef.CameraPositionTransform;
        if (!DuelAim.ValidView(chef.CharacterController, eye, eye.position, direction, 1f))
            return;
        var aimed = CounterKick.Aim(chef, direction);
        if (!Station(aimed, out ulong station) || station != target)
            return;
        if (action == Start && CounterKick.CanKick(aimed))
            Holds[sender] = (Session.Epoch, client, chef, chef.NetworkObjectId, aimed, station, now);
        else if (action == Complete && aimed == start.Target)
            CounterKick.TryKick(aimed);
    }

    internal static void Reset() => Holds.Clear();
}
#endif
