#if !RATLAB_PRACTICE
using System.Collections.Generic;
using RatLab.API;
using UnityEngine;

namespace RatLab.Advanced;

internal static class CageSlip
{
    // 房主试玩决定。一直按住时每满五秒再试一次。
    internal const float Seconds = 5f;
    private static readonly List<Hold> Holds = new();

    internal static bool CanHold(RatController rat)
    {
        if (!Session.Roles || !rat || !rat.IsSpawned || rat.ControllingClientIdVar.Value != rat.OwnerClientId)
            return false;
        var cage = GameManager.instance.RatCage;
        var door = cage && cage.IsSpawned && cage.isActiveAndEnabled ? cage.CageDoorInteractable : null;
        return door && door.IsSpawned && door.isActiveAndEnabled && !door.IsOpenVar.Value &&
            rat.CharacterController && rat.IsInCage() && Swap.Free(rat) && !Exile.Contains(rat) &&
            !Puppet.IsActor(rat) && !Puppet.IsShell(rat) && !PropInteraction.Blocked(rat) &&
            !rat.GetCurrentInteractable() && !RatStatus.Interacting(rat, InteractionTimer.Active);
    }

    private sealed class Hold
    {
        internal readonly ulong Owner, Body;
        private readonly RatController _rat;
        private readonly CageDoorInteractable _door;
        private readonly object _client;
        private double _started;
        private bool _pending;

        internal Hold(RatController rat)
        {
            _rat = rat;
            Owner = rat.OwnerClientId;
            Body = rat.NetworkObjectId;
            _client = rat.NetworkManager.ConnectedClients[Owner];
            _started = rat.NetworkManager.ServerTime.Time;
            _door = GameManager.instance.RatCage.CageDoorInteractable;
            _door.IsOpenVar.OnValueChanged += Interrupt;
            rat.HeldByVar.OnValueChanged += Interrupt;
            rat.RatStateVar.OnValueChanged += Interrupt;
            rat.ControllingClientIdVar.OnValueChanged += Interrupt;
        }

        // 同一帧开门又关门、抓起又放下，也要重新起手。
        private void Interrupt<T>(T before, T after)
        {
            if (!EqualityComparer<T>.Default.Equals(before, after))
                Stop();
        }

        internal void Stop()
        {
            _door.IsOpenVar.OnValueChanged -= Interrupt;
            _rat.HeldByVar.OnValueChanged -= Interrupt;
            _rat.RatStateVar.OnValueChanged -= Interrupt;
            _rat.ControllingClientIdVar.OnValueChanged -= Interrupt;
            Holds.Remove(this);
        }

        internal void Advance(bool request)
        {
            if (!CanHold(_rat) || _rat.NetworkObjectId != Body || Round.ControlledPlayer(Owner) != _rat ||
                !ReferenceEquals(_door, GameManager.instance.RatCage.CageDoorInteractable) ||
                !ReferenceEquals(_client, _rat.NetworkManager.ConnectedClients[Owner]))
            {
                Stop();
                return;
            }

            // 两包在路上可能挤近。只等一次到点，不把同帧重复的请求带到下一轮。
            double now = _rat.NetworkManager.ServerTime.Time;
            if (request && now > _started)
                _pending = true;
            if (!_pending || now < _started + Seconds)
                return;
            _pending = false;
            _started = now;
            // 同帧新起的原版读条还没进 InteractionTimer。最终按机关上的操作者复核。
            if (RatStatus.Interacting(_rat))
            {
                Stop();
                return;
            }
            if (!EscapeLuck.Cage(Random.Range))
                return;
            int round = Round.Id;
            if (!TarotCage.MoveOutside(_rat, GameManager.instance.RatCage) || Round.Id != round || !Round.Active)
                return;
            Stop();
            var notice = new Cast { Kind = EffectKind.LuckySlip, Actor = Body, Start = now };
            foreach (ulong id in GameManager.instance.NetworkManager.ConnectedClientsIds)
                if (Tarot.CanView(Round.ControlledPlayer(id)))
                    Session.Emit(notice, id);
        }
    }

    internal static void Receive(ulong sender, ulong body, SlipAction action)
    {
        foreach (var hold in Holds)
        {
            if (hold.Owner != sender || hold.Body != body)
                continue;
            if (action == SlipAction.Try)
            {
                hold.Advance(request: true);
                return;
            }
            hold.Stop();
            break;
        }
        // 房主这一帧开门又关门，客机可能只看到门始终关着。仍在长按的下一次请求
        // 只能开始全新的五秒，不能补判已被中断的那一次。
        if (action != SlipAction.Stop && Round.ControlledPlayer(sender) is RatController rat &&
            rat.NetworkObjectId == body && CanHold(rat))
            Holds.Add(new Hold(rat));
    }

    internal static void Tick()
    {
        for (int i = Holds.Count - 1; i >= 0; i--)
            Holds[i].Advance(request: false);
    }

    internal static void Reset()
    {
        while (Holds.Count > 0)
            Holds[Holds.Count - 1].Stop();
    }
}
#endif
