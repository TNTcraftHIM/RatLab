using System;
using RatLab.API;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.Advanced;

/// <summary>隐行者：空手渐隐，完全隐身后静音加速，再次发动或按交互键渐显，完全显形后进入冷却。</summary>
internal sealed class Phantom : RoleLogic
{
    internal static readonly TextTable Text = new(typeof(Phantom), "cloak");
    internal const byte Reveal = 1;

    // 默认值和范围见 docs/design.md 的可调数值表。
    internal static readonly RoleNumber
        CooldownTime = new("cooldown", initial: 8, min: 0, max: 90),
        Enter = new("enter", initial: 15, min: 4, max: 40, scale: 10),
        Exit = new("exit", initial: 15, min: 6, max: 50, scale: 10),
        Slow = new("slow", initial: 65, min: 0, max: 95),
        Speed = new("speed", initial: 30, min: 0, max: 100);

    [BuiltInRole]
    internal static RoleInfo Info => new("cloak", Text)
    {
        Side = RoleSide.Chef,
        Cooldown = CooldownTime,
        OwnCooldown = true,
        Numbers = new[] { Enter, Exit, Slow, Speed },
        Logic = () => new Phantom(),
        View = () => new PhantomView()
    };

    // 渐变、铃声、移速和显形截止都在全员电脑上按本局同步的数值算，避免各端读到不同的数。
    internal static double EnterSeconds => RoleRuntime.Number(ChefStyle.Cloak, Enter);
    internal static double ExitSeconds => RoleRuntime.Number(ChefStyle.Cloak, Exit);
    internal static float SlowPercent => RoleRuntime.Number(ChefStyle.Cloak, Slow);
    internal static float SpeedBonus => RoleRuntime.Number(ChefStyle.Cloak, Speed);

    internal static float SpeedPercent(in Frame state, double now) =>
        state.Job == Job.Chef && state.Style == ChefStyle.Cloak && state.CloakActor == state.Actor
            ? CloakRules.SpeedPercent(state, now, EnterSeconds, ExitSeconds, SlowPercent, SpeedBonus) : 0f;

    // 开始渐隐后技能条一直亮到显形结束，冷却留到完全显形那一刻再记。
    protected override bool OnUse(in RoleUse use)
    {
        if (!Chef || !Chef.IsSpawned || Chef.IsHoldingItem || Wait > 0f || !Cloak.Enter(Chef))
            return false;
        Left = float.PositiveInfinity;
        return true;
    }

    protected override void OnAgain(in RoleUse use)
    {
        if (Chef && Cloak.Revealed(Chef))
            Stop();
        else
            TryReveal();
    }

    // 完全隐身后，本人按原版交互键走这里开始显形。
    protected override void OnReceive(in RoleSignal signal)
    {
        if (signal.Code == Reveal && Active && Chef && !RatStatus.Stunned(Chef) && TryReveal())
            Plugin.Refresh();
    }

    private bool TryReveal()
    {
        if (!Chef || !Cloak.Leave(Chef))
            return false;
        Left = Number(Exit);
        return true;
    }

    protected override void OnTick()
    {
        if (Active && (!Chef || !Cloak.IsActive(Chef)))
        {
            Stop();
            Plugin.Refresh();
            return;
        }
        if (Cloak.Tick())
            Plugin.Refresh();
    }

    protected override void OnStop()
    {
        if (Chef && Cloak.Revealed(Chef))
        {
            // 按精确的显形截止时刻扣去帧延迟，不能因为迟到的 Tick 拉长冷却。
            double over = Math.Max(0d, Chef.NetworkManager.ServerTime.Time - Cloak.At - Number(Exit));
            Wait = Math.Max(0f, Cooldown - (float)over);
            Cloak.Tick();
        }
        else if (Chef && Cloak.IsActive(Chef))
        {
            Cloak.Reset();
            Wait = Cooldown;
        }
        else
            Cloak.Reset();
    }

    protected override void OnEnd() => Cloak.Reset();
}

internal sealed class PhantomView : RoleView
{
    private int _revealedFrame = -1;

    private bool State(out CloakPhase phase, out double elapsed)
    {
        phase = CloakPhase.None;
        elapsed = 0d;
        if (!Chef || !Chef.NetworkManager || !LocalView.TryGetState(Chef, out var state) ||
            state.Cloak == CloakPhase.None || state.CloakActor != Chef.NetworkObjectId)
            return false;
        elapsed = Math.Max(0d, Chef.NetworkManager.ServerTime.Time - state.CloakAt);
        phase = CloakRules.AtTime(state.Cloak, elapsed, Number(Phantom.Enter), Number(Phantom.Exit));
        return phase != CloakPhase.None;
    }

    // 进出过渡中不发无效按键；冷却中当场拒按。完全隐身后按技能键开始显形。
    protected override bool OnPress(ref NetworkObject target)
    {
        if (_revealedFrame == Time.frameCount || !Chef || !Chef.NetworkManager || !LocalView.TryGetState(Chef, out var state))
            return false;
        double now = Chef.NetworkManager.ServerTime.Time;
        if (state.Cloak != CloakPhase.None && state.CloakActor == Chef.NetworkObjectId)
        {
            double elapsed = Math.Max(0d, now - state.CloakAt);
            double exit = Number(Phantom.Exit);
            var phase = CloakRules.AtTime(state.Cloak, elapsed, Number(Phantom.Enter), exit);
            if (phase != CloakPhase.None)
                return phase == CloakPhase.Hidden;
            if (state.Cloak == CloakPhase.Leaving && elapsed - exit < Number(Phantom.CooldownTime))
            {
                NativeHud.Denied();
                return false;
            }
        }
        if (Wait > 0f)
        {
            NativeHud.Denied();
            return false;
        }
        return true;
    }

    // 完全隐身后，原版交互键只触发显形，不会顺手抓鼠。
    protected override void OnTick()
    {
        if (LocalView.AcceptInput && Chef && Chef.CanControlCharacter() && !Duel.Stunned(Chef) &&
            InputController.instance.GetInteractionStartTriggered(InteractionKey.Use) &&
            State(out var phase, out _) && phase == CloakPhase.Hidden)
        {
            _revealedFrame = Time.frameCount;
            Send(Phantom.Reveal);
        }
    }

    protected override float? Fill() => State(out var phase, out double elapsed)
        ? 1f - CloakRules.Opacity(phase, elapsed, Number(Phantom.Enter), Number(Phantom.Exit)) : null;

    protected override bool Glow() => State(out _, out _);

    protected override string Status()
    {
        if (!State(out var phase, out double elapsed))
            return Wait > 0f ? null : Phantom.Text["cloak.action"];
        if (phase == CloakPhase.Hidden)
            return Phantom.Text["cloak.hidden"];
        bool entering = phase == CloakPhase.Entering;
        double left = (entering ? Number(Phantom.Enter) : Number(Phantom.Exit)) - elapsed;
        return entering
            ? left > 0 ? Phantom.Text.Format("cloak.enter-time", left) : Phantom.Text["cloak.entering"]
            : left > 0 ? Phantom.Text.Format("cloak.exit-time", left) : Phantom.Text["cloak.leaving"];
    }

    protected override string Hint()
    {
        if (!State(out var phase, out _))
            return Wait > 0f ? null : "cloak.ready";
        if (phase == CloakPhase.Entering)
            return "cloak.enter-hint";
        if (phase == CloakPhase.Leaving)
            return "cloak.exit-hint";
        string key = HudArt.Binding("Sprint");
        string use = HudArt.Binding("Interact_Use");
        if (key == NativeHud.Unbound && use != NativeHud.Unbound)
            return "cloak.reveal-use";
        return use == NativeHud.Unbound || key == use ? "cloak.reveal-key" : "cloak.reveal";
    }
}
