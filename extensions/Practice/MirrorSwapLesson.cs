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

    private static bool Notify(string text)
    {
        _notice = text;
        _noticeUntil = Time.time + 1.4f;
        return false;
    }

    internal static bool Use(RatController rat)
    {
        if (!Ready(rat) || Swapped || (_live && (_live._rat != rat || Left <= 0)))
            return false;
        if (rat.HeldObject)
            return Notify("先放下手里的东西");
        if (!rat.IsGroundedVar.Value || !rat.CharacterController.isGrounded)
            return Notify("落地后再试");
        if (RatStatus.Interacting(rat))
            return Notify("先结束手上的操作");
        if (_live)
            return _live.Exchange();

        // 选边和落点仍由原镜像裁决。单机 Session.Emit 同步把这一次结果交给 Show。
        if (!FieldEffects.TryDecoy(rat) || !_live)
            return Notify("两侧空间不足，换个地方再试");
        _notice = null;
        return true;
    }

    internal static void Show(Cast cast)
    {
        if (_live || !Playing || cast.Kind != EffectKind.Rat)
            return;
        var rat = Exercises.Mice[0];
        if (!Ready(rat) || cast.Actor != rat.NetworkObjectId)
            return;
        var echo = new GameObject("Practice · Mirror swap").AddComponent<MirrorSwapLesson>();
        echo._rat = rat;
        echo._ground = new Vector3(cast.X, cast.Y, cast.Z);
        echo._plane = new MirrorMotion(cast.X, cast.Z, cast.Yaw);
        echo._normal = Quaternion.Euler(0, cast.Yaw, 0) * Vector3.right;
        echo._sourceFloor = cast.Y;
        echo._until = Time.timeAsDouble + Seconds;
        echo.transform.position = echo._ground;
        if (!echo.Follow())
        {
            Destroy(echo.gameObject);
            return;
        }
        echo._pose = StandIn.Mirror(echo.transform, rat);
        _live = echo;
        SwapCamera.Follow(rat);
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
            Notify("假鼠前方没路了，换个方向再试");
            return;
        }
        _pose.Follow();
    }

    private bool Follow()
    {
        var body = _rat.AllVisuals;
        var point = body.position;
        var goal = _plane.Reflect(point.x, point.z, body.eulerAngles.y);
        if (_rat.IsGroundedOrClimbing && MirrorGround.Floor(point, out var hit))
            _sourceFloor = hit.point.y;
        float height = point.y - _sourceFloor;
        float lift = Mathf.Max(0, transform.position.y - _ground.y - .11f);
        if (!MirrorGround.Path(_ground, new Vector3(goal.X, 0, goal.Z), out var next, lift, Mathf.Max(0, height - .11f)))
            return false;
        _ground = next;
        transform.SetPositionAndRotation(next + Vector3.up * height,
            Quaternion.LookRotation(Vector3.Reflect(body.forward, _normal), Vector3.Reflect(body.up, _normal)));
        return true;
    }

    private bool Exchange()
    {
        if (!MirrorLanding.Try(_rat, _ground, out var from, out var to))
            return Notify("两边都要能站稳，中间不能有障碍");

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
        string notice = Time.time < _noticeUntil ? _notice : null;
        if (!_live)
            return ($"空手按 {taunt} 放出假鼠", notice ?? $"4 秒内再按 {taunt}，和假鼠换位一次");
        if (Swapped)
            return ("已换位，假鼠从原处继续跑", $"假鼠还剩 {Left:F1} 秒    这次不能再换");
        return ($"再按 {taunt} 换位    还剩 {Left:F1} 秒", notice ?? "左右移动拉开距离，假鼠碰墙就会消失");
    }
}
