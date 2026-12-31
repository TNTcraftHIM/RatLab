using System;
using HarmonyLib;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RatLab.Advanced;

[HarmonyPatch]
internal static class Movement
{
    private enum Step { None, FreeSprint, Glide, FastGlide, Soar, FastSoar, WallJump, Climb }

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
    private static GliderAero _wing;
    private static Step _active;

    private static bool Soaring(Step action) => action is Step.Soar or Step.FastSoar;
    private static bool InFlight(Step action) => action is Step.Glide or Step.FastGlide || Soaring(action);
    public static bool Gliding => InFlight(_active);
    public static bool FastGlide => _active is Step.FastGlide or Step.FastSoar;
    public static bool Climbing => _active == Step.Climb;
    public static bool NeedsLanding => _flight.Exhausted;

#if RATLAB_PRACTICE
    // 两堂飞鼠课共用新手感，只有试飞场可以切回对照。百变鼠仍沿用联机规则。
    internal static bool PracticeDive { get; set; }
    internal static bool PracticeClassic { get; set; }
    private static bool PracticeWingsuit => PracticeDive && !PracticeClassic;
    internal static GliderAero Wing => _wing;

    internal static void ResetWing()
    {
        _wing = default;
        _active = Step.None;
        _flight = default;
    }
#endif

    // 定身跟随被命中的身体。百变鼠在这期间换招也不能提前解除。
    private static bool Rooted(RatController rat) => RatStatus.Restrained(rat) || EchoRooted(rat);

    private static bool EchoRooted(RatController rat) =>
        rat.IsOwner && LocalView.TryGetActorFrame(rat, out var state) && state.Cue == Cue.Rooted &&
        state.CueUntil > rat.NetworkManager.ServerTime.Time && RatStatus.CanLocate(rat);

    // 清除命中前的跳跃和水平惯性。保留垂直速度，原版重力和落地继续结算。
    private static void StopMoving(RatController rat, ref bool jumpStart, ref bool jumpEnd)
    {
        jumpStart = jumpEnd = false;
        rat.Velocity.x = rat.Velocity.z = 0f;
    }

    // 入场后若方向还没松开，只在原版物理步拦住移动，仍能转头观察和说话。
    [HarmonyPostfix, HarmonyPatch(typeof(PlayerController), nameof(PlayerController.CanControlCharacter))]
    private static void Control(PlayerController __instance, ref bool __result)
    {
        if (!__result)
            return;
        if ((Gamble.Contains(__instance) && Gamble.Phase == GambleResult.Preparing) ||
            (__instance is ChefController chef && (Duel.Stunned(chef) || ChefStun.Active(chef))))
            __result = false;
        else if (__instance is RatController rat &&
            (ExileStage.BlocksControl(rat) || PuppetView.Watching(rat) ||
                (Time.inFixedTimeStep && (Rooted(rat) || GambleView.WaitForRelease(rat)))))
            __result = false;
    }

    // 最后一帧收到的跳跃可能到解除定身后的物理步才会执行。
    [HarmonyPostfix, HarmonyPatch(typeof(RatController), nameof(RatController.Update))]
    private static void AfterInput(RatController __instance, ref bool ___inputJumpStart, ref bool ___inputJumpEnd)
    {
        ExileStage.KeepView(__instance);
        // 两个物理步之间也可能已经松开又按下。
        GambleView.SampleMove(__instance);
        if ((___inputJumpStart || ___inputJumpEnd) &&
            ((Gamble.Contains(__instance) && Gamble.Phase == GambleResult.Preparing) ||
                GambleView.WaitForRelease(__instance) || Rooted(__instance)))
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
        // 判定跟随身体，切换练习视角后仍然有效。夹住的鼠继续受重力和地面碰撞约束。
        if (CaughtTrap.Held(rat))
        {
            if (_owner == rat)
                _active = Step.None;
            rat.IsSprinting = false;
            StopMoving(rat, ref ___inputJumpStart, ref ___inputJumpEnd);
            // 原版自然醒会向上弹，短暂离开救援准星。脚仍在夹中时只拦上行，保留下落和触地判定。
            if (rat.RatStateVar.Value == RatController.RatState.Normal && rat.Velocity.y > 0f)
                rat.Velocity.y = 0f;
            return true;
        }
        bool shell = Puppet.IsShell(rat);
        if (shell || Sentry.Held(rat))
        {
            // 套身或被机器厨师扣住时只跟随持有者。保留 Update 的转头与饥饿。
            if (_owner == rat)
                _active = Step.None;
            ___inputJumpStart = ___inputJumpEnd = false;
            rat.IsSprinting = false;
            rat.Velocity = Vector3.zero;
            if (shell)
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
        bool soaring = _owner == rat && Soaring(_active);
        _active = Step.None;
        if (_owner != rat)
        {
            _owner = rat;
            _flight = default;
        }
        if (rat.IsGroundedOrClimbing)
            _flight.Land();
        if (Gamble.Contains(rat))
        {
            // 准备时消除带进来的冲刺、跳跃和水平惯性。整场都不叠加职业推力。
            GambleView.SampleMove(rat);
            if (Gamble.Phase == GambleResult.Preparing || GambleView.WaitForRelease(rat))
            {
                rat.IsSprinting = false;
                StopMoving(rat, ref ___inputJumpStart, ref ___inputJumpEnd);
            }
            return true;
        }
        if (ExileStage.Move(rat, ref ___inputJumpStart, ref ___inputJumpEnd))
            return true;
        if (Duel.Contains(rat))
        {
            if (!Exile.Contains(rat.NetworkObjectId) && !rat.IsHeldByChef &&
                !rat.IsStunnedOrDead() && rat.CanControlCharacter())
                RunDuel(rat);
            return true;
        }
        if (EchoRooted(rat))
            StopMoving(rat, ref ___inputJumpStart, ref ___inputJumpEnd);
        if (!LocalView.TryGetState(rat, out var state))
            return true;
        if (QuietStep.On(rat) && rat.IsGroundedOrClimbing && rat.CanControlCharacter())
        {
            // 原版随后照常加一次走路推力，这里先扣掉多出的部分，阻力和碰撞都不变。
            float thrust = rat.Movement.Acceleration * (rat.HeldObject ? rat.Movement.HoldingObjectAccelerationRatio : 1f);
            Accelerate(rat, thrust, WispRules.QuietPace - 1f);
        }

        // 登记过的职业在画面里写推力加成。被抱住和不能自己动的时候不给。
        if (RoleRuntime.Boost != 0f && rat.CanControlCharacter() && !rat.IsStunnedOrDead() && !rat.IsHeldByChef)
            Accelerate(rat, Thrust(rat), RoleRuntime.Boost);

        // 受伤只影响冲刺支出。没有职业移动效果时不在这一步查笼位。
        double remaining = state.Job is Job.Trickster or Job.Fighter or Job.Puppeteer
            ? state.BoostUntil - rat.NetworkManager.ServerTime.Time : 0;
        bool skill = state.Job == Job.Glider || remaining > 0;
        if (!skill && state.HuntTier == 0 && state.TrapMeters <= 0)
            return true;

        float energy = Math.Max(0f, rat.SprintAmountVar.Value);
        __state = (Step.None, energy, 0f);
        if (!skill || RatStatus.CageBlocks(rat, state.Job))
            return true;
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
            else if (!rat.IsGroundedOrClimbing && (soaring || rat.Velocity.y < 0f) && JumpHeld())
            {
                // 平视起飞沿用房主的推力和限降。俯仰后直到收翼都保留惯性，避免改平时瞬间刹停。
                float pitch = GliderAero.Pitch(GameCamera.instance.transform.forward.y, InputController.instance.GetMove().y);
                bool useWing = soaring || pitch != 0f;
#if RATLAB_PRACTICE
                useWing |= PracticeDive;
#endif
                if (useWing)
                {
                    if (!_flight.CanOpen(___timeSinceGrounded, energy))
                        return true;
                    if (!soaring)
                        _wing = default;
                    __state = (Soar(rat, direction, pitch), energy, position.y);
                }
                else if (_flight.LimitDescent(ref rat.Velocity.y, rat.Movement.Gravity, Time.fixedDeltaTime, ___timeSinceGrounded, energy))
                    __state = (Glide(rat, direction), energy, position.y);
            }
            return true;
        }

        if (state.Job == Job.Puppeteer)
        {
            if (Flight.Active(remaining, Balance.PuppetBoostSeconds) && Free(rat))
                Accelerate(rat, Thrust(rat), Balance.PuppetBoostPercent * .01f);
            return true;
        }

        bool trick = state.Job == Job.Trickster;
        if (!trick && state.Job != Job.Fighter)
            return true;
        float duration = trick ? Balance.BoostSeconds : Balance.StaminaSeconds;
        if (!Flight.Active(remaining, duration))
            return true;

        if (rat.IsStunnedOrDead() || rat.IsHeldByChef ||
            (trick && (rat.HeldObject || !rat.CanControlCharacter() || !RatStatus.CanDecoy(rat))))
            return true;
        if (trick)
        {
            // 力竭后按住冲刺不算重新起跑。每步强制起跑会反复重置原版的一秒恢复等待。
            if (rat.IsSprinting && energy > 0)
                Accelerate(rat, rat.Movement.SprintAcceleration, Balance.ExtraAcceleration);
            return true;
        }

        if (!rat.IsSprinting && rat.CanControlCharacter() && InputController.instance.GetSprint())
            rat.IsSprinting = true;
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
        if (!InFlight(__state.Action))
            return;
        var body = rat.CharacterController;
        float end = body.transform.position.y;
        bool carried = end > __state.Height;
#if RATLAB_PRACTICE
        // 过顶的一小步可能被坐标精度舍成同一高度。只有真正撞顶才打断这一步。
        if (PracticeWingsuit && end == __state.Height)
            carried = (body.collisionFlags & CollisionFlags.Above) == 0;
#endif
        if (!Flight.RecordGlide(rat.IsGroundedOrClimbing, rat.Velocity.y, end, ref ___startJumpY,
            Soaring(__state.Action) && carried))
            return;

        _active = __state.Action;
        rat.SprintAmountVar.Value = _flight.Spend(__state.Energy, rat.SprintAmountVar.Value, Time.fixedDeltaTime);
    }

    private static Step Soar(RatController rat, Vector3 direction, float pitch)
    {
        var input = InputController.instance;
        var move = input.GetMove();
        var camera = GameCamera.instance.transform;
        var look = camera.forward;
        var velocity = rat.CharacterController.velocity;
        // 松开方向沿惯性前进，后拉只改俯仰。练习中横移也以镜头为准，避免一直追逐上一帧的侧向偏角。
        var aim = new Vector3(velocity.x, 0, velocity.z);
        bool sideways = Math.Abs(move.x) > .05f;
        bool follow = move.y > .05f || aim.sqrMagnitude < .0025f;
#if RATLAB_PRACTICE
        follow |= PracticeWingsuit && sideways;
#endif
        if (follow)
            aim = new Vector3(look.x, 0, look.z);
        aim = aim.normalized;
        if (sideways)
            aim += new Vector3(aim.z, 0, -aim.x) * move.x;
        var movement = rat.Movement;
        bool sprint = rat.IsSprinting && input.GetSprint();
        float dt = Time.fixedDeltaTime;
#if RATLAB_PRACTICE
        if (PracticeWingsuit)
        {
            // 推力加成影响巡航速度，冲刺门槛和扣费仍由原版决定。
            var tuning = Tuning.Current;
            float efficiency = 1f + (tuning.GlideSpeed + (sprint ? tuning.GlideSprint : 0)) * .01f;
            if (sprint)
                efficiency *= movement.SprintAcceleration / movement.AirAcceleration;
            _wing.StepWingsuit(ref velocity.x, ref velocity.y, ref velocity.z, aim.x, aim.z, pitch, look.y,
                dt, tuning.GlideDescentTenths * .1f, efficiency, movement.Gravity);
        }
        else
#endif
        _wing.Step(ref velocity.x, ref velocity.y, ref velocity.z, aim.x, aim.z, pitch, sprint, movement.Gravity, dt);
        // 控制器的实际速度以米/秒计，原版 Velocity 是位移。抵消随后一次原生推力、
        // 空气阻尼和重力，保留原版 Move、碰撞、落地和体力结算。
        float thrust = rat.IsSprinting ? movement.SprintAcceleration : movement.AirAcceleration;
        rat.Velocity = new Vector3(velocity.x / movement.AirDrag - direction.x * thrust,
            velocity.y + movement.Gravity, velocity.z / movement.AirDrag - direction.z * thrust) * dt;
        return sprint ? Step.FastSoar : Step.Soar;
    }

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

    // 原版本步实际的水平推力。按它补差，保留叼物减速，不开启冲刺或改写共享移动设置。
    private static float Thrust(RatController rat)
    {
        var movement = rat.Movement;
        float thrust = rat.IsSprinting && rat.SprintAmountVar.Value > 0f ? movement.SprintAcceleration :
            rat.IsGroundedOrClimbing ? movement.Acceleration : movement.AirAcceleration;
        return rat.HeldObject ? thrust * movement.HoldingObjectAccelerationRatio : thrust;
    }

    private static bool Free(RatController rat) =>
        rat.CanControlCharacter() && !rat.IsStunnedOrDead() && RatStatus.Free(rat);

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
        float dt = Time.fixedDeltaTime;
        var direction = MoveDirection();
        var step = new Vector3(rat.Velocity.x, 0, rat.Velocity.z);
        step += Vector3.ClampMagnitude(direction * (DuelState.RatSpeed * dt) - step, 40f * dt * dt);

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

    private static void Accelerate(RatController rat, float thrust, float extra)
    {
        rat.Velocity += MoveDirection() * (thrust * extra * Time.fixedDeltaTime);
    }
}
