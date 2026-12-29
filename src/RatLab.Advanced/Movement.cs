using System;
using HarmonyLib;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RatLab.Advanced;

[HarmonyPatch]
internal static class Movement
{
    private enum Step { None, FreeSprint, Glide, FastGlide, WallJump, Climb }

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
    private static Step _active;

    public static bool Gliding => _active is Step.Glide or Step.FastGlide;
    public static bool FastGlide => _active == Step.FastGlide;
    public static bool Climbing => _active == Step.Climb;
    public static bool NeedsLanding => _flight.Exhausted;

#if RATLAB_PRACTICE
    // 只有单人俯冲课会接管滑翔，普通飞鼠的原生推力和限降不变。
    internal static bool PracticeDive { get; set; }
    private static GliderAero _wing;
    internal static GliderAero Wing => _wing;

    internal static void ResetWing()
    {
        _wing = default;
        _active = Step.None;
        _flight = default;
    }
#endif

    // 定身跟随被命中的身体。百变鼠在这期间换招也不能提前解除。
    private static bool Rooted(RatController rat) =>
        rat.IsOwner && LocalView.TryGetActorFrame(rat, out var state) && state.Cue == Cue.Rooted &&
        state.CueUntil > rat.NetworkManager.ServerTime.Time && RatStatus.CanLocate(rat);

    // 套身接管全部角色输入。敲锅只挡物理步的移动方向，保留 Update 中的镜头和交互。
    [HarmonyPostfix, HarmonyPatch(typeof(PlayerController), nameof(PlayerController.CanControlCharacter))]
    private static void Control(PlayerController __instance, ref bool __result)
    {
        if (!__result)
            return;
        if (__instance is ChefController chef && Duel.Stunned(chef))
            __result = false;
        else if (__instance is RatController rat &&
            (ExileStage.BlocksControl(rat) || PuppetView.Watching(rat) || (Time.inFixedTimeStep && Rooted(rat))))
            __result = false;
    }

    // 最后一帧收到的跳跃可能到解除定身后的物理步才会执行。
    [HarmonyPostfix, HarmonyPatch(typeof(RatController), nameof(RatController.Update))]
    private static void AfterInput(RatController __instance, ref bool ___inputJumpStart, ref bool ___inputJumpEnd)
    {
        ExileStage.KeepView(__instance);
        if ((___inputJumpStart || ___inputJumpEnd) && Rooted(__instance))
            ___inputJumpStart = ___inputJumpEnd = false;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(RatController), "FixedUpdate")]
    private static bool Before(RatController __instance, float ___timeSinceGrounded, ref bool ___inputJumpStart, ref bool ___inputJumpEnd,
        out (Step Action, float Energy, float Height) __state)
    {
        __state = default;
        var rat = __instance;
        if (!rat.IsSpawned || !rat.IsOwner)
            return true;
        if (Puppet.IsShell(rat))
        {
            // 外层只跟随内部角色。不能在同一物理步又按自己原来的输入跳跃或执行摔落。
            ___inputJumpStart = ___inputJumpEnd = false;
            rat.IsSprinting = false;
            rat.Velocity = Vector3.zero;
            Puppet.Follow();
            return false;
        }
        if (!rat.IsControlled)
        {
            if (_owner == rat)
                _active = Step.None;
            // 幽灵接管后身体收不到松开冲刺的输入。体力写权限仍在原玩家一端。
            if (rat.IsSprinting && Projection.IsBody(rat))
                rat.IsSprinting = false;
            return true;
        }

        bool onWall = _owner == rat && Climbing;
#if RATLAB_PRACTICE
        bool gliding = PracticeDive && _owner == rat && Gliding;
#endif
        _active = Step.None;
        if (_owner != rat)
        {
            _owner = rat;
            _flight = default;
        }
        if (rat.IsGroundedOrClimbing)
            _flight.Land();
        if (ExileStage.Move(rat, ref ___inputJumpStart, ref ___inputJumpEnd))
            return true;
        if (Duel.Contains(rat))
        {
            if (!Exile.Contains(rat.NetworkObjectId) && !rat.IsHeldByChef &&
                !rat.IsStunnedOrDead() && rat.CanControlCharacter())
                RunDuel(rat);
            return true;
        }
        if (Rooted(rat))
        {
            // 清除命中前的跳跃和水平惯性。保留垂直速度，原版重力和格斗者免耗继续结算。
            ___inputJumpStart = ___inputJumpEnd = false;
            rat.Velocity.x = rat.Velocity.z = 0f;
        }
        if (!LocalView.TryGetState(rat, out var state) || RatStatus.CageBlocks(rat, state.Job))
            return true;

        float energy = Math.Max(0f, rat.SprintAmountVar.Value);
        __state = (Step.None, energy, 0f);
        if (state.Job == Job.Glider)
        {
            if (rat.HeldObject || !Free(rat))
                return true;
            var position = rat.CharacterController.transform.position;
            var direction = MoveDirection();
            _flight.ObservePosition(position.x, position.z);
            // 贴墙前进即爬。蹬开消耗原生跳跃的这一次按下沿，避免离地宽限期叠跳。
            if (_flight.CanKick(___inputJumpStart, ___timeSinceGrounded, energy, onWall) && Kick(rat, position))
            {
                ___inputJumpStart = false;
                __state = (Step.WallJump, energy, position.y);
            }
            else if (!___inputJumpStart && _flight.CanClimb(energy) && Climb(rat, direction))
                __state = (Step.Climb, energy, position.y);
#if RATLAB_PRACTICE
            else if (PracticeDive)
            {
                if (!rat.IsGroundedOrClimbing && (gliding || rat.Velocity.y < 0f) && JumpHeld() &&
                    _flight.CanOpen(___timeSinceGrounded, energy))
                {
                    if (!gliding)
                        _wing = default;
                    __state = (Soar(rat, direction), energy, position.y);
                }
            }
#endif
            else if (!rat.IsGroundedOrClimbing && rat.Velocity.y < 0f && JumpHeld() &&
                _flight.LimitDescent(ref rat.Velocity.y, rat.Movement.Gravity, Time.fixedDeltaTime, ___timeSinceGrounded, energy))
                __state = (Glide(rat, direction), energy, position.y);
            return true;
        }

        bool trick = state.Job == Job.Trickster;
        if (!trick && state.Job != Job.Fighter)
            return true;
        double remaining = state.BoostUntil - rat.NetworkManager.ServerTime.Time;
        float duration = trick ? Balance.BoostSeconds : Balance.StaminaSeconds;
        if (!Flight.Active(remaining, duration))
            return true;

        if (rat.IsStunnedOrDead() || rat.IsHeldByChef || (trick && (!Free(rat) || rat.HeldObject)))
            return true;
        if (!rat.IsSprinting && rat.CanControlCharacter() && InputController.instance.GetSprint())
            rat.IsSprinting = true;
        if (trick)
        {
            if (rat.IsSprinting && energy > 0)
                Accelerate(rat);
            return true;
        }

        // 原版先检查体力再扣费。仅在当前物理步托底，结束时还原，不补满体力条。
        if (rat.IsSprinting)
        {
            __state = (Step.FreeSprint, energy, 0);
            float reserve = 2f * Time.fixedDeltaTime / rat.Movement.SprintDuration;
            if (energy < reserve)
                rat.SprintAmountVar.Value = reserve;
        }
        return true;
    }

    [HarmonyPostfix, HarmonyPatch(typeof(RatController), "FixedUpdate")]
    private static void After(RatController __instance, ref float ___startJumpY,
        (Step Action, float Energy, float Height) __state)
    {
        var rat = __instance;
        if (__state.Action == Step.FreeSprint)
            rat.SprintAmountVar.Value = __state.Energy;
        else if (rat.IsSprinting && __state.Energy > 0f)
            Hunt.SpendSprint(rat, __state.Energy);
        if (__state.Action == Step.Climb)
        {
            float height = rat.CharacterController.transform.position.y;
            if (height > __state.Height)
            {
                _active = Step.Climb;
                ___startJumpY = height;
                rat.SprintAmountVar.Value = _flight.SpendClimb(__state.Energy, rat.SprintAmountVar.Value,
                    Time.fixedDeltaTime, rat.Movement.SprintDuration);
            }
            return;
        }
        if (__state.Action == Step.WallJump && rat.Velocity.y > 0f)
            rat.SprintAmountVar.Value = _flight.SpendKick(__state.Energy, rat.SprintAmountVar.Value);
        // 原版在落地步内判定摔伤。只记下实际滑翔步结束时的高度，停飞后由原版累计剩余落差。
#if RATLAB_PRACTICE
        if (__state.Action is not (Step.Glide or Step.FastGlide))
            return;
        float end = rat.CharacterController.transform.position.y;
        if (!Flight.RecordGlide(rat.IsGroundedOrClimbing, rat.Velocity.y, end, ref ___startJumpY,
            PracticeDive && end > __state.Height))
#else
        if (__state.Action is not (Step.Glide or Step.FastGlide) ||
            !Flight.RecordGlide(rat.IsGroundedOrClimbing, rat.Velocity.y,
                rat.CharacterController.transform.position.y, ref ___startJumpY))
#endif
            return;

        _active = __state.Action;
        rat.SprintAmountVar.Value = _flight.Spend(__state.Energy, rat.SprintAmountVar.Value, Time.fixedDeltaTime);
    }

#if RATLAB_PRACTICE
    private static Step Soar(RatController rat, Vector3 direction)
    {
        var input = InputController.instance;
        var move = input.GetMove();
        var camera = GameCamera.instance.transform;
        var look = camera.forward;
        var velocity = rat.CharacterController.velocity;
        // 松开方向沿惯性前进。向前追随视线，横向输入压翼，后拉只改俯仰。
        var aim = new Vector3(velocity.x, 0, velocity.z);
        if (move.y > .05f || aim.sqrMagnitude < .0025f)
            aim = new Vector3(look.x, 0, look.z);
        aim = aim.normalized;
        if (Math.Abs(move.x) > .05f)
            aim += new Vector3(aim.z, 0, -aim.x) * move.x;
        // 俯看前方落点时留出平飞范围。约低头 44° 全俯冲，抬头 30° 全拉起。
        float pitch = Mathf.Clamp((look.y - .087f) * 2.45f, 0, 1) -
            Mathf.Clamp((-look.y - .259f) * 2.30f, 0, 1);
        if (move.y < -.05f)
            pitch = Math.Max(pitch, -move.y);
        var movement = rat.Movement;
        bool sprint = rat.IsSprinting && input.GetSprint();
        float dt = Time.fixedDeltaTime;
        _wing.Step(ref velocity.x, ref velocity.y, ref velocity.z, aim.x, aim.z, pitch, sprint, movement.Gravity, dt);
        // 控制器的实际速度以米/秒计，原版 Velocity 是位移。抵消随后一次原生推力、
        // 空气阻尼和重力，保留原版 Move、碰撞、落地和体力结算。
        float thrust = rat.IsSprinting ? movement.SprintAcceleration : movement.AirAcceleration;
        rat.Velocity = new Vector3(velocity.x / movement.AirDrag - direction.x * thrust,
            velocity.y + movement.Gravity, velocity.z / movement.AirDrag - direction.z * thrust) * dt;
        return sprint ? Step.FastGlide : Step.Glide;
    }
#endif

    private static Step Glide(RatController rat, Vector3 direction)
    {
        if (direction.sqrMagnitude < .01f)
            return Step.Glide;
        // 原生冲刺负责按键、力竭锁定和扣费。只在冲刺已经生效且仍按住时追加冲刺加成。
        bool sprint = rat.IsSprinting && InputController.instance.GetSprint();
        float acceleration = sprint ? rat.Movement.SprintAcceleration : rat.Movement.AirAcceleration;
        rat.Velocity += direction * Flight.GlideStep(acceleration, sprint, Time.fixedDeltaTime, Tuning.Current);
        return sprint && Tuning.Current.GlideSprint > 0 ? Step.FastGlide : Step.Glide;
    }

    // 控制器半径是局部尺寸。使用物理世界包围盒，避免角色缩放后射线够不到墙。
    private static bool Climb(RatController rat, Vector3 direction)
    {
        float rise = Flight.ClimbStep(rat.Movement.Gravity, Time.fixedDeltaTime);
        if (rat.Velocity.y >= rise)
            return false;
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
        rat.CanControlCharacter() && !rat.IsStunnedOrDead() && RatStatus.Free(rat) && rat.TeleporterFadeProgress <= 0.05f;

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

    private static void RunDuel(RatController rat)
    {
        // 原版 Velocity 是每步位移。给转向和停步约 0.1 秒，保留原版跳跃、重力及碰撞。
        const float speed = 3.8f;
        float dt = Time.fixedDeltaTime;
        var direction = MoveDirection();
        var step = new Vector3(rat.Velocity.x, 0, rat.Velocity.z);
        step += Vector3.ClampMagnitude(direction * (speed * dt) - step, 40f * dt * dt);

        // 原版随后还会加一次推力再乘阻力。只补齐这一步的差额，其他鼠共用的移动参数不变。
        var movement = rat.Movement;
        bool ground = rat.IsGroundedOrClimbing;
        float drag = ground ? movement.Drag : movement.AirDrag;
        float thrust = rat.IsSprinting && rat.SprintAmountVar.Value > 0f ? movement.SprintAcceleration :
            ground ? movement.Acceleration : movement.AirAcceleration;
        var before = step * (1f / drag) - direction * (thrust * dt);
        rat.Velocity.x = before.x;
        rat.Velocity.z = before.z;
    }

    private static void Accelerate(RatController rat)
    {
        rat.Velocity += MoveDirection() * (rat.Movement.SprintAcceleration * Balance.ExtraAcceleration * Time.fixedDeltaTime);
    }
}
