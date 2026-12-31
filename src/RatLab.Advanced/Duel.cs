using RatLab.API;
using UnityEngine;

namespace RatLab.Advanced;

/// <summary>真人单厨决斗。房主只裁决这一对身体，餐厅继续使用原来的角色和胜负流程。</summary>
internal static class Duel
{
    private static DuelState _state;
    private static ChefController _chef;
    private static RatController _rat;
    private static ulong _chefOwner, _ratOwner;
    // 激光射中后先锁定这一对，亮完才拉走。锁定时 Phase 还是 None，两人照常行动。
    private static bool _locked;
    private static double _pullAt;

    // 房主可能在广播到自己的那一帧之前收到原版交互。此时须按已裁决的状态拦截。
    internal static DuelState State => GameManager.instance && GameManager.instance.IsHost ? _state : DuelView.State;
    internal static bool Idle => _state.Phase == DuelPhase.None && DuelView.State.Phase == DuelPhase.None;

    internal static bool Contains(PlayerController player) => player && player.IsSpawned && Contains(player.NetworkObjectId);

    internal static bool Contains(ulong actor)
    {
        // 两种挑战共用餐厅交互、职业技能和目标筛选。放逐时只有鼠离场。
        return Fighting(actor) || Exile.Contains(actor);
    }

    // 只算决斗。放逐的鼠由放逐者自己占用。
    internal static bool Fighting(PlayerController player) => player && player.IsSpawned && Fighting(player.NetworkObjectId);

    private static bool Fighting(ulong actor)
    {
        var state = State;
        return state.Phase == DuelPhase.Active && (state.Chef == actor || state.Rat == actor);
    }

    internal static bool Stunned(ChefController chef)
    {
        var state = State;
        return state.Phase == DuelPhase.Lost && chef && chef.IsSpawned && state.Chef == chef.NetworkObjectId &&
            chef.NetworkManager.ServerTime.Time < state.Until;
    }

    // 餐厅枪没子弹也能挑战。房内的弹量从个人帧读取，不装进枪里。
    internal static bool CanChallenge(ChefController chef) => DuelGun.Held(chef);

    internal static bool CanRecall(ChefController chef) => chef && chef.IsSpawned && !chef.IsBotVar.Value &&
        !chef.IsHoldingItem && !chef.HeldObject && !chef.HeldRat &&
        State.Phase == DuelPhase.None && Exile.State.Kind == ExileKind.None;

    internal static bool Begin(ChefController chef, DuelRequest request, double now)
    {
        if (_state.Phase != DuelPhase.None || _locked || !CanChallenge(chef))
            return false;
        var rat = DuelAim.Resolve(chef, request);
        if (!rat || !DuelGuard.CanEnter(chef, rat))
            return false;
        _locked = true;
        _pullAt = now + BeamRules.Seconds;
        _chef = chef;
        _rat = rat;
        return true;
    }

    // 激光灭的那一刻进场。这一小会儿里鼠可能被抱走、钻进管道，枪也可能脱手，所以重新核对。
    private static bool Enter(double now)
    {
        var chef = _chef;
        var rat = _rat;
        _locked = false;
        _chef = null;
        _rat = null;
        if (!chef || !chef.IsSpawned || !DuelAim.Eligible(rat, chef) || !DuelGuard.CanEnter(chef, rat))
            return false;

        var start = chef.CharacterController.transform;
        var target = rat.CharacterController.transform.position;
        var origin = start.position;
        var next = new DuelState
        {
            Phase = DuelPhase.Active,
            Chef = chef.NetworkObjectId,
            Rat = rat.NetworkObjectId,
            Until = now + DuelState.Seconds,
            Ammo = DuelState.Shots,
            ChefX = origin.x,
            ChefY = origin.y,
            ChefZ = origin.z,
            // 远端厨师转身时眼位先同步，碰撞体朝向会滞后。回程按起手镜头的水平朝向。
            ChefYaw = chef.IsOwner ? start.eulerAngles.y : chef.CameraPositionTransform.eulerAngles.y,
            RatX = target.x,
            RatY = target.y,
            RatZ = target.z,
            RatYaw = rat.AllVisuals.eulerAngles.y
        };

        // 先核实房间、枪和回程位置。只有确定能进入时才让鼠在原地松口。
        try
        {
            if (!DuelStage.Ensure() || !DuelGun.Begin(chef, out next.Gun) || !next.Valid ||
                !DuelGuard.Release(rat) || !Plugin.Active)
                return false;
            _chef = chef;
            _rat = rat;
            _chefOwner = chef.OwnerClientId;
            _ratOwner = rat.OwnerClientId;
            _state = next;
            ChefSkills.DuelEntered(chef, now);
            return true;
        }
        finally
        {
            // 成功后由各端的 DuelView 在回场时拆房间。
            if (_state.Phase != DuelPhase.Active)
            {
                DuelGun.Clear();
                DuelStage.Clear();
            }
        }
    }

    private static bool Current => _chef && _rat && _chef.IsSpawned && _rat.IsSpawned &&
        _chef.NetworkObjectId == _state.Chef && _rat.NetworkObjectId == _state.Rat &&
        Round.ControlledPlayer(_chefOwner) == _chef && Round.ControlledPlayer(_ratOwner) == _rat &&
        !_chef.IsBotVar.Value && !_rat.IsStunnedOrDead() && !_rat.IsHeldByChef && !_rat.IsInCage() &&
        DuelGun.Ready(_chef, _state.Gun);

    internal static bool Fire(ChefController chef, DuelRequest request)
    {
        // 同一把原枪可以多次挑战。截止时间区分场次，开枪前弹量区分同场的每一次按键。
        if (_state.Phase != DuelPhase.Active || _chef != chef || request.Target != _state.Gun ||
            request.Until != _state.Until || request.Shot != _state.Ammo)
            return false;
        if (Tick())
            return true;
        if (!DuelGun.Fire(chef, _rat, request, out bool hit))
            return false;
        _state.Ammo--;
        if (hit || _state.Ammo == 0)
            Finish(hit ? DuelPhase.Won : DuelPhase.Lost, chef.NetworkManager.ServerTime.Time);
        return true;
    }

    internal static bool Tick()
    {
        if (_state.Phase == DuelPhase.None && !_locked)
            return false;
        double now = GameManager.instance.NetworkManager.ServerTime.Time;
        if (_locked)
            return now >= _pullAt && Enter(now);
        if (_state.Phase == DuelPhase.Active && !Current)
            Finish(DuelPhase.Cancelled, now);
        else if (now < _state.Until)
            return false;
        else if (_state.Phase == DuelPhase.Active)
            Finish(DuelPhase.Lost, now);
        else
            _state = default;
        return true;
    }

    private static void Finish(DuelPhase result, double now)
    {
        // 先结束决斗，原版放手入口才会放行。结果帧立即回程，失败者单独计眩晕。
        _state.Phase = result;
        _state.Until = now + (result == DuelPhase.Lost ? DuelState.StunSeconds : DuelState.ResultSeconds);
        var chef = _chef;
        _chef = null;
        _rat = null;
        if (result == DuelPhase.Lost)
            DuelGun.Disarm(chef, _state);
        DuelGun.Clear();
        // 房主临时没有可控身体时不会收到个人帧。此时房间只有 Ensure 建立的静态场景。
        if (DuelView.State.Phase != DuelPhase.Active)
            DuelStage.Clear();
        if (result == DuelPhase.Won)
        {
            ChefSkills.DuelWon(now);
            DuelSupply.Reward(chef, new Vector3(_state.ChefX, _state.ChefY, _state.ChefZ));
        }
    }

    internal static void Reset()
    {
        _state = default;
        _locked = false;
        _chef = null;
        _rat = null;
        DuelGun.Clear();
        DuelStage.Clear();
    }
}
