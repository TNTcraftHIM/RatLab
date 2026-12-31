using System;
using RatLab.API;
using UnityEngine;

namespace RatLab.Advanced;

// 登记过的职业共用一种技能条。绿色能用，金色正在生效，灰色不能用并写出原因。
// 作者只给文字，见 RoleView 的 Blocked、Hint 和 Status，位置和颜色都在这里定。
internal static partial class NativeHud
{
    // 从上往下找第一个对得上的。第二项写在技能条右侧，第三项写在上面一行。
    private static readonly (Situation Flag, string Status, string Hint)[] Reasons =
    {
        (Situation.Away, "blocked.unavailable", null),
        (Situation.Held, "blocked.held", "blocked.held-hint"),
        (Situation.Caged, "meter.caged", null),
        (Situation.Trapped, "blocked.unavailable", null),
        (Situation.Ghost, "blocked.unavailable", null),
        (Situation.Tunnel | Situation.Covered, "blocked.unavailable", "blocked.hidden"),
        (Situation.Carrying, "blocked.hands", "blocked.hands-hint"),
        (Situation.Busy, "blocked.busy", null),
        (Situation.Airborne, "blocked.ground", null)
    };

    // 这一次生效一共多久，用来画还剩多少。作者中途改了 Left 就按新的算。
    private static (double Until, float Total) _roleSpan;

    private static void DrawRole(Role role, PlayerController actor, in Frame state, float active, float wait, bool refresh)
    {
        // 首份状态可能比数值先到，那时先只写名字。
        var sheet = RoleRuntime.Sheet;
        var view = RoleRuntime.View;
        string input = role.Side == RoleSide.Chef ? "Sprint" : "Taunt";
        var reason = role.Passive || active > 0f ? Situation.None : RoleRuntime.Blocked(role, actor);
        bool cooling = !role.OwnCooldown && wait > 0f;
        string own = reason == Situation.None && !cooling && active == 0f ? view.BlockedBy : null;
        bool ready = !role.Passive && reason == Situation.None && !cooling && own == null;

        if (_roleSpan.Until != state.BoostUntil)
            _roleSpan = (state.BoostUntil, active);
        float ratio = role.Passive ? 1f :
            active > 0f ? float.IsInfinity(active) ? 1f : active / _roleSpan.Total :
            reason != Situation.None ? 0f :
            role.Reserve is { } reserve ? sheet == null ? 0f : state.Energy / sheet.Of(reserve.Seconds) :
            wait > 0f ? float.IsInfinity(wait) ? 0f : 1f - wait / state.Cooldown : 1f;
        _primary.Fill(ratio);
        if (!refresh)
            return;

        string key = role.Passive || (!ready && active == 0f) ? null : HudArt.Binding(input);
        _primary.Tint(role.Passive ? Speed : SkillColor(ready && key != Unbound, active > 0f));
        string value, hint = view.Hint is { } line && sheet != null
            ? sheet.Fill(role.Words[line], HudArt.Binding(input)).Replace("{target}", Target(view)) : null;
        if (reason != Situation.None)
        {
            var why = Array.Find(Reasons, item => (item.Flag & reason) != 0);
            value = Text[why.Status];
            hint = why.Hint == null || (why.Flag == Situation.Carrying && role.Side == RoleSide.Chef) ? "" : Text[why.Hint];
        }
        else if (own != null)
        {
            value = Text["blocked.unavailable"];
            hint = sheet.Fill(role.Words[own], HudArt.Binding(input));
        }
        else
        {
            value = view.Status ?? (role.Passive ? "" :
                active > 0f ? float.IsInfinity(active) ? "" : Text.Format("meter.remaining", active) :
                role.Reserve != null ? Text.Format("meter.reserve", cooling ? Mathf.Floor(state.Energy * 10f) / 10f : state.Energy) :
                cooling ? float.IsInfinity(wait) ? Text["blocked.unavailable"] :
                    Text.Format("meter.cooldown", Mathf.Max(1, Mathf.CeilToInt(wait))) :
                Target(view) ?? Text["meter.ready"]);
            // 按键说明只在能按的时候写。
            hint ??= ready && active == 0f && sheet != null ? sheet.Fill(role.Words[role.Name + ".use"], key) : "";
        }
        // 原版也有一行写着这个键。技能条上有动作名时借用那一行，两处不重复写按键。
        if (role.Side == RoleSide.Rats)
        {
            string action = ready && active == 0f ? view.Status : null;
            string borrowed = ActionPrompt(input, action);
            if (action != null)
                key = borrowed;
        }
        _primary.Label(role.Words[role.Name], value, key);
        HudArt.Set(_hint, key == Unbound ? MissingBinding : hint);
    }

    // 选中的是谁写在技能条右侧。选中的是物品就只亮轮廓。
    private static string Target(RoleStage view) => view.Target && view.Target.TryGetComponent<PlayerController>(out var player)
        ? TarotHud.Name(player) : null;
}
