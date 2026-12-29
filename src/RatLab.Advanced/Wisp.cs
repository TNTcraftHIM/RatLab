namespace RatLab.Advanced;

internal static class Wisp
{
    // 本人的提示和厨师所见取同一份原版动画速度。叼的物品另有原生模型。
    internal static float Opacity(RatController rat) =>
        RatStatus.CanLocate(rat) && !Shepherd.IsMole(Plugin.Seat(rat)) &&
        (rat.IsServer ? RatStatus.CurrentBody(rat) : rat.ControllingClientIdVar.Value == rat.OwnerClientId)
            ? WispRules.Opacity(rat.SyncedVelocity.Value.magnitude) : 1f;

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
