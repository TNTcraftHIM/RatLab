using System.Collections.Generic;
using RatLab.API;
using UnityEngine;

namespace RatLab.Advanced;

/// <summary>预警名单中的每只鼠在首次响起脚步时标记一次。第二声仅复核听见过的身体。</summary>
internal static partial class Listening
{
    private static readonly HashSet<ulong> Warned = new();
    private static readonly HashSet<ulong> Detected = new();
    private static Listen _clock;
    private static ListenTimings _timings;
    private static ChefController _listener;
    private static ulong _owner;
    private static Vector3 _mark;
    internal static int FirstHitFrame { get; private set; }

    internal static void Start(ListenTimings timings)
    {
        ClearTargets();
        _timings = timings;
        _clock = new Listen(timings);
    }

    public static void Reset()
    {
        ClearTargets();
        _clock = null;
        _timings = default;
    }

    internal static float FollowLeft(double now) =>
        _clock != null && _clock.CanFollow(now, Detected.Count > 0) ? (float)System.Math.Max(0, _clock.FollowUntil - now) : 0f;

    internal static float RootLeft(double now) =>
        _clock != null ? (float)System.Math.Max(0, ActiveRootUntil - now) : 0f;

    private static void ClearTargets()
    {
        _listener = null;
        _owner = 0;
        _mark = default;
        FirstHitFrame = -1;
        Warned.Clear();
        Detected.Clear();
    }

    private static bool Eligible(RatController rat) =>
        RatStatus.CanLocate(rat) && rat.CharacterController && RatStatus.CurrentBody(rat);

    // 主冷却可能先于第二声结束。重新敲锅会清空名单，命中时须等定身结束，打空不占用。
    private static double ActiveRootUntil => Detected.Count > 0 ? _clock.RootUntil : 0;

    public static bool Begin(ChefController chef)
    {
        double now = chef.NetworkManager.ServerTime.Time;
        if (chef.IsHoldingItem || now < ActiveRootUntil || !_clock.TryBegin(now))
            return false;

        ClearTargets();
        _listener = chef;
        _owner = chef.OwnerClientId;
        foreach (var rat in GameManager.instance.RatControllers)
        {
            if (Eligible(rat))
                Warned.Add(rat.NetworkObjectId);
        }
        return true;
    }

    public static bool Follow(ChefController chef, double now)
    {
        if (chef != _listener || chef.OwnerClientId != _owner || chef.IsHoldingItem ||
            _clock is null || !_clock.TryFollow(now, Detected.Count > 0))
            return false;

        // 追加即停听。只给此刻已听见的身体预警，前摇结束再复核它们能否被探测。
        Warned.Clear();
        Warned.UnionWith(Detected);
        Detected.Clear();
        return true;
    }

    public static bool Resolve()
    {
        if (_listener is null || _clock is null)
            return false;
        var game = GameManager.instance;
        double now = game.NetworkManager.ServerTime.Time;
        if (!_listener || !_listener.IsSpawned || (!game.InTestModeVar.Value && Round.ControlledPlayer(_owner) != _listener))
        {
            _clock.Cancel();
            ClearTargets();
            return true;
        }
        if (!_clock.Pending)
        {
            if (_clock.Expired(now, Detected.Count > 0))
                ClearTargets();
            return false;
        }

        bool changed = _clock.Advance(now);
        bool sample = _clock.Stage == Cue.Listening || (_clock.Follow && changed);
        if (!sample || Warned.Count == Detected.Count)
            return changed;
        foreach (var rat in game.RatControllers)
        {
            if (!rat || !Warned.Contains(rat.NetworkObjectId) || Detected.Contains(rat.NetworkObjectId) || !Eligible(rat))
                continue;
            if (!_clock.Follow)
            {
                var velocity = rat.SyncedVelocity.Value;
                if (!Listen.Footstep(rat.IsGroundedVar.Value, velocity.x, velocity.z))
                    continue;
            }

            changed = true;
            Detected.Add(rat.NetworkObjectId);
            if (!_clock.Follow && Detected.Count == 1)
                FirstHitFrame = Time.frameCount;
            // 首声命中时刻各不相同，逐个单发快照。第二声仍随定身帧发送首个位置。
            Vector3 point = rat.CharacterController.transform.position;
            if (_clock.Follow && Detected.Count == 1)
                _mark = point;
            else
                Session.Emit(new Cast
                {
                    Kind = EffectKind.Echo,
                    Actor = rat.NetworkObjectId,
                    Start = _clock.Follow ? _clock.Until : now + _timings.MarkerSeconds,
                    X = point.x,
                    Y = point.y,
                    Z = point.z
                }, _owner);
        }
        return changed;
    }

    public static void Write(PlayerController player, ref Frame frame)
    {
        if (_clock is null)
            return;
        bool chef = player is ChefController;
        if (chef ? player != _listener || player.OwnerClientId != _owner : !Warned.Contains(player.NetworkObjectId))
            return;

        bool hit = chef ? Detected.Count > 0 : Detected.Contains(player.NetworkObjectId);
        var (cue, until) = _clock.Feedback(chef, hit);
        double now = player.NetworkManager.ServerTime.Time;
        if (until <= now)
            return;

        frame.Sequence = _clock.Sequence;
        frame.CueUntil = until;
        frame.Cue = cue;
        if (chef && cue == Cue.Rooted)
        {
            frame.X = _mark.x;
            frame.Y = _mark.y;
            frame.Z = _mark.z;
        }
    }
}
