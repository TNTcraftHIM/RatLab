using HarmonyLib;
using Unity.Netcode.Components;
using UnityEngine;

namespace RatLab.Advanced;

/// <summary>所有人看到同一间房和原位的暂离牌。两位参加者各自在拥有端传送本人的原版身体。</summary>
internal static class DuelView
{
    internal static DuelState State { get; private set; }
    private static PlayerController _body;
    private static Quaternion _homeLook;
    private static bool _signed;

    // 首份个人帧先于本局数值到达，拿到数值再按同步后的时限画倒计时圈。
    private static void ShowSigns()
    {
        if (!Gunslinger.HasNumbers)
            return;
        _signed = true;
        AwaySign.Show(State.Chef, new Vector3(State.ChefX, State.ChefY, State.ChefZ), State.ChefYaw,
            State.Until, Gunslinger.Seconds, "style.gunslinger");
        AwaySign.Show(State.Rat, new Vector3(State.RatX, State.RatY, State.RatZ), State.RatYaw,
            State.Until, Gunslinger.Seconds, "style.gunslinger");
    }

    internal static void Receive(DuelState state, ulong actor)
    {
        if (state.Phase != DuelPhase.None && GameManager.instance.NetworkManager.ServerTime.Time >= state.Until)
            state = default;
        var previous = State;
        State = state;
        DuelFlash.Clear();
        if (previous.InRoom && (!state.InRoom || previous.Chef != state.Chef || previous.Rat != state.Rat ||
            previous.Gun != state.Gun || (state.Phase == DuelPhase.Active && previous.Until != state.Until)))
            Leave(previous);
        // 命中只改回程时刻。若本机已按原截止时间回场，迟到的命中帧不能再把人拉走。
        if (state.Phase == DuelPhase.Hit)
        {
            if (_signed)
                ShowSigns();
            return;
        }
        if (state.Phase != DuelPhase.Active || !DuelStage.Ensure())
            return;

        // 模型或控制权可能晚于首帧。后续帧补齐，但剩余弹量变化不能重置玩家的位置和朝向。
        ShowSigns();
        if (_body is not null || (actor != state.Chef && actor != state.Rat))
            return;
        var player = GameManager.instance.GetControlledPlayerController();
        if (!player || !player.IsSpawned || !player.IsOwner || player.NetworkObjectId != actor ||
            !player.CharacterController || !player.CharacterController.enabled || !GameCamera.instance)
            return;

        if (actor == state.Chef && player is ChefController chef && chef.Visuals && chef.CameraPositionTransform)
        {
            _body = chef;
            _homeLook = chef.CameraPositionTransform.localRotation;
            MoveChef(chef, Spawn(chef, DuelStage.ChefSpawn), DuelStage.ChefYaw, Quaternion.Euler(19f, 0, 0));
        }
        else if (actor == state.Rat && player is RatController rat && rat.AllVisuals && rat.FirstPersonCameraPosition)
        {
            _body = rat;
            _homeLook = rat.FirstPersonCameraPosition.rotation;
            MoveRat(rat, Spawn(rat, DuelStage.RatSpawn), Quaternion.Euler(0, DuelStage.RatYaw, 0));
        }
    }

    // 个人帧短时断流不撤地板。服务器截止时刻到达或对局已经结束时，不依赖下一份结果帧。
    internal static void Tick(bool currentRound)
    {
        if (!currentRound || GameManager.instance.NetworkManager.ServerTime.Time >= State.Until)
            Clear();
        else if (!_signed && State.Phase == DuelPhase.Active)
            ShowSigns();
    }

    internal static void Clear()
    {
        var previous = State;
        State = default;
        DuelFlash.Clear();
        if (previous.InRoom)
            Leave(previous);
    }

    private static void Leave(DuelState previous)
    {
        var player = _body;
        _body = null;
        _signed = false;
        try
        {
            // 只送回实际进场的那具身体。掉线、复活或换局后的新对象即使复用了编号也不挪动。
            if (!player || !player.IsSpawned || !player.IsOwner || !player.CharacterController)
                return;
            // 连接关闭过程中原版传送仍会取相机、访问物权并广播。此时仅就地收回尚未销毁的身体。
            var network = player.NetworkManager;
            if (!GameManager.instance || !GameCamera.instance || !GameCanvas.instance ||
                !network || !network.IsConnectedClient || network.ShutdownInProgress)
            {
                Retreat(player, player is ChefController ?
                    new Vector3(previous.ChefX, previous.ChefY, previous.ChefZ) :
                    new Vector3(previous.RatX, previous.RatY, previous.RatZ));
                return;
            }
            if (player is ChefController chef && player.NetworkObjectId == previous.Chef)
                MoveChef(chef, new Vector3(previous.ChefX, previous.ChefY, previous.ChefZ), previous.ChefYaw, _homeLook);
            else if (player is RatController rat && player.NetworkObjectId == previous.Rat)
                MoveRat(rat, new Vector3(previous.RatX, previous.RatY, previous.RatZ), _homeLook);
        }
        finally
        {
            AwaySign.Return(previous.Chef);
            AwaySign.Return(previous.Rat);
            DuelStage.Clear();
        }
    }

    internal static void Retreat(PlayerController player, Vector3 point)
    {
        var body = player.CharacterController;
        var enabled = body.enabled;
        body.enabled = false;
        var chef = player as ChefController;
        body.transform.position = point;
        var visuals = chef ? chef.Visuals : ((RatController)player).AllVisuals;
        if (visuals)
            visuals.position = point;
        body.enabled = enabled;
    }

    // 地图给的是地面。胶囊的世界尺寸包含缩放，鼠和不同姿态的厨师都保留自己的脚底偏移。
    internal static Vector3 Spawn(PlayerController player, Vector3 floor)
    {
        var body = player.CharacterController;
        return floor + Vector3.up * (body.transform.position.y - body.bounds.min.y + .01f);
    }

    internal static void MoveChef(ChefController chef, Vector3 point, float yaw, Quaternion look)
    {
        var facing = Quaternion.Euler(0, yaw, 0);
        var body = chef.CharacterController.transform;
        var from = body.position;
        var inverse = Quaternion.Inverse(body.rotation);
        Vector3 MovePoint(Transform part) => point + facing * (inverse * (part.position - from));
        var eye = MovePoint(chef.CameraPositionTransform);
        var torso = MovePoint(chef.BodyTargetTransform);
        var left = MovePoint(chef.LeftArmTransform);
        var right = MovePoint(chef.RightArmTransform);
        chef.TeleportTo(point, facing);
        // 原版只传送厨师碰撞体。带相机的模型另做平滑跟随，HardsetPosition 也不处理厨师。
        chef.Visuals.SetPositionAndRotation(point, facing);
        chef.BodyTargetTransform.position = torso;
        chef.CameraPositionTransform.position = eye;
        chef.CameraPositionTransform.localRotation = look;
        SnapArms(chef, left, right);
        SnapNetwork(chef.Visuals);
        SnapCamera(chef, chef.CameraPositionTransform);
        WarpFx.Arrived(chef, from, point);
    }

    // 手臂由独立刚体驱动。败方短晕期间原版不更新手臂目标，旧坐标会把手和枪留在房内。
    private static void SnapArms(ChefController chef, Vector3 left, Vector3 right)
    {
        AccessTools.FieldRefAccess<ChefController, Vector3>(chef, "leftArmTarget") = left;
        AccessTools.FieldRefAccess<ChefController, Vector3>(chef, "rightArmTarget") = right;
        Snap(chef.LeftArmTransform, chef.LeftArmRigidbody, left);
        Snap(chef.RightArmTransform, chef.RightArmRigidbody, right);

        static void Snap(Transform arm, Rigidbody body, Vector3 point)
        {
            body.position = arm.position = point;
            if (!body.isKinematic)
                body.linearVelocity = Vector3.zero;
            SnapNetwork(arm);
        }
    }

    internal static void MoveRat(RatController rat, Vector3 point, Quaternion look)
    {
        // 不沿用另一张地板的起跳高度，也不执行切场前缓存的跳跃。
        AccessTools.FieldRefAccess<RatController, float>(rat, "startJumpY") = point.y;
        AccessTools.FieldRefAccess<RatController, bool>(rat, "inputJumpStart") = false;
        AccessTools.FieldRefAccess<RatController, bool>(rat, "inputJumpEnd") = false;
        // 原版先按当前眼位同步一次模型，再更新眼睛。
        rat.FirstPersonCameraPosition.rotation = look;
        var from = rat.CharacterController.transform.position;
        rat.TeleportTo(point, look);
        SnapCamera(rat, rat.FirstPersonCameraPosition);
        WarpFx.Arrived(rat, from, point);
    }

    private static void SnapCamera(PlayerController player, Transform eye)
    {
        SnapNetwork(eye);
        var camera = GameCamera.instance;
        var game = GameManager.instance;
        if (!game || !camera || camera.InFreeModeOrEndOfGame || game.GetControlledPlayerController() != player)
            return;
        AccessTools.FieldRefAccess<GameCamera, Vector3>(camera, "camVelo") = Vector3.zero;
        if (player is RatController)
            AccessTools.FieldRefAccess<GameCamera, float>(camera, "camYaw") = (eye.eulerAngles.y + 90f) * Mathf.Deg2Rad;
        camera.transform.SetPositionAndRotation(eye.position, eye.rotation);
    }

    // 与碰撞体独立同步的模型和眼位也跳到新位置，避免远端在两间房之间插值。
    private static void SnapNetwork(Transform part)
    {
        if (part.TryGetComponent<NetworkTransform>(out var sync) && sync.IsSpawned &&
            sync.CanCommitToTransform && !sync.InLocalSpace)
            sync.Teleport(part.position, part.rotation, part.localScale);
    }
}
