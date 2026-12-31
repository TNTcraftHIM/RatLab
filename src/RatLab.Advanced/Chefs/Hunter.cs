using System.Globalization;
using RatLab.API;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.Advanced;

/// <summary>追猎者：发动追猎后沿脚印加速，可分析一枚脚印持续报点，笼内有鼠时提高压力并可减冷却和静音。</summary>
internal sealed class Hunter : RoleLogic
{
    internal static readonly TextTable Text = new(typeof(Hunter), "hunter");
    // 默认值和范围见 docs/design.md 的可调数值表。
    internal static readonly RoleNumber Time = new("time", initial: 20, min: 2, max: 20),
        Speed = new("speed", initial: 25, min: 5, max: 60),
        Pressure = new("pressure", initial: 15, min: 0, max: 20),
        Interval = new("interval", initial: 30, min: 10, max: 50, scale: 10),
        Marker = new("marker", initial: 15, min: 5, max: 30, scale: 10);

    [BuiltInRole]
    internal static RoleInfo Info => new("hunter", Text)
    {
        Side = RoleSide.Chef,
        Duration = Time,
        Numbers = new[] { Speed, Pressure, Interval, Marker },
        Logic = () => new Hunter(),
        View = () => new HunterView()
    };

    // 本局数值开局就发给了全员，追猎者、笼外鼠和 HUD 都读那一份。
    internal static bool Synced => RoleRuntime.SheetFor(RoleRuntime.Of(ChefStyle.Hunter)) is RoleSheet;
    internal static float Seconds => RoleRuntime.Number(ChefStyle.Hunter, Time);
    internal static int BaseSpeed => (int)RoleRuntime.Number(ChefStyle.Hunter, Speed);
    internal static int PressurePerRat => (int)RoleRuntime.Number(ChefStyle.Hunter, Pressure);
    internal static double ReportInterval => RoleRuntime.Number(ChefStyle.Hunter, Interval);
    internal static double MarkerSeconds => RoleRuntime.Number(ChefStyle.Hunter, Marker);

    internal static string FormatTip(RoleSheet sheet, string row, string text) =>
        row == "hunter.tip" && sheet.Role == RoleRuntime.Of(ChefStyle.Hunter)
            ? string.Format(CultureInfo.InvariantCulture, text,
                (2 * sheet.Of(Interval)).ToString("0.##", CultureInfo.InvariantCulture))
            : text;

    protected override bool OnUse(in RoleUse use)
    {
        float duration = Number(Time);
        if (!Hunt.Begin(Chef, duration))
            return false;
        float reduction = HuntRules.CooldownReduction(Cooldown, Hunt.Tier, duration);
        if (reduction > 0f)
            Wait = Cooldown - reduction;
        return true;
    }

    protected override void OnTick()
    {
        // 笼内人数变化或追猎到点要当场告诉全员，警告和静音才能马上切。
        if (Hunt.Tick())
            Plugin.Refresh();
    }

    protected override void OnStop() => Hunt.Reset();
    protected override void OnEnd() => Hunt.Reset();
}

internal sealed class HunterView : RoleView
{
    // 追猎进行中再按冲刺键不重发请求，也不把分析脚印和技能键混在一起。
    protected override bool OnPress(ref NetworkObject target) => !Active;

    protected override float? Fill() => Active ? Left / Number(Hunter.Time) : null;

    protected override string Status() => Active ? Hunter.Text.Format("hunter.active", Mathf.Max(.1f, Left)) :
        Wait > 0f ? null : Hunter.Text["hunter.action"];

    protected override string Hint()
    {
        if (!Active)
            return Wait > 0f ? null : "hunter.ready";
        if (Chef && Chef.IsHoldingItem)
            return Hunt.Analyzed ? "hunter.hands" : "hunter.free";
        if (Hunt.Analyzed)
            return Hunt.OnTrail ? "hunter.used" : "hunter.follow";
        return Hunt.OnTrail ? "hunter.near" : "hunter.analyze";
    }
}
