using UnityEngine;

namespace RatLab.Advanced;

// 只有两位当事人收到题面。各自在拥有端搬动原身体，原生鼠视角、语音和碗下移动保持原样。
internal static class GambleView
{
    private static Viewer _viewer;
    private static RatController _waiting;
    private static uint _epoch, _turn;
    internal static GambleNotice State => _viewer?.Notice ?? default;
    internal static bool Active => _viewer != null && _viewer.Playing;
    internal static bool Visible => BowlHud.Visible;
    internal static byte Answer => _viewer?.Answer ?? 0;

    // 碗下仍由原版第三人称绕身。只在本机选碗时借用静止鼠眼的视野，离碗后原版照常设定。
    internal static void WidenBowlView(GameCamera rig)
    {
        if (Gamble.Idle || Gamble.Phase != GambleResult.Pending || rig.InFreeModeOrEndOfGame || !rig.Cam ||
            !GameCanvas.instance || GameCanvas.instance.CurrentScreen is not GameScreen ||
            !GameManager.instance || GameManager.instance.GetControlledPlayerController() is not RatController rat ||
            !rat || !rat.IsOwner || !rat.IsControlled || !Gamble.Contains(rat) || rat.InFirstPersonVar.Value)
            return;
        var bowl = rat.EnteredObject;
        if (BowlProps.Contains(bowl) && bowl.IsSpawned && bowl.EnteredBy == rat)
            rig.Cam.fieldOfView = rig.FirstPersonRatFov;
    }

    // 只在揭开遮挡时取一次当前方向。已经松开的玩家无需额外再按一次。
    internal static void AwaitMove(RatController rat)
    {
        _waiting = rat;
        SampleMove(rat);
    }

    internal static void SampleMove(RatController rat)
    {
        // GetMove 和原版移动读同一动作，含键盘合成方向和手柄死区。
        if (ReferenceEquals(_waiting, rat) && rat && rat.IsControlled && InputController.instance &&
            InputController.instance.GetMove().sqrMagnitude == 0f)
            _waiting = null;
    }

    internal static bool WaitForRelease(RatController rat) =>
        ReferenceEquals(_waiting, rat) && rat && rat.IsControlled && Gamble.Phase == GambleResult.Pending &&
        rat.EnteredObject is RatEnterable bowl && BowlProps.Contains(bowl) && bowl.EnteredBy == rat;

    internal static void Receive(GambleNotice notice)
    {
        uint epoch = Session.Epoch;
        if (!notice.Valid || epoch == 0 || !GameManager.instance)
            return;
        if (_epoch != epoch)
            Clear();
        if (notice.Result != GambleResult.Preparing)
        {
            _viewer?.Apply(notice);
            return;
        }

        var player = GameManager.instance.GetControlledPlayerController();
        if (notice.Turn <= _turn || !player || !player.IsOwner || !player.IsSpawned ||
            player.NetworkObjectId != notice.Actor || !LocalView.TryGetActorFrame(player, out var frame))
            return;
        bool eligible = notice.Side == GambleSide.Chef
            ? player is ChefController && frame.Job == Job.Chef && frame.Style == ChefStyle.Gambler
            : player is RatController && frame.Job is not (Job.Chef or Job.Ghost or Job.Mole);
        double left = notice.Until - player.NetworkManager.ServerTime.Time;
        if (!eligible || !(left > 0 && left <= GambleRules.PrepareSeconds + 1))
            return;
        _viewer?.Leave();
        _epoch = epoch;
        _turn = notice.Turn;
        _viewer = new Viewer(player, notice);
    }

    internal static void Tick()
    {
        var viewer = _viewer;
        if (viewer == null)
            return;
        if (_epoch != Session.Epoch || !GameManager.instance ||
            GameManager.instance.GetControlledPlayerController() != viewer.Body || !viewer.Tick())
        {
            // 保留本局收过的回合号，迟到的准备通知不能再次传人。
            _viewer = null;
            viewer.Leave();
            BowlHud.Reset();
            return;
        }

        var state = viewer.Notice;
        if (state.Side == GambleSide.Rat && state.Result == GambleResult.Pending)
            state.Bowl = viewer.Answer;
        BowlHud.Draw(state);
    }

    internal static void Clear()
    {
        var viewer = _viewer;
        _viewer = null;
        _epoch = _turn = 0;
        try
        {
            viewer?.Leave();
        }
        finally
        {
            BowlHud.Reset();
        }
    }

    // 单练时同一连接拥有两具身体，各持一份与联机相同的进出场记录。
    internal sealed class Viewer
    {
        internal readonly PlayerController Body;
        internal GambleNotice Notice { get; private set; }
        internal bool Playing => Notice.Result is GambleResult.Preparing or GambleResult.Pending or
            GambleResult.Lifting or GambleResult.Chasing;
        internal byte Answer => Notice.Result is GambleResult.Preparing or GambleResult.Pending ? _slot : (byte)0;

        private readonly byte _slot;
        private readonly bool _guest;
        private bool _built, _moved, _ready;
        private Vector3 _home;
        private Quaternion _look;
        private float _yaw;
        private ChefMovementState _posture;
        private bool _first;

        internal Viewer(PlayerController body, GambleNotice notice)
        {
            Body = body;
            Notice = notice;
            _slot = notice.Side == GambleSide.Rat ? notice.Bowl : (byte)0;
            _guest = !body.IsServer;
        }

        internal void Apply(GambleNotice next)
        {
            if (!Playing || next.Turn != Notice.Turn || next.Actor != Notice.Actor || next.Side != Notice.Side ||
                next.Result == GambleResult.Preparing || next.Result == Notice.Result)
                return;
            if (next.Result switch
            {
                GambleResult.Pending => !_ready || Notice.Result != GambleResult.Preparing,
                GambleResult.Lifting => Notice.Result != GambleResult.Pending,
                GambleResult.Chasing => Notice.Result != GambleResult.Lifting,
                _ => false
            })
                return;
            Notice = next;
            if (Body is RatController rat)
            {
                if (next.Result == GambleResult.Pending)
                    AwaitMove(rat);
                else if (ReferenceEquals(_waiting, rat))
                    _waiting = null;
            }
            // 结果消息可能比原生抓取变量早一帧。持有人到齐之前不要在鼠脚下撤掉房间。
            if (!Playing && !WaitingForGrip)
                Leave();
        }

        private bool WaitingForGrip => Notice.Result == GambleResult.Hit && Body is RatController rat &&
            rat && !rat.IsHeldByChef;

        internal bool Tick()
        {
            if (!Body || !Body.IsSpawned || !Body.IsOwner || Body.NetworkObjectId != Notice.Actor ||
                !Body.NetworkManager || !Body.NetworkManager.IsConnectedClient)
                return false;
            // 等待房主推进阶段，短暂延迟不能在两份通知之间拆掉脚下的场地。
            double left = Notice.Until - Body.NetworkManager.ServerTime.Time;
            if (!Playing)
            {
                if (_moved && (!WaitingForGrip || left <= 0))
                    Leave();
                return left > 0;
            }
            if (left <= -1)
                return false;
            if (!_ready && left > 0)
                Prepare();
            return true;
        }

        private void Prepare()
        {
            if (!_built)
            {
                if (_guest && !BowlStage.Ensure())
                    return;
                _built = true;
            }
            if (!_moved)
            {
                // 原物权与三碗可能迟到。先等手上物品放妥，再移动身体。
                if (Body.HeldObject || !Body.CharacterController || !Body.CharacterController.enabled ||
                    !GameCamera.instance || !GameCanvas.instance ||
                    (_guest && !BowlProps.Sync(Notice.Left, Notice.Middle, Notice.Right)))
                    return;
                _home = Body.CharacterController.transform.position;
                if (Body is ChefController chef && chef.Visuals && chef.CameraPositionTransform)
                {
                    _yaw = chef.CharacterController.transform.eulerAngles.y;
                    _look = chef.CameraPositionTransform.localRotation;
                    _posture = chef.MovementStateVar.Value;
                    _moved = true;
                    chef.MovementStateVar.Value = ChefMovementState.Default;
                    DuelView.MoveChef(chef, DuelView.Spawn(chef, BowlStage.ChefSpawn),
                        BowlStage.ChefYaw, Quaternion.Euler(14, 0, 0));
                }
                else if (Body is RatController rat && rat.AllVisuals && rat.FirstPersonCameraPosition)
                {
                    _look = rat.FirstPersonCameraPosition.rotation;
                    _first = rat.InFirstPersonVar.Value;
                    _moved = true;
                    DuelView.MoveRat(rat, BowlProps.RatFoot(rat, _slot), Quaternion.LookRotation(Vector3.back));
                }
                else
                    return;
                Physics.SyncTransforms();
            }
            if (!BowlStage.Contains(Body.CharacterController.transform.position))
                return;
            if (Body is RatController mouse)
            {
                // 房主收到鼠身位置后才执行原生入碗。双向占用到齐才允许厨师看见三碗。
                mouse.AllVisuals.gameObject.SetActive(false);
                var bowl = BowlProps.At(_slot);
                if (!bowl || !bowl.IsSpawned || bowl.EnteredBy != mouse || mouse.EnteredObject != bowl)
                    return;
            }
            else if (!CoveredMouse())
                return;
            _ready = true;
            Session.ReadyGamble(Notice.Turn, Notice.Actor);
        }

        // 厨师端不能只凭自己的传送完成就移走遮挡。等同一房间的原生占用关系也已同步。
        private static bool CoveredMouse()
        {
            foreach (var rat in GameManager.instance.RatControllers)
                if (rat && rat.IsSpawned && rat.CharacterController &&
                    BowlStage.Contains(rat.CharacterController.transform.position) &&
                    rat.EnteredObject is RatEnterable bowl && bowl && bowl.IsSpawned && bowl.EnteredBy == rat &&
                    BowlProps.Contains(bowl))
                    return true;
            return false;
        }

        internal void Leave()
        {
            if (ReferenceEquals(_waiting, Body))
                _waiting = null;
            try
            {
                if (!_moved)
                    return;
                _moved = false;
                if (!Body || !Body.IsOwner || !Body.IsSpawned || Body.NetworkObjectId != Notice.Actor ||
                    !Body.CharacterController)
                    return;
                var network = Body.NetworkManager;
                if (!network || !network.IsConnectedClient || network.ShutdownInProgress ||
                    !GameManager.instance || !GameCamera.instance || !GameCanvas.instance)
                {
                    DuelView.Retreat(Body, _home);
                    return;
                }
                if (Body is ChefController chef)
                {
                    chef.MovementStateVar.Value = _posture;
                    DuelView.MoveChef(chef, _home, _yaw, _look);
                }
                else if (Body is RatController rat)
                {
                    // 抓取成功由原版持有人锚点接走，不能在旧鼠位和厨师手里来回闪。
                    if (rat.IsHeldByChef)
                        return;
                    rat.InFirstPersonVar.Value = _first;
                    if (rat.AllVisuals && !rat.EnteredObject)
                        rat.AllVisuals.gameObject.SetActive(true);
                    DuelView.MoveRat(rat, _home, _look);
                }
                Physics.SyncTransforms();
            }
            catch (System.Exception error)
            {
                Debug.LogException(error);
                if (Body && Body.IsSpawned && Body.IsOwner && Body.CharacterController)
                    DuelView.Retreat(Body, _home);
            }
            finally
            {
                // 旁观房主也持有裁决用的场地和碗。这里只清理客机自己建的部分。
                if (_guest && _built)
                {
                    _built = false;
                    try
                    {
                        BowlProps.Clear();
                    }
                    finally
                    {
                        BowlStage.Clear();
                    }
                }
            }
        }
    }
}
