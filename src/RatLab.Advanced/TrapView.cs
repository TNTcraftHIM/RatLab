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
    private float _progress, _clock;
    private int _flags;
    private bool _cried, _untrapCried;
    private PoisonClock _poison;
    private RatController _rat;
    private RatReviveInteractable _revive;

    private TrapView(Cast cast)
    {
        _actor = cast.Actor;
        _start = cast.Start;
        Update(cast);
        // 伤势可能比原版晕态先到。首帧不能沿用受伤前的跑动立即叫出声。
        _nextCry = Time.time + CryDelay;
        Bind();
    }

    private void Update(Cast cast)
    {
        _received = Time.unscaledTime;
        _progress = cast.X;
        _flags = (int)cast.Y;
        _clock = cast.Z;
        if (Hold == 0)
            _untrapCried = false;
    }

    private int Hold => _flags & ~TrapSignal.Done;

    private static TrapView Find(RatController rat)
    {
        if (rat && rat.IsSpawned && LocalView.CurrentRound)
            foreach (var trap in AttachedRats)
                if (trap._actor == rat.NetworkObjectId && ReferenceEquals(trap._rat, rat))
                    return trap;
        return null;
    }

    internal static bool Attached(RatController rat) => Find(rat) != null;
    internal static bool HelpIdle(RatController rat) =>
        Find(rat) is { } view && TrapSnare.HelpIdle(rat, ref view._revive);
    internal static bool Caught(RatController rat) => Find(rat)?.Hold is TrapSignal.Stunned or TrapSignal.Awake;
    internal static bool Awake(RatController rat) => Find(rat)?.Hold == TrapSignal.Awake;
    internal static float SecondsLeft(RatController rat) => Find(rat) is { Hold: TrapSignal.Awake } view
        ? Mathf.Max(0, view._clock - (Time.unscaledTime - view._received)) : 0;
    internal static double InjuryStart(RatController rat) => Find(rat)?._start ?? -1;
    internal static float CareProgress(RatController rat) => Find(rat)?._progress ?? 0f;
    internal static float CareElapsed(RatController rat) => Find(rat) is { Hold: 0 } view ? view._clock : 0f;
    internal static bool CueDone(RatController rat) => Find(rat) is { Hold: 0 } view && (view._flags & TrapSignal.Done) != 0;
    internal static bool UntrapDone(RatController rat) => Find(rat) is { Hold: not 0 } view && (view._flags & TrapSignal.Done) != 0;
    internal static bool Poisoned(RatController rat) => Find(rat) is { _poison.Active: true };

    // 恢复计时的通知可能比身体坐标先到。等队友真正回到餐厅再指路。
    internal static bool ShowPoisonMarker(RatController rat)
    {
        if (Find(rat) is not { _poison.Active: true, _poison.Paused: false })
            return false;
        var position = rat.CharacterController.transform.position;
        return !ExileStage.InBounds(position) && !DuelStage.Contains(position) && !BowlStage.InBounds(position);
    }

    internal static float PoisonLeft(RatController rat) => Find(rat) is { _poison.Active: true } view
        ? view._poison.Left(rat.NetworkManager.ServerTime.Time) : 0;
    internal static float PoisonAmount(RatController rat) => Find(rat) is { _poison.Active: true } view
        ? 1 - view._poison.Left(rat.NetworkManager.ServerTime.Time) / view._poison.Total : 0;

    internal static void Apply(Cast cast)
    {
        static bool Finite(float value) => value is > float.NegativeInfinity and < float.PositiveInfinity;
        var game = GameManager.instance;
        if (!game || !game.NetworkManager ||
            cast.Yaw is not (TrapSignal.Mark or TrapSignal.Cry or 0 or TrapSignal.Injury or TrapSignal.Poison) ||
            !(cast.Start >= 0 && cast.Start < double.PositiveInfinity) || !Finite(cast.X) || !Finite(cast.Y) || !Finite(cast.Z))
            return;
        if (cast.Yaw == TrapSignal.Mark)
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
            if (cast.Yaw == TrapSignal.Poison)
            {
                if (trap._start == cast.Start)
                    trap._poison.Receive(game.NetworkManager.ServerTime.Time, cast.X, cast.Y != 0, cast.Z);
                return;
            }
            if (cast.Yaw == TrapSignal.Cry)
            {
                // 房主先按顺序同步当前动作，再发痛叫。同次伤势下的拆夹和治疗各自只响一次。
                ref bool cried = ref (trap.Hold != 0 ? ref trap._untrapCried : ref trap._cried);
                if (trap._start == cast.Start && !cried)
                {
                    cried = true;
                    trap.Cry();
                }
                return;
            }
            // 同一次受伤只更新进度、扣留和有效期，不重置痛叫间隔。
            if (cast.Yaw > 0 && trap._start == cast.Start)
            {
                trap.Update(cast);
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
        Tick();
    }

    // 断帧期间不应重新画待放置鼠夹，但仍要让已收到的受伤鼠按 TTL 退场。
    internal static void Tick()
    {
        for (int i = AttachedRats.Count - 1; i >= 0; i--)
            if (!AttachedRats[i].Follow())
                AttachedRats.RemoveAt(i);
    }

    private bool Follow()
    {
        if (!LocalView.CurrentRound || Time.unscaledTime - _received > TrapSnare.RepeatSeconds + 2f)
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
            Cry();
        }
        return true;
    }

    private void Cry()
    {
        if (_rat && _rat.IsSpawned && _rat.NetworkObjectId == _actor && _rat.CharacterController &&
            _rat.CharacterController.enabled && GameCamera.instance && !_rat.FallDamageSound.IsNull)
            _rat.FallDamageSound.Play(_rat.CharacterController.transform.position);
    }

    internal static void Clear()
    {
        AttachedRats.Clear();
        TrapPreview.Clear();
    }
}
