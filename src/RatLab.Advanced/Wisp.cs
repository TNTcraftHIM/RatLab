using UnityEngine;

namespace RatLab.Advanced;

internal static class Wisp
{
    private static RatController _body;
    private static float _opacity, _at;
    private static uint _epoch;

#if RATLAB_PRACTICE
    internal static void Observe(Interactable action) => InteractionTimer.Observe(action);
#endif

    internal static bool Reading(RatController rat) => InteractionFloor(rat).HasValue;

    private static float? InteractionFloor(RatController rat)
    {
        float? floor = null;
        var timers = InteractionTimer.Active;
        for (int i = 0; i < timers.Count; i++)
        {
            var action = timers[i];
            if (action.InteractingPlayer == rat)
                floor = action is CageDoorInteractable or RatReviveInteractable
                    ? WispRules.WithProgress(floor ?? 0f, action.FillAmountVar.Value) : 1f;
        }
        return floor;
    }

    internal static void Reset() => _body = null;

    // 本人的提示和各端外观取同一份原版动画速度。叼的物品另有原生模型。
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

    internal static RatController Target(in Frame state)
    {
        if (state.WispActorPlusOne == 0 || state.Phase != Phase.Match ||
            !GameManager.instance || !GameCamera.instance || !GameCanvas.instance)
            return null;
        ulong id = state.WispActorPlusOne - 1;
        var rat = _body;
        if (!rat || !rat.IsSpawned || rat.NetworkObjectId != id)
        {
            rat = null;
            foreach (var candidate in GameManager.instance.RatControllers)
                if (candidate && candidate.IsSpawned && candidate.NetworkObjectId == id)
                {
                    rat = candidate;
                    break;
                }
        }
        // 原版按本机实际镜头判断，远端鼠自己的第一人称设置不影响旁人。
        return rat && !rat.InFirstPerson() ? rat : null;
    }
}
