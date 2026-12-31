using System.Collections.Generic;
using UnityEngine;

namespace RatLab.Advanced;

/// <summary>房主从机器厨师的当前眼位采样。持续看见且已追到身边，才扣住一只鼠并报警。</summary>
internal static partial class Sentry
{
    public const int DefaultWatchTenths = 6;
    public static double Seconds => Plugin.WatchTenths / 10d;
    internal static Vector3? Target { get; private set; }
    private const double Interval = .05;
    // 服务器时钟与“首次看见 + 时长”分别取整，跨过同一拍时可能相差一个浮点尾数。
    private const double Epsilon = 1e-9;
    private const float Range = 10f;
    private static readonly float HalfHeight = Mathf.Tan(ChefBot.BotFov * Mathf.Deg2Rad * .5f);
    // 站立眼高下平视会在追近时丢掉脚边的鼠。视锥整体向下转，仍使用原版视角和两点遮挡检查。
    private static readonly Quaternion InversePitch = Quaternion.Inverse(Quaternion.Euler(14f, 0, 0));
    private static Dictionary<ulong, double> _seen = new();
    private static Dictionary<ulong, double> _scan = new();
    private static ChefController _chef;
    private static Transform _anchor;
    private static float _height;
    private static Vector3 _eye;
    private static Quaternion _inverse;
    private static int _walls;
    private static double _start, _last;
    private static bool _cleared;

    public static void Watch(ChefController chef, Transform anchor, double start)
    {
        if (!Plugin.Active || !chef || !chef.IsServer || !chef.IsSpawned || !anchor ||
            (_chef == chef && _start == start))
            return;
        Reset();
        _chef = chef;
        _anchor = anchor;
        _start = start;
        _last = double.NegativeInfinity;
        // 只取真人站立时的眼高，之后真人的走动、转头和俯卧均不影响视线。
        _height = chef.HeadTransform.position.y - chef.CharacterController.transform.position.y +
            chef.DefaultBodyPosition.position.y - chef.BodyTargetTransform.position.y;
        _walls = LayerMask.GetMask("Default", "DontPush", "Cage") | chef.Bot.VisibilityMask.value;
    }

    public static void Reset()
    {
        _cleared |= _seen.Count != 0 || _held is not null;
        _seen.Clear();
        _scan.Clear();
        _held = null;
        _chef = null;
        _anchor = null;
        Target = null;
    }

    public static bool Tick()
    {
        if (_chef is not null && (!Plugin.Active || !_chef || !_chef.IsSpawned || !_chef.IsServer ||
            !_anchor || _chef.NetworkManager.ServerTime.Time >= _start + Warden.DurationFor(_chef.OwnerClientId)))
            Reset();
        bool changed = _cleared;
        _cleared = false;
        if (!_chef)
            return changed;
        if (_held is not null)
            return !Holding || !RatStatus.CurrentBody(_held) || _held.EnteredObject ? Release() : changed;

        double now = _chef.NetworkManager.ServerTime.Time;
        if (now + Epsilon < _last + Interval)
            return changed;
        // 只继承上一次采样也看见的身体。长时间没有采样不能算作连续暴露。
        bool gap = now > _last + 4 * Interval + Epsilon;
        _last = now;
        _eye = _anchor.position + Vector3.up * _height;
        _inverse = Quaternion.Inverse(_anchor.rotation);
        Target = null;
        float nearest = float.PositiveInfinity;
        RatController catchable = null;
        float closest = float.PositiveInfinity;
        _scan.Clear();
        foreach (var rat in GameManager.instance.RatControllers)
        {
            if (!rat || !rat.IsSpawned || rat == Projection.Body || !rat.CharacterController ||
                !WithinRange(rat) || !RatStatus.CanLocate(rat) || !RatStatus.CurrentBody(rat) ||
                Puppet.IsActor(rat) || Puppet.IsPropActor(rat) || !Visible(rat))
                continue;
            var point = rat.CharacterController.transform.position;
            float distance = (point - _eye).sqrMagnitude;
            if (distance < nearest)
            {
                nearest = distance;
                Target = point;
            }
            ulong actor = rat.NetworkObjectId;
            if (gap || !_seen.TryGetValue(actor, out double until))
            {
                until = now + Seconds;
                changed = true;
            }
            if (now + Epsilon >= until && distance < closest && InReach(rat))
            {
                catchable = rat;
                closest = distance;
            }
            _scan[actor] = until;
        }
        if (catchable && TryHold(catchable))
            return true;
        changed |= _scan.Count != _seen.Count;
        (_seen, _scan) = (_scan, _seen);
        return changed;
    }

    public static void Write(PlayerController player, ref Frame frame)
    {
        if (player is RatController rat && _seen.TryGetValue(rat.NetworkObjectId, out double until))
        {
            frame.Cue = Cue.Watched;
            frame.CueUntil = until;
        }
    }

    // 在调用 CanLocate 的重叠检测前，先按与 Visible 相同的可见点排除超出视距的鼠。
    private static bool WithinRange(RatController rat)
    {
        if (rat.VisibilityCheckPoints == null)
            return false;
        int count = 0;
        // 预筛给旋转矩阵的浮点舍入留余量，实际视距仍由 Visible 按 Range 裁决。
        const float limit = Range * Range + .01f;
        foreach (var point in rat.VisibilityCheckPoints)
            if (point && (point.position - _eye).sqrMagnitude <= limit && ++count == 2)
                return true;
        return false;
    }

    // 原版机器人要求至少两个鼠身可见点，视锥不能借用仍跟随真人转动的组件。
    private static bool Visible(RatController rat)
    {
        var hiding = rat.HideInObjectHelper;
        if (hiding && hiding.IsInObject && !hiding.VisibleToCamera(_eye))
            return false;
        int count = 0;
        foreach (var point in rat.VisibilityCheckPoints)
        {
            if (!point)
                continue;
            var local = InversePitch * (_inverse * (point.position - _eye));
            if (local.sqrMagnitude > Range * Range ||
                !MoleView.OnScreen(local.x, local.y, local.z, .1f, Range, HalfHeight, ChefBot.BotAspect) ||
                Physics.Linecast(point.position, _eye, out _, _walls, QueryTriggerInteraction.Ignore))
                continue;
            if (++count == 2)
                return true;
        }
        return false;
    }
}
