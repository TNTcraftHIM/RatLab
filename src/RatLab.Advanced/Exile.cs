using RatLab.API;
using UnityEngine;

namespace RatLab.Advanced;

/// <summary>房主只锁一只鼠。挑战由它的拥有端运行，厨师与其他人继续餐厅对局。</summary>
internal static class Exile
{
    private static ExileState _state, _returning;
    // 放逐者的规则。那只鼠归它占用，冷却也由它减半。
    private static Exiler _role;
    private static ChefController _chef;
    private static RatController _rat;
    private static ulong _chefOwner, _ratOwner;
    private static bool _entered;
    private static byte _misses;
    // 房主端亮着的圈和放圈的厨师。上一只被放逐的席位记到本局结束。
    private static ExileRing _ring;
    private static ChefController _ringChef;
    private static ulong? _lastSeat;
    // 这一圈里站过刚被放逐的那只。放空时告诉厨师真正的原因。
    private static bool _recent;

    internal static ExileState State => GameManager.instance && GameManager.instance.IsHost ? _state : _view;
    internal static bool Idle => _state.Kind == ExileKind.None && _view.Kind == ExileKind.None;

    // 客机先报结果，再收到结束帧并传送。挑笼位时仍在挑战房的鼠按原位占位。
    internal static Vector3 RestaurantPosition(PlayerController player)
    {
        var feet = player.CharacterController.transform.position;
        var trip = player == _rat ? _state : _returning;
        return trip.Kind != ExileKind.None && trip.Rat == player.NetworkObjectId && ExileStage.InBounds(feet)
            ? new Vector3(trip.RatX, trip.RatY, trip.RatZ) : feet;
    }

    internal static bool Contains(PlayerController player) => player && player.IsSpawned && Contains(player.NetworkObjectId);

    internal static bool Contains(ulong actor)
    {
        var state = State;
        return state.Kind != ExileKind.None && state.Rat == actor;
    }

    internal static bool Ready(ChefController chef) => chef && chef.IsSpawned && !chef.IsHoldingItem &&
        !chef.HeldObject && !chef.HeldRat && State.Kind == ExileKind.None;

    // 本人这边先判一次：准星下有没有放得住圈的地方。
    internal static bool CanDrop(ChefController chef) => Ready(chef) && DuelAim.TryView(chef, out var view) &&
        DuelAim.Ray(chef, view, out var origin, out var direction) &&
        ExileAim.Spot(chef, origin, direction, preview: true, out _);

    internal static bool Begin(Exiler role, DuelRequest view, float stay)
    {
        var chef = role.Chef;
        if (!Ready(chef) || _ring.Live || !DuelAim.Ray(chef, view, out var eye, out var direction) ||
            !ExileAim.Spot(chef, eye, direction, preview: false, out var spot))
            return false;
        double now = chef.NetworkManager.ServerTime.Time;
        _role = role;
        _ring = ExileRing.Drop(spot.x, spot.y, spot.z, now, stay);
        _ringChef = chef;
        _recent = false;
        // 圈里已有鼠就当场带走，不放感叹号。否则圈留到停留结束，所有人看得见、听得到。
        // 停留调成 0 秒时圈不亮，下一个物理帧直接按放空结算。
        if (!Take(now) && AimRules.RingLit(_ring.Until, now))
            Session.Emit(Signal(ExileRingSignal.Lit, _ring.Until));
        return true;
    }

    private static Cast Signal(float signal, double time) => new()
    {
        Kind = EffectKind.ExileRing,
        Actor = _ringChef.NetworkObjectId,
        Start = time,
        X = _ring.X,
        Y = _ring.Y,
        Z = _ring.Z,
        Yaw = signal
    };

    // 圈亮着时房主每个物理帧判一次，谁先沾到带走谁。到点没人才算放空，剩余冷却从这时减半。
    internal static bool Watch()
    {
        if (!_ring.Live)
            return false;
        var chef = _ringChef;
        if (!chef || !chef.IsSpawned)
        {
            _ring = default;
            return false;
        }
        double now = chef.NetworkManager.ServerTime.Time;
        // 到点的那一步不再判。停留调成 0 秒时，就只有落下那一刻判过一次。
        if (!_ring.Expired(now))
            return Take(now);
        var empty = Signal(ExileRingSignal.Empty, now);
        _ring = default;
        _ringChef = null;
        _role.HalveWait();
        if (_recent)
            _role.Recent();
        else
            Session.Emit(empty, chef.OwnerClientId);
        return true;
    }

    private static bool Take(double now)
    {
        var chef = _ringChef;
        var rat = ExileAim.Pick(chef, new Vector3(_ring.X, _ring.Y, _ring.Z), _lastSeat, out bool recent);
        _recent |= recent;
        if (!rat)
            return false;

        var home = rat.CharacterController.transform.position;
        var next = new ExileState
        {
            Kind = Random.Range(0, 2) == 0 ? ExileKind.Rope : ExileKind.Order,
            Seed = (uint)Random.Range(1, int.MaxValue),
            Chef = chef.NetworkObjectId,
            Rat = rat.NetworkObjectId,
            Until = now + Exiler.Seconds,
            RatX = home.x,
            RatY = home.y,
            RatZ = home.z,
            RatYaw = rat.AllVisuals.eulerAngles.y
        };
        // 原版松口会同步触发回调。放手失败或期间已换局时，不把旧挑战带进新局。
        uint epoch = Session.Epoch;
        if (epoch == 0 || !next.Valid || !DuelGuard.Release(rat) || !Plugin.Active || Session.Epoch != epoch)
            return false;
        RatStatus.StopInteracting(rat);
        var taken = Signal(ExileRingSignal.Taken, now);
        _ring = default;
        _ringChef = null;
        _lastSeat = Plugin.Seat(rat);
        Session.Emit(taken);
        _chef = chef;
        _rat = rat;
        _chefOwner = chef.OwnerClientId;
        _ratOwner = rat.OwnerClientId;
        _state = next;
        // 同一帧停住药夹倒计时，避免首次物理步先扣掉半秒。
        TrapSnare.Away(rat, now);
        _role.Pull(rat);
        return true;
    }

    private static bool Current => _chef && _rat && _chef.IsSpawned && _rat.IsSpawned &&
        _chef.NetworkObjectId == _state.Chef && _rat.NetworkObjectId == _state.Rat &&
        Round.ControlledPlayer(_chefOwner) == _chef && Round.ControlledPlayer(_ratOwner) == _rat &&
        !_chef.IsBotVar.Value && _rat.ControllingClientIdVar.Value == _ratOwner &&
        !_rat.IsStunnedOrDead() && !_rat.IsHeldByChef && !_rat.IsInCage() &&
        !_rat.EnteredObject && !_rat.GetCurrentDeathZone() &&
        // 从洞口带走的鼠，在它自己那端搬进挑战房之前仍在管里。
        (!_entered || !_rat.GetCurrentTeleport());

    // 只有结束需要立即发新帧。入场确认和中途累计失误仅在房主本机记录。
    internal static bool Report(ulong sender, ExileReport report)
    {
        if (_state.Kind == ExileKind.None || sender != _ratOwner || !Current ||
            !report.Matches(_state, _entered, _misses, _rat.NetworkManager.ServerTime.Time, Exiler.Seconds))
            return false;
        if (report.Event == ExileEvent.Entered)
        {
            _entered = true;
            return false;
        }
        _misses = report.Misses;
        if (report.Event == ExileEvent.Miss)
            return false;
        Finish(report.Event);
        return true;
    }

    internal static bool Tick()
    {
        if (_state.Kind == ExileKind.None)
            return false;
        bool current = Current;
        if (current && _rat.NetworkManager.ServerTime.Time < _state.Until)
            return false;
        Finish(ExileEvent.None, timedOut: current && _entered);
        return true;
    }

    private static void Finish(ExileEvent result, bool timedOut = false)
    {
        // 跳缝第三撞先报失误，落地后才报失败。只有已入场的有效挑战才按超时结算。
        bool failed = result == ExileEvent.Fell || timedOut;
        var state = _state;
        var chef = _chef;
        ulong chefOwner = _chefOwner;
        uint epoch = Session.Epoch;
        var rat = _rat;
        ulong owner = _ratOwner;
        float cost = failed || result == ExileEvent.Won ? state.Cost(_misses, timedOut, Exiler.MissPercent / 100f) : 0f;
        // 下一圈可以在上一只鼠传回之前命中。到结算时才替换上一场的记录。
        if (state.Kind != ExileKind.None)
            _returning = state;
        _state = default;
        _chef = null;
        _rat = null;
        _chefOwner = _ratOwner = 0;
        _entered = false;
        _misses = 0;
        if (rat is not null)
            _role.Return(rat);
        // 房主本人临时没有可控角色时收不到下一张个人帧，仍需马上清场。
        Clear();
        // 仅在正常结束时按剩余饱食度扣一次。原版的自然消耗和挨饿计时继续运行。
        if (cost > 0f && rat && Round.ControlledPlayer(owner) == rat)
            Fine(rat, owner, Mathf.Min(cost, rat.HungerAmountVar.Value));

        // 回程和扣费都可能触发同步回调。结算只属于同局的原厨师和原鼠身。
        if ((!failed && result != ExileEvent.Won) || epoch == 0 || Session.Epoch != epoch || !chef || !rat ||
            Round.ControlledPlayer(chefOwner) != chef || Round.ControlledPlayer(owner) != rat ||
            chef.NetworkObjectId != state.Chef || rat.NetworkObjectId != state.Rat)
            return;

        var notice = new Cast
        {
            Kind = failed ? EffectKind.ExileFailed : EffectKind.ExileReturned,
            Actor = state.Chef,
            Start = chef.NetworkManager.ServerTime.Time
        };
        if (failed)
        {
            // 原冷却可能早已结束。若回程中已开始下一场，不得缩短新一场的冷却。
            if (_state.Kind == ExileKind.None)
                _role.HalveWait();
            notice.X = state.RatX;
            notice.Y = state.RatY;
            notice.Z = state.RatZ;
        }
        Session.Emit(notice, chefOwner);
    }

    // 先告诉本人再扣，扣费可能触发换局。饿到零的鼠没有可扣的，也就不提示。
    private static void Fine(RatController rat, ulong owner, float cost)
    {
        if (cost <= 0f)
            return;
        Session.Emit(new Cast
        {
            Kind = EffectKind.ExileFine,
            Actor = rat.NetworkObjectId,
            Start = rat.NetworkManager.ServerTime.Time,
            Yaw = cost * 100f
        }, owner);
        rat.HungerAmountVar.Value -= cost;
    }

    internal static void Reset()
    {
        _ring = default;
        _ringChef = null;
        _lastSeat = null;
        Finish(ExileEvent.Cancelled);
        _returning = default;
        _role = null;
    }

    private static ExileState _view;
    private static bool _participant, _finished, _showRing, _signed;
    private static byte _reported;
    private static RatController _body;
    private static Quaternion _homeLook;

    private static void ShowSign()
    {
        // 首份个人帧先于本局数值到达，拿到数值再按同步后的时限画倒计时圈。
        if (_signed || RoleRuntime.SheetFor(RoleRuntime.Of(ChefStyle.Exile)) == null)
            return;
        _signed = true;
        AwaySign.Show(_view.Rat, new Vector3(_view.RatX, _view.RatY, _view.RatZ), _view.RatYaw,
            _view.Until, Exiler.Seconds, "style.exile", _showRing);
    }

    internal static void Receive(ExileState state, ulong actor)
    {
        if (state.Kind != ExileKind.None && GameManager.instance.NetworkManager.ServerTime.Time >= state.Until)
            state = default;
        if (_view.Kind != ExileKind.None &&
            (_view.Until != state.Until || _view.Rat != state.Rat || _view.Seed != state.Seed))
            Clear();
        if (state.Kind == ExileKind.None)
            return;
        _view = state;
        _participant = actor == state.Rat;
        // 厨师还在餐厅，看得到圈就能掐着点蹲守。要让他也看倒计时，这里改成 true。
        _showRing = actor != state.Chef;
        ShowSign();
    }

    // 在个人帧回调之外进场，避免房主自己被放逐时同步回报重入广播。
    internal static void Draw(bool currentRound)
    {
        if (_view.Kind == ExileKind.None)
            return;
        var game = GameManager.instance;
        if (!currentRound || !game || game.NetworkManager.ServerTime.Time >= _view.Until)
        {
            Clear();
            return;
        }
        ShowSign();
        if (!_participant && _body is not null)
            Cancel();
        if (_finished || !_participant)
            return;

        var rat = game.GetControlledPlayerController() as RatController;
        if (_body is null)
        {
            // 控制权和松口可能晚于首份挑战帧。不要把原物品一起传送到远处。
            if (!rat || !rat.IsOwner || !rat.IsSpawned || !rat.IsControlled || rat.NetworkObjectId != _view.Rat ||
                !rat.CharacterController || !rat.CharacterController.enabled || !rat.FirstPersonCameraPosition ||
                rat.HeldObject || !GameCamera.instance || !GameCanvas.instance)
                return;
            _body = rat;
            _homeLook = rat.FirstPersonCameraPosition.rotation;
            var before = rat.CharacterController.transform.position;
            if (!ExileCourse.Begin(rat, _view))
            {
                if (rat && rat.CharacterController && rat.CharacterController.transform.position == before)
                    _body = null;
                Cancel();
                return;
            }
            Send(ExileEvent.Entered);
            // 进场后 _body 一直在，回场或取消时 _finished 已置位，所以一次放逐只说一遍。
            NativeHud.Notify(Exiler.Text.Format("exile.entered", Words.StyleName(ChefStyle.Exile)), 3f);
            return;
        }
        if (!rat || rat != _body || !rat.IsSpawned || !rat.IsOwner || !rat.IsControlled || rat.NetworkObjectId != _view.Rat)
        {
            Cancel();
            return;
        }

        (int misses, bool won, bool fell) result;
        try
        {
            result = ExileCourse.Tick();
        }
        catch (System.Exception error)
        {
            Debug.LogException(error);
            Cancel();
            return;
        }
        if (result.won || result.fell)
        {
            _finished = true;
            Send(result.won ? ExileEvent.Won : ExileEvent.Fell, (byte)result.misses);
        }
        else if (result.misses > _reported)
        {
            _reported = (byte)result.misses;
            Send(ExileEvent.Miss, _reported);
        }
    }

    private static void Send(ExileEvent action, byte misses = 0) => Session.RequestExile(new ExileReport
    {
        Rat = _view.Rat,
        Until = _view.Until,
        Event = action,
        Misses = misses
    });

    private static void Cancel()
    {
        _finished = true;
        Leave();
        Send(ExileEvent.Cancelled);
    }

    internal static void Clear()
    {
        if (_view.Kind == ExileKind.None)
            return;
        try
        {
            Leave();
        }
        finally
        {
            AwaySign.Return(_view.Rat);
            _view = default;
            _participant = _finished = _showRing = _signed = false;
            _reported = 0;
        }
    }

    private static void Leave()
    {
        var rat = _body;
        _body = null;
        if (rat is null)
            return;
        try
        {
            ExileCourse.Clear();
        }
        catch (System.Exception error)
        {
            Debug.LogException(error);
        }
        if (!rat || !rat.IsSpawned || !rat.IsOwner || rat.NetworkObjectId != _view.Rat || !rat.CharacterController)
            return;
        var home = new Vector3(_view.RatX, _view.RatY, _view.RatZ);
        var network = rat.NetworkManager;
        if (GameManager.instance && GameCamera.instance && GameCanvas.instance && rat.FirstPersonCameraPosition &&
            network && network.IsConnectedClient && !network.ShutdownInProgress)
        {
            try
            {
                DuelView.MoveRat(rat, home, _homeLook);
                Physics.SyncTransforms();
                return;
            }
            catch (System.Exception error)
            {
                Debug.LogException(error);
            }
        }
        // 连接关闭时不能再依赖原版传送 RPC，仍把尚存的旧身体收回餐厅。
        DuelView.Retreat(rat, home);
    }
}
