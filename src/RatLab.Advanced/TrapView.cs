using System.Collections.Generic;
using UnityEngine;

namespace RatLab.Advanced;

/// <summary>各端按同一只受伤鼠的移动播放短促痛叫。原夹留在触发处供厨师复位。</summary>
internal sealed class TrapView
{
    private const float CryDelay = .4f;
    private static readonly List<TrapView> AttachedRats = new();
    private readonly ulong _actor;
    private readonly double _start;
    private float _received, _nextCry;
    private RatController _rat;

    private TrapView(Cast cast)
    {
        _actor = cast.Actor;
        _start = cast.Start;
        _received = Time.unscaledTime;
        // 伤势可能比原版晕态先到。首帧不能沿用受伤前的跑动立即叫出声。
        _nextCry = Time.time + CryDelay;
        Bind();
    }

    internal static bool Attached(RatController rat)
    {
        if (!rat || !rat.IsSpawned || !LocalView.InMatch)
            return false;
        foreach (var trap in AttachedRats)
            if (trap._actor == rat.NetworkObjectId && trap._rat == rat)
                return true;
        return false;
    }

    internal static void Apply(Cast cast)
    {
        static bool Finite(float value) => value is > float.NegativeInfinity and < float.PositiveInfinity;
        var game = GameManager.instance;
        if (!game || !game.NetworkManager || cast.Yaw is not (-1 or 0 or SnareRules.Distance) ||
            !(cast.Start >= 0 && cast.Start < double.PositiveInfinity) || !Finite(cast.X) || !Finite(cast.Y) || !Finite(cast.Z))
            return;
        if (cast.Yaw == -1)
        {
            TrapPreview.Mark(cast, game.NetworkManager.ServerTime.Time);
            return;
        }
        for (int i = 0; i < AttachedRats.Count; i++)
        {
            var trap = AttachedRats[i];
            if (trap._actor != cast.Actor)
                continue;
            if (trap._start > cast.Start)
                return;
            // 每秒补发的是同一次受伤。只续期，不重置痛叫间隔。
            if (cast.Yaw > 0 && trap._start == cast.Start)
            {
                trap._received = Time.unscaledTime;
                return;
            }
            AttachedRats.RemoveAt(i);
            break;
        }
        if (cast.Yaw > 0)
            AttachedRats.Add(new TrapView(cast));
    }

    private void Bind()
    {
        foreach (var rat in GameManager.instance.RatControllers)
            if (rat && rat.IsSpawned && rat.NetworkObjectId == _actor)
            {
                _rat = rat;
                return;
            }
    }

    internal static void Draw(Frame frame)
    {
        var game = GameManager.instance;
        if (!game || !game.NetworkManager || frame.TrapMeters < 0)
        {
            Clear();
            return;
        }
        var chef = game.GetControlledPlayerController() as ChefController;
        TrapPreview.Draw(chef && chef.IsSpawned && chef.NetworkObjectId == frame.Actor ? chef : null);
        for (int i = AttachedRats.Count - 1; i >= 0; i--)
            if (!AttachedRats[i].Follow())
                AttachedRats.RemoveAt(i);
    }

    private bool Follow()
    {
        if (Time.unscaledTime - _received > 2.5f)
            return false;
        // 补发可能早于对应网络对象生成。绑定后只跟随这个身体，不转移给复用编号的新鼠。
        if (ReferenceEquals(_rat, null))
        {
            Bind();
            if (!_rat)
                return true;
        }
        if (!_rat || !_rat.IsSpawned || _rat.NetworkObjectId != _actor)
            return false;
        // 原版 moveTimer 在停步时清零。短暂起步、被抱、跳跃和眩晕都不叫，点按移动也不能连响。
        var speed = _rat.SyncedVelocity.Value;
        if (Time.time >= _nextCry && _rat.moveTimer >= CryDelay &&
            _rat.IsGroundedVar.Value && Listen.Audible(speed.x, speed.z) && _rat.CharacterController &&
            _rat.CharacterController.enabled && RatStatus.CanLocate(_rat) && !Projection.IsBody(_rat) &&
            GameCamera.instance && !_rat.FallDamageSound.IsNull)
        {
            _nextCry = Time.time + 2f;
            // 只借原版受伤短音。Play 处理三维距离和遮挡，不触发摔伤、眩晕或嘲讽。
            _rat.FallDamageSound.Play(_rat.CharacterController.transform.position);
        }
        return true;
    }

    internal static void Clear()
    {
        AttachedRats.Clear();
        TrapPreview.Clear();
    }
}
