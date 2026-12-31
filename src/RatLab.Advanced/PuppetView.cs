using System.Collections.Generic;
using HarmonyLib;
using Unity.Netcode.Components;
using UnityEngine;

namespace RatLab.Advanced;

/// <summary>被套的活鼠只借用傀儡师的镜头。控制人、语音追踪和暂停菜单仍归本人。</summary>
[HarmonyPatch]
internal static class PuppetView
{
    private static readonly int Obstacles = LayerMask.GetMask("Default", "DontPush", "Cage",
        "SmellovisionHighlight", "Item", "ItemNoHighlight");
    private static readonly AccessTools.FieldRef<NetworkTransform, Vector3> TargetAngles =
        AccessTools.Field(typeof(NetworkTransform), "m_TargetRotation") is { IsStatic: false } field &&
        field.FieldType == typeof(Vector3) ? AccessTools.FieldRefAccess<NetworkTransform, Vector3>(field) : null;
    private static RatController _viewer, _propViewer;

    internal static bool Watching(RatController rat) =>
        Puppet.IsShell(rat) && rat.IsOwner && rat.IsControlled && !rat.IsStunnedOrDead();

    // 原版只在决定视角时读取一次 IsEmoting。沿用躲碗的绕身和恢复方向，不写表情或网络视角。
    [HarmonyTranspiler, HarmonyPatch(typeof(RatController), nameof(RatController.Update))]
    private static IEnumerable<CodeInstruction> PropCamera(IEnumerable<CodeInstruction> instructions) =>
        Transpilers.MethodReplacer(instructions, AccessTools.PropertyGetter(typeof(RatController), nameof(RatController.IsEmoting)),
            AccessTools.Method(typeof(PuppetView), nameof(UseThirdPerson)));

    private static bool UseThirdPerson(RatController rat)
    {
#if RATLAB_PRACTICE
        if (RatLab.Practice.PuppetPracticeView.Preview(rat))
            return true;
#endif
        return rat.IsEmoting || (rat.IsControlled && Puppet.IsPropActor(rat));
    }

    // 表情轮盘单独读按键。让它走原版无角色分支，也会收起套上前已打开的轮盘。
    [HarmonyPrefix, HarmonyPatch(typeof(GameScreen), "UpdateEmoteMenu")]
    private static void Emote(ref PlayerController localPlayer)
    {
        if (localPlayer is RatController rat && (Watching(rat) ||
            (Gamble.Phase == GambleResult.Preparing && Gamble.Contains(rat))))
            localPlayer = null;
    }

    [HarmonyPostfix, HarmonyPatch(typeof(RatController), nameof(RatController.InFirstPerson))]
    private static void FirstPerson(RatController __instance, ref bool __result)
    {
        // 实际显示的是换了皮肤的傀儡师。旁观者也要由原版一起隐藏它的眼睛、耳朵和帽子。
        if ((__instance == Puppet.Actor || __instance == Puppet.Shell) && Watching(Puppet.Shell) &&
            !GameCamera.instance.InFreeModeOrEndOfGame && GameCanvas.instance.CurrentScreen is not CustomizationScreen)
            __result = Puppet.Actor.InFirstPersonVar.Value;
    }

    // 仅替换相机本帧的取景对象和第三人称转动输入。鼠眼的位置和旋转由原版 ClientNetworkTransform 同步。
    [HarmonyTranspiler, HarmonyPatch(typeof(GameCamera), "LateUpdate")]
    private static IEnumerable<CodeInstruction> Camera(IEnumerable<CodeInstruction> instructions)
    {
        var follow = Transpilers.MethodReplacer(instructions,
            AccessTools.Method(typeof(GameManager), nameof(GameManager.GetControlledPlayerController)),
            AccessTools.Method(typeof(PuppetView), nameof(Follow)));
        return Transpilers.MethodReplacer(follow,
            AccessTools.Method(typeof(InputController), nameof(InputController.GetLook)),
            AccessTools.Method(typeof(PuppetView), nameof(Look)));
    }

    private static PlayerController Follow(GameManager game)
    {
        var player = game.GetControlledPlayerController();
        return player is RatController rat && Watching(rat) ? Puppet.Actor : player;
    }

    // 原版第三人称绕身单独读取视角，不经过 CanControlCharacter。
    private static Vector2 Look(InputController input) =>
        Watching(Puppet.Shell) || (Gamble.Phase == GambleResult.Preparing &&
            Gamble.Contains(GameManager.instance.GetControlledPlayerController()))
            ? Vector2.zero : input.GetLook();

    // 原版 Lerp 把两次转向之间的静止时间也算进插值。只让远端观战相机读取已收到的世界角度。
    private static void FollowAim(RatController rat, Transform view)
    {
        if (rat.IsOwner || TargetAngles == null || !rat.FirstPersonCameraPosition.TryGetComponent<NetworkTransform>(out var sync) ||
            !sync.IsSpawned || sync.CanCommitToTransform || !sync.Interpolate || sync.InLocalSpace ||
            sync.UseQuaternionSynchronization || !sync.SyncRotAngleX || !sync.SyncRotAngleY || !sync.SyncRotAngleZ)
            return;

        var angles = TargetAngles(sync);
        if (angles.sqrMagnitude < float.PositiveInfinity)
            view.rotation = Quaternion.Euler(angles.x, angles.y, angles.z);
    }

    // 原版 BlocksCamera 恒为 false，且跟随插值之后还有震动。按最终镜位检查墙面。
    [HarmonyPostfix, HarmonyPatch(typeof(GameCamera), "LateUpdate")]
    private static void Guard(GameCamera __instance, ref Vector3 ___camVelo)
    {
        GambleView.WidenBowlView(__instance);
        var previous = _viewer;
        _viewer = Watching(Puppet.Shell) ? Puppet.Shell : null;
        var owner = _viewer ? _viewer : previous;
        var previousProp = _propViewer;
        _propViewer = null;
        if (!owner && (Puppet.PropActor || previousProp))
        {
            var wearer = Puppet.PropActor;
            bool wearing = wearer && wearer.IsSpawned && wearer.IsOwner && wearer.IsControlled && Puppet.IsPropActor(wearer);
            var local = wearing ? wearer : previousProp;
            if (local && local.IsSpawned && local.IsOwner && local.IsControlled && local.CharacterController &&
                !__instance.InFreeModeOrEndOfGame && GameCanvas.instance.CurrentScreen is not CustomizationScreen &&
                GameManager.instance.GetControlledPlayerController() == local)
            {
                // 解除可能晚于鼠本帧的 Update。原版接回水平朝向后才跳到眼位，避免从紧贴的墙后插值回来。
                if (!wearing && (local.IsStunnedOrDead() || local.IsHeldByChef || local.EnteredObject || UseThirdPerson(local)))
                    return;
                if (!wearing && local.InFirstPersonVar.Value)
                {
                    __instance.HardsetPosition();
                    ___camVelo = Vector3.zero;
                }
                else
                    _propViewer = local;
                if (GuardPosition(local.CharacterController.transform.position, __instance.Cam))
                    ___camVelo = Vector3.zero;
                PropLook.ClearView(__instance.Cam.transform.position);
                return;
            }
        }
        if (!owner)
        {
            // 傀儡师本人只在原版第三人称下收短镜距。保留绕身转角，WASD 仍以原版镜头为准。
            owner = Puppet.Actor;
            if (!owner || !Puppet.IsActor(owner) || !owner.IsOwner || owner.InFirstPersonVar.Value)
                return;
        }
        if (!owner.IsSpawned || !owner.IsControlled || __instance.InFreeModeOrEndOfGame ||
            GameCanvas.instance.CurrentScreen is CustomizationScreen || GameManager.instance.GetControlledPlayerController() != owner)
            return;

        var rat = _viewer ? Puppet.Actor : owner;
        // 碗本身也在物品遮挡层。两端都沿用原版碗外镜头，避免把镜头压回碗内。
        if (rat.EnteredObject)
            return;
        var origin = rat.CharacterController.transform.position;
        var camera = __instance.Cam;
        var position = camera.transform.position;
        if (rat.InFirstPersonVar.Value)
        {
            if (_viewer)
                FollowAim(rat, camera.transform);
            var eye = rat.FirstPersonCameraPosition.position;
            // 两只鼠的观察点可能分处墙两侧，切换时不在两个视角之间插值。
            float reach = rat.CharacterController.bounds.extents.x;
            if (_viewer != previous || (position - eye).sqrMagnitude > reach * reach ||
                Physics.Linecast(eye, position, Obstacles, QueryTriggerInteraction.Ignore))
            {
                position = eye;
                ___camVelo = Vector3.zero;
            }
            position = origin + Vector3.ClampMagnitude(position - origin, reach);
            camera.transform.position = position;
        }
        if (GuardPosition(origin, camera))
            ___camVelo = Vector3.zero;
    }

    // 用包住近裁面四角的球扫过视线。旁观、披物和练习分身都在原生震动后检查最终镜位。
    internal static bool GuardPosition(Vector3 origin, UnityEngine.Camera camera)
    {
        float near = camera.nearClipPlane;
        float halfHeight = near * Mathf.Tan(camera.fieldOfView * .5f * Mathf.Deg2Rad);
        float radius = Mathf.Sqrt(near * near + halfHeight * halfHeight * (1f + camera.aspect * camera.aspect)) + .002f;
        if (Physics.CheckSphere(origin, radius, Obstacles, QueryTriggerInteraction.Ignore))
        {
            // 球扫无法识别起点已经重叠的墙。原版每帧重新设置角色遮罩，保留菜单和语音。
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
