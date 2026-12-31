using RatLab.API;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.Advanced;

/// <summary>循声者：空手敲锅监听脚步，听见后可空手再敲定身。判定在 Listening，计时在 Listen。</summary>
internal sealed class EchoChef : RoleLogic
{
    internal static readonly TextTable Text = new(typeof(EchoChef), "listen");
    // 默认值和范围见 docs/design.md 的可调数值表。
    internal static readonly RoleNumber Warning = new("warning", initial: 5, min: 3, max: 30, scale: 10),
        Scan = new("scan", initial: 25, min: 5, max: 40, scale: 10),
        Marker = new("marker", initial: 15, min: 5, max: 100, scale: 10),
        Follow = new("follow-window", initial: 6, min: 1, max: 15),
        Cast = new("cast", initial: 4, min: 2, max: 20, scale: 10),
        Root = new("root", initial: 12, min: 1, max: 30, scale: 10),
        ExtraCooldown = new("extra-cd", initial: 5, min: 0, max: 30);

    [BuiltInRole]
    internal static RoleInfo Info => new("listen", Text)
    {
        Side = RoleSide.Chef,
        Numbers = new[] { Warning, Scan, Marker, Follow, Cast, Root, ExtraCooldown },
        Logic = () => new EchoChef(),
        View = () => new EchoChefView()
    };

    // 被听见的鼠和看标记的厨师都在别人的电脑上。本局数值开局就发给了全员，都读那一份。
    internal static float FollowWindow => RoleRuntime.Number(ChefStyle.Listen, Follow);
    internal static float MarkerSeconds => RoleRuntime.Number(ChefStyle.Listen, Marker);

    protected override void OnStart() => Listening.Start(new ListenTimings(
        Number(Warning), Number(Scan), Number(Follow), Number(Cast), Number(Root), Number(Marker)));

    // 首声进通用冷却；还没听见脚步前不进入生效，避免没听见鼠也能再敲。
    protected override bool OnUse(in RoleUse use) => Chef is { } chef && Listening.Begin(chef);

    // 听见脚步后空手再敲，原有剩余冷却加追加冷却，并收掉可再敲窗口。
    protected override void OnAgain(in RoleUse use)
    {
        if (Chef is not { } chef || !Listening.Follow(chef, chef.NetworkManager.ServerTime.Time))
            return;
        Stealth.Break(chef);
        Wait += Number(ExtraCooldown);
        Stop();
    }

    protected override void OnTick()
    {
        // 预警、首声命中和第二声定身都要当场告诉全员，不能等下一次定时帧。
        if (!Listening.Resolve())
            return;
        if (Chef is { } chef)
        {
            double now = chef.NetworkManager.ServerTime.Time;
            float follow = Listening.FollowLeft(now);
            if (follow > 0f)
                Left = follow;
            else if (Active)
                Stop();
            float root = Listening.RootLeft(now);
            if (root > Wait)
                Wait = root;
        }
        else if (Active)
            Stop();
        Plugin.Refresh();
    }

    protected override void OnEnd() => Listening.Reset();
}

internal sealed class EchoChefView : RoleView
{
    private bool Current(out Cue cue, out float left)
    {
        if (Chef is { } chef && LocalView.TryGetState(chef, out var state))
        {
            left = Mathf.Max(0f, (float)(state.CueUntil - chef.NetworkManager.ServerTime.Time));
            if (left > 0f)
            {
                cue = state.Cue;
                return true;
            }
        }
        cue = Cue.None;
        left = 0f;
        return false;
    }

    protected override bool OnPress(ref NetworkObject target)
    {
        if (Active)
        {
            // 房主在 Update 刚听见首声、画面还没画出来之前，同一帧按下的键不能直接变成第二声。
            if (Chef && Chef.IsServer && Listening.FirstHitFrame == Time.frameCount)
                return false;
            if (Current(out var cue, out _) && cue == Cue.Heard && Chef && !Chef.IsHoldingItem)
                return true;
            NativeHud.Denied();
            return false;
        }
        if (Current(out var stage, out _) && stage is Cue.Windup or Cue.Listening or Cue.FollowWindup)
        {
            NativeHud.Denied();
            return false;
        }
        return true;
    }

    protected override string Hint()
    {
        if (Current(out var cue, out _))
        {
            if (cue == Cue.Heard)
                return Chef && Chef.IsHoldingItem ? null : "listen.follow";
            if (cue is Cue.Windup or Cue.Listening or Cue.FollowWindup)
                return null;
        }
        return Wait > 0f ? null : "listen.ready";
    }

    protected override string Status()
    {
        if (Current(out var cue, out float left))
        {
            float tenths = Mathf.CeilToInt(left * 10f) / 10f;
            return cue switch
            {
                Cue.Windup => EchoChef.Text.Format("listen.meter-warning", tenths),
                Cue.Listening => EchoChef.Text.Format("listen.meter-scan", tenths),
                Cue.Heard => Chef && Chef.IsHoldingItem
                    ? NativeHud.Text["blocked.hands"]
                    : EchoChef.Text.Format("listen.meter-follow", tenths),
                Cue.FollowWindup => EchoChef.Text.Format("listen.meter-root", tenths),
                _ => Wait > 0f ? null : EchoChef.Text["listen.action"]
            };
        }
        return Wait > 0f ? null : EchoChef.Text["listen.action"];
    }

    protected override float? Fill()
    {
        if (!Current(out var cue, out float left))
            return null;
        return cue switch
        {
            Cue.Windup => left / Number(EchoChef.Warning),
            Cue.Listening => left / Number(EchoChef.Scan),
            Cue.Heard => left / (Number(EchoChef.Scan) + Number(EchoChef.Follow)),
            Cue.FollowWindup => left / Number(EchoChef.Cast),
            _ => null
        };
    }

    protected override bool Glow() => Current(out var cue, out _) &&
        (cue is Cue.Windup or Cue.Listening or Cue.FollowWindup or Cue.Rooted ||
         (cue == Cue.Heard && !(Chef && Chef.IsHoldingItem)));
}
