using System;
using RatLab.API;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.Advanced;

/// <summary>枪手：持枪瞄准一只鼠，把它拉去决斗。空手时召回餐厅里的枪。决斗流程在 <see cref="Duel"/>。</summary>
internal sealed class Gunslinger : RoleLogic
{
    internal static readonly TextTable Text = new(typeof(Gunslinger), "gunslinger");
    // 默认值和范围见 docs/design.md 的可调数值表。
    private static readonly RoleNumber Time = new("time", initial: 10, min: 5, max: 30),
        Shots = new("shots", initial: 4, min: 1, max: DuelState.MaxShots);
    internal static readonly RoleNumber Stun = new("stun", initial: 15, min: 5, max: 100, scale: 10),
        RecallCooldown = new("recall-cooldown", initial: 90, min: 30, max: 180);
    // 决斗里的一枪，附带 DuelRequest。
    internal const byte Shot = 1;
    private const byte Recalled = 2;
    // 手里那团烟只有原版的一半大，冒在眼睛右前方、枪举起来的地方。收到时手还垂着。待试玩。
    private const float HandPuff = .5f;
    private static readonly Vector3 HandSpot = new(.55f, -.33f, .9f);

    [BuiltInRole]
    internal static RoleInfo Info => new("gunslinger", Text)
    {
        Side = RoleSide.Chef,
        // 拿着枪才能决斗。
        AllowWhile = Situation.Carrying,
        // 决斗和召回各有一份冷却，一份在走时另一份照样能用，所以自己管。
        OwnCooldown = true,
        Numbers = new[] { Time, Shots, Stun, RecallCooldown },
        Logic = () => new Gunslinger(),
        View = () => new GunslingerView(),
        Received = Receive
    };

    // 对手鼠和看暂离牌的人在别人的电脑上。本局数值开局就发给了全员，都读那一份。
    internal static bool HasNumbers => RoleRuntime.SheetFor(RoleRuntime.Of(ChefStyle.Gunslinger)) is { };
    internal static float Seconds => RoleRuntime.Number(ChefStyle.Gunslinger, Time);
    internal static byte Rounds => (byte)RoleRuntime.Number(ChefStyle.Gunslinger, Shots);
    // 截止时刻用双精度算，先收掉单精度的尾数。
    internal static double StunSeconds => Math.Round(RoleRuntime.Number(ChefStyle.Gunslinger, Stun), 1);

    internal static double Now => GameManager.instance.NetworkManager.ServerTime.Time;

    // 下次能召回的时刻，写进本人的状态帧。
    internal static double RecallUntil { get; private set; }
    // 下次能决斗的时刻，和技能条上正在写的那个时刻。
    private double _duelAt, _shownAt;

    // 开局只配一次枪，被别人拿着就算了。三选一还没定的不能先拿，练习房自己发枪。
    protected override void OnStart()
    {
        if (Session.Roles && !ChefChoice.CanChange)
            DuelSupply.Grant(Chef, out _, recall: false);
    }

    // 选中了谁由本人定，房主只复核。空手按下没有目标，那是召回。
    protected override bool OnUse(in RoleUse use) => use.Target ? Challenge(use) : RecallGun();

    // 圈还在收紧的时候不算放成。两人真的进场才扣冷却，见 Entered。
    private bool Challenge(in RoleUse use)
    {
        var request = DuelAim.View(use.Eye, use.Aim);
        request.Target = use.Target.NetworkObjectId;
        if (Now < _duelAt)
            return false;
        if (!Duel.Begin(this, request))
        {
            Slipped();
            return false;
        }
        ChefChoice.Lock();
        Plugin.Refresh();
        return false;
    }

    private bool RecallGun()
    {
        double now = Now;
        // 原版拾取确认拿到同一把枪后才扣。拾取的回调若结束了本局，这里已经没有厨师。
        if (ChefChoice.CanChange || now < RecallUntil || !Duel.CanRecall(Chef) || RatStatus.Interacting(Chef) ||
            !DuelSupply.Grant(Chef, out var from, recall: true) || !Chef)
            return false;
        SignalAll(Recalled, from);
        RecallUntil = now + Number(RecallCooldown);
        ShowWait();
        return true;
    }

    // 枪的原位和厨师手里各冒一团烟，人人都看得见。
    private static void Receive(RoleSignal signal)
    {
        if (signal.Code != Recalled)
            return;
        WarpFx.At(signal.Read<Vector3>(), DuelMark.PuffSize);
        if (signal.Player is ChefController chef && chef && chef.CameraPositionTransform)
            WarpFx.Puff(chef.CameraPositionTransform.position + chef.CameraPositionTransform.rotation * HandSpot, HandPuff);
    }

    protected override void OnReceive(in RoleSignal signal)
    {
        if (signal.Code != Shot)
            return;
        var request = signal.Read<DuelRequest>();
        if (!request.Valid || !Duel.Fire(Chef, request))
            return;
        ShowWait();
        Plugin.Refresh();
    }

    protected override void OnTick()
    {
        // 进场、结束和换手要当场告诉全员。
        if (Duel.Tick() | ShowWait())
            Plugin.Refresh();
    }

    protected override void OnEnd()
    {
        Duel.Cancel(this);
        RecallUntil = 0;
    }

    // 技能条只有一格冷却，写了就是灰的。手里有枪或决斗刚结束时写决斗那份，空手时按下去是召回，不写。
    private bool ShowWait()
    {
        double at = DuelGun.Held(Chef) || Duel.State.Phase != DuelPhase.None ? _duelAt : 0;
        if (at == _shownAt)
            return false;
        _shownAt = at;
        Wait = (float)Math.Max(0, at - Now);
        return _duelAt > Now;
    }

    internal void Entered(ChefController chef, RatController rat)
    {
        Occupy(chef);
        Occupy(rat);
        _duelAt = Now + Cooldown;
    }

    // 选中了，但对方正在忙、刚被抱走或钻了洞。冷却没扣，说一声免得以为坏了。
    internal void Slipped() => Refuse("gunslinger.slipped");

    internal void Returned(ChefController chef, RatController rat)
    {
        Release(chef);
        Release(rat);
    }

    // 赢了决斗，剩余冷却减半，让枪手能接着打。待试玩。
    internal void Won() => _duelAt = Now + (_duelAt - Now) / 2;
}

internal sealed class GunslingerView : RoleView
{
    // 开枪从原版的左键进来，那边只认得枪，找不到画面。
    private static GunslingerView _mine;

    // 空手时状态帧不写决斗冷却。记住上次看到的，刚捡起枪、新帧还没到时先用它。
    private double _duelAt;
    private bool _recalling;

    internal static void Shoot(in DuelRequest request) => _mine?.Send(Gunslinger.Shot, request);

    // 三选一没定、手上有东西或正在读条都不能召回。
    internal static bool CanRecall(ChefController chef) =>
        !ChefChoice.Pending && Duel.CanRecall(chef) && !chef.GetCurrentInteractable();

    private static bool Duelling => Duel.State.Phase != DuelPhase.None;
    // 既不能召回也不能决斗：拿着别的东西，或决斗刚结束。
    private bool Stuck => Duelling || (!CanRecall(Chef) && !Duel.CanChallenge(Chef));
    private float DuelLeft => Remaining(_duelAt);
    private float RecallLeft => LocalView.TryGetState(Chef, out var state) ? Remaining(state.GunRecallUntil) : 0f;
    private static float Remaining(double at) => (float)Math.Max(0, at - Gunslinger.Now);

    protected override void OnStart() => _mine = this;

    protected override void OnEnd() => _mine = null;

    // 持枪能决斗时按住才亮瞄准线，松开决斗。空手是召回，照样一按就发。
    protected override bool OnAim(bool held)
    {
        bool duel = held && !CanRecall(Chef) && !Stuck && DuelLeft <= 0f && !DuelMark.Lit;
        DuelMark.Preview(duel ? Chef : null);
        return duel;
    }

    protected override bool OnPress(ref NetworkObject target)
    {
        // 线还在闪就等于这一下没打完，再按不算。
        if (DuelMark.Lit)
            return false;
        bool recall = CanRecall(Chef);
        if (recall ? RecallLeft > 0f : Stuck || DuelLeft > 0f)
        {
            NativeHud.Denied();
            return false;
        }
        if (recall)
        {
            // 活鼠可能刚放手，提示后仍把请求发给房主。
            if (DuelSupply.HeldByAnother(Chef))
                Say("gunslinger.recall-held");
            return true;
        }
        if (!DuelAim.TryRequest(Chef, out var rat))
        {
            NativeHud.DuelMiss();
            return false;
        }
        target = rat.NetworkObject;
        return true;
    }

    protected override void OnTick()
    {
        if (Wait > 0f)
            _duelAt = Gunslinger.Now + Wait;
        bool recall = CanRecall(Chef), recalling = recall && RecallLeft > 0f;
        // 召回冷却开始和走完时技能条也跳一下。换手不算走完，不响。
        if (recalling != _recalling)
            NativeHud.Pulse(ready: recall && !recalling);
        _recalling = recalling;
    }

    protected override string Blocked() => Duelling ? "gunslinger.wait" : Stuck ? "gunslinger.equip" :
        CanRecall(Chef) && RecallLeft > 0f ? "" : null;

    protected override string Status()
    {
        if (Stuck)
            return NativeHud.Text["blocked.unavailable"];
        bool recall = CanRecall(Chef);
        float left = recall ? RecallLeft : DuelLeft;
        return left > 0f ? Gunslinger.Text.Format(recall ? "gunslinger.recall-wait" : "gunslinger.duel-wait", Math.Ceiling(left)) :
            Gunslinger.Text[recall ? "gunslinger.recall-action" : "gunslinger.duel"];
    }

    protected override float? Fill() => Stuck ? 0f :
        CanRecall(Chef) ? 1f - RecallLeft / Number(Gunslinger.RecallCooldown) : null;
}
