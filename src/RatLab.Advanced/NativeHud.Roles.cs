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

    private static void DrawRole(Role role, PlayerController actor, in Frame state, float active, float wait, float grip, bool refresh)
    {
        // 首份状态可能比数值先到，那时先只写名字。
        var sheet = RoleRuntime.Sheet;
        var view = RoleRuntime.View;
        string input = RoleSheet.InputOf(role);
        var reason = active > 0f ? Situation.None : RoleRuntime.Blocked(role, actor);
        // 自己管冷却的职业也一样：写了 Wait 就画成灰色加倒计时，按下去有没有用由它自己判断。
        bool cooling = wait > 0f;
        // 厨师常常抱着鼠等冷却，这时先写还剩几秒。身体不归自己管的那几种情形才排在倒计时前面。用储备的没有倒计时。
        if (cooling && role.Reserve == null)
            reason &= Situation.Away | Situation.Held | Situation.Caged | Situation.Ghost;
        // 生效中只写还剩多久。自己管冷却的职业这时还能再按，能不能按照样问它。
        string own = reason == Situation.None && !cooling && (active == 0f || role.OwnCooldown) ? view.BlockedBy : null;
        // 主动职业眩晕时不会画到这里，保留自己那条的被动职业会。
        bool free = reason == Situation.None && !cooling && own == null && !(role.Passive && RatStatus.Stunned(actor));
        bool ready = free && !role.Passive;
        bool chefStunned = actor is ChefController stunChef && ChefStun.Active(stunChef);
        bool noGrab = role.Side == RoleSide.Chef && grip > 0f && !Recall.Pending(state.Actor);
        // 死后那一次不看储备也不扣，不能写还剩几秒。
        bool lastChance = actor is GhostController && active == 0f;
        // 装满是多少秒，没有储备的职业是 0。
        float full = role.Reserve is { } reserve && sheet != null && !lastChance ? sheet.Of(reserve.Seconds) : 0f;

        if (_roleSpan.Until != state.BoostUntil)
            _roleSpan = (state.BoostUntil, active);
        float ratio = noGrab
            ? Mathf.Clamp01(1f - grip / Mathf.Max(Balance.GrabLockSeconds, Fighter.StunSeconds))
            : view.Fill ?? (
                active > 0f ? float.IsInfinity(active) ? 1f : active / (full > 0f ? full : _roleSpan.Total) :
                reason != Situation.None ? 0f :
                role.Passive ? 1f :
                role.Reserve != null && !lastChance ? full > 0f ? state.Energy / full : 0f :
                wait > 0f ? float.IsInfinity(wait) ? 0f : 1f - wait / state.Cooldown : 1f);
        _primary.Fill(ratio);
        bool hunt = active > 0f && role == RoleRuntime.Of(ChefStyle.Hunter);
        if (!refresh)
        {
            if (hunt && Hunt.CanAnalyze && _promptAction != null)
            {
                var previous = _prompt;
                string promptKey = ActionPrompt(UseControl, _promptAction);
                _primary.Key(promptKey);
                if (previous != _prompt)
                    HudArt.Set(_hint, HunterAnalyzeHint(_promptAction, promptKey));
            }
            return;
        }

        string key = role.Passive || hunt || (!ready && (active == 0f || own != null)) ? null : HudArt.Binding(input);
        // 离体快撑不住时改用红橙，见 docs/standards.md 的颜色表。
        _primary.Tint(actor is GhostController && active is > 0f and < 3f ? Coral :
            SkillColor(free && !chefStunned && key != Unbound, view.Glow ?? active > 0f));
        string value, hint = view.Hint is { } line && sheet != null ? Hint(sheet, view, line) : null;
        if (hunt && hint != null && view.Hint is "hunter.follow" or "hunter.analyze")
            hint = string.Format(System.Globalization.CultureInfo.InvariantCulture, hint,
                HuntRules.Speed(state.HuntTier, Hunter.BaseSpeed));
        if (hint != null && view.Hint is "fighter.escape-wait" or "fighter.escape-only")
            hint = string.Format(System.Globalization.CultureInfo.InvariantCulture, hint,
                Math.Max(1, FighterView.EscapeSeconds));
        if (OwnBar(role))
        {
            value = view.Status;
            if (hint == null)
            {
                string situationHint = null, situationStatus = null;
                if (reason != Situation.None)
                {
                    var why = Array.Find(Reasons, item => (item.Flag & reason) != 0);
                    situationStatus = why.Status;
                    situationHint = why.Hint != null && !(why.Flag == Situation.Carrying && role.Side == RoleSide.Chef)
                        ? why.Hint : null;
                }
                string fallback = HudCueRules.OwnBarFallbackKey(
                    actor is RatController rat && Puppet.IsShell(rat),
                    RatStatus.Stunned(actor),
                    situationHint, situationStatus);
                hint = fallback != null ? Text[fallback]
                    : own != null && own.Length > 0 && sheet != null ? Line(sheet, own) : "";
            }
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
            hint = own.Length == 0 || sheet == null ? "" : Line(sheet, own);
        }
        else
        {
            // 有储备的职业右侧一直写读数，它的 Status 只写在原版那一行按键上。
            value = (role.Reserve == null || lastChance ? view.Status : null) ?? (role.Passive ? "" :
                active > 0f ? float.IsInfinity(active) ? "" : Text.Format("meter.remaining", active) :
                role.Reserve != null ? Text.Format("meter.reserve", cooling ? Mathf.Floor(state.Energy * 10f) / 10f : state.Energy) :
                cooling ? float.IsInfinity(wait) ? Text["blocked.unavailable"] :
                    Text.Format("meter.cooldown", Mathf.Max(1, Mathf.CeilToInt(wait))) :
                Target(view) ?? Text["meter.ready"]);
            if (active == 0f && state.Energy < full)
                hint = Recharge(state, wait);
            // 按键说明只在能按的时候写。
            hint ??= ready && active == 0f && sheet != null ? Line(sheet, role.Name + ".use") : "";
        }
        // 原版也有一行写着这个键。技能条上有动作名时借用那一行，两处不重复写按键。
        if (role.Side == RoleSide.Rats && !role.Passive)
        {
            bool named = active > 0f ? role.Reserve != null : ready;
            string action = named ? view.Status : null;
            string borrowed = ActionPrompt(input, action);
            if (action != null)
                key = borrowed;
        }
        if (hunt)
        {
            string action = Hunt.CanAnalyze && HudArt.Binding(UseControl, pathOnly: true) != Unbound
                ? Hunter.Text["hunter.analyze-action"] : null;
            key = ActionPrompt(Hunt.CanAnalyze ? UseControl : null, action);
            if (Hunt.CanAnalyze)
                hint = action == null ? MissingBinding : HunterAnalyzeHint(action, key);
        }
        if (noGrab)
        {
            value = Text.Format("meter.no-grab", grip);
            hint = Text["chef.no-grab"];
        }
        _primary.Label(role.Words[role.Name], value, key);
        HudArt.Set(_hint, key == Unbound ? MissingBinding : hint);
    }

    // 追猎计时始终保留。只有右下没有可用交互行时，才用副行和键帽提示分析。
    private static string HunterAnalyzeHint(string action, string key) =>
        key == null ? Hunter.Text["hunter.once"] : key == Unbound ? MissingBinding : action;

    // 储备没满时写什么时候开始回、还要多久能再放。
    private static string Recharge(in Frame state, float wait)
    {
        // 储备足够就能重开，回充等待只管何时开始补充。起手仍等房主确认。
        if (state.Wait > 0f && wait <= 0f)
            return Text["blocked.unavailable"];
        int delay = Mathf.CeilToInt(state.Cooldown);
        if (wait <= 0f)
            return delay > 0 ? Text.Format("meter.recharge", delay) : Text["meter.recharging"];
        int ready = Mathf.CeilToInt(wait);
        return delay > 0 ? Text.Format("meter.recharge-wait", delay, ready) : Text.Format("meter.wait", ready);
    }

    // 选中的是谁写在技能条右侧。选中的是物品就只亮轮廓。
    private static string Target(RoleStage view) => view.Target && view.Target.TryGetComponent<PlayerController>(out var player)
        ? TarotHud.Name(player) : null;

    private static string Hint(RoleSheet sheet, RoleStage view, string line)
    {
        string text = Line(sheet, line);
        if (text.Contains("{target}"))
            text = text.Replace("{target}", Target(view));
        if (text.Contains("{distance}"))
        {
            string distance = Distance(view);
            if (distance == null)
                return null;
            text = text.Replace("{distance}", distance);
        }
        return text;
    }

    private static string Distance(RoleStage view)
    {
        if (!view.Target || !view.Target.TryGetComponent<PlayerController>(out var target) ||
            !view.Player || !view.Player.CharacterController || !target.CharacterController)
            return null;
        return Vector3.Distance(view.Player.CharacterController.transform.position,
            target.CharacterController.transform.position).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
    }
}
