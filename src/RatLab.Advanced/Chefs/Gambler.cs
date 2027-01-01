using RatLab.API;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.Advanced;

/// <summary>赌徒：把附近的一只鼠和自己一起拉进猜碗局。猜碗流程在 <see cref="Gamble"/>。</summary>
internal sealed class Gambler : RoleLogic
{
    internal static readonly TextTable Text = new(typeof(Gambler), "gambler");
    // 默认值和范围见 docs/design.md 的可调数值表。
    private static readonly RoleNumber CooldownOption = new("cooldown", initial: 30, min: 15, max: 120);
    internal static readonly RoleNumber Range = new("range", initial: 6, min: 2, max: 12);
    private static readonly RoleNumber Time = new("time", initial: 6, min: 2, max: 10);
    internal const double RingSeconds = .5;
    // 房主定的比例。已放圈但未进场只收本局赌徒冷却的六分之一。
    internal const int MissDivisor = 6;
    private ExileRing _ring;
    private Bounds _origin;
    private ulong _actor;
    private ChefController _caster;
    private bool _interrupted;

    [BuiltInRole]
    internal static RoleInfo Info => new("gambler", Text)
    {
        Side = RoleSide.Chef,
        Cooldown = CooldownOption,
        Numbers = new[] { Range, Time },
        // 厨师默认只挡 Carrying，读条中也不能突然进猜碗房间。
        BlockWhile = Situation.Busy,
        Logic = () => new Gambler(),
        View = () => new GamblerView()
    };

    // 旁人的暂离牌要按本局猜碗时限画倒计时圈，每台电脑都读那一份。
    internal static float Seconds => RoleRuntime.Number(ChefStyle.Gambler, Time);
    internal static float CooldownSeconds => RoleRuntime.Number(ChefStyle.Gambler, CooldownOption);
    internal static float RingRadius => RoleRuntime.Number(ChefStyle.Gambler, Range);

    protected override bool OnUse(in RoleUse use)
    {
        var chef = Chef;
        if (_ring.Live || !Plugin.Active || !Gamble.CanUse(chef))
            return false;
        // 圆心和两条遮挡射线都留在起手位置。厨师可以走，鼠也可以趁这半秒出圈。
        Physics.SyncTransforms();
        _origin = chef.CharacterController.bounds;
        _actor = chef.NetworkObjectId;
        _ring = ExileRing.Drop(_origin.center.x, _origin.min.y, _origin.center.z,
            chef.NetworkManager.ServerTime.Time, RingSeconds);
        _caster = chef;
        _interrupted = false;
        chef.HeldObjectVar.OnValueChanged += HandsChanged;
        chef.HeldRatVar.OnValueChanged += HandsChanged;
        // 收圈时再决定是哪一档冷却。
        Wait = 0;
        Signal(ExileRingSignal.Lit, _ring.Until, Center);
        return true;
    }

    private Vector3 Center => new(_ring.X, _ring.Y, _ring.Z);

    private void Signal(float signal, double time, Vector3 point) =>
        Session.Emit(new Cast
        {
            Kind = EffectKind.GambleRing,
            Actor = _actor,
            Start = time,
            X = point.x,
            Y = point.y,
            Z = point.z,
            Yaw = signal
        });

    // 同一帧抓起又放下也算中断。这里只记下变化，不在原版交互的回调里发消息。
    private void HandsChanged(NetworkBehaviourReference previous, NetworkBehaviourReference current) => _interrupted = true;

    private void ClearRing()
    {
        _ring = default;
        _caster.HeldObjectVar.OnValueChanged -= HandsChanged;
        _caster.HeldRatVar.OnValueChanged -= HandsChanged;
        _caster = null;
    }

    private void CancelRing()
    {
        var center = Center;
        ClearRing();
        if (Plugin.Active)
            Signal(ExileRingSignal.Empty, GameManager.instance.NetworkManager.ServerTime.Time, center);
    }

    private void Miss()
    {
        Wait = Cooldown / MissDivisor;
        CancelRing();
        Plugin.Refresh();
    }

    protected override void OnTick()
    {
        if (_ring.Live)
        {
            var chef = Chef;
            if (_interrupted || !Gamble.CanUse(chef) || chef != _caster || chef.NetworkObjectId != _actor)
            {
                Miss();
                return;
            }
            double now = chef.NetworkManager.ServerTime.Time;
            if (!_ring.Expired(now))
                return;
            if (Gamble.Start(this, _origin, (int)Number(Range), (int)Number(Time), out var taken))
            {
                ClearRing();
                Wait = Cooldown;
                Signal(ExileRingSignal.Taken, now, taken);
                Plugin.Refresh();
            }
            else if (_ring.Live)
                Miss();
            return;
        }
        // 结束时马上刷新全员状态，不等多半拍的定时同步。
        if (!Gamble.Idle && Gamble.Tick(Chef.NetworkManager.ServerTime.Time))
            Plugin.Refresh();
    }

    protected override void OnEnd()
    {
        // 中途断线时 Chef 已经取不到，收圈仍用起手时的身体编号。
        if (_ring.Live)
            CancelRing();
        Gamble.Reset();
    }

    internal void Nobody() => Refuse("gambler.nobody");
    internal void Pull(PlayerController player) => Occupy(player);
    internal void Return(PlayerController player) => Release(player);
}

internal sealed class GamblerView : RoleView
{
    private bool CanCast => Gamble.CanUse(Chef) && !AimFx.GambleLit(Chef);

    // 按住时脚下的圈线跟着自己走，松开把圈留在那里。
    protected override bool OnAim(bool held)
    {
        bool ready = held && CanCast;
        AimFx.Preview(ready ? Chef : null, gamble: true);
        return ready;
    }

    protected override bool OnPress(ref NetworkObject target)
    {
        if (CanCast)
            return true;
        NativeHud.Denied();
        return false;
    }

    protected override string Status() => Wait > 0f ? null : Gambler.Text["gambler.action"];
}
