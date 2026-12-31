using System;
using RatLab.API;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.Advanced;

/// <summary>守望者：派出机器厨师巡逻，第二次按键折返接手。替身与警戒在 FieldEffects、Patrol、Sentry、Recall。</summary>
internal sealed class Warden : RoleLogic
{
    internal static readonly TextTable Text = new(typeof(Warden), "scarecrow");
    // 默认值和范围见 docs/design.md 的可调数值表。
    internal static readonly RoleNumber PatrolDuration = new("duration", initial: 15, min: 1, max: 20),
        PatrolSpeed = new("patrol-speed", initial: 16, min: 5, max: 30, scale: 10),
        PatrolChase = new("patrol-chase", initial: 28, min: 10, max: 50, scale: 10),
        Watch = new("watch", initial: Sentry.DefaultWatchTenths, min: 2, max: 20, scale: 10),
        RecallWindup = new("recall-windup", initial: 8, min: 3, max: 30, scale: 10);

    private static Warden _current;
    private bool _ticking;

    [BuiltInRole]
    internal static RoleInfo Info => new("scarecrow", Text)
    {
        Side = RoleSide.Chef,
        Duration = PatrolDuration,
        Numbers = new[] { PatrolSpeed, PatrolChase, Watch, RecallWindup },
        Logic = () => new Warden(),
        View = () => new WardenView()
    };

    // 机器厨师的时长、速度、报警等待和折返读条在多台电脑上都要用，本局数值开局已发给全员。
    internal static float DurationSeconds => RoleRuntime.Number(ChefStyle.Scarecrow, PatrolDuration);
    internal static float WalkSpeed => RoleRuntime.Number(ChefStyle.Scarecrow, PatrolSpeed);
    internal static float ChaseSpeed => RoleRuntime.Number(ChefStyle.Scarecrow, PatrolChase);
    internal static double WatchSeconds => Math.Round(RoleRuntime.Number(ChefStyle.Scarecrow, Watch) * 10f) / 10d;
    internal static float WindupSeconds => RoleRuntime.Number(ChefStyle.Scarecrow, RecallWindup);

    // 派出成功就进入持续与冷却，不等结果。折返只在 OnAgain 处理。
    protected override bool OnUse(in RoleUse use)
    {
        if (Chef is not { } chef || FieldEffects.DecoyFor(chef.NetworkObjectId) || Recall.Pending(chef.NetworkObjectId))
            return false;
        _current = this;
        FieldEffects.Scarecrow(chef);
        return true;
    }

    // 生效期间再按一次折返；满手或已在折返时由 Recall.Begin 拒绝，不改冷却和剩余时长。
    protected override void OnAgain(in RoleUse use)
    {
        if (Chef is { } chef && Recall.Begin(chef))
            Left = Recall.Windup;
    }

    protected override void OnTick()
    {
        _ticking = true;
        try
        {
            bool changed = Sentry.Tick() | Recall.Tick();
            if (Active && (!Chef || (!FieldEffects.DecoyFor(Chef.NetworkObjectId) && !Recall.Pending(Chef.NetworkObjectId))))
            {
                Stop();
                changed = true;
            }
            if (changed)
                Plugin.Refresh();
        }
        finally
        {
            _ticking = false;
        }
    }

    protected override void OnStop()
    {
        if (_current == this)
            _current = null;
    }

    protected override void OnEnd()
    {
        if (_current == this)
            _current = null;
        Sentry.Reset();
    }

    // 提前接手、落雷打断或折返结束后立即收招，不改冷却。
    internal static void Ended(ulong actor)
    {
        if (_current is not { Active: true, Chef: { } chef } || !Plugin.Active || !chef.IsServer ||
            chef.NetworkObjectId != actor || FieldEffects.DecoyFor(actor) || Recall.Pending(actor))
            return;
        var active = _current;
        active.Stop();
        if (!active._ticking)
            Plugin.Refresh();
    }
}

internal sealed class WardenView : RoleView
{
    private bool Recalling => Chef && Recall.Pending(Chef.NetworkObjectId);

    // 巡逻中满手或已在折返时当场提示，不发无效请求。
    protected override bool OnPress(ref NetworkObject target)
    {
        if (!Active)
            return true;
        if (!Chef || Chef.IsHoldingItem || Recall.Pending(Chef.NetworkObjectId) || !FieldEffects.DecoyFor(Chef.NetworkObjectId))
        {
            NativeHud.Denied();
            return false;
        }
        return true;
    }

    protected override string Hint()
    {
        if (Active && Chef)
        {
            if (Recalling)
                return Sentry.Holding ? "scarecrow.recalling-held" : "scarecrow.recalling";
            if (Chef.IsHoldingItem)
                return "scarecrow.empty-hands";
            return Sentry.Holding ? "scarecrow.recall-held" : "scarecrow.recall";
        }
        return Wait > 0f ? null : "scarecrow.ready";
    }

    protected override string Status()
    {
        if (Active && Chef)
        {
            double now = Chef.NetworkManager.ServerTime.Time;
            if (Recalling)
                return Tenths("scarecrow.returning", Recall.Left(Chef.NetworkObjectId, now));
            return Tenths("scarecrow.patrol", Left);
        }
        return Wait > 0f ? null : Warden.Text["scarecrow.action"];
    }

    protected override float? Fill()
    {
        if (!Active || !Chef)
            return null;
        if (Recalling)
            return 1f - Recall.Left(Chef.NetworkObjectId, Chef.NetworkManager.ServerTime.Time) / Number(Warden.RecallWindup);
        return Left / Number(Warden.PatrolDuration);
    }

    private static string Tenths(string key, float seconds) =>
        Warden.Text.Format(key, Mathf.CeilToInt(seconds * 10f) / 10f);
}
