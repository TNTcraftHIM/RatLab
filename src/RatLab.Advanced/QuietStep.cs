using HarmonyLib;

namespace RatLab.Advanced;

/// <summary>幽影的静步。借厨师的趴下键开关，走得慢，也没有脚步声。</summary>
[HarmonyPatch]
internal static class QuietStep
{
    private static RatController _rat;

    internal static bool On(RatController rat) => _rat && _rat == rat;

    // 原版已经读过本帧的冲刺键。起跑会退出静步，跑着点一下则改成静步。
    [HarmonyPostfix, HarmonyPatch(typeof(RatController), nameof(RatController.Update))]
    private static void Toggle(RatController __instance)
    {
        var rat = __instance;
        if (!rat.IsControlled)
            return;
        bool on = On(rat) && !rat.IsSprinting;
        // 长按时同一个键用来答题，不能顺带切换。
        if (InputController.instance.GetProneTriggered() && rat.CanControlCharacter() && !Wisp.Reading(rat) && !SelfCare.Active)
            on = !on;
        on = on && LocalView.TryGetState(rat, out var state) && state.Job == Job.Wisp &&
            !rat.IsHeldByChef && !rat.IsStunnedOrDead() && !rat.IsInCage();
        _rat = on ? rat : null;
        if (on)
            rat.IsSprinting = false;
    }

    // 每只鼠的脚步都由各端自己播。幽影编号和速度本来就同步给所有人，按速度判断就不用另发消息。
    [HarmonyPrefix, HarmonyPatch(typeof(RatController), nameof(RatController.PlayFootstepSound))]
    private static bool PlayFootstep(RatController __instance, SurfaceDataStore surfaceData)
    {
        var rat = __instance;
        if (!LocalView.IsWisp(rat))
            return true;
        var movement = rat.Movement;
        float thrust = movement.Acceleration * (rat.HeldObject ? movement.HoldingObjectAccelerationRatio : 1f);
        float drag = surfaceData.SurfaceType == SurfaceType.Water ? movement.WaterDrag : movement.Drag;
        return !WispRules.Silent(rat.SyncedVelocity.Value.magnitude, Wisp.Pace(thrust, drag));
    }
}
