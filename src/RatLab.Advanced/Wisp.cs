using System.Collections.Generic;
using UnityEngine;

namespace RatLab.Advanced;

internal static class Wisp
{
    private static readonly List<Interactable> Timers = new();
    private static RatController _body;
    private static float _opacity, _at;
    private static uint _epoch;

    // 候选交互只在操作者本机更新。厨师也能从原版机关上读到计时和实际操作人。
    internal static void Observe(Interactable action)
    {
        if (action.InteractionType == InteractionType.Status_RequireInteraction &&
            LocalView.HasRoles && action.InteractingPlayer is RatController && !Timers.Contains(action))
            Timers.Add(action);
    }

    internal static bool Reading(RatController rat) => InteractionFloor(rat).HasValue;

    private static float? InteractionFloor(RatController rat)
    {
        float? floor = null;
        for (int i = Timers.Count - 1; i >= 0; i--)
        {
            var action = Timers[i];
            if (!action || !action.IsSpawned || !action.isActiveAndEnabled || !action.IsTimingVar.Value)
                Timers.RemoveAt(i);
            else if (action.InteractingPlayer == rat)
                floor = action is CageDoorInteractable or RatReviveInteractable
                    ? WispRules.WithProgress(floor ?? 0f, action.FillAmountVar.Value) : 1f;
        }
        return floor;
    }

    internal static void Reset()
    {
        _body = null;
        Timers.Clear();
    }

    // 本人的提示和厨师所见取同一份原版动画速度。叼的物品另有原生模型。
    internal static float Opacity(RatController rat)
    {
        bool reveal = !RatStatus.CanLocate(rat) || Shepherd.IsMole(Plugin.Seat(rat)) ||
            !(rat.IsServer ? RatStatus.CurrentBody(rat) : rat.ControllingClientIdVar.Value == rat.OwnerClientId);
        float target = reveal ? 1f : WispRules.Opacity(rat.SyncedVelocity.Value.magnitude,
            rat.IsGroundedVar.Value, rat.IsSprinting, rat.SprintAmountVar.Value);
        // 同帧重读不推进渐变。救助进度立即生效，取消或读完后从当前可见度淡回。
        float now = Time.unscaledTime;
        _opacity = reveal || _body != rat || _epoch != Session.Epoch ? target :
            WispRules.Step(_opacity, target, now - _at);
        if (!reveal && InteractionFloor(rat) is float floor)
            _opacity = Mathf.Max(_opacity, floor);
        _at = now;
        _body = rat;
        _epoch = Session.Epoch;
        return _opacity;
    }

    internal static RatController Target(ChefController chef, in Frame state)
    {
        if (state.WispActorPlusOne == 0 || state.Phase != Phase.Match || state.Job != Job.Chef ||
            !chef || !chef.IsSpawned || !chef.IsOwner || !chef.IsControlled || chef.NetworkObjectId != state.Actor ||
            !GameManager.instance || GameManager.instance.GetControlledPlayerController() != chef ||
            !GameCamera.instance || GameCamera.instance.InFreeModeOrEndOfGame)
            return null;
        foreach (var rat in GameManager.instance.RatControllers)
            if (rat && rat.IsSpawned && rat.NetworkObjectId == state.WispActorPlusOne - 1)
                return rat;
        return null;
    }
}
