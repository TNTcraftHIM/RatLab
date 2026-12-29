using RatLab.Advanced;
using RatLab.API;
using UnityEngine;

namespace RatLab.Practice;

// 单机 A。只让本次假鼠拥有计时、镜面与网格。换位不新建假鼠，也不重算结束时间。
[DefaultExecutionOrder(100)]
internal sealed class MirrorSwapLesson : MonoBehaviour
{
    private const float Seconds = 4;
    private static MirrorSwapLesson _live;
    private static string _notice;
    private static float _noticeUntil;
    private RatController _rat;
    private StandIn _pose;
    private MirrorMotion _plane;
    private Vector3 _normal, _ground;
    private float _sourceFloor;
    private double _until;
    private bool _swapped;

    internal static bool Active => _live;
    internal static bool Swapped => _live && _live._swapped;
    internal static Transform Anchor => _live ? _live.transform : null;
    internal static float Left => _live ? Mathf.Max(0, (float)(_live._until - Time.timeAsDouble)) : 0;

    private static bool Playing => Room.Current == Course.Sprint && TrickLesson.Mode == TrickMode.MirrorSwap &&
        Round.Active && GameCamera.instance && GameCanvas.instance && GameCanvas.instance.CurrentScreen is GameScreen;

    private static bool Ready(RatController rat) => Playing && rat && rat == Exercises.Mice[0] && rat.IsSpawned &&
        rat.IsControlled && rat.CanControlCharacter() && rat.CharacterController.enabled &&
        rat.InFirstPersonVar.Value && !rat.IsEmoting && RatStatus.CanLocate(rat) && !rat.GetCurrentDeathZone() &&
        rat.AllVisuals.gameObject.activeInHierarchy;

    internal static void Begin() => End();

    internal static void End()
    {
        var prior = _live;
        _live = null;
        _notice = null;
        if (!prior)
            return;
        SwapCamera.Reset();
        prior.gameObject.SetActive(false);
        Destroy(prior.gameObject);
    }

    private void OnDestroy()
    {
        _pose?.Release();
        if (ReferenceEquals(_live, this))
        {
            _live = null;
            SwapCamera.Reset();
        }
    }

    internal static void Tick()
    {
        if (_live && (Left <= 0 || !Ready(_live._rat)))
            End();
    }

    private static bool Notify(string key)
    {
        _notice = key;
        _noticeUntil = Time.time + 1.4f;
        return false;
    }

    internal static bool Use(RatController rat)
    {
        if (!Ready(rat) || Swapped || (_live && (_live._rat != rat || Left <= 0)))
            return false;
        if (rat.HeldObject)
            return Notify("hands.empty");
        if (!rat.IsGroundedVar.Value || !rat.CharacterController.isGrounded)
            return Notify("mirror.land");
        if (RatStatus.Interacting(rat))
            return Notify("mirror.busy");
        if (_live)
            return _live.Exchange();

        // A 的单只假鼠仍从左右选边，镜面穿过中点。正式分身的施法坐标已改为真鼠起点。
        if (!FieldEffects.Floor(rat.CharacterController.transform.position, out var floor))
            return Notify("mirror.space");
        float yaw = rat.FirstPersonCameraPosition.eulerAngles.y;
        var normal = Quaternion.Euler(0, yaw, 0) * Vector3.right;
        var origin = rat.AllVisuals.position;
        origin.y = floor.point.y;
        var offset = normal * MirrorMotion.Spacing;
        if (Vector3.Dot(offset, rat.SyncedVelocity.Value) > 0)
            offset = -offset;
        if (!FieldEffects.Path(origin, origin + offset, out _))
        {
            offset = -offset;
            if (!FieldEffects.Path(origin, origin + offset, out _))
                return Notify("mirror.space");
        }
        var middle = origin + offset * .5f;
        var echo = new GameObject("Practice · Mirror swap").AddComponent<MirrorSwapLesson>();
        echo._rat = rat;
        echo._ground = middle;
        echo._plane = new MirrorMotion(middle.x, middle.z, yaw);
        echo._normal = normal;
        echo._sourceFloor = middle.y;
        echo._until = Time.timeAsDouble + Seconds;
        echo.transform.position = echo._ground;
        if (!echo.Follow())
        {
            Destroy(echo.gameObject);
            return Notify("mirror.space");
        }
        echo._pose = StandIn.Mirror(echo.transform, rat);
        _live = echo;
        _notice = null;
        SwapCamera.Follow(rat);
        return true;
    }

    private void LateUpdate()
    {
        if (_live != this)
            return;
        Tick();
        if (_live != this)
            return;
        if (!Follow())
        {
            End();
            Notify("mirror.blocked");
            return;
        }
        _pose.Follow();
    }

    private bool Follow()
    {
        var body = _rat.AllVisuals;
        var point = body.position;
        var goal = _plane.Reflect(point.x, point.z, body.eulerAngles.y);
        if (_rat.IsGroundedOrClimbing && FieldEffects.Floor(point, out var hit))
            _sourceFloor = hit.point.y;
        float height = point.y - _sourceFloor;
        float lift = Mathf.Max(0, transform.position.y - _ground.y - FieldEffects.BodyHeight);
        if (!FieldEffects.Path(_ground, new Vector3(goal.X, 0, goal.Z), out var next, lift,
            Mathf.Max(0, height - FieldEffects.BodyHeight)))
            return false;
        _ground = next;
        transform.SetPositionAndRotation(next + Vector3.up * height,
            Quaternion.LookRotation(Vector3.Reflect(body.forward, _normal), Vector3.Reflect(body.up, _normal)));
        return true;
    }

    private bool Exchange()
    {
        if (!MirrorLanding.Try(_rat, _ground, out var from, out var to))
            return Notify("mirror.path");

        // AllVisuals 有约 0.05 秒跟随滞后。用真人碰撞体交换前的位置校正镜面，避免下一帧弹回。
        var body = _rat.CharacterController.transform;
        var offset = body.position - from;
        var middle = (from + to) * .5f;
        _swapped = true;
        _notice = null;
        _rat.TeleportTo(to + offset, _rat.FirstPersonCameraPosition.rotation);
        _ground = from;
        _sourceFloor = to.y;
        _normal = Vector3.ProjectOnPlane(to - from, Vector3.up).normalized;
        _plane = new MirrorMotion(middle.x, middle.z, Mathf.Atan2(-_normal.z, _normal.x) * Mathf.Rad2Deg);
        transform.position = from + offset;
        SwapCamera.Follow(_rat);
        return true;
    }

    internal static (string Goal, string Hint) Lesson(string taunt)
    {
        string notice = _notice != null && Time.time < _noticeUntil ? Room.Lessons[_notice] : null;
        if (!_live)
            return (Room.Lessons.Prompt("mirror.send", taunt), notice ?? Room.Lessons.Prompt("mirror.window", taunt, Seconds));
        if (Swapped)
            return (Room.Lessons["mirror.used"], Room.Lessons.Format("mirror.timer", Left));
        return (Room.Lessons.Prompt("mirror.swap", taunt, Left), notice ?? Room.Lessons["mirror.strafe"]);
    }
}
