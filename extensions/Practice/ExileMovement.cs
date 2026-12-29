using HarmonyLib;
using UnityEngine;

namespace RatLab.Practice;

[HarmonyPatch]
internal static class ExileMovement
{
    // 原版在 Update 捕捉按下与松开跳键，FixedUpdate 才读取移动方向。
    // 留下跳跃、重力和着地。绊倒后不能靠前进收回一格，侧移也不能绕开绳头。
    [HarmonyPostfix, HarmonyPatch(typeof(PlayerController), nameof(PlayerController.CanControlCharacter))]
    private static void Direction(PlayerController __instance, ref bool __result)
    {
        if (__result && Time.inFixedTimeStep && __instance == ExileLab.Rat && ExileLab.Running)
            __result = false;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(RatController), "FixedUpdate")]
    private static void Slide(RatController __instance, ref bool ___inputJumpStart, ref bool ___inputJumpEnd)
    {
        if (__instance != ExileLab.Rat || !ExileLab.Running)
            return;
        var game = ExileLab.Game;
        if (game.Fell || game.Resolved == RopeRound.Count)
            ___inputJumpStart = ___inputJumpEnd = false;

        // 先走退格的水平距离，再由本次原版 Move 负责垂直碰撞及最终 grounded。
        __instance.Velocity.x = __instance.Velocity.z = 0f;
        var body = __instance.CharacterController;
        var move = BanishCourse.Spawn + Vector3.forward * game.Offset - body.transform.position;
        move.y = 0f;
        if (move.sqrMagnitude > .000001f)
            body.Move(Vector3.ClampMagnitude(move, 3f * Time.fixedDeltaTime));
    }
}
