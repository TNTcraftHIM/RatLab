using System;
using System.Collections.Generic;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace RatLab.Advanced;

// All graphics live under the existing canvas. Refer to loaded sprites and fonts only.
internal static class HudArt
{
    public static readonly Color Gold = new Color32(255, 204, 74, 255);
    public static readonly Color Milk = new Color32(255, 242, 219, 255);
    public static readonly Color Ink = new Color32(25, 17, 15, 255);
    public static readonly Vector2 Top = new(.5f, 1f);
    public static readonly Vector2 Left = new(0f, 1f);
    public static readonly Vector2 Mid = new(.5f, .5f);

    public static RectTransform Rect(Transform parent, string name, Vector2 anchor, float x, float y, float w, float h)
    {
        var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = anchor;
        rect.sizeDelta = new Vector2(w, h);
        rect.anchoredPosition = new Vector2(x, y);
        return rect;
    }

    public static void Visible(Component target, bool show)
    {
        if (target && target.gameObject.activeSelf != show)
            target.gameObject.SetActive(show);
    }

    public static Image Paint(RectTransform rect, Sprite sprite, Color color)
    {
        var image = rect.gameObject.AddComponent<Image>();
        image.raycastTarget = false;
        image.sprite = sprite;
        image.type = Image.Type.Sliced;
        image.color = color;
        return image;
    }

    public static TextMeshProUGUI Label(RectTransform rect, float size, Color color,
        TextAlignmentOptions align = TextAlignmentOptions.Left, bool outlined = false)
    {
        var label = rect.gameObject.AddComponent<TextMeshProUGUI>();
        var screen = GameCanvas.instance.GetScreen<GameScreen>();
        var source = screen.SprintBar.GetComponentInChildren<TextMeshProUGUI>(true);
        label.font = source && source.font ? source.font : FontManager.instance.GetFont(FontType.Regular);
        if (source && source.fontSharedMaterial)
            label.fontSharedMaterial = source.fontSharedMaterial;
        label.fontSize = size;
        label.color = color;
        label.fontStyle = FontStyles.Bold | FontStyles.Italic;
        label.alignment = align;
        label.raycastTarget = false;
        label.richText = false;
        if (outlined)
        {
            label.outlineColor = Color.black;
            label.outlineWidth = .24f;
        }
        return label;
    }

    public static void Set(TextMeshProUGUI label, string text)
    {
        if (label.text != text)
            label.text = text;
    }

    public static Sprite Edge(GameScreen screen)
    {
        var image = screen.SprintBar.transform.parent.GetComponent<Image>();
        return image && image.sprite ? image.sprite : screen.SprintBar.sprite;
    }

    public static void Ribbon(GameScreen screen, RectTransform rect, Color fill)
    {
        Paint(rect, Edge(screen), Color.black);
        var inner = Rect(rect, "Paper", Mid, 0, 0, rect.sizeDelta.x - 10, rect.sizeDelta.y - 10);
        Paint(inner, screen.SprintBar.sprite, fill);
    }
}


internal static class NativeHud
{
    private static RectTransform _root, _callout;
    private static TextMeshProUGUI _hint, _goals, _warning, _taunt;
    private static string _originalTaunt, _tauntAction;
    private static (OvenProgress Ovens, int LockSeconds) _lastGoals;
    private static GameScreen _screen;
    private static Meter _primary, _breath;
    private static float _pop, _denied, _until, _nextText;
    private static int _lastSequence;
    private static uint _announcedRound;
    private static Cue _lastCue;
    private static CloakPhase _lastCloak;
    private static bool _cooling, _carrying;
    private static string _pending;
    private static readonly Color Amber = new Color32(255, 201, 72, 255);
    private static readonly Color Speed = new Color32(129, 232, 148, 255);
    private static readonly Color Blue = new Color32(134, 223, 240, 255);
    private static readonly Color Coral = new Color32(255, 155, 88, 255);
    private static readonly Color Lilac = new Color32(204, 162, 255, 255);

    private static void FitSingleLine(TextMeshProUGUI label, int minimum = 18)
    {
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.fontSizeMax = label.fontSize;
        label.fontSizeMin = minimum;
        label.enableAutoSizing = true;
    }

    private sealed class Meter
    {
        public readonly RectTransform Root;
        private readonly RectTransform _cap;
        private readonly SlicedFilledImage _fill;
        private readonly TextMeshProUGUI _name, _value, _key;

        public Meter(float bottom)
        {
            Root = HudArt.Rect(_root, "Ability", Vector2.zero, 0, bottom, 360, 45);
            Root.localRotation = Quaternion.Euler(0, 0, 1.5f);
            HudArt.Ribbon(_screen, Root, new Color32(192, 171, 144, 255));
            var meter = HudArt.Rect(Root, "Reserve", HudArt.Mid, 0, 0, 350, 35);
            _fill = meter.gameObject.AddComponent<SlicedFilledImage>();
            _fill.sprite = _screen.SprintBar.sprite;
            _fill.fillDirection = SlicedFilledImage.FillDirection.Right;
            _fill.raycastTarget = false;
            _name = HudArt.Label(HudArt.Rect(Root, "Skill", Vector2.zero, 15, 1, 165, 43), 24, HudArt.Ink);
            _value = HudArt.Label(HudArt.Rect(Root, "Time", Vector2.zero, 165, 1, 176, 43), 22, HudArt.Ink, TextAlignmentOptions.Right);
            _cap = HudArt.Rect(Root, "Keycap", Vector2.zero, 368, 2, 84, 41);
            HudArt.Paint(_cap, _screen.SprintBar.sprite, Color.black);
            _key = HudArt.Label(HudArt.Rect(_cap, "Key", HudArt.Mid, 0, 0, 80, 41), 22, Color.white, TextAlignmentOptions.Center);
            FitSingleLine(_key, 10);
        }

        public void Set(float ratio, Color color)
        {
            _fill.fillAmount = Mathf.Clamp01(ratio);
            _fill.color = color;
        }

        public void Label(string name, string text, string key)
        {
            HudArt.Set(_name, name);
            HudArt.Set(_value, text);
            Key(key);
        }

        public void Key(string key)
        {
            HudArt.Visible(_cap, key != null);
            if (key != null)
                HudArt.Set(_key, key);
        }
    }

    private static void Build(GameScreen screen)
    {
        _screen = screen;
        _root = HudArt.Rect(screen.transform, "RatLab Skill", Vector2.zero, 10, 110, 458, 144);
        _primary = new Meter(0);
        _breath = new Meter(50);
        _hint = HudArt.Label(HudArt.Rect(_root, "Hint", Vector2.zero, 6, 59, 660, 36), 23, Color.white, TextAlignmentOptions.Left, true);
        _goals = HudArt.Label(HudArt.Rect(_root, "Goals", Vector2.zero, 6, 95, 660, 36), 23,
            HudArt.Gold, TextAlignmentOptions.Left, true);
        _lastGoals = default;
        FitSingleLine(_hint);
        FitSingleLine(_goals);
        _callout = HudArt.Rect(screen.transform, "Skill feedback", HudArt.Mid, 0, 132, 830, 65);
        _warning = HudArt.Label(HudArt.Rect(_callout, "Feedback", HudArt.Mid, 0, 0, 815, 60),
            35, HudArt.Gold, TextAlignmentOptions.Center, true);
        Hide();
    }

    public static void Reset()
    {
        _lastSequence = 0;
        _lastCue = Cue.None;
        _lastCloak = CloakPhase.None;
        _cooling = _carrying = false;
        _until = _denied = _pop = _nextText = 0;
        _pending = null;
        Hide();
    }

    public static void Hide()
    {
        TauntPrompt(null);
        _nextText = 0;
        ScoutVision.Hide();
        ShowObjectives(false);
        HudArt.Visible(_root, false);
        HudArt.Visible(_callout, false);
    }

    public static void Denied()
    {
        _denied = Time.unscaledTime + .28f;
        _nextText = 0;
    }

    public static void Say(string text, float duration = 1.4f)
    {
        _pending = text;
        _until = Time.unscaledTime + duration;
    }

    private static void DrawGoals(OvenProgress progress, int lockSeconds, float bottom)
    {
        bool visible = progress != OvenProgress.Off || lockSeconds > 0;
        HudArt.Visible(_goals, visible);
        if (!visible)
            return;
        _goals.rectTransform.anchoredPosition = new Vector2(6, bottom);
        if (_lastGoals == (progress, lockSeconds))
            return;
        _lastGoals = (progress, lockSeconds);
        _goals.color = lockSeconds == 0 && progress == OvenProgress.Done ? Speed : HudArt.Gold;
        string text = progress switch
        {
            OvenProgress.Idle => "双炉齐鸣  0/2  ·  厨房、储藏室微波炉同时运转",
            OvenProgress.Kitchen => "双炉齐鸣  1/2  ·  还需开启储藏室微波炉",
            OvenProgress.Storage => "双炉齐鸣  1/2  ·  还需开启厨房微波炉",
            OvenProgress.Done => "双炉齐鸣  2/2  ·  已完成",
            _ => ""
        };
        if (lockSeconds > 0)
        {
            string locked = $"主线锁定 {lockSeconds} 秒";
            text = text.Length == 0 ? locked : $"{locked}  ·  {text}";
        }
        HudArt.Set(_goals, text);
    }

    public static void Draw(PlayerController actor, Frame state, float age)
    {
        var screen = GameCanvas.instance.GetScreen<GameScreen>();
        if (!_root || _screen != screen)
            Build(screen);
        bool chef = state.Job == Job.Chef;
        bool ghost = actor is GhostController;
        bool dead = state.Job == Job.Ghost || (ghost && state.Job != Job.Medium) ||
            (actor is RatController mouse && mouse.RatStateVar.Value == RatController.RatState.Dead);
        bool watching = !dead && actor is RatController shell && PuppetView.Watching(shell);
        bool playing = !dead && !watching;
        var puppet = playing && state.Job == Job.Puppeteer ? actor as RatController : null;
        if (!puppet && _tauntAction != null)
        {
            TauntPrompt(null);
            _nextText = 0;
        }
        bool primary = playing && (chef ? state.Style != ChefStyle.None : state.Job != Job.None);
        bool breath = chef && state.BreathWait >= 0;
        bool wildcard = playing && state.RotationAt > 0;
        if (_announcedRound != Session.Epoch && playing && !ghost)
        {
            _announcedRound = Session.Epoch;
            if (!GameManager.instance.InTestModeVar.Value)
            {
                if (wildcard)
                    Say(state.Job == Job.None ? "百变鼠  ·  空档" : $"百变鼠  ·  {Name(state.Job)}", 2.5f);
                else if (primary)
                    Say(chef ? $"本局厨师  ·  {StyleName(state.Style)}" : $"{JobDraw.Duty(state.Job)}  ·  {Name(state.Job)}", 2.5f);
                else
                    RatLab.API.Panel.Notify(chef ? "本局是普通厨师，未分配流派" : "本局是普通鼠，未分配鼠职");
            }
        }
        HudArt.Visible(_root, true);
        HudArt.Visible(_primary.Root, primary);
        HudArt.Visible(_breath.Root, breath || wildcard);
        HudArt.Visible(_hint, !dead);
        _root.anchoredPosition = new Vector2(10, chef ? Mathf.Max(180, screen.RatStatusPanel.rect.height + 20) : ghost ? 15 : 110);
        _breath.Root.anchoredPosition = new Vector2(0, primary ? 50 : 0);
        float top = (primary ? 50 : 0) + (breath || wildcard ? 50 : 0) + 9;
        _hint.rectTransform.anchoredPosition = new Vector2(6, top);
        double server = actor.NetworkManager.ServerTime.Time;
        int lockSeconds = state.GoalLockUntil > 0 && state.GoalLockUntil > server
            ? (int)Math.Ceiling(state.GoalLockUntil - server) : 0;
        DrawGoals(state.Ovens, lockSeconds, dead ? top : top + 36);
        ShowObjectives(playing && state.Job == Job.Scout && state.BoostUntil > server);
        if (!playing)
        {
            ScoutVision.Hide();
            HudArt.Visible(_callout, false);
            if (watching)
            {
                _hint.color = HudArt.Gold;
                HudArt.Set(_hint, "临时观战  ·  傀儡师视角  ·  暂停操作，仍可语音");
                _nextText = 0;
            }
            return;
        }

        float now = Time.unscaledTime;
        float signal = chef && !primary ? 0 : Left(state.CueUntil, server);
        bool winding = signal > 0 && state.Cue == Cue.Windup;
        double cloakElapsed = Math.Max(0d, server - state.CloakAt);
        var cloak = chef && state.Style == ChefStyle.Cloak && state.CloakActor == state.Actor
            ? CloakRules.AtTime(state.Cloak, cloakElapsed) : CloakPhase.None;
        float active = Left(state.BoostUntil, server);
        float decoy = chef && state.Style == ChefStyle.Scarecrow ? FieldEffects.ScarecrowLeft(state.Actor, server) : 0;
        float recall = chef ? Recall.Left(state.Actor, server) : 0;
        bool cageBlocked = primary && actor is RatController caged && RatStatus.CageBlocks(caged, state.Job);
        bool straining = state.Job == Job.Fighter && actor is RatController fighter && fighter.IsHeldByChef &&
            state.Wait == 0 && state.EscapeLock == 0;
        if (state.Job == Job.Scout && active > 0f)
            ScoutVision.Show();
        else if (state.Job == Job.Medium && actor is GhostController spirit &&
            Projection.BodyOf(spirit) is RatController body && body)
            ScoutVision.Show(body.NetworkObjectId);
        else
            ScoutVision.Hide();

        float wait = Mathf.Max(0f, state.Wait - age);
        float grip = Mathf.Max(0f, state.GripLock - age);
        bool cooling = primary && state.Wait > 0f;
        if (cooling != _cooling)
        {
            _cooling = cooling;
            _pop = now + .29f;
            _nextText = 0f;
            if (!cooling && !cageBlocked && AudioManager.instance)
                AudioManager.instance.Checkbox_Check.Play();
        }
        bool carrying = puppet && Puppet.IsActor(puppet);
        if (puppet && _carrying && !carrying && puppet.HungerAmountVar.Value <= 0 && !winding && now >= _until)
            Say("饱食耗尽，已自动脱下");
        bool refresh = now >= _nextText || cloak != _lastCloak || carrying != _carrying || (winding && state.Cue != _lastCue);
        if (refresh)
        {
            _lastCloak = cloak;
            _carrying = carrying;
            _nextText = now + .07f;
        }
        bool pad = InputController.instance.CurrentSchemeIsController;
        if (breath && cloak != CloakPhase.None)
        {
            _breath.Set(0, Blue);
            _breath.Label("屏息", "隐身时禁用", "—");
        }
        else if (breath)
            DrawBreath(state, age, server, decoy, refresh, pad);
        else if (wildcard)
        {
            float left = Left(state.RotationAt, server);
            _breath.Set(Mathf.Clamp01(left / Tuning.Current.RotationSeconds), Lilac);
            if (refresh)
            {
                string value = left > 0 ? $"{Mathf.CeilToInt(left)} 秒后轮换" : ghost ? "归位后轮换" : "轮换中";
                _breath.Label("百变鼠", value, state.Job == Job.None ? "空档" : "换");
            }
        }
        Feedback(state, chef, winding, signal, now);
        if (!primary)
        {
            if (refresh)
            {
                _hint.color = Color.white;
                HudArt.Set(_hint, Hint(actor, state, active, wait, grip));
            }
            return;
        }

        float pulse = Mathf.Clamp01((_pop - now) / .29f);
        float deny = Mathf.Clamp01((_denied - now) / .28f);
        _primary.Root.localScale = Vector3.one * (1f + .1f * Mathf.Sin(pulse * Mathf.PI));
        _primary.Root.anchoredPosition = new Vector2(deny * 9 * Mathf.Sin(deny * 17f), 0f);
        _hint.color = Color.Lerp(Color.white, Coral, deny);

        if (cageBlocked)
        {
            TauntPrompt(null);
            _primary.Set(0, Coral);
            _primary.Label(Name(state.Job), "笼内禁用", "—");
            HudArt.Set(_hint, "出笼后才能使用当前技能");
            return;
        }
        if (cloak != CloakPhase.None)
        {
            DrawCloak(cloak, cloakElapsed, refresh, pad);
            return;
        }
        Color tint = state.Job switch
        {
            Job.Trickster or Job.Glider => Speed,
            Job.Scout => Blue,
            Job.Puppeteer when carrying => Speed,
            Job.Medium or Job.Shaman or Job.Puppeteer => Lilac,
            Job.Fighter => Coral,
            _ => Amber
        };
        bool charged = state.Job is Job.Scout or Job.Medium;
        float ratio = state.Cooldown > 0f ? 1f - wait / state.Cooldown : 1f;
        if (puppet && !cooling)
        {
            ratio = puppet.HungerAmountVar.Value;
            if (!carrying && !Puppet.CanPay(ratio))
                tint = Coral;
        }
        if (chef && winding)
            ratio = signal / Listen.Windup;
        if (straining)
            ratio = state.Struggle / (float)Struggle.Required;
        if (decoy > 0)
            ratio = decoy / Balance.ScarecrowSeconds;
        if (!straining && state.Job is Job.Trickster or Job.Fighter && active > 0f)
            ratio = active / (state.Job == Job.Trickster ? Balance.BoostSeconds : Balance.StaminaSeconds);
        if (state.Job == Job.Glider)
            ratio = ((RatController)actor).SprintAmountVar.Value;
        if (charged)
            ratio = (active > 0 ? active : state.Energy) / (state.Job == Job.Scout ? Balance.ScanSeconds : Balance.SpiritSeconds);
        if (grip > 0f)
            ratio = Mathf.Clamp01(1 - grip / (state.Style == ChefStyle.Scarecrow ? Recall.Recovery : Balance.GrabLockSeconds));
        if (recall > 0f)
            ratio = 1 - Mathf.Clamp01(recall / Recall.Windup);
        if (state.Job == Job.Medium && ghost && active < 3)
            tint = Coral;
        _primary.Set(ratio, Color.Lerp(tint, Color.white, pulse));

        // 原版键位和交互行可能在两次文案刷新之间变化。
        if (puppet && !refresh)
            _primary.Key(TauntPrompt(_tauntAction));
        if (refresh)
        {
            string value = cooling ? $"冷却 {Mathf.Max(1, Mathf.CeilToInt(wait))} 秒" : "就绪";
            if (puppet)
            {
                DrawPuppet(puppet, carrying, cooling, value);
                return;
            }
            string key = chef ? (pad ? "RT" : "Shift") : state.Job == Job.Glider ? (pad ? "A" : "空格") : (pad ? "→" : "F");
            if (state.Job == Job.Fighter && !cooling && state.EscapeLock > 0)
                value = $"厨师免疫 {Mathf.CeilToInt(state.EscapeLock)} 秒";
            if (active > 0f)
                value = $"剩 {active:F1} 秒";
            else if (charged)
                value = $"储备 {state.Energy:F1} 秒";

            if (state.Job == Job.Glider)
                value = $"{Mathf.CeilToInt(ratio * 100f)}% 体力";
            if (chef && winding)
                value = $"听声 {signal:F1} 秒";
            if (straining)
                value = $"挣脱 {state.Struggle} / {Struggle.Required}";
            if (decoy > 0)
                value = $"替身 {decoy:F1} 秒";
            if (grip > 0)
                value = $"禁抓 {grip:F1} 秒";
            if (recall > 0f)
                value = $"折返 {recall:F1} 秒";
            string label = ghost ? "灵魂出窍" : chef ? StyleName(state.Style) : Name(state.Job);
            string hint = Hint(actor, state, active, wait, grip);
            if (actor is RatController rat && !cooling && active == 0f && state.EscapeLock <= 0)
            {
                var blocked = Blocked(rat, state.Job);
                if (blocked.Status != null)
                {
                    value = blocked.Status;
                    if (blocked.Hint != null)
                        hint = blocked.Hint;
                }
            }
            _primary.Label(label, value, key);
            HudArt.Set(_hint, hint);
        }
    }

    // 原版每帧按交互对象重排右下角。只改嘲讽行的动作名，行被原版征用后不写回旧字。
    private static string TauntPrompt(string action)
    {
        string key = action == null ? null : InputController.instance.GetActionDisplayString("Taunt");
        TextMeshProUGUI label = null;
        if (!string.IsNullOrWhiteSpace(key) && _screen.InteractElements != null)
            foreach (var row in _screen.InteractElements)
                if (row && row.Enable && row.isActiveAndEnabled && row.ControlText && row.ControlText.text == key &&
                    string.Equals(row.ControlName, "Taunt", StringComparison.OrdinalIgnoreCase) &&
                    string.IsNullOrEmpty(row.ControlDescriptionOverrideTerm) && row.InteractText)
                {
                    label = row.InteractText;
                    break;
                }
        if (_taunt && _taunt != label && _taunt.text == _tauntAction)
            HudArt.Set(_taunt, _originalTaunt);
        if (label)
        {
            if (label != _taunt || label.text != _tauntAction)
                _originalTaunt = label.text;
            HudArt.Set(label, action);
        }
        _taunt = label;
        _tauntAction = action;
        if (label || action == null)
            return null;
        return string.IsNullOrWhiteSpace(key) ? "未绑定" : key;
    }

    private static void DrawPuppet(RatController rat, bool carrying, bool cooling, string value)
    {
        var tuning = Tuning.Current;
        float drain = tuning.PuppetDrainTenths / 10f;
        string action = null;
        string hint;
        if (carrying)
        {
            string target = Puppet.Shell.RatStateVar.Value == RatController.RatState.Dead ? "尸体" : "队友";
            action = "脱下傀儡";
            value = cooling ? "套上" + value : "套上已就绪";
            hint = $"随时脱下  ·  每秒多耗 {drain:0.#}% 饱食，耗尽自动脱下  ·  被抓时交出{target}";
        }
        else if (cooling)
            hint = "冷却从套上时开始";
        else
        {
            var blocked = Blocked(rat, Job.Puppeteer);
            if (blocked.Status == null)
                action = "套上傀儡";
            value = blocked.Status ?? $"饱食 -{tuning.PuppetCost}%";
            hint = blocked.Hint ?? $"空手靠近活鼠或尸体套上  ·  冷却 {tuning.PuppetCd} 秒  ·  每秒多耗 {drain:0.#}% 饱食";
        }
        _primary.Label(Name(Job.Puppeteer), value, TauntPrompt(action));
        HudArt.Set(_hint, hint);
    }

    private static void DrawCloak(CloakPhase phase, double elapsed, bool refresh, bool pad)
    {
        _primary.Set(1f - CloakRules.Opacity(phase, elapsed), Lilac);
        if (!refresh)
            return;
        string label = StyleName(ChefStyle.Cloak);
        if (phase == CloakPhase.Hidden)
        {
            string key = pad ? "RT" : "Shift";
            string use = InputController.instance.GetActionDisplayString(InteractionKey.Use);
            _primary.Label(label, "隐身中", key);
            HudArt.Set(_hint, $"按 {key} 或交互键 {use} 显形  ·  不会自动抓鼠");
            return;
        }

        bool entering = phase == CloakPhase.Entering;
        string action = entering ? "渐隐" : "渐显";
        double left = (entering ? CloakRules.EnterSeconds : CloakRules.ExitSeconds) - elapsed;
        _primary.Label(label, left > 0 ? $"{action} {left:F2} 秒" : $"{action}中", "—");
        HudArt.Set(_hint, entering ? "两声钟后隐身  ·  暂时不能抓鼠或互动" : "三声钟后显形  ·  显形后再按交互键抓鼠");
    }

    private static void DrawBreath(Frame state, float age, double server, float decoy, bool refresh, bool pad)
    {
        float hidden = Left(state.HiddenUntil, server);
        bool self = state.HiddenActor == state.Actor && hidden > 0f;
        float rest = Mathf.Max(0, state.BreathWait - age);
        float charge = state.BreathCharge > 0 ? Mathf.Min(1, state.BreathCharge + age / (float)Breath.Windup) : 0;
        float fill = hidden > 0 ? hidden / (float)Breath.Duration : charge > 0 ? charge : 1 - rest / (float)Breath.Cooldown;
        _breath.Set(fill, self ? Speed : Blue);
        if (refresh)
        {
            string text = decoy > 0 ? "替身生效中" : self ? $"剩 {hidden:F1} 秒" :
                rest > 0 ? $"冷却 {Mathf.CeilToInt(rest)} 秒" : charge > 0 ? "准备中" : "趴下蓄力";
            _breath.Label("屏息", text, pad ? "L3" : "C");
        }
    }

    private static float Left(double until, double now) => Mathf.Max(0f, (float)(until - now));

    // 使用原版当前任务列表和目标引用，只显示已揭晓的任务，不泄露后续抽签。
    private static readonly AccessTools.FieldRef<GameManager, Dictionary<GameGoal, IGameGoalObject>> Targets =
        AccessTools.FieldRefAccess<GameManager, Dictionary<GameGoal, IGameGoalObject>>("goalToObject");
    private static AlertMessageElement _objective;
    private static GameGoal _markedGoal;

    private static void ShowObjectives(bool active)
    {
        if (!active && !_objective)
            return;
        var game = GameManager.instance;
        MonoBehaviour nearest = null;
        GameGoal selected = default;
        if (active && game.GetControlledPlayerController() is RatController rat)
        {
            Vector3 origin = rat.CharacterController.transform.position;
            float shortest = float.PositiveInfinity;
            var items = Targets(game);
            foreach (var goal in game.GetCurrentGoals())
            {
                if (!items.TryGetValue(goal, out var item) || item is not MonoBehaviour target || !target)
                    continue;
                float distance = (target.transform.position - origin).sqrMagnitude;
                if (distance >= shortest)
                    continue;
                shortest = distance;
                selected = goal;
                nearest = target;
            }
        }

        if (_objective && (!nearest || _markedGoal != selected))
        {
            _objective.gameObject.SetActive(false);
            Object.Destroy(_objective.gameObject);
            _objective = null;
        }
        if (!nearest)
            return;
        if (!_objective)
        {
            _markedGoal = selected;
            _objective = Pin("ratlab-goal-" + selected, PlanElement.GetGoalText(selected, preferShort: true));
        }
        _objective.WorldPos = nearest.transform.position;
        _objective.ResetTime();
    }

    private static AlertMessageElement Pin(string id, string caption)
    {
        var screen = GameCanvas.instance.GetScreen<GameScreen>();
        var marker = Object.Instantiate(screen.AlertMessageElementPrefab);
        marker.Id = id;
        marker.transform.SetParentClean(screen.AlertMessageParent);
        marker.SetAngle = false;
        foreach (var icon in marker.GetComponentsInChildren<Image>(true))
            icon.color = HudArt.Gold;
        var label = HudArt.Label(HudArt.Rect(marker.transform, "Goal", HudArt.Mid, 0, -42, 290, 34),
            22, HudArt.Gold, TextAlignmentOptions.Center, true);
        HudArt.Set(label, caption);
        return marker;
    }

    internal static void CageMoved(int site)
    {
        string place = CageMove.Name(site);
        RatLab.API.Panel.Notify($"鼠笼已移至{place}");
        var marker = Pin("ratlab-cage", $"鼠笼  ·  {place}");
        marker.WorldPos = GameManager.instance.RatCage.transform.position;
        // 网络物体的位置可能迟于房主的状态消息。先按原版笼位定位。
        foreach (var spot in Object.FindObjectsByType<CageSpawn>(FindObjectsSortMode.None))
            if ((int)spot.Location == site)
            {
                marker.WorldPos = spot.transform.position;
                break;
            }
        marker.MaxTime = 5f;
    }

    public static void Echo(Cast cast)
    {
        var game = GameManager.instance;
        if (!game || game.GetControlledPlayerController() is not ChefController)
            return;
        float left = Left(cast.Start, game.NetworkManager.ServerTime.Time);
        if (left <= 0f)
            return;
        var screen = GameCanvas.instance.GetScreen<GameScreen>();
        string id = $"ratlab-echo-{cast.Actor}";
        // 首个标记已播放提示音。其余位置沿用相同标记，避免多人时重复响铃。
        var marker = Object.Instantiate(screen.AlertMessageElementPrefab);
        marker.Id = id;
        marker.transform.SetParentClean(screen.AlertMessageParent);
        marker.WorldPos = new Vector3(cast.X, cast.Y, cast.Z);
        marker.MaxTime = Mathf.Min(left, Listen.MarkerSeconds);
    }

    private static void Feedback(Frame state, bool chef, bool winding, float signal, float now)
    {
        if (state.Cue != Cue.None && signal > 0 && (_lastSequence != state.Sequence || _lastCue != state.Cue))
        {
            _lastSequence = state.Sequence;
            _lastCue = state.Cue;
            if (winding)
            {
                var bell = Object.FindAnyObjectByType<BellInteractable>();
                if (bell)
                    bell.BellSound.Play();
            }
            if (state.Cue == Cue.Heard)
            {
                string id = $"ratlab-{_screen.GetInstanceID()}-{state.Sequence}";
                _screen.ShowAlertMessage(new Vector3(state.X, state.Y, state.Z), id);
                var group = _screen.AlertMessageParent;
                if (group.childCount > 0)
                {
                    var marker = group.GetChild(group.childCount - 1).GetComponent<AlertMessageElement>();
                    if (marker && marker.Id == id)
                        marker.MaxTime = Mathf.Min(signal, Listen.MarkerSeconds);
                }
                Say("有脚步！", 1f);
            }
            if (state.Cue == Cue.Miss)
                Say("没听见动静");
            if (state.Cue == Cue.Detected)
                Say("你暴露了脚步！");
            if (state.Cue == Cue.Quiet)
                Say("躲过了听声");
        }
        bool visible = winding || (now < _until && _pending != null);
        HudArt.Visible(_callout, visible);
        if (!visible)
            return;
        HudArt.Set(_warning, winding ? (chef ? "听声中…" : "停下！厨师正在听声") : _pending);
        float power = winding ? Mathf.Abs(Mathf.Sin(signal * 12f)) : Mathf.Clamp01((_until - now) * 4f);
        _warning.color = winding ? Color.Lerp(HudArt.Gold, Color.white, power) : HudArt.Gold;
        _callout.localScale = Vector3.one * (winding ? 1 + .07f * power : Mathf.SmoothStep(0f, 1f, power));
    }


    internal static string StyleName(ChefStyle style) => style switch
    {
        ChefStyle.None => "普通厨师",
        ChefStyle.Scarecrow => "稻草人",
        ChefStyle.Cloak => "隐身鬼",
        ChefStyle.Dash => "飞扑",
        ChefStyle.Ticket => "小票封条",
        _ => "敲锅听声"
    };

    private static string Name(Job job) => job switch
    {
        Job.None => "普通鼠",
        Job.Chef => "敲锅听声",
        Job.Fighter => "格斗者",
        Job.Trickster => "诈骗师",
        Job.Glider => "飞鼠",
        Job.Shaman => "萨满",
        Job.Medium => "通灵师",
        Job.Magician => "魔术师",
        Job.Puppeteer => "傀儡师",
        _ => "侦察员"
    };

    private static (string Status, string Hint) Blocked(RatController rat, Job job)
    {
        if (rat.IsStunnedOrDead())
            return ("暂不可用", "眩晕结束后再试");
        if (job == Job.Magician)
        {
            if (!Swap.Free(rat))
                return ("暂不可用", "恢复自由行动后再换位");
            if (!SwapRules.CanPay(rat.HungerAmountVar.Value))
                return ("饱食不足", $"饱食度达到 {Tuning.Current.SwapCost}% 就能换位");
            return default;
        }
        if (rat.IsHeldByChef)
        {
            if (job != Job.Fighter)
                return ("被抱住", "被厨师抱住时无法使用");
            return default;
        }
        if (rat.GetCurrentTeleport() || rat.EnteredObject)
            return ("暂不可用", "先离开藏身处或管道");
        if (rat.HeldObject && job is Job.Medium or Job.Trickster or Job.Glider or Job.Puppeteer)
            return ("需要空手", "先放下手里的东西");
        if (job == Job.Puppeteer && !Puppet.CanPay(rat.HungerAmountVar.Value))
            return ("饱食不足", $"饱食度高于 {Tuning.Current.PuppetCost}% 才能套上");
        if (job == Job.Glider && Movement.NeedsLanding)
            return ("体力耗尽", "落地后再滑翔或爬墙");
        if (job == Job.Medium && rat.GetCurrentInteractable())
            return ("正在交互", "结束操作后才能离体");
        return default;
    }

    private static string GlideHint()
    {
        if (Movement.Climbing)
            return "爬墙中  ·  按跳跃蹬开";
        if (!Movement.Gliding)
            return "下落时按住跳跃滑翔  ·  朝墙走就爬";
        var tuning = Tuning.Current;
        if (Movement.FastGlide)
            return $"冲刺滑翔  ·  水平推力 +{tuning.GlideSpeed + tuning.GlideSprint}%  ·  额外耗体";
        string glide = tuning.GlideSpeed > 0 ? $"滑翔中  ·  移动推力 +{tuning.GlideSpeed}%" : "滑翔中";
        if (tuning.GlideSprint == 0)
            return glide + "  ·  朝墙移动即可爬墙";
        string sprint = InputController.instance.GetActionDisplayString("Sprint");
        return $"{glide}  ·  按住 {sprint} 冲刺";
    }

    private static string Hint(PlayerController actor, Frame s, float active, float wait, float grip)
    {
        if (actor is GhostController ghost)
        {
            if (Projection.VesselFor(ghost))
                return InputController.instance.CurrentSchemeIsController ? "方向键右借尸，原身死亡" : "F 借尸，原身死亡";
            var body = Projection.BodyOf(ghost);
            if (!body)
                return "身体已失去联系";
            float distance = Vector3.Distance(ghost.CharacterController.transform.position, body.CharacterController.transform.position);
            if (body.IsHeldByChef)
                return $"身体被抱走，暂不能归位  ·  相距 {distance:F1}";
            if (distance > RatStatus.Reach)
                return $"飞回紫色身体旁  ·  相距 {distance:F1}  ·  超时死亡";
            if (!RatStatus.ClearPath(ghost, body))
                return "中间有阻挡，绕到身体旁";
            if (body.IsInCage())
                return "身体在笼内，归位后仍在笼内";
            bool pad = InputController.instance.CurrentSchemeIsController;
            if (ghost.HeldObject)
                return pad ? "方向键右归位，物品原地放下" : "F 归位，物品原地放下";
            return pad ? "方向键右归位" : "E 拿放物品  ·  F 归位";
        }
        if (actor is ChefController chef)
        {
            bool primary = s.Style != ChefStyle.None;
            bool breath = s.BreathWait >= 0;
            if (Recall.Pending(s.Actor))
                return "正在折返";
            if (grip > 0)
                return "暂时不能抓鼠";
            if (chef.HeldRat && s.CarryBoost > 0)
                return $"抱鼠加速  +{s.CarryBoost}%";
            if (chef.IsHoldingItem)
                return primary ? "空手才能施放" : breath ? "空手才能屏息" : "";

            if (breath && s.HiddenActor == s.Actor && s.HiddenUntil > actor.NetworkManager.ServerTime.Time)
                return primary ? "屏息中，起身或用主技能会暴露" : "屏息中，起身会暴露";
            if (s.Style == ChefStyle.Scarecrow && FieldEffects.DecoyFor(s.Actor))
                return "再按一次，回到假人处";
            if (s.EscapeLock > 0)
                return $"可以抓鼠  ·  {Mathf.CeilToInt(s.EscapeLock)} 秒内免疫挣脱";

            if (!primary || wait > 0)
                return "";
            return s.Style switch
            {
                ChefStyle.Cloak => "空手隐身  ·  显形后可立即再次隐身",
                ChefStyle.Scarecrow => $"留下假人 {Balance.ScarecrowSeconds:0.#} 秒  ·  再按折返",
                ChefStyle.Dash => $"空手蓄力 {DashRules.Windup:0.#} 秒，直扑最多 {DashRules.Distance:0.#} 米  ·  停下手动抓",
                ChefStyle.Ticket => $"铺 {TicketRules.Seconds:0.#} 秒封条  ·  鼠或物品碰破会提示，可跳过",
                _ => $"全图听声，{Listen.Windup:0.#} 秒后标记仍在跑动的鼠"
            };
        }
        if (s.Job == Job.Glider)
            return GlideHint();
        if (s.Job == Job.Scout && active > 0)
            return "再按一次结束侦察";
        if (s.Job == Job.Trickster && active > 0)
            return "分身中";
        if (s.Job == Job.Fighter && active > 0 && actor is RatController free && !free.IsHeldByChef)
            return "冲刺不耗体力";
        if (s.Job == Job.Fighter && wait > 0)
            return $"爆发与挣脱共用 {Tuning.Current.FighterCd} 秒冷却";
        if (wait > 0)
            return s.Job is Job.Scout or Job.Medium ? $"{Mathf.CeilToInt(wait)} 秒后可用" : "";
        var mouse = (RatController)actor;

        return s.Job switch
        {
            Job.None when s.RotationAt > 0 => "空档  ·  暂时没有技能",
            Job.Fighter when s.EscapeLock > 0 => "这位厨师暂时免疫挣脱",
            Job.Fighter when mouse.IsHeldByChef => $"连按 {Struggle.Required} 次挣脱",
            Job.Fighter => $"冲刺 {Balance.StaminaSeconds} 秒不耗体力  ·  被抓后可挣脱",
            Job.Trickster => $"镜像假身  ·  冲刺加速 {Balance.BoostSeconds} 秒",
            Job.Scout => "隔墙看厨师和最近的任务",
            Job.Shaman => "全图落雷  ·  震落厨师手里的鼠或物品",
            Job.Magician when mouse.IsHeldByChef => $"花 {Tuning.Current.SwapCost}% 饱食度换队友到厨师手里",
            Job.Medium => "离体后可借尸  ·  超时死亡",
            Job.Magician when mouse.IsInCage() => $"花 {Tuning.Current.SwapCost}% 饱食度换队友进笼  ·  门不会开",
            Job.Magician => $"随机换位  ·  消耗 {Tuning.Current.SwapCost}% 饱食度",
            _ => ""
        };
    }
}
