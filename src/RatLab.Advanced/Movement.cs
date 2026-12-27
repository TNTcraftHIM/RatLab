using System;
using HarmonyLib;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RatLab.Advanced;

[HarmonyPatch(typeof(RatController), "FixedUpdate")]
internal static class Movement
{
    private static RatController _owner;
    private static InputController _input;
    private static InputAction _jump;
    private static Flight _flight;

    public static bool Gliding { get; private set; }
    public static bool NeedsLanding => _flight.Exhausted;

    [HarmonyPrefix]
    private static void Before(RatController __instance, float ___timeSinceGrounded,
        out (bool Freeze, bool Glide, float Energy) __state)
    {
        __state = default;
        var rat = __instance;
        if (!rat.IsSpawned || !rat.IsOwner)
            return;
        if (!rat.IsControlled)
        {
            // 幽灵接管后身体收不到松开冲刺的输入。体力写权限仍在原玩家一端。
            if (rat.IsSprinting && Projection.IsBody(rat))
                rat.IsSprinting = false;
            return;
        }

        Gliding = false;
        if (_owner != rat)
        {
            _owner = rat;
            _flight = default;
        }
        if (rat.IsGroundedOrClimbing)
            _flight.Land();
        if (!LocalView.TryGetState(rat, out var state))
            return;

        float energy = Math.Max(0f, rat.SprintAmountVar.Value);
        if (state.Job == Job.Glider)
        {
            if (!rat.IsGroundedOrClimbing && rat.Velocity.y < 0f && !rat.HeldObject &&
                JumpHeld() && Free(rat) && _flight.LimitDescent(ref rat.Velocity.y,
                    rat.Movement.Gravity, Time.fixedDeltaTime, ___timeSinceGrounded, energy))
                __state = (false, true, energy);
            return;
        }

        bool trick = state.Job == Job.Trickster;
        if (!trick && state.Job != Job.Scout)
            return;
        double remaining = state.BoostUntil - rat.NetworkManager.ServerTime.Time;
        if (!Flight.Active(remaining, trick ? Balance.BoostSeconds : Balance.ScanSeconds))
            return;

        if (rat.IsStunnedOrDead() || rat.IsHeldByChef || (trick && (!Free(rat) || rat.HeldObject)))
            return;
        if (!rat.IsSprinting && rat.CanControlCharacter() && InputController.instance.GetSprint())
            rat.IsSprinting = true;
        if (trick && rat.IsSprinting)
            Accelerate(rat);

        // 原版先检查体力再扣费。仅在当前物理步托底，结束时还原，不补满体力条。
        if (rat.IsSprinting)
        {
            __state = (true, false, energy);
            float reserve = 2f * Time.fixedDeltaTime / rat.Movement.SprintDuration;
            if (energy < reserve)
                rat.SprintAmountVar.Value = reserve;
        }
    }

    [HarmonyPostfix]
    private static void After(RatController __instance, (bool Freeze, bool Glide, float Energy) __state)
    {
        var rat = __instance;
        if (__state.Freeze)
            rat.SprintAmountVar.Value = __state.Energy;
        if (!__state.Glide || rat.IsGroundedOrClimbing || rat.Velocity.y >= 0f)
            return;

        Gliding = true;
        rat.SprintAmountVar.Value = _flight.Spend(__state.Energy, rat.SprintAmountVar.Value, Time.fixedDeltaTime);
    }

    private static bool Free(RatController rat) =>
        rat.CanControlCharacter() && !rat.IsStunnedOrDead() && !rat.IsHeldByChef &&
        !rat.EnteredObject && rat.TeleporterFadeProgress <= 0.05f && !rat.GetCurrentTeleport() && !rat.IsInCage();

    private static bool JumpHeld()
    {
        if (_input != InputController.instance)
        {
            _input = InputController.instance;
            _jump = _input.PlayerInput.actions["Jump"];
        }
        return _jump.IsPressed();
    }

    private static void Accelerate(RatController rat)
    {
        var move = InputController.instance.GetMove().normalized;
        var camera = GameCamera.instance.transform;
        Vector3 forward = camera.forward, right = camera.right;
        forward.y = right.y = 0f;
        var direction = forward.normalized * move.y + right.normalized * move.x;
        rat.Velocity += direction * (rat.Movement.SprintAcceleration * Balance.ExtraAcceleration * Time.fixedDeltaTime);
    }
}
