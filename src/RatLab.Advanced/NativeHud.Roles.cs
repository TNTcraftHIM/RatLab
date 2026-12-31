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

    // 词表里的一行，填好本局数值和当前按键。用到的键有没绑的，整句换成提示。
    internal static string Line(RoleSheet sheet, string row)
    {
        bool missing = false;
        string text = sheet.Fill(sheet.Role.Words[row], input =>
        {
            string key = HudArt.Binding(input);
            missing |= key == Unbound;
            return key;
        });
        return missing ? MissingBinding : text;
    }

    // 被动职业没有「能不能按」，它自己写了右侧短字就一直用自己的，被抱住和不能行动时也留着。
    private static bool OwnBar(Role role) => role is { Passive: true } && RoleRuntime.View.Status != null;

    private static void DrawRole(Role role, PlayerController actor, in Frame state, float active, float wait, bool refresh)
    {
        // 首份状态可能比数值先到，那时先只写名字。
        var sheet = RoleRuntime.Sheet;
        var view = RoleRuntime.View;
        string input = RoleSheet.InputOf(role);
        var reason = active > 0f ? Situation.None : RoleRuntime.Blocked(role, actor);
        // 自己管冷却的职业也一样：写了 Wait 就画成灰色加倒计时，按下去有没有用由它自己判断。
        bool cooling = wait > 0f;
        string own = reason == Situation.None && !cooling && active == 0f ? view.BlockedBy : null;
        // 主动职业眩晕时不会画到这里，保留自己那条的被动职业会。
        bool free = reason == Situation.None && !cooling && own == null && !(role.Passive && RatStatus.Stunned(actor));
        bool ready = free && !role.Passive;

        if (_roleSpan.Until != state.BoostUntil)
            _roleSpan = (state.BoostUntil, active);
        float ratio = view.Fill ?? (
            active > 0f ? float.IsInfinity(active) ? 1f : active / _roleSpan.Total :
            reason != Situation.None ? 0f :
            role.Passive ? 1f :
            role.Reserve is { } reserve ? sheet == null ? 0f : state.Energy / sheet.Of(reserve.Seconds) :
            wait > 0f ? float.IsInfinity(wait) ? 0f : 1f - wait / state.Cooldown : 1f);
        _primary.Fill(ratio);
        if (!refresh)
            return;

        string key = role.Passive || (!ready && active == 0f) ? null : HudArt.Binding(input);
        _primary.Tint(SkillColor(free && key != Unbound, view.Glow ?? active > 0f));
        string value, hint = view.Hint is { } line && sheet != null ? Line(sheet, line) : null;
        if (OwnBar(role))
        {
            value = view.Status;
            hint ??= own != null ? Line(sheet, own) : "";
        }
        else if (reason != Situation.None)
        {
            var why = Array.Find(Reasons, item => (item.Flag & reason) != 0);
            value = Text[why.Status];
            hint = why.Hint == null || (why.Flag == Situation.Carrying && role.Side == RoleSide.Chef) ? "" : Text[why.Hint];
        }
        else if (own != null)
        {
            value = view.Status ?? Text["blocked.unavailable"];
            hint = Line(sheet, own);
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
            hint ??= ready && active == 0f && sheet != null ? Line(sheet, role.Name + ".use") : "";
        }
        // 原版也有一行写着这个键。技能条上有动作名时借用那一行，两处不重复写按键。
        if (role.Side == RoleSide.Rats && !role.Passive)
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
        ? SwapRules.DisplayName(player.UserNameVar.Value.ToString()) : null;
}
