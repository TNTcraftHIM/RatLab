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
    private static RatController _viewer;

    internal static bool Watching(RatController rat) =>
        Puppet.IsShell(rat) && rat.IsOwner && rat.IsControlled && !rat.IsStunnedOrDead();

    // 表情轮盘单独读按键。让它走原版无角色分支，也会收起套上前已打开的轮盘。
    [HarmonyPrefix, HarmonyPatch(typeof(GameScreen), "UpdateEmoteMenu")]
    private static void Emote(ref PlayerController localPlayer)
    {
        if (localPlayer is RatController rat && (Watching(rat) || Gamble.Contains(rat)))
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
        Watching(Puppet.Shell) || (!Gamble.Idle && Gamble.Contains(GameManager.instance.GetControlledPlayerController()))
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
        var previous = _viewer;
        _viewer = Watching(Puppet.Shell) ? Puppet.Shell : null;
        var owner = _viewer ? _viewer : previous;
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
        // 用包住近裁面四角的球扫过视线。宽屏和冲刺会增大所需净空。
        float halfHeight = camera.nearClipPlane * Mathf.Tan(camera.fieldOfView * .5f * Mathf.Deg2Rad);
        float radius = Mathf.Sqrt(camera.nearClipPlane * camera.nearClipPlane +
            halfHeight * halfHeight * (1f + camera.aspect * camera.aspect)) + .002f;
        if (Physics.CheckSphere(origin, radius, Obstacles, QueryTriggerInteraction.Ignore))
        {
            // 球扫无法识别起点已经重叠的墙。原版每帧重新设置角色遮罩，保留菜单和语音。
            camera.transform.position = origin;
            camera.cullingMask = 0;
            ___camVelo = Vector3.zero;
            return;
        }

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
        }
        var path = position - origin;
        if (path.sqrMagnitude > 0f &&
            Physics.SphereCast(origin, radius, path.normalized, out var hit, path.magnitude, Obstacles, QueryTriggerInteraction.Ignore))
        {
            position = origin + path.normalized * Mathf.Max(0f, hit.distance - .002f);
            ___camVelo = Vector3.zero;
        }
        camera.transform.position = position;
    }
}
