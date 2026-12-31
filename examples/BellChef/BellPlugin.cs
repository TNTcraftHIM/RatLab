using System;
using System.Globalization;
using System.Runtime.InteropServices;
using BepInEx;
using RatLab.API;
using Unity.Netcode;
using UnityEngine;

namespace Example;

/// <summary>
/// 摇铃手外部厨师流派示例：演示通用冷却继承、持续生效、搬运放行、提前收招返还冷却、
/// 非托管通知结构（NetworkObjectReference）以及 RoleView 的目标高亮、提示、状态与加速。
/// </summary>
[BepInPlugin(Id, "Bell Chef", Version)]
[BepInDependency(Panel.Id, Panel.Version)]
public sealed class BellPlugin : BaseUnityPlugin
{
    public const string Id = "example.bellchef";
    private const string Version = "1.0.0";
    internal const byte CodeMarked = 1;
    internal const byte CodeClear = 2;

    internal static readonly RoleNumber Range = new("range", initial: 14, min: 8, max: 24, step: 2);
    internal static readonly RoleNumber BoostPct = new("boost", initial: 20, min: 5, max: 40, step: 5);
    internal static readonly RoleNumber Refund = new("refund", initial: 3, min: 0, max: 10, step: 1);

    private IDisposable _role;

    private void Awake() => _role = Roles.Register(this,
        new RoleInfo("bell", new TextTable(typeof(BellPlugin), "bellchef"))
        {
            Side = RoleSide.Chef,
            Cooldown = null,
            Duration = new RoleNumber("duration", initial: 6, min: 3, max: 12, step: 1),
            AllowWhile = Situation.Carrying,
            Numbers = new[] { Range, BoostPct, Refund },
            Logic = () => new BellLogic(),
            View = () => new BellView(),
            Received = OnReceived
        });

    private void OnDestroy()
    {
        _role?.Dispose();
        _role = null;
    }

    private static void OnReceived(RoleSignal signal)
    {
        if (signal.Code != CodeMarked)
            return;
        var mark = signal.Read<BellMark>();
        if (!NetworkManager.Singleton || NetworkManager.Singleton.SpawnManager == null)
            return;
        if (mark.Target.TryGet(out NetworkObject obj) && obj && obj.IsOwner)
            signal.Say("bell.marked");
    }

    internal static bool IsMarkableRat(RatController rat, Situation situation) =>
        rat && rat.IsSpawned && rat.CharacterController &&
        !rat.IsStunnedOrDead() &&
        (situation & (Situation.Covered | Situation.Away)) == 0;
}

[StructLayout(LayoutKind.Sequential)]
internal struct BellMark
{
    public NetworkObjectReference Target;
}

internal sealed class BellLogic : RoleLogic
{
    private RatController _marked;
    private bool _manualCancel;

    protected override bool OnUse(in RoleUse use)
    {
        _manualCancel = false;
        var chef = Chef;
        if (!chef || !chef.IsSpawned || !chef.CharacterController)
            return false;

        var rat = use.Target && use.Target.IsSpawned ? use.Target.GetComponent<RatController>() : null;
        if (!rat || !BellPlugin.IsMarkableRat(rat, SituationOf(rat)) ||
            Vector3.Distance(chef.CharacterController.transform.position, rat.CharacterController.transform.position) > Number(BellPlugin.Range))
        {
            Say("bell.no-target");
            return false;
        }

        _marked = rat;
        SignalAll(BellPlugin.CodeMarked, new BellMark { Target = new NetworkObjectReference(rat.NetworkObject) });
        Say("bell.ring");
        return true;
    }

    protected override void OnAgain(in RoleUse use)
    {
        _manualCancel = true;
        Stop();
    }

    protected override void OnTick()
    {
        if (!Active)
            return;
        if (!_marked || !BellPlugin.IsMarkableRat(_marked, SituationOf(_marked)))
            Stop();
    }

    protected override void OnStop()
    {
        bool manualCancel = _manualCancel;
        _manualCancel = false;
        if (manualCancel && Left > 0f)
        {
            Wait = Math.Max(0f, Wait - Number(BellPlugin.Refund));
            Say("bell.early");
        }
        else
        {
            Say("bell.done");
        }
        _marked = null;
        SignalAll(BellPlugin.CodeClear);
    }

    protected override void OnEnd()
    {
        _manualCancel = false;
        _marked = null;
    }
}

internal sealed class BellView : RoleView
{
    private int _marks;
    private NetworkObject _target;
    private bool _checked;

    protected override void OnTick()
    {
        Boost = Active ? Number(BellPlugin.BoostPct) / 100f : 0f;
        _target = Active ? null : FindTarget();
        _checked = true;
    }

    protected override void OnReceive(in RoleSignal signal)
    {
        if (signal.Code == BellPlugin.CodeMarked)
            _marks++;
    }

    protected override void OnEnd()
    {
        Boost = 0f;
        _target = null;
        _checked = false;
    }

    protected override NetworkObject Target()
    {
        if (Active)
            return null;
        return _checked ? _target : FindTarget();
    }

    protected override string Blocked()
    {
        if (Active)
            return null;
        return (_checked ? _target : FindTarget()) == null ? "bell.no-target" : null;
    }

    protected override string Hint() => Active ? "bell.cancel" : null;

    protected override string Status() =>
        Active && _marks > 0 ? string.Concat("#", _marks.ToString(CultureInfo.InvariantCulture)) : null;

    private NetworkObject FindTarget()
    {
        var chef = Chef;
        if (!chef || !chef.CharacterController)
            return null;
        var origin = chef.CharacterController.transform.position;
        float range = Number(BellPlugin.Range);
        return Nearest(22f, range, player =>
            player is RatController rat &&
            BellPlugin.IsMarkableRat(rat, SituationOf(rat)) &&
            Vector3.Distance(origin, rat.CharacterController.transform.position) <= range)?.NetworkObject;
    }
}
