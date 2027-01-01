using System;
using System.Collections.Generic;
using RatLab.Advanced;
using RatLab.API;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.Tests;

// 一张桌子两头各一台电脑。房主是 0 号，玩胡椒鼠的客机是 7 号，8 号只旁观。
// 线路当场送达，用来核对先后顺序，不模拟网络。Log 按发生先后记下每一步。
internal sealed class RoleTable : IRoleWire, IDisposable
{
    internal const ulong Owner = 7, Watcher = 8;
    internal readonly List<string> Log = new();
    internal readonly List<Exception> Errors = new();
    // 房主收到的按键请求。
    internal readonly List<RolePress> Presses = new();
    internal readonly RatController Body = new() { OwnerClientId = Owner };
    internal readonly Dictionary<ulong, RoleStage> Stages = new();
    internal readonly RoleSheet Sheet;
    internal readonly RoleClock Clock;
    internal readonly RoleRun Run;
    internal readonly RoleLife Life = new();
    internal PlayerController Current;
    internal double Now;

    internal RoleTable(RoleInfo info, int chefCooldown = 0)
    {
        Debug.ExceptionLogged = Errors.Add;
        var plugin = RoleRegistrationTests.Plugin("example.pepperrat");
        using (Roles.Register(plugin, info))
            Sheet = RoleSheet.FromSettings(Roles.All[^1], chefCooldown);
        Current = Body;
        Clock = new RoleClock(Sheet, () => Now);
        Run = new RoleRun(Owner, Sheet, Clock, Life, this, () => Current);
        foreach (ulong id in new[] { Owner, Watcher })
            Stages[id] = new RoleStage(this, () => Now, () => id == Owner ? Current : null, owner => owner == Owner ? Current : null,
                text => Log.Add($"{id} say {text}"), _ => "G", text => Log.Add($"{id} refuse {text}"));
    }

    internal RoleStage Mine => Stages[Owner];

    // 和正式开局同一个顺序：首份状态、数值、OnStart。
    internal void Begin()
    {
        Frame();
        foreach (var stage in Stages.Values)
            stage.Numbers(new[] { Sheet.Pack() }, key => key == Sheet.Role.Key ? Sheet.Role : null);
        Run.Start();
    }

    internal void Frame() => Mine.Observe(Sheet.Role, Clock.Active ? Now + Clock.Left : 0, Clock.Wait);

    internal bool Press(Situation now = Situation.None, int presses = 0, double? at = null) =>
        Run.Press(new RoleUse(default, new Vector3(0, 0, 1), null, presses), at ?? Now, now);

    internal bool Tick(double seconds = 0, Situation now = Situation.None, bool taken = false, bool dead = false)
    {
        Now += seconds;
        Life.See(dead, Run.Role);
        return Run.Tick(now, taken);
    }

    // Log 里除掉每帧的记录。
    internal string Story() => string.Join(" | ", Log.FindAll(line => line != "tick" && line != "view tick"));

    public void Press(in RolePress press) => Presses.Add(press);
    public void Send(ulong role, byte code, byte[] data) => Run.Receive(code, data);
    public void Signal(ulong to, ulong role, ulong owner, byte code, byte[] data) => Stages[to].Signal(role, owner, code, data, to);
    public void SignalAll(ulong role, ulong owner, byte code, byte[] data)
    {
        foreach (var pair in Stages)
            pair.Value.Signal(role, owner, code, data, pair.Key);
    }
    public void Say(ulong to, ulong role, string key) => Stages[to].Say(role, key);
    public void Refuse(ulong to, ulong role, string key) => Stages[to].Refuse(role, key);
    public void Numbers(IReadOnlyList<RoleValues> roles) { }
    public void Away(ulong body, bool away) { }

    public void Dispose()
    {
        Debug.ExceptionLogged = null;
        Round.Occupied.Clear();
        Round.Situations.Clear();
    }
}

// 每一步做什么由测试临时给，默认只记一行。
internal sealed class TableLogic : RoleLogic
{
    internal readonly List<string> Log;
    internal Action<TableLogic> Start = _ => { }, Again = _ => { }, Tick = _ => { }, Stopped = _ => { }, Ending = _ => { };
    internal Func<TableLogic, bool> Use = _ => true;
    internal Action<TableLogic, RoleSignal> Received = (_, _) => { };
    internal RoleUse Last;

    internal TableLogic(List<string> log) => Log = log;

    internal new float Left { get => base.Left; set => base.Left = value; }
    internal new float Wait { get => base.Wait; set => base.Wait = value; }
    internal new float Cooldown => base.Cooldown;
    internal new float Number(RoleNumber number) => base.Number(number);
    internal new void Say(string key) => base.Say(key);
    internal new void Refuse(string key) => base.Refuse(key);
    internal new void Stop() => base.Stop();
    internal new void Occupy(PlayerController player) => base.Occupy(player);
    internal new void Release(PlayerController player) => base.Release(player);
    internal new void SignalSelf(byte code) => base.SignalSelf(code);
    internal new void SignalTo(PlayerController player, byte code) => base.SignalTo(player, code);
    internal new void SignalAll(byte code) => base.SignalAll(code);
    internal void SignalSelfWith<T>(byte code, T data) where T : unmanaged => base.SignalSelf(code, data);

    protected override void OnStart() { Log.Add("start"); Start(this); }
    protected override bool OnUse(in RoleUse use) { Last = use; Log.Add("use"); return Use(this); }
    protected override void OnAgain(in RoleUse use) { Last = use; Log.Add("again"); Again(this); }
    protected override void OnReceive(in RoleSignal signal) { Log.Add($"receive {signal.Code}"); Received(this, signal); }
    protected override void OnTick() { Log.Add("tick"); Tick(this); }
    protected override void OnStop() { Log.Add($"stop {Left:0.##}"); Stopped(this); }
    protected override void OnEnd() { Log.Add("end"); Ending(this); }
}

internal sealed class TableView : RoleView
{
    internal readonly List<string> Log;
    internal Action<TableView> Start = _ => { }, Tick = _ => { };
    internal Func<float?> Filled = () => null;
    internal Func<bool> Glowing;
    internal NetworkObject Chosen;
    internal delegate bool PressRule(ref NetworkObject target);
    internal PressRule Pressed;
    internal Func<bool, bool> Aimed = _ => false;
    internal Action<TableView, RoleSignal> Received = (_, _) => { };

    internal TableView(List<string> log) => Log = log;
    internal new void Send(byte code) => base.Send(code);
    internal new float Number(RoleNumber number) => base.Number(number);
    internal new void Say(string key) => base.Say(key);
    internal new PlayerController Nearest(float degrees, float metres, Func<PlayerController, bool> fits) => base.Nearest(degrees, metres, fits);

    protected override void OnStart() { Log.Add("view start"); Start(this); }
    protected override void OnReceive(in RoleSignal signal) { Log.Add($"view {signal.Code}"); Received(this, signal); }
    protected override void OnTick() { Log.Add("view tick"); Tick(this); }
    protected override void OnEnd() => Log.Add("view end");
    protected override NetworkObject Target() => Chosen;
    protected override bool OnAim(bool held) { Log.Add(held ? "aim" : "aim off"); return Aimed(held); }
    protected override bool OnPress(ref NetworkObject target) => Pressed?.Invoke(ref target) ?? base.OnPress(ref target);
    protected override string Blocked() => "pepper.nobody";
    protected override string Status() => "3/5";
    protected override float? Fill() => Filled();
    protected override bool Glow() => Glowing?.Invoke() ?? base.Glow();
}
