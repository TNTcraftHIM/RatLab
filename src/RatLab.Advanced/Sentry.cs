using System.Collections.Generic;
using UnityEngine;

namespace RatLab.Advanced;

/// <summary>只有房主从稻草人的固定眼位采样。预警按鼠身体计时，警报只带假人的身份。</summary>
internal static class Sentry
{
    public const int DefaultWatchTenths = 6;
    public static double Seconds => Plugin.WatchTenths / 10d;
    private const double Interval = .05;
    // 服务器时钟与“首次看见 + 时长”分别取整，跨过同一拍时可能相差一个浮点尾数。
    private const double Epsilon = 1e-9;
    private const float Range = 10f;
    private static readonly float HalfHeight = Mathf.Tan(ChefBot.BotFov * Mathf.Deg2Rad * .5f);
    private static Dictionary<ulong, double> _seen = new();
    private static Dictionary<ulong, double> _scan = new();
    private static ChefController _chef;
    private static Transform _anchor;
    private static Vector3 _eye;
    private static Quaternion _inverse;
    private static int _walls;
    private static double _start, _last;
    private static bool _alerted, _cleared;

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
        // 还原站立时的头部高度，之后真人俯卧或假人折返时晃动都不改变视线。
        float height = chef.HeadTransform.position.y - chef.CharacterController.transform.position.y +
            chef.DefaultBodyPosition.position.y - chef.BodyTargetTransform.position.y;
        _eye = anchor.position + Vector3.up * height;
        _inverse = Quaternion.Inverse(anchor.rotation);
        _walls = LayerMask.GetMask("Default", "DontPush", "Cage") | chef.Bot.VisibilityMask.value;
    }

    public static void Reset()
    {
        _cleared |= _seen.Count != 0;
        _seen.Clear();
        _scan.Clear();
        _chef = null;
        _anchor = null;
        _alerted = false;
    }

    public static bool Tick()
    {
        if (_chef is not null && (!Plugin.Active || !_chef || !_chef.IsSpawned || !_chef.IsServer ||
            !_anchor || _chef.IsHoldingItem || _chef.NetworkManager.ServerTime.Time >= _start + Balance.ScarecrowSeconds))
            Reset();
        bool changed = _cleared;
        _cleared = false;
        if (!_chef || _alerted)
            return changed;

        double now = _chef.NetworkManager.ServerTime.Time;
        if (now + Epsilon < _last + Interval)
            return changed;
        // 只继承上一次采样也看见的身体。长时间没有采样不能算作连续暴露。
        bool gap = now > _last + 4 * Interval + Epsilon;
        _last = now;
        _scan.Clear();
        foreach (var rat in GameManager.instance.RatControllers)
        {
            if (!RatStatus.CanLocate(rat) || rat == Projection.Body || !RatStatus.CurrentBody(rat) || !Visible(rat))
                continue;
            ulong actor = rat.NetworkObjectId;
            if (gap || !_seen.TryGetValue(actor, out double until))
            {
                until = now + Seconds;
                changed = true;
            }
            if (now + Epsilon >= until)
            {
                _alerted = true;
                _seen.Clear();
                _scan.Clear();
                Session.Emit(new Cast { Kind = EffectKind.Alert, Actor = _chef.NetworkObjectId, Start = _start });
                return true;
            }
            _scan[actor] = until;
        }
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
            var local = _inverse * (point.position - _eye);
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
