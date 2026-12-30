using System.Collections.Generic;
using System.Reflection.Emit;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.Practice;

// 只有练习房两种分身课借用原版绕身镜头。角色、鼠眼瞄准和移动仍由原版驱动。
[HarmonyPatch]
internal static class SwapCamera
{
    private static readonly int Obstacles = LayerMask.GetMask("Default", "DontPush", "Cage",
        "SmellovisionHighlight", "Item", "ItemNoHighlight");
    private static RatController _actor;
    private static GameCamera _view;

    internal static void Follow(RatController actor) => _actor = actor;

    internal static void Reset()
    {
        _actor = null;
        var view = _view;
        _view = null;
        if (!view || !view.Cam)
            return;
        if (view.Cam.cullingMask == 0)
            view.Cam.cullingMask = view.RatMask;
        if (!GameManager.instance || !GameCanvas.instance || view.InFreeModeOrEndOfGame ||
            GameCanvas.instance.CurrentScreen is CustomizationScreen)
            return;

        // 暂停、换人或技能中断时立即回到当前控制人的眼睛。不能把旧鼠的角度写给新角色。
        var player = GameManager.instance.GetControlledPlayerController();
        if (player is RatController rat && rat && rat.InFirstPersonVar.Value)
        {
            view.HardsetPosition();
            view.Cam.fieldOfView = rat.IsSprinting ? view.FirstPersonSprintingRatFov : view.FirstPersonRatFov;
            view.ThirdPersonSpotlight.enabled = false;
        }
        else if (player is ChefController chef && chef)
        {
            Exercises.SnapView();
            view.Cam.fieldOfView = view.ChefFov;
            view.Cam.cullingMask = view.ChefMask;
            view.ThirdPersonSpotlight.enabled = false;
        }
    }

    private static bool Active => TrickLesson.Mode switch
    {
        TrickMode.MirrorSwap => MirrorSwapLesson.Active,
        TrickMode.DecoyBurst => DecoyBurst.Active,
        _ => false
    };

    private static bool Watching(RatController rat) =>
        rat && rat == _actor && Room.Current == Course.Sprint && API.Round.Active && Active &&
        rat.IsSpawned && rat.IsOwner && rat.IsControlled &&
        GameManager.instance.GetControlledPlayerController() == rat && rat.InFirstPersonVar.Value &&
        !rat.IsHeldByChef && !rat.IsStunnedOrDead() && !rat.EnteredObject && !rat.IsEmoting &&
        GameCanvas.instance && GameCanvas.instance.CurrentScreen is GameScreen && !GameCanvas.instance.ShowLoadingScreen &&
        GameCamera.instance && !GameCamera.instance.InFreeModeOrEndOfGame;

    // 与 PuppetView 一样让原生 Update 统一显示身体、耳朵、眼睛和帽子。
    [HarmonyPostfix, HarmonyPatch(typeof(RatController), nameof(RatController.InFirstPerson))]
    private static void Visible(RatController __instance, ref bool __result)
    {
        if (__result && Watching(__instance))
            __result = false;
    }

    // 只改 GameCamera 内的一处判断。直接写 InFirstPersonVar 会让进碗和吃食物的射线变成近身盒。
    [HarmonyTranspiler, HarmonyPatch(typeof(GameCamera), "LateUpdate")]
    private static IEnumerable<CodeInstruction> Orbit(IEnumerable<CodeInstruction> instructions)
    {
        var first = AccessTools.Field(typeof(RatController), nameof(RatController.InFirstPersonVar));
        var read = AccessTools.PropertyGetter(typeof(NetworkVariable<bool>), nameof(NetworkVariable<bool>.Value));
        var choose = AccessTools.Method(typeof(SwapCamera), nameof(FirstPerson));
        bool flag = false;
        foreach (var instruction in instructions)
        {
            if (flag && instruction.Calls(read))
            {
                instruction.opcode = OpCodes.Call;
                instruction.operand = choose;
            }
            flag = instruction.LoadsField(first);
            yield return instruction;
        }
    }

    private static bool FirstPerson(NetworkVariable<bool> flag) =>
        flag.Value && !(_view && _actor && ReferenceEquals(flag, _actor.InFirstPersonVar));

    [HarmonyPrefix, HarmonyPatch(typeof(GameCamera), "LateUpdate")]
    private static void Aim(GameCamera __instance, ref float ___camYaw, ref float ___camPitch,
        ref Vector3 ___camVelo, out float? __state)
    {
        __state = null;
        if (ReferenceEquals(_actor, null))
            return;
        if (!Watching(_actor))
        {
            Reset();
            return;
        }

        _view = __instance;
        __state = ___camPitch;
        // 鼠眼已在 Update 读过一次输入。每帧用这个方向起步，换身后也不会从墙另一侧平滑穿回。
        var angles = _actor.FirstPersonCameraPosition.eulerAngles;
        float tilt = TrickLesson.Mode == TrickMode.DecoyBurst ? 24f : 0f;
        float pitch = Mathf.Clamp(Mathf.DeltaAngle(0, angles.x) + tilt, _view.AngleMin, _view.AngleMax);
        ___camYaw = (angles.y + 90f) * Mathf.Deg2Rad;
        ___camPitch = pitch * Mathf.Deg2Rad;
        ___camVelo = Vector3.zero;
        var forward = Quaternion.Euler(pitch, angles.y, 0) * Vector3.forward;
        _view.transform.position = _actor.AllVisuals.position - forward * _view.FollowDistance;
    }

    [HarmonyPostfix, HarmonyPatch(typeof(GameCamera), "LateUpdate")]
    private static void Guard(GameCamera __instance, ref float ___camYaw, ref float ___camPitch,
        ref Vector3 ___camVelo, float? __state)
    {
        if (!__state.HasValue)
            return;
        // 丢弃原版绕身分支重复累加的输入，保留本帧鼠眼方向和原来的躲碗俯仰角。
        ___camPitch = __state.Value;
        ___camYaw = (_actor.FirstPersonCameraPosition.eulerAngles.y + 90f) * Mathf.Deg2Rad;
        ___camVelo = Vector3.zero;
        if (__instance.InFreeModeOrEndOfGame)
        {
            Reset();
            return;
        }

        var origin = _actor.CharacterController.transform.position;
        var camera = __instance.Cam;
        if (TrickLesson.Mode == TrickMode.DecoyBurst)
        {
            // 六只向外跑的鼠半秒后约在 1.3 米圈上。绕身方向与震动保留，镜距仅本帧改变。
            camera.transform.position += camera.transform.forward * (__instance.FollowDistance - 2.25f);
            camera.fieldOfView = Mathf.Max(camera.fieldOfView, 62f);
        }
        GuardPosition(origin, camera);
    }

    // 原版 BlocksCamera 恒为 false。分身和披物共用近裁面球扫，在震动之后检查最终位置。
    internal static bool GuardPosition(Vector3 origin, Camera camera)
    {
        float near = camera.nearClipPlane;
        float halfHeight = near * Mathf.Tan(camera.fieldOfView * .5f * Mathf.Deg2Rad);
        float radius = Mathf.Sqrt(near * near + halfHeight * halfHeight * (1f + camera.aspect * camera.aspect)) + .002f;
        if (Physics.CheckSphere(origin, radius, Obstacles, QueryTriggerInteraction.Ignore))
        {
            camera.transform.position = origin;
            camera.cullingMask = 0;
            return true;
        }
        var path = camera.transform.position - origin;
        if (path.sqrMagnitude <= 0f || !Physics.SphereCast(origin, radius, path.normalized, out var hit,
            path.magnitude, Obstacles, QueryTriggerInteraction.Ignore))
            return false;
        camera.transform.position = origin + path.normalized * Mathf.Max(0f, hit.distance - .002f);
        return true;
    }
}
