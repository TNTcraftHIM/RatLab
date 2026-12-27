using System;
using HarmonyLib;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RatLab.Advanced;

[HarmonyPatch(typeof(RatController), "FixedUpdate")]
internal static class Movement
{
    private enum Step { None, FreeSprint, Glide, WallJump, Climb }

    private static readonly int Walls = LayerMask.GetMask("Default", "DontPush", "Cage");
    private static readonly Vector3[] Directions =
    {
        new(1, 0, 0), new(-1, 0, 0), new(0, 0, 1), new(0, 0, -1),
        new(.7071f, 0, .7071f), new(-.7071f, 0, .7071f), new(.7071f, 0, -.7071f), new(-.7071f, 0, -.7071f)
    };
    private static RatController _owner;
    private static InputController _input;
    private static InputAction _jump;
    private static Flight _flight;

    public static bool Gliding { get; private set; }
    public static bool Climbing { get; private set; }
    public static bool NeedsLanding => _flight.Exhausted;

    [HarmonyPrefix]
    private static void Before(RatController __instance, float ___timeSinceGrounded, bool ___inputJumpStart,
        out (Step Action, float Energy, float Height) __state)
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

        Gliding = Climbing = false;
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
            if (rat.IsGroundedOrClimbing)
                return;
            var position = rat.CharacterController.transform.position;
            _flight.ObservePosition(position.x, position.z);
            if (rat.HeldObject)
                return;
            bool press = _flight.CanKick(___inputJumpStart, ___timeSinceGrounded, energy);
            bool held = JumpHeld();
            if ((!press && !held) || !Free(rat))
                return;
            // 原版 Update 记录按下沿。点按蹬开，按住朝墙移动则爬升，离墙下落时继续滑翔。
            if (press && Kick(rat, position))
                __state = (Step.WallJump, energy, position.y);
            else if (held && _flight.CanClimb(___timeSinceGrounded, energy) && Climb(rat))
                __state = (Step.Climb, energy, position.y);
            else if (held && rat.Velocity.y < 0f && _flight.LimitDescent(ref rat.Velocity.y,
                rat.Movement.Gravity, Time.fixedDeltaTime, ___timeSinceGrounded, energy))
                __state = (Step.Glide, energy, position.y);
            return;
        }

        bool trick = state.Job == Job.Trickster;
        if (!trick && state.Job != Job.Fighter)
            return;
        double remaining = state.BoostUntil - rat.NetworkManager.ServerTime.Time;
        if (!Flight.Active(remaining, trick ? Balance.BoostSeconds : Balance.StaminaSeconds))
            return;

        if (rat.IsStunnedOrDead() || rat.IsHeldByChef || (trick && (!Free(rat) || rat.HeldObject)))
            return;
        if (!rat.IsSprinting && rat.CanControlCharacter() && InputController.instance.GetSprint())
            rat.IsSprinting = true;
        if (trick)
        {
            if (rat.IsSprinting && energy > 0)
                Accelerate(rat);
            return;
        }

        // 原版先检查体力再扣费。仅在当前物理步托底，结束时还原，不补满体力条。
        if (rat.IsSprinting)
        {
            __state = (Step.FreeSprint, energy, 0);
            float reserve = 2f * Time.fixedDeltaTime / rat.Movement.SprintDuration;
            if (energy < reserve)
                rat.SprintAmountVar.Value = reserve;
        }
    }

    [HarmonyPostfix]
    private static void After(RatController __instance, ref float ___startJumpY,
        (Step Action, float Energy, float Height) __state)
    {
        var rat = __instance;
        if (__state.Action == Step.FreeSprint)
            rat.SprintAmountVar.Value = __state.Energy;
        if (__state.Action == Step.Climb)
        {
            float height = rat.CharacterController.transform.position.y;
            if (height > __state.Height)
            {
                Climbing = true;
                ___startJumpY = height;
                rat.SprintAmountVar.Value = _flight.SpendClimb(__state.Energy, rat.SprintAmountVar.Value,
                    Time.fixedDeltaTime, rat.Movement.SprintDuration);
            }
            return;
        }
        if (__state.Action == Step.WallJump && rat.Velocity.y > 0f)
            rat.SprintAmountVar.Value = _flight.SpendKick(__state.Energy, rat.SprintAmountVar.Value);
        // 原版在落地步内判定摔伤。只记下实际滑翔步结束时的高度，停飞后由原版累计剩余落差。
        if (__state.Action != Step.Glide || !Flight.RecordGlide(rat.IsGroundedOrClimbing, rat.Velocity.y,
            rat.CharacterController.transform.position.y, ref ___startJumpY))
            return;

        Gliding = true;
        rat.SprintAmountVar.Value = _flight.Spend(__state.Energy, rat.SprintAmountVar.Value, Time.fixedDeltaTime);
    }

    // 控制器半径是局部尺寸。使用物理世界包围盒，避免角色缩放后射线够不到墙。
    private static bool Climb(RatController rat)
    {
        float rise = Flight.ClimbStep(rat.Movement.Gravity, Time.fixedDeltaTime);
        if (rat.Velocity.y >= rise)
            return false;
        var direction = MoveDirection();
        var bounds = rat.CharacterController.bounds;
        float reach = bounds.extents.x + .04f;
        if (direction.sqrMagnitude < .01f ||
            !Physics.Raycast(bounds.center, direction, out var hit, reach, Walls, QueryTriggerInteraction.Ignore) ||
            !Flight.IsWall(hit.normal.y) || Vector3.Dot(direction, hit.normal) >= -.5f ||
            Physics.Raycast(bounds.center, new Vector3(0, 1, 0), out _, bounds.extents.y + rise,
                Walls, QueryTriggerInteraction.Ignore))
            return false;
        // 推升仍由原版 CharacterController.Move 碰撞和阻挡。不修改原生梯子状态。
        rat.Velocity.y = rise;
        return true;
    }

    private static bool Kick(RatController rat, Vector3 origin)
    {
        var bounds = rat.CharacterController.bounds;
        float reach = bounds.extents.x + .04f;
        var away = Vector3.zero;
        foreach (var direction in Directions)
        {
            if (!Physics.Raycast(bounds.center, direction, out var hit, reach, Walls, QueryTriggerInteraction.Ignore) ||
                !Flight.IsWall(hit.normal.y))
                continue;
            reach = hit.distance;
            away = hit.normal;
        }
        away.y = 0;
        if (away.sqrMagnitude == 0)
            return false;
        away = away.normalized;
        _flight.PushOff(origin.x, origin.z, away.x, away.z);
        // 和原版跳跃一样只改本步位移。原版随后施加重力并执行 CharacterController.Move。
        rat.Velocity = away * (rat.Movement.JumpStrength * .8f);
        rat.Velocity.y = rat.Movement.JumpStrength * .85f;
        return true;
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

    private static Vector3 MoveDirection()
    {
        var move = InputController.instance.GetMove().normalized;
        var camera = GameCamera.instance.transform;
        Vector3 forward = camera.forward, right = camera.right;
        forward.y = right.y = 0f;
        return forward.normalized * move.y + right.normalized * move.x;
    }

    private static void Accelerate(RatController rat)
    {
        rat.Velocity += MoveDirection() * (rat.Movement.SprintAcceleration * Balance.ExtraAcceleration * Time.fixedDeltaTime);
    }
}
