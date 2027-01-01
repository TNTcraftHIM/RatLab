using System;
using System.Collections.Generic;
using RatLab.API;
using UnityEngine;

namespace RatLab.Advanced;

// 只有标了这个接口的内置职业，首次死亡后才能等冷却再用。其他幽灵技能仍只放成一次。
internal interface IGhostCooldown { }

/// <summary>
/// 一名玩家手上的一个职业，只在房主那边。按 docs/role-api.md「先后顺序」调作者的 <see cref="RoleLogic"/>，
/// 也是作者的代码唯一的出入口：抛出的异常只在 <see cref="Guard"/> 接住，本局停掉这名玩家的职业，对局继续。
/// </summary>
internal sealed class RoleRun : IRoleHost
{
    private readonly RoleSheet _sheet;
    private readonly RoleClock _clock;
    private readonly RoleLife _life;
    private readonly IRoleWire _wire;
    private readonly Func<PlayerController> _body;
    private readonly Dictionary<PlayerController, IDisposable> _occupied = new();
    private RoleLogic _logic;
    private Action _tick;

    internal RoleRun(ulong owner, RoleSheet sheet, RoleClock clock, RoleLife life, IRoleWire wire, Func<PlayerController> body)
    {
        Owner = owner;
        _sheet = sheet;
        _clock = clock;
        _life = life;
        _wire = wire;
        _body = body;
    }

    internal ulong Owner { get; }
    internal Role Role => _sheet.Role;
    internal bool Ended { get; private set; }
    internal RoleClock GhostClock { get; private set; }

    // 调用前，全员的首份状态和本局数值都已经发出。
    internal void Start()
    {
        if (Role.Logic != null)
            Guard(() =>
            {
                _logic = Role.Logic();
                if (_logic is IGhostCooldown)
                    GhostClock = _clock.ForGhost(_sheet);
                _logic.Connect(this);
                _tick = _logic.RunTick;
                _logic.RunStart();
            });
    }

    // 返回 true 表示状态变了，要给本人补一份状态帧。
    internal bool Press(RoleUse use, double at, Situation now)
    {
        if (Ended || Role.Passive)
            return false;
        // 生效期间再按不看情形表。
        if (_clock.Active)
        {
            Guard(() => _logic.RunAgain(use));
            return true;
        }
        bool ghost = (now & Situation.Ghost) != 0;
        var clock = ghost ? GhostClock : _clock;
        if ((now & RoleGate.Blocks(Role)) != 0 || (ghost && !LastChance) || (clock != null && !clock.Ready(at)))
            return false;
        bool used = false;
        // 作者的代码可能让本局当场结束，那时不能再记成放成了。
        bool Cast() => _logic.RunUse(use) && !Ended;
        // 幽灵不用活鼠的冷却或储备。没有独立冷却的，放成就收回资格。
        Guard(() => used = clock?.Use(Cast) ?? Cast());
        if (used && clock == null)
            _life.Spend();
        return used || Ended;
    }

    // 首次死亡时的职业保留到资格结束，百变鼠换招也不变。
    internal bool LastChance => !Ended && _life.LastChance(Role);

    // 每帧一次。taken 是眩晕、死亡或被别人拉走。返回 true 表示收招了。
    internal bool Tick(Situation now, bool taken)
    {
        if (Ended)
            return false;
        bool wasActive = _clock.Active;
        bool stopped = wasActive && (_clock.Expired || taken || (now & RoleGate.Breaks(Role)) != 0);
        if (stopped)
            Guard(Stop);
        if (!Ended && _logic != null)
            Guard(_tick);
        return stopped || (wasActive && !_clock.Active) || Ended;
    }

    internal void Receive(byte code, byte[] data)
    {
        if (!Ended && _logic != null)
            Guard(() => _logic.RunReceive(new RoleSignal(this, code, Owner, Player, data)));
    }

    // 对局结束、断线、被换走或出错都走这里。OnStop 出错时照样调 OnEnd，占着的身体一定还回去。
    internal void End()
    {
        if (Ended)
            return;
        Ended = true;
        if (_logic != null)
        {
            Guard(Stop);
            Guard(_logic.RunEnd);
            _logic.Disconnect();
        }
        foreach (var handle in _occupied.Values)
            handle.Dispose();
        _occupied.Clear();
    }

    private void Guard(Action code)
    {
        try
        {
            code();
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            Debug.LogException(new InvalidOperationException(
                $"[{Role.Guid}] Role {Role.Id} failed on the host. It is off for this player until the round ends.", error));
            End();
        }
    }

    public PlayerController Player
    {
        get
        {
            var body = _body();
            return body ? body : null;
        }
    }

    public bool Active => _clock.Active;
    public float Left { get => _clock.Left; set => _clock.Left = value; }
    public float Wait { get => _clock.Wait; set => _clock.Wait = value; }
    public float Cooldown => _clock.Cooldown;
    public float Number(RoleNumber number) => _sheet.Of(number);
    public void Stop() => _clock.Stop(_logic.RunStop);

    public void Occupy(PlayerController player)
    {
        if (!_occupied.ContainsKey(player))
            _occupied.Add(player, Round.Occupy(player, this));
    }

    public void Release(PlayerController player)
    {
        if (_occupied.Remove(player, out var handle))
            handle.Dispose();
    }

    // 写错的键在这里就报出来，不等到客机上才查不到。
    public void Say(string key)
    {
        if (!Role.Words.Contains(key))
            throw new ArgumentException($"RatLab.{Role.Words.Name}.tsv has no row '{key}'.");
        _wire.Say(Owner, Role.Key, key);
    }

    public void Refuse(string key)
    {
        if (!Role.Words.Contains(key))
            throw new ArgumentException($"RatLab.{Role.Words.Name}.tsv has no row '{key}'.");
        _wire.Refuse(Owner, Role.Key, key);
    }

    public void SignalSelf(byte code, byte[] data) => _wire.Signal(Owner, Role.Key, Owner, code, data);

    public void SignalTo(PlayerController player, byte code, byte[] data)
    {
        // 身体已经不在场的是刚掉线的人。机器厨师没有电脑，它归房主所有，不挡住就会发到房主那里。
        if (player && player.IsSpawned && (player is not ChefController chef || !chef.IsBotVar.Value))
            _wire.Signal(player.OwnerClientId, Role.Key, Owner, code, data);
    }

    public void SignalAll(byte code, byte[] data) => _wire.SignalAll(Role.Key, Owner, code, data);
}
