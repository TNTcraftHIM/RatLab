using System;
using System.Collections.Generic;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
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
    // 判定提示共用准星上方的位置，避开左上任务清单和下方救援条。
    public static readonly Vector2 CheckPrompt = new(.5f, .7f);

    internal static GameMessageElement Notice(GameScreen screen, string text, float duration)
    {
        var notice = Object.Instantiate(screen.GameMessageElementPrefab, screen.GameMessageParent, false);
        notice.PlaySoundOnDestroy = false;
        notice.Timer = 10f - duration; // 原版计到 10 秒收起。
        notice.MessageText.text = text;
        return notice;
    }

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

    // 仅用于自己新建或克隆的独立对象。销毁延迟到帧末，重建前先隐藏旧控件。
    public static void DestroyOwned(Component target)
    {
        if (!target)
            return;
        Visible(target, false);
        Object.Destroy(target.gameObject);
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
        ApplyFont(label, source, outlined);
        label.fontSize = size;
        label.color = color;
        label.alignment = align;
        label.raycastTarget = false;
        label.richText = false;
        return label;
    }

    public static TextMeshProUGUI SingleLine(RectTransform rect, float size, float minimum, Color color,
        TextAlignmentOptions align = TextAlignmentOptions.Left, bool outlined = false)
    {
        var label = Label(rect, size, color, align, outlined);
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.fontSizeMax = size;
        label.fontSizeMin = minimum;
        label.enableAutoSizing = true;
        return label;
    }

    internal static void ApplyFont(TextMeshProUGUI label, TextMeshProUGUI source, bool outlined)
    {
        var font = FontManager.instance.GetFont(FontType.Regular);
        label.font = font;
        label.fontStyle = RatLab.API.TextTable.Language is "Chinese (Simplified)" or "Chinese (Traditional)"
            ? FontStyles.Bold : FontStyles.Bold | FontStyles.Italic;
        var material = source && source.font == font && source.fontSharedMaterial
            ? source.fontSharedMaterial : font ? font.material : null;
        if (material)
            label.fontSharedMaterial = material;
        if (outlined)
        {
            label.outlineColor = Color.black;
            label.outlineWidth = .24f;
        }
    }

    public static void Set(TextMeshProUGUI label, string text)
    {
        if (label.text != text)
            label.text = text;
    }

    // 右下角的原生行可同时显示两种设备。教程和小键帽只用当前输入方案。
    internal static string Binding(string action, bool pathOnly = false)
    {
        var input = InputController.instance;
        if (!input)
            return NativeHud.Unbound;
        var key = input.PlayerInput.actions[action];
        var bindings = key.bindings;
        for (int index = 0; index < bindings.Count; index++)
        {
            string path = bindings[index].effectivePath;
            if (string.IsNullOrEmpty(path) || bindings[index].isComposite || bindings[index].isPartOfComposite)
                continue;
            if (path.StartsWith("<Gamepad>", StringComparison.OrdinalIgnoreCase) != input.CurrentSchemeIsController)
                continue;
            if (pathOnly)
                return path;
            string display = key.GetBindingDisplayString(index);
            if (!string.IsNullOrWhiteSpace(display))
                return display;
        }
        return NativeHud.Unbound;
    }

    // 按短清单最后一行的实际字底排版。原版给文字留了固定高度和一个空行。
    internal static float TaskBottom(GameScreen screen)
    {
        var view = (RectTransform)screen.transform;
#if RATLAB_PRACTICE
        var lesson = RatLab.Practice.PracticeHud.LessonPanel;
        if (lesson && lesson.gameObject.activeInHierarchy && lesson.parent == view)
            return view.rect.yMax - view.InverseTransformPoint(lesson.TransformPoint(lesson.rect.min)).y;
#endif
        var list = screen.TodoText;
        if (!list || !list.isActiveAndEnabled)
            return 0;
        var lines = list.textInfo;
        for (int i = lines.lineCount - 1; i >= 0; i--)
        {
            var line = lines.lineInfo[i];
            if (line.visibleCharacterCount == 0)
                continue;
            var rect = list.rectTransform;
            var end = rect.TransformPoint(rect.rect.xMin, line.descender, 0);
            return view.rect.yMax - view.InverseTransformPoint(end).y;
        }
        return 0;
    }

    // 上方居中的短时牌面只避让有横向重叠的区域。原生通知、教学和任务仍由各自的所有者管理。
    internal static float TransientTop(GameScreen screen, float width)
    {
        var view = (RectTransform)screen.transform;
        var area = view.rect;
        float left = area.center.x - width * .5f;
        float top = 16;
        void Avoid(RectTransform rect)
        {
            if (!rect || !rect.gameObject.activeInHierarchy)
                return;
            var min = view.InverseTransformPoint(rect.TransformPoint(rect.rect.min));
            var max = view.InverseTransformPoint(rect.TransformPoint(rect.rect.max));
            if (min.x < left + width && max.x > left)
                top = Mathf.Max(top, area.yMax - min.y + 10);
        }

        Avoid(RoleIntro.Panel);
#if RATLAB_PRACTICE
        Avoid(RatLab.Practice.PracticeHud.LessonPanel);
        Avoid(RatLab.Practice.PracticeHud.RestaurantKeys);
#endif
        var list = screen.TodoText;
        if (list && list.isActiveAndEnabled &&
            view.InverseTransformPoint(list.rectTransform.TransformPoint(list.textBounds.max)).x > left)
            top = Mathf.Max(top, TaskBottom(screen) + 10);
        Avoid(NativeHud.LockPanel);
        var messages = screen.GameMessageParent;
        if (messages)
            for (int i = 0; i < messages.childCount; i++)
                Avoid(messages.GetChild(i) as RectTransform);
        return top;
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


[HarmonyPatch]
internal static partial class NativeHud
{
    internal static readonly RatLab.API.TextTable Text = new(typeof(NativeHud), "hud");
    private const string UseControl = "Interact_Use";
    private const string PuppetEscape = "puppet.escaped";
    internal static string Unbound => Text["binding.unbound"];
    internal static string MissingBinding => Text["binding.missing"];

    private static RectTransform _root, _callout;
    private static TextMeshProUGUI _hint, _warning, _goalLock;
    private static int _lockSeconds;
    internal static RectTransform LockPanel => _goalLock ? _goalLock.rectTransform : null;
    private static InteractElement _prompt;
    private static StatusLine _boost, _immunity, _injury, _hunt, _huntCost, _echo, _cageMove, _silent, _warden;
    private static string _originalPrompt, _promptAction, _promptControl, _promptTerm;
    private static (Job Job, ChefStyle Style, bool Caged, bool Busy, bool Tug, int Presses, bool OrdinaryHalf, bool Immune,
        bool Hunting, bool Following, bool CanAnalyze, byte Tier, Cue Cue, bool Stunned, bool Interacting,
        bool GunRecall, double JumpUntil, string Taunt) _lastSkill;
    private static SlicedFilledImage _struggleBar;
    private static Image _struggleTrack;
    private static Color _trackColor;
    private static float _fullUntil;
    private static bool _heldSwap;
    private static ((string Id, string Key, int Count, string Language, TMP_FontAsset Font,
        float Min, float Max, float Width, Vector2 Canvas) Input, string Label) _heldHint;
    private static (string Language, string Path, string Binding, string Text) _takeHint, _recallHint;
    private static (string Language, string Key, int Tenths, string Text) _wardenTime;
    private static int _wispPercent;
    private static string _wispLabel, _watchingHint;
    private static GameScreen _screen;
    private static Meter _primary, _breath;
    private static float _pop, _denied, _until, _nextText;
    private static int _lastSequence, _heardSequence;
    private static uint _announcedRound;
    private static (uint Epoch, Job Viewer, ulong Mole) _announcedRecruit;
    private static (uint Epoch, double Until) _announcedHunt;
    private static (uint Epoch, double Until) _announcedLock;
    private static (uint Epoch, ulong Actor, double Until) _announcedPuppet;
    private static GameMessageElement _lockNotice, _puppetNotice;
    private static bool _huntNotice;
    private static Cue _lastCue;
    private static CloakPhase _lastCloak;
    private static bool _cooling, _carrying;
    private static string _pending, _language;
    private static readonly Color Amber = new Color32(255, 201, 72, 255);
    private static readonly Color Speed = new Color32(129, 232, 148, 255);
    private static readonly Color Blue = new Color32(134, 223, 240, 255);
    private static readonly Color Coral = new Color32(255, 155, 88, 255);
    private static readonly Color Lilac = new Color32(204, 162, 255, 255);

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
            _name = HudArt.SingleLine(HudArt.Rect(Root, "Skill", Vector2.zero, 15, 1, 145, 43), 24, 16, HudArt.Ink);
            _value = HudArt.SingleLine(HudArt.Rect(Root, "Time", Vector2.zero, 165, 1, 176, 43),
                22, 16, HudArt.Ink, TextAlignmentOptions.Right);
            _cap = HudArt.Rect(Root, "Keycap", Vector2.zero, 368, 2, 84, 41);
            HudArt.Paint(_cap, _screen.SprintBar.sprite, Color.black);
            _key = HudArt.SingleLine(HudArt.Rect(_cap, "Key", HudArt.Mid, 0, 0, 80, 41),
                22, 10, Color.white, TextAlignmentOptions.Center);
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

    // 每种效果保留自己的文本对象。数值或语言变化时才格式化，结束后不占行。
    private sealed class StatusLine
    {
        private readonly TextMeshProUGUI _label;
        private readonly Color _normal;
        private (string Key, string Language, float Value, int Extra) _last;

        public StatusLine(string name, Color color, int size = 20)
        {
            _normal = color;
            _label = HudArt.SingleLine(HudArt.Rect(_root, name, Vector2.zero, 6, 0, 600, size + 7),
                size, 16, color, outlined: true);
        }

        private bool Place(ref float bottom, bool show)
        {
            HudArt.Visible(_label, show);
            if (!show)
                return false;
            if (_label.rectTransform.anchoredPosition.y != bottom)
                _label.rectTransform.anchoredPosition = new Vector2(6, bottom);
            bottom += _label.rectTransform.sizeDelta.y;
            return true;
        }

        public void ShowText(ref float bottom, string text)
        {
            _last = default;
            if (Place(ref bottom, text != null))
                HudArt.Set(_label, text);
        }

        public bool Draw(ref float bottom, string key, float value = 0, int extra = 0, bool negative = false)
        {
            if (!Place(ref bottom, key != null))
                return false;
            var current = (key, _language, value, extra);
            if (current == _last)
                return false;
            _last = current;
            _label.color = negative ? Coral : _normal;
            HudArt.Set(_label, Text.Format(key, value, extra));
            return true;
        }
    }

    private static void Build(GameScreen screen)
    {
        HudArt.DestroyOwned(_root);
        HudArt.DestroyOwned(_callout);
        HudArt.DestroyOwned(_goalLock);
        _lockSeconds = 0;
        _screen = screen;
        _root = HudArt.Rect(screen.transform, "RatLab Skill", Vector2.zero, 10, 110, 458, 144);
        _primary = new Meter(0);
        _breath = new Meter(50);
        _hint = HudArt.SingleLine(HudArt.Rect(_root, "Hint", Vector2.zero, 6, 59, 660, 36),
            23, 18, Color.white, outlined: true);
        _boost = new StatusLine("Boost", Speed);
        _immunity = new StatusLine("Immunity", Speed);
        _injury = new StatusLine("Injury", Coral);
        _warden = new StatusLine("Warden", Amber);
        _silent = new StatusLine("Silent", Amber);
        _hunt = new StatusLine("Hunt", HudArt.Gold);
        _huntCost = new StatusLine("HuntCost", HudArt.Gold);
        _echo = new StatusLine("Echo", Coral);
        _goalLock = HudArt.SingleLine(HudArt.Rect(screen.transform, "RatLab Goal Lock", HudArt.Left, 10, -10, 396, 36),
            27, 22, Amber, outlined: true);
        _cageMove = new StatusLine("CageMove", Amber);
        _callout = HudArt.Rect(screen.transform, "Skill feedback", HudArt.Mid, 0, 132, 830, 65);
        _warning = HudArt.SingleLine(HudArt.Rect(_callout, "Feedback", HudArt.Mid, 0, 0, 815, 60),
            35, 24, HudArt.Gold, TextAlignmentOptions.Center, true);
        Hide();
    }

    public static void Reset()
    {
        _lastSkill = default;
        _lastSequence = _heardSequence = 0;
        _lastCue = Cue.None;
        _lastCloak = CloakPhase.None;
        _cooling = _carrying = _huntNotice = false;
        _until = _denied = _pop = _nextText = 0;
        _pending = null;
        RoleIntro.Hide();
        Hide();
    }

    public static void Hide()
    {
        HudArt.Visible(_duelRibbon, false);
        HideSkills();
    }

    private static void HideSkills()
    {
        _heldHint = default;
        _takeHint = _recallHint = default;
        _wardenTime = default;
        HideStruggleBar();
        ChallengeRing.Hide();
        ChefChoiceHud.Hide();
        TarotHud.Hide();
        RoleIntro.Hide(dismiss: false);
        ClearMoleMarks();
        ClearShepherdCageHud();
        ClearNotice(ref _lockNotice);
        ClearNotice(ref _puppetNotice);
        ActionPrompt(null, null);
        _nextText = 0;
        ScoutVision.Hide();
        ScoutAlert.Hide();
        ShowObjectives(null);
        HudArt.Visible(_root, false);
        HudArt.Visible(_goalLock, false);
        HudArt.Visible(_callout, false);
    }

    public static void Denied()
    {
        _denied = Time.unscaledTime + .28f;
        _nextText = 0;
    }

    internal static void AnalysisStarted()
    {
        _nextText = 0;
        _pop = Time.unscaledTime + .29f;
        Say(Text["hunt.found"]);
    }

    private static void RefreshLanguage()
    {
        string language = RatLab.API.TextTable.Language;
        if (_language == language)
            return;
        _language = language;
        _wispLabel = _watchingHint = null;
        _nextText = _until = 0;
        _pending = null;
        ActionPrompt(null, null);
        ShowObjectives(null);
        // 切语言时，原版会换字库。旧材质只能配原来的字库。
        var source = _screen && _screen.SprintBar ? _screen.SprintBar.GetComponentInChildren<TextMeshProUGUI>(true) : null;
        if (_root)
            foreach (var label in _root.GetComponentsInChildren<TextMeshProUGUI>(true))
                HudArt.ApplyFont(label, source, label.transform.parent == _root);
        if (_warning)
            HudArt.ApplyFont(_warning, source, true);
        if (_goalLock)
            HudArt.ApplyFont(_goalLock, source, true);
        _lockSeconds = 0;
        RefreshMoleMarks();
        ClearShepherdCageHud();
        // 搬笼标记仍按原版倒计时，换语言只更新地点文字。
        if (_cageLabel)
        {
            HudArt.ApplyFont(_cageLabel, source, true);
            HudArt.Set(_cageLabel, Text.Format("cage.marker", CageMove.Name(_cageSite)));
        }
    }

    public static void Say(string text, float duration = 1.4f)
    {
        RefreshLanguage();
        _huntNotice = false;
        _pending = text;
        _until = Time.unscaledTime + duration;
    }

    private static void ClearNotice(ref GameMessageElement notice)
    {
        if (notice)
            Object.Destroy(notice.gameObject);
        notice = null;
    }

    private static void ShortNotice(ref GameMessageElement notice, string text, float duration)
    {
        ClearNotice(ref notice);
        notice = HudArt.Notice(_screen, text, duration);
    }

    // 用原版消息区，给机器厨师和敲锅留出中央警告。换身体、重复收帧都不重播。
    private static void DrawGoalLock(double until, double server)
    {
        int left = GoalLockRules.DisplaySeconds(until - server);
        HudArt.Visible(_goalLock, left > 0);
        if (left == 0)
        {
            ClearNotice(ref _lockNotice);
            return;
        }
        if (left != _lockSeconds)
        {
            _lockSeconds = left;
            HudArt.Set(_goalLock, Text.Format("goals.lock", left));
        }
        _goalLock.rectTransform.anchoredPosition = new Vector2(10, -HudArt.TaskBottom(_screen) - 10);
        var current = (Session.Epoch, until);
        if (_announcedLock == current)
            return;
        _announcedLock = current;
        ShortNotice(ref _lockNotice, Text.Format("goals.paused", left), 2f);
    }

    // 原生交互行可能同时显示两套设备。这里按当前设备的有效路径更新单键提示。
    private static string WardenHint(string control, string key,
        ref (string Language, string Path, string Binding, string Text) cached)
    {
        string path = HudArt.Binding(control, pathOnly: true);
        if (cached.Language != _language || cached.Path != path)
        {
            string binding = HudArt.Binding(control);
            cached = (_language, path, binding, binding == Unbound ? MissingBinding : Text.Format(key, binding));
        }
        return cached.Text;
    }

    private static string WardenTime(string key, float left)
    {
        int tenths = Mathf.CeilToInt(left * 10f);
        if (_wardenTime.Language != _language || _wardenTime.Key != key || _wardenTime.Tenths != tenths)
            _wardenTime = (_language, key, tenths, Text.Format(key, tenths / 10f));
        return _wardenTime.Text;
    }

    private static void DrawEffects(ref float bottom, in Frame state, RatController rat, ChefController chef,
        float hunt, bool boosted, double server, bool inCage)
    {
        bool hunting = chef && state.Style == ChefStyle.Hunter && hunt > 0;
        bool freeSprint = boosted && state.Job == Job.Fighter;
        bool escaped = boosted && state.Job == Job.Puppeteer &&
            Flight.Active(state.BoostUntil - server, Balance.PuppetBoostSeconds);
        if (!escaped)
            ClearNotice(ref _puppetNotice);
        int cloakSpeed = Mathf.RoundToInt(CloakRules.SpeedPercent(state, server));
        if (cloakSpeed != 0)
            _boost.Draw(ref bottom, cloakSpeed > 0 ? "cloak.faster" : "cloak.slower", Math.Abs(cloakSpeed), negative: cloakSpeed < 0);
        else if (chef && chef.HeldRat && state.CarryBoost > 0)
            _boost.Draw(ref bottom, "chef.carry", state.CarryBoost);
        else if (hunting && !chef.IsHoldingItem && Hunt.OnTrail)
            _boost.Draw(ref bottom, "hunt.faster", HuntRules.Speed(state.HuntTier));
        else if (freeSprint)
            _boost.Draw(ref bottom, "fighter.active");
        else if (escaped)
        {
            // 只按实际的脱身加速提示。主动解除和技能冷却都不能触发通知。
            float left = Left(state.BoostUntil, server);
            _boost.Draw(ref bottom, "puppet.boost", Mathf.CeilToInt(left * 10f) / 10f);
            var current = (Session.Epoch, state.Actor, state.BoostUntil);
            if (_announcedPuppet != current)
            {
                _announcedPuppet = current;
                ShortNotice(ref _puppetNotice, Text[PuppetEscape], left);
            }
        }
        else if (boosted && state.Job == Job.Trickster && !rat.HeldObject && RatStatus.CanDecoy(rat))
            _boost.Draw(ref bottom, "trickster.active", Tuning.Current.Acceleration);
        else
            _boost.Draw(ref bottom, null);

        _injury.ShowText(ref bottom, rat && state.TrapMeters > 0 ? CareHint.Injury : null);
        bool waiting = chef && state.Style == ChefStyle.Scarecrow && RatLab.Advanced.Sentry.Holding &&
            !Recall.Pending(state.Actor);
        _warden.ShowText(ref bottom, waiting ? WardenHint(UseControl, "sentry.take", ref _takeHint) :
            rat && RatLab.Advanced.Sentry.Held(rat) ? Text["sentry.held"] : null);

        // 预览只读追猎者本人的房主帧。等待结束帧时不沿用上次追猎的档位。
        if (chef && state.Style == ChefStyle.Hunter && state.HuntUntil == 0 && state.HuntTier > 0)
        {
            int caged = state.HuntTier;
            int costBonus = HuntRules.Pressure(caged);
            float reduction = HuntRules.CooldownReduction(state.Cooldown, caged);
            bool silent = HuntRules.Silent(caged);
            _hunt.Draw(ref bottom, costBonus > 0 ? "hunt.preview" : "hunt.preview-count", caged, costBonus);
            _huntCost.Draw(ref bottom, "hunt.preview-tracks", HuntRules.TrackSeconds(caged), HuntRules.Speed(caged));
            string extra = silent ? reduction > 0 ? "hunt.preview-both" : "hunt.preview-silent" :
                reduction > 0 ? "hunt.preview-cooldown" : null;
            _silent.Draw(ref bottom, extra, reduction);
            HuntNotice(0, 0, false, false);
            return;
        }
        _silent.Draw(ref bottom, hunt > 0f && HuntRules.Silent(state.HuntTier) ? "hunt.silent" : null);
        int pressure = HuntRules.Pressure(state.HuntTier);
        int seconds = rat ? Mathf.CeilToInt(hunt) : 0;
        bool hungerOnly = seconds > 0 && (freeSprint || rat.IsHeldByChef);
        bool capped = state.HuntTier > HuntRules.MaxTier;
        string reason = null;
        if (seconds > 0)
            reason = capped ? "hunt.warning-capped" : "hunt.warning";
        else if (hunting)
            reason = capped ? "hunt.tier-capped" : "hunt.tier";

        // 从下往上排。上行显示实际关押数，下行只列本人受影响的消耗。
        string cost = reason == null || pressure == 0 ? null :
            hunting ? "hunt.pressure" : hungerOnly ? "hunt.hunger" : "hunt.drain";
        bool changed = _huntCost.Draw(ref bottom, cost, pressure, negative: seconds > 0);
        _hunt.Draw(ref bottom, reason, state.HuntTier, seconds);
        HuntNotice(state.HuntUntil, seconds > 0 ? pressure : 0, hungerOnly, changed);
    }

    // 同次追猎只在本人开始加耗时提示一次。档位变化更新文字，不重置横幅的结束时间。
    private static void HuntNotice(double until, int pressure, bool hungerOnly, bool changed)
    {
        if (pressure == 0)
        {
            if (_huntNotice)
                _pending = null;
            _huntNotice = false;
            return;
        }
        bool first = _announcedHunt != (Session.Epoch, until);
        if (!first && (!changed || !_huntNotice || _pending == null || Time.unscaledTime >= _until))
            return;
        string text = hungerOnly ? Text.Format("hunt.notice-food", pressure) : Text.Format("hunt.notice", pressure);
        if (first)
        {
            _announcedHunt = (Session.Epoch, until);
            Say(text);
            _huntNotice = true;
        }
        else
            _pending = text;
    }

    public static void Draw(PlayerController actor, Frame state, float age, bool? knownInCage = null)
    {
        RefreshLanguage();
        var screen = GameCanvas.instance.GetScreen<GameScreen>();
        if (!_root || _screen != screen || _root.parent != screen.transform)
            Build(screen);
        double server = actor.NetworkManager.ServerTime.Time;
        var duel = DrawDuel(state, server);
        if (GambleView.Active || Exile.Contains(state.Actor) || duel == DuelPhase.Active ||
            (duel == DuelPhase.Lost && state.Job == Job.Chef))
        {
            // 只收起进场者的技能。放逐者留在餐厅，仍能看到自己的冷却和屏息。
            if (_root.gameObject.activeSelf)
            {
                HideSkills();
                _pending = null;
            }
            return;
        }
        if (actor is ChefController owner && ChefChoice.Showing(owner, out var offer, out int seconds))
            ChefChoiceHud.Draw(screen, offer, seconds);
        else
            ChefChoiceHud.Hide();
        GoalLock.Hint(actor, screen, Text);
        bool roles = state.Phase == Phase.Match;
        bool chef = roles ? state.Job == Job.Chef : actor is ChefController;
        bool ghost = actor is GhostController;
        bool lastDraw = ghost && state.Job == Job.Tarot && state.BoostUntil == 0;
        bool dead = state.Job == Job.Ghost || (ghost && state.Job != Job.Medium && !lastDraw) ||
            (actor is RatController mouse && mouse.RatStateVar.Value == RatController.RatState.Dead);
        bool watching = roles && !dead && actor is RatController shell && PuppetView.Watching(shell);
        bool playing = roles && !dead && !watching;
        var puppet = playing && state.Job == Job.Puppeteer ? actor as RatController : null;
        bool mole = playing && state.Job == Job.Mole;
        var shepherd = playing && chef && state.Style == ChefStyle.Shepherd ? actor as ChefController : null;
        var hunter = playing && chef && state.Style == ChefStyle.Hunter ? actor as ChefController : null;
        var gunslinger = playing && chef && state.Style == ChefStyle.Gunslinger ? actor as ChefController : null;
        var exiler = playing && chef && state.Style == ChefStyle.Exile ? actor as ChefController : null;
        var gambler = playing && chef && state.Style == ChefStyle.Gambler ? actor as ChefController : null;
        bool recruited = shepherd && state.MoleOwnerPlusOne != 0 && state.Cue != Cue.MoleDown;
        var localRat = playing ? actor as RatController : null;
        bool tug = localRat && localRat.IsHeldByChef && InputController.instance && GameCamera.instance &&
            localRat.CanControlCharacter() && Tug.CanPull(localRat);
        bool taunt = localRat && (tug || state.Job is not (Job.Glider or Job.Wisp or Job.None));
        bool hunting = hunter && state.HuntUntil > server;
        bool canAnalyze = hunting && Hunt.CanAnalyze;
        string control = taunt ? "Taunt" : hunting ? (canAnalyze ? UseControl : null) :
            shepherd || hunter || gunslinger || exiler || gambler ? "Sprint" : null;
        if (control == null && _promptAction != null)
        {
            ActionPrompt(null, null);
            _nextText = 0;
        }
        bool primary = playing && (chef ? state.Style != ChefStyle.None : state.Job != Job.None);
        bool breath = chef && state.BreathWait >= 0;
        bool wildcard = playing && !mole && state.RotationAt > 0;
        bool teach = playing && !ghost && duel == DuelPhase.None && !ChefChoice.Pending &&
            !GameManager.instance.InTestModeVar.Value && InputController.instance;
        var recruit = (Session.Epoch, state.Job, state.MoleOwnerPlusOne);
        if (teach && ((_announcedRound != Session.Epoch && actor.CanControlCharacter()) ||
            (mole && _announcedRecruit != recruit)))
        {
            _announcedRound = Session.Epoch;
            RoleIntro.Show(screen, state);
        }
        // 只向当事人提示换队，不公开下一位内鬼。换身体不重复宣布。
        if (_announcedRecruit.Epoch == Session.Epoch && _announcedRecruit.Viewer == Job.Mole &&
            state.MoleOwnerPlusOne != 0 && _announcedRecruit.Mole != state.MoleOwnerPlusOne && !chef && !mole)
        {
            _announcedRecruit = default;
            // 幽灵没有技能横幅，换身体还会清空待播文字。原版个人通知能跨过这次切换。
            if (_pending == Text["round.mole"])
                _pending = null;
            RatLab.API.Panel.Notify(Text["round.released"]);
        }
        if (_lastCue == Cue.MoleDown && state.Cue != Cue.MoleDown)
            _lastCue = Cue.None;
        if ((mole || recruited) && _announcedRecruit != recruit)
        {
            _announcedRecruit = recruit;
            _nextText = 0;
            Say(mole ? Text["round.mole"] : Text["round.recruited"], 2.5f);
        }
        RoleIntro.Draw(screen, state, teach);
        HudArt.Visible(_root, true);
        HudArt.Visible(_primary.Root, primary);
        HudArt.Visible(_breath.Root, breath || wildcard);
        HudArt.Visible(_hint, roles && !dead);
        _root.anchoredPosition = new Vector2(10, chef ? Mathf.Max(180, screen.RatStatusPanel.rect.height + 20) : ghost ? 15 : 110);
        _breath.Root.anchoredPosition = new Vector2(0, primary ? 50 : 0);
        float top = (primary ? 50 : 0) + (breath || wildcard ? 50 : 0) + 9;
        float hunt = Left(state.HuntUntil, server);
        double cloakElapsed = Math.Max(0d, server - state.CloakAt);
        var cloak = chef && state.Style == ChefStyle.Cloak && state.CloakActor == state.Actor
            ? CloakRules.AtTime(state.Cloak, cloakElapsed) : CloakPhase.None;
        float active = Left(state.BoostUntil, server);
        float signal = chef && !primary ? 0 : Left(state.CueUntil, server);
        // 内鬼死亡是持续状态，没有 CueUntil。复活或换人时要立即撤掉再次策反的按键。
        var cue = signal > 0 || state.Cue == Cue.MoleDown ? state.Cue : Cue.None;
        // 原版 IsInCage 会查询周围的碰撞体。技能限制、追猎和受伤提示共用一次结果。
        bool checkCage = primary && !SkillRules.CanUseInCage(state.Job);
        if (cue == Cue.Watched && !localRat)
            cue = Cue.None;
        bool targeted = localRat && cue is Cue.Windup or Cue.Listening or Cue.Detected or Cue.FollowWindup or Cue.Rooted or Cue.Watched;
        bool inCage = localRat && (checkCage || hunt > 0 || targeted || state.TrapMeters > 0) &&
            (knownInCage ?? localRat.IsInCage());
        if (targeted && (inCage || localRat.IsStunnedOrDead() || !RatStatus.Free(localRat)))
            cue = Cue.None;
        if (cue != Cue.Detected && _lastCue == Cue.Detected && _pending == Text["listen.detected"])
            _pending = null;
        int heard = localRat && cue == Cue.Detected ? Mathf.CeilToInt(signal) : 0;
        bool cageBlocked = checkCage && inCage;
        bool boosted = localRat && active > 0 && !inCage && !localRat.IsHeldByChef && !localRat.IsStunnedOrDead();
        DrawEffects(ref top, state, localRat, chef ? actor as ChefController : null,
            inCage ? 0 : hunt, boosted, server, inCage);
        int immunity = chef ? Mathf.CeilToInt(state.EscapeLock - age) : 0;
        _immunity.Draw(ref top, immunity > 0 ? "chef.immune" : null, immunity);
        _echo.Draw(ref top, heard == 0 ? null : signal > Listen.FollowWindow ? "listen.exposed" : "listen.risk", heard);
        _hint.rectTransform.anchoredPosition = new Vector2(6, top);
        // 左下只排个人状态。任务倒计时随左上清单移动。
        if (roles && !dead)
            top += _hint.rectTransform.sizeDelta.y + 4;
        DrawGoalLock(Plugin.Active ? GoalLock.Until : state.GoalLockUntil, server);
        // 灵体和普通鼠都按房主发给本人的倍率显示，离体时不再查原身周围的碰撞体。
        int multiplier = HudCueRules.CageMultiplier(state, playing);
        if (multiplier > 0)
            _cageMove.Draw(ref top, multiplier == 6 ? "cage.hunger-cap" : "cage.hunger", multiplier / 2, multiplier, negative: true);
        else
        {
            string reason = chef ? CageHint.Reason(actor as ChefController) : null;
            if (reason == null && playing && chef && state.MoveWait == 0 && RoleIntro.Showing)
                reason = "cage.teach";
            _cageMove.Draw(ref top, reason, Mathf.Max(1, Mathf.CeilToInt(state.MoveWait - age)));
        }
        ObserveCageHunger(multiplier);
        ScoutAlert.Draw(screen, state.Job == Job.Scout ? localRat : null, inCage);
        if (!playing)
        {
            ShowObjectives(null);
            HideStruggleBar();
            ChallengeRing.Hide();
            ClearMoleMarks();
            ClearShepherdTarget();
            ScoutVision.Hide();
            HudArt.Visible(_callout, false);
            if (watching)
            {
                _hint.color = HudArt.Gold;
                _watchingHint ??= Text.Format("puppet.watching", Words.JobName(Job.Puppeteer));
                HudArt.Set(_hint, _watchingHint);
                _nextText = 0;
            }
            return;
        }

        float now = Time.unscaledTime;
        bool winding = cue is Cue.Windup or Cue.FollowWindup;
        bool followUp = chef && state.Style == ChefStyle.Listen && cue == Cue.Heard;
        float decoy = chef && state.Style == ChefStyle.Scarecrow ? FieldEffects.ScarecrowLeft(state.Actor, server) : 0;
        float recall = chef ? Recall.Left(state.Actor, server) : 0;
        // 被抱或眩晕可能先于房主的收招帧。剪影通过本机复核后，才给同一只鼠标任务。
        RatController scout = null;
        if (state.Job == Job.Scout && active > 0f)
        {
            if (ScoutVision.Show(inCage: inCage))
                scout = localRat;
        }
        else if (state.Job == Job.Medium && actor is GhostController spirit)
            ScoutVision.Show(state.BoostUntil > 0 ? Projection.BodyOf(spirit) : null, spirit);
        else if (recruited)
            ScoutVision.ShowMole(shepherd, state);
        else
            ScoutVision.Hide();
        ShowObjectives(scout);

        // 拾取关系和冷却帧可能先后到达。按当前双手选计时，决斗的 Wait 和 Cooldown 不随拿放枪改写。
        bool gunRecall = gunslinger && LocalView.CanRecallGun(gunslinger);
        bool gunBlocked = gunslinger && !gunRecall && (duel != DuelPhase.None || !Duel.CanChallenge(gunslinger));
        float wait = gunRecall ? Left(state.GunRecallUntil, server) : Mathf.Max(0f, state.Wait - age);
        bool charged = state.Job is Job.Scout or Job.Medium;
        // 服务器截止时刻已过、收招帧尚未到达时，不能把上一帧的侦察余量当作可用储备。
        if (state.Job == Job.Scout && state.BoostUntil > 0 && active == 0f)
        {
            state.Energy = 0f;
            state.Cooldown = Left(state.BoostUntil + state.Tuning.ScoutRest, server);
            state.Wait = state.Tuning.ScoutRest + Reservoir.ScoutMinimum * state.Tuning.ScoutRecharge;
            wait = Left(state.BoostUntil + state.Wait, server);
        }
        else if (charged)
            state.Cooldown = Mathf.Max(0f, state.Cooldown - age);
        float grip = Mathf.Max(0f, state.GripLock - age);
        // 厨师主技能和被抱换位的动作提示与按键共用本帧剩余时间。召枪另计。
        if ((chef && !gunRecall) || (tug && state.Job == Job.Magician))
            state.Wait = wait;
        bool cooling = primary && !recruited && !gunBlocked && (gunRecall ? wait > 0f : state.Wait > 0f);
        if (cooling != _cooling)
        {
            _cooling = cooling;
            _pop = now + .29f;
            _nextText = 0f;
            if (!cooling && !cageBlocked && !gunBlocked && gunRecall == _lastSkill.GunRecall && AudioManager.instance)
                AudioManager.instance.Checkbox_Check.Play();
        }
        bool carrying = puppet && Puppet.IsActor(puppet);
        if (puppet && Puppet.IsPropActor(puppet))
        {
            if (!_carrying)
                PropHint.ClearPrevious(screen);
            carrying = true;
        }
        if (puppet && _carrying && !carrying && puppet.HungerAmountVar.Value <= 0 && !winding && now >= _until)
            Say(Text["puppet.exhausted"]);
        // 换招、拿放物品、被抓和追猎结束时，立即撤下上一帧的动作名。
        bool busy = gunslinger ? gunBlocked :
            exiler ? !Exile.Ready(exiler) :
            shepherd ? shepherd.HeldRat :
            actor is ChefController chefActor ? chefActor.IsHoldingItem || Recall.Pending(state.Actor) :
            localRat && (localRat.IsHeldByChef || localRat.HeldObject ||
                (localRat.EnteredObject && (state.Job != Job.Trickster || !RatStatus.CanDecoy(localRat))));
        ChallengeRing.Draw(screen, !busy && !cooling && !gunRecall ? gunslinger ?? exiler : null);
        // 同轮报点可能标出多只鼠。只用本人帧里的传送截止时间提示一次。
        bool recruitHeld = shepherd && Shepherd.CanRecruitHeld(shepherd);
        double jumpUntil = recruited && ShepherdJump.Revealing(shepherd, state.BoostUntil) ? state.BoostUntil : 0;
        if (jumpUntil > 0 && jumpUntil != _lastSkill.JumpUntil)
        {
            _pop = now + .29f;
            if (AudioManager.instance)
                AudioManager.instance.Checkbox_Check.Play();
        }
        bool interacting = state.Job == Job.Wisp ? Wisp.Reading(localRat) :
            (state.Job is Job.Medium or Job.Tarot || gambler || jumpUntil > 0) && actor.GetCurrentInteractable();
        bool following = hunting && !busy && Hunt.OnTrail;
        bool stunned = localRat && localRat.IsStunnedOrDead();
        var skill = (state.Job, state.Style, cageBlocked, busy, tug, state.Struggle, LocalView.OrdinaryHalf,
            state.EscapeLock > 0, hunting, following, canAnalyze, state.HuntTier, cue, stunned, interacting, gunRecall, jumpUntil,
            tug ? HudArt.Binding("Taunt", pathOnly: true) : null);
        bool refresh = now >= _nextText || skill != _lastSkill || cloak != _lastCloak || carrying != _carrying;
        // 和房主采用相同的换位优先级。只在提示刷新时查找候选，不能让一次按键出现两个动作。
        if (refresh)
            _heldSwap = tug && state.Job == Job.Magician && !cooling && Swap.CanSwapHeld(localRat);
        bool struggling = tug && !_heldSwap;
        if (struggling)
            DrawStruggleBar(localRat, state, now);
        else
            HideStruggleBar();
        TickMoleMarks(mole, server);
        TickShepherdTarget(shepherd, !recruitHeld && jumpUntil > 0 ? active : 0f, server, refresh, interacting);
        if (refresh)
        {
            _lastSkill = skill;
            _lastCloak = cloak;
            _carrying = carrying;
            _nextText = now + .07f;
        }
        if (breath && cloak != CloakPhase.None)
        {
            _breath.Set(0, Blue);
            _breath.Label(Text["breath.name"], Text["breath.cloaked"], "—");
        }
        else if (breath)
            DrawBreath(state, age, server, decoy, refresh);
        else if (wildcard)
        {
            float left = Left(state.RotationAt, server);
            _breath.Set(Mathf.Clamp01(left / Tuning.Current.RotationSeconds), Lilac);
            if (refresh)
            {
                string value = left > 0 ? Text.Format("wildcard.next", Mathf.CeilToInt(left)) :
                    ghost ? Text["wildcard.return"] : Text["wildcard.switching"];
                _breath.Label(Words.JobName(Job.Wildcard), value,
                    state.Job == Job.None ? Text["wildcard.gap"] : Text["wildcard.switch"]);
            }
        }
        if (!TryDrawShepherdCallout(cue, now))
            Feedback(state, chef, cue, signal, now, refresh);
        if (state.Job == Job.Wisp)
        {
            DrawWisp(localRat, interacting, stunned || cageBlocked, refresh, tug);
            if (!tug)
                return;
        }
        if (tug)
        {
            // 普通鼠没有技能条，幽影鼠保留可见度条。两者都需要被抱时的操作说明。
            DrawHeld(state, primary && state.Job != Job.Wisp, wait, age, refresh);
            return;
        }
        // 鼠眩晕时保留警告和读条，撤下按键行的旧动作。
        if (stunned)
        {
            ActionPrompt(null, null);
            if (primary)
            {
                _primary.Set(0, Coral);
                _primary.Label(Words.JobName(state.Job), Text["blocked.unavailable"], null);
            }
            HudArt.Set(_hint, Puppet.IsShell(localRat) ? Text["puppet.carried"] : primary ? Text["blocked.stunned"] : "");
            return;
        }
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

        if (lastDraw)
        {
            if (refresh)
            {
                string key = HudArt.Binding("Taunt");
                _primary.Set(1f, Lilac);
                _primary.Label(Words.JobName(Job.Tarot), Text["action.tarot-last"], key);
                HudArt.Set(_hint, key == Unbound ? MissingBinding : Text["tarot.last"]);
            }
            return;
        }
        // 只有真正死亡的首次幽灵有还魂资格。主动离体的临界帧仍携带原截止时间。
        if (ghost && state.Job == Job.Medium && state.BoostUntil == 0)
        {
            if (refresh)
            {
                var target = Projection.VesselFor((GhostController)actor);
                string key = target ? HudArt.Binding("Taunt") : null;
                _primary.Set(target ? 1f : 0f, Lilac);
                _primary.Label(Words.JobName(Job.Medium), Text["meter.afterlife"], key);
                HudArt.Set(_hint, !target ? Text["spirit.seek"] : key == Unbound ? MissingBinding :
                    Text.Format("spirit.rise", key));
            }
            return;
        }
        if (cageBlocked)
        {
            ActionPrompt(null, null);
            _primary.Set(0, Coral);
            _primary.Label(Words.JobName(state.Job), Text["meter.caged"], null);
            HudArt.Set(_hint, "");
            return;
        }
        if (cloak != CloakPhase.None)
        {
            DrawCloak(cloak, cloakElapsed, refresh);
            return;
        }
        if (followUp)
        {
            _primary.Set(signal / (Listen.ScanSeconds + Listen.FollowWindow), busy ? Amber : Speed);
            if (refresh)
            {
                _primary.Label(StyleName(state.Style), Text.Format("meter.follow", Mathf.CeilToInt(signal * 10) / 10f),
                    busy ? null : HudArt.Binding("Sprint"));
                HudArt.Set(_hint, busy ? Text["chef.empty-hands"] :
                    Text.Format("listen.follow", Listen.RootSeconds, Listen.ExtraCooldown));
            }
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
        float cooldown = gunRecall ? state.Tuning.GunRecallCd : state.Cooldown;
        float ratio = gunBlocked ? 0f : cooldown > 0f ? 1f - wait / cooldown : 1f;
        if (recruited && !recruitHeld)
        {
            ratio = jumpUntil > 0 ? Mathf.Clamp01(active / ShepherdJump.Seconds) : 0f;
            if (jumpUntil > 0)
                tint = busy ? Amber : Speed;
        }
        if (puppet && (carrying || !cooling))
        {
            ratio = puppet.HungerAmountVar.Value;
            if (!carrying && !Puppet.CanPay(ratio))
                tint = Coral;
        }
        if (chef && (winding || cue == Cue.Listening))
            ratio = signal / (cue == Cue.FollowWindup ? Listen.FollowWindup :
                cue == Cue.Listening ? Listen.ScanSeconds : Listen.Windup);
        if (decoy > 0)
            ratio = decoy / Balance.ScarecrowSeconds;
        if (state.Job is Job.Trickster or Job.Fighter && active > 0f)
            ratio = active / (state.Job == Job.Trickster ? Balance.BoostSeconds : Balance.StaminaSeconds);
        if (state.Job == Job.Glider)
            ratio = ((RatController)actor).SprintAmountVar.Value;
        if (charged)
            ratio = (active > 0 ? active : state.Energy) / (state.Job == Job.Scout ? Balance.ScanSeconds : Balance.SpiritSeconds);
        if (grip > 0f)
            ratio = Mathf.Clamp01(1 - grip / Balance.GrabLockSeconds);
        if (recall > 0f)
            ratio = 1 - Mathf.Clamp01(recall / Recall.Windup);
        if (state.Job == Job.Medium && ghost && active < 3)
            tint = Coral;
        if (hunting)
        {
            ratio = hunt / Tuning.Current.HuntSeconds;
            tint = following ? Speed : Blue;
        }
        _primary.Set(ratio, Color.Lerp(tint, Color.white, pulse));

        // 原版键位和交互行可能在两次文案刷新之间变化。
        if (control != null && !refresh)
        {
            var previous = _prompt;
            string fallback = ActionPrompt(control, _promptAction);
            _primary.Key(fallback);
            // 原生行接手或让位时，同帧移走或补上分析提示，不等下一次刷新。
            if (hunting && _promptAction != null && previous != _prompt)
                HudArt.Set(_hint, AnalysisHint(_promptAction, fallback));
        }
        if (refresh)
        {
            if (chef && state.Style == ChefStyle.Scarecrow && (decoy > 0 || recall > 0))
            {
                // 折返时机器仍在场，只格式化最终显示的那一个倒计时。
                string timer = recall > 0 ? WardenTime("meter.recall", recall) :
                    grip > 0 ? WardenTime("meter.no-grab", grip) : WardenTime("meter.decoy", decoy);
                WardenHint("Sprint", "chef.recall-held", ref _recallHint);
                _primary.Label(StyleName(state.Style), timer, _recallHint.Binding);
                HudArt.Set(_hint, Hint(actor, state, active, wait, grip));
                return;
            }
            string cooldownKey = !gunslinger ? "meter.cooldown" : gunRecall ? "meter.gun-wait" : "meter.duel-wait";
            string value = cooling ? Text.Format(cooldownKey, Mathf.Max(1, Mathf.CeilToInt(wait))) : Text["meter.ready"];
            if (puppet)
            {
                DrawPuppet(puppet, carrying, cooling, value);
                return;
            }
            if (gambler || (localRat && state.Job == Job.Tarot))
            {
                DrawChance(localRat, gambler, state, cooling, interacting, value);
                return;
            }
            if (hunter)
            {
                DrawHunter(hunter, state, hunt, following, value, grip, control);
                return;
            }
            if (gunslinger || exiler)
            {
                bool ongoing = gunslinger ? duel != DuelPhase.None : state.Exile.Kind != ExileKind.None;
                DrawChallenge(state.Style, busy, cooling, value, ongoing, gunRecall);
                return;
            }
            if (shepherd)
            {
                DrawShepherd(shepherd, state, recruitHeld, recruited, jumpUntil > 0 ? active : 0f);
                return;
            }
            string key = control == null ? HudArt.Binding(chef ? "Sprint" : ghost ? "Taunt" : "Jump") : null;
            if (state.Job == Job.Fighter && !cooling && state.EscapeLock > 0)
                value = Text.Format("meter.immunity", Mathf.CeilToInt(state.EscapeLock));
            if (active > 0f)
                value = Text.Format(ghost ? "meter.spirit" : "meter.remaining", active);
            else if (charged)
            {
                // 储备未达起手门槛时，不能把 1.49 秒或 3.99 秒进位显示成可用。
                float reserve = cooling ? Mathf.Floor(state.Energy * 10f) / 10f : state.Energy;
                value = Text.Format("meter.reserve", reserve);
            }

            if (state.Job == Job.Glider)
                value = Text.Format("meter.stamina", Mathf.CeilToInt(ratio * 100f));
            if (chef && (winding || cue == Cue.Listening))
            {
                string stage = cue == Cue.FollowWindup ? "meter.root" :
                    cue == Cue.Listening ? "meter.listen" : "meter.warning";
                value = Text.Format(stage, Mathf.CeilToInt(signal * 10) / 10f);
                key = null;
            }
            if (grip > 0)
                value = Text.Format("meter.no-grab", grip);
            string label = chef ? StyleName(state.Style) : Words.JobName(state.Job);
            string hint = Hint(actor, state, active, wait, grip);
            bool ready = !cooling && !(state.Job == Job.Fighter && state.EscapeLock > 0) &&
                (!localRat || !localRat.IsHeldByChef);
            if (actor is RatController rat && (!cooling || charged) && active == 0f && state.EscapeLock <= 0)
            {
                var blocked = Blocked(rat, state.Job);
                if (blocked.Status != null)
                {
                    ready = false;
                    value = blocked.Status;
                    if (blocked.Hint != null)
                        hint = blocked.Hint;
                }
            }
            if (taunt)
            {
                string action = state.Job switch
                {
                    Job.Mole => Text["action.report"],
                    Job.Trickster => Text[localRat.EnteredObject ? "action.bowl-decoy" : "action.decoy"],
                    Job.Fighter => Text["action.burst"],
                    Job.Scout when active > 0f => Text["action.stop-scout"],
                    Job.Scout => Text["action.scout"],
                    Job.Medium => Text["action.project"],
                    Job.Shaman => Text["action.lightning"],
                    Job.Magician => Text["action.swap"],
                    _ => null
                };
                key = ActionPrompt(control, ready ? action : null);
                // 原版行是否空闲只决定键帽放在哪。已在计时或显示储备时，保留读数。
                if (ready && action != null && active == 0f && !charged && grip == 0f)
                    value = action;
            }
            else if (actor is ChefController readyChef && ready && active == 0f && grip == 0f && !winding && cue != Cue.Listening)
            {
                if (readyChef.IsHoldingItem)
                {
                    value = Text["blocked.hands"];
                    hint = "";
                }
                else
                    value = state.Style switch
                    {
                        ChefStyle.Listen => Text["action.listen"],
                        ChefStyle.Scarecrow => Text["action.deploy"],
                        ChefStyle.Cloak => Text["action.cloak"],
                        _ => value
                    };
            }
            _primary.Label(label, value, key);
            HudArt.Set(_hint, hint);
        }
    }

    // 原版画面和行自身都会调用 UpdateText。覆盖词非空时，每次都会写回默认动作。
    [HarmonyPrefix, HarmonyPatch(typeof(InteractElement), nameof(InteractElement.UpdateText))]
    private static bool KeepAction(InteractElement __instance, ref string ___lastControlName)
    {
        if (!__instance.Enable || string.IsNullOrEmpty(__instance.ControlName))
            return true;
        bool social = IsControl(__instance, "Taunt") || IsControl(__instance, "Emote");
        bool hide = (social && PuppetView.Watching(Puppet.Shell)) || PropHint.HideControl(__instance.ControlName);
        if (hide)
        {
            __instance.Enable = false;
            return true;
        }
        // 原版切换语言或输入方案会清空缓存，放行这一帧以取得新的原文和按键。
        if (___lastControlName != __instance.ControlName)
            return true;
        bool current = __instance == _prompt && IsControl(__instance, _promptControl);
        if (!current && !social && !(_promptControl == UseControl && IsControl(__instance, UseControl)))
            return true;
        if (!LocalView.HasRoles || !__instance.ControlText || !InputController.instance)
            return true;

        // 从物品行切回默认动作时，原版可能仍缓存旧键名。只让这一行重新取键和描述。
        if (__instance.ControlText.text != InputController.instance.GetActionDisplayString(__instance.ControlName) ||
            (current && __instance.ControlDescriptionOverrideTerm != _promptTerm))
        {
            ___lastControlName = null;
            return true;
        }
        return !current || !__instance.InteractText || __instance.InteractText.text != _promptAction;
    }

    // 厨师的空闲交互行默认写“抓鼠”。实际可抓鼠、拿物或开门时，原版改用没有 ControlName 的目标行。
    private static bool IsControl(InteractElement row, string control) =>
        string.Equals(row.ControlName, control, StringComparison.OrdinalIgnoreCase) &&
        (control == "Taunt" || control == "Emote" || string.IsNullOrEmpty(row.ControlDescriptionOverrideTerm) ||
        (control == UseControl && row.ControlDescriptionOverrideTerm == "interact_pick_up_rat"));

    private static bool MatchesPrompt(InteractElement row, string control, string key) =>
        row && row.Enable && row.isActiveAndEnabled && IsControl(row, control) &&
        row.ControlText && row.ControlText.text == key && row.InteractText;

    // 原版每帧按交互对象重排右下角。只改同一绑定的动作名，行被原版征用后不写回旧字。
    private static string ActionPrompt(string control, string action)
    {
        string key = action == null || !InputController.instance ? null : InputController.instance.GetActionDisplayString(control);
        InteractElement target = null;
        if (!string.IsNullOrWhiteSpace(key) && _screen.InteractElements != null)
        {
            if (_promptAction == action && MatchesPrompt(_prompt, control, key) &&
                _prompt.ControlDescriptionOverrideTerm == _promptTerm && _prompt.InteractText.text == action)
                return null;
            foreach (var row in _screen.InteractElements)
                if (MatchesPrompt(row, control, key))
                {
                    target = row;
                    break;
                }
        }
        if (_prompt && _prompt != target && _prompt.InteractText && _prompt.InteractText.text == _promptAction &&
            (!_prompt.Enable || (IsControl(_prompt, _promptControl) && _prompt.ControlDescriptionOverrideTerm == _promptTerm)))
            HudArt.Set(_prompt.InteractText, _originalPrompt);
        if (target)
        {
            if (target != _prompt || target.InteractText.text != _promptAction)
                _originalPrompt = target.InteractText.text;
            HudArt.Set(target.InteractText, action);
        }
        _prompt = target;
        _promptTerm = target ? target.ControlDescriptionOverrideTerm : null;
        _promptControl = control;
        _promptAction = action;
        if (target || action == null)
            return null;
        return HudArt.Binding(control);
    }

    // 原生浅色填充在浅底上很难分辨。借用时只压暗底图，归还时保留别处新写入的颜色。
    private static void SetStruggleBar(SlicedFilledImage bar)
    {
        if (ReferenceEquals(_struggleBar, bar))
            return;
        if (_struggleTrack && _struggleTrack.color == HudArt.Ink)
            _struggleTrack.color = _trackColor;
        _struggleBar = bar;
        _struggleTrack = bar ? bar.transform.parent.GetComponent<Image>() : null;
        if (_struggleTrack)
        {
            _trackColor = _struggleTrack.color;
            _struggleTrack.color = HudArt.Ink;
        }
    }

    // GameScreen.Update 先显示原版交互。LateUpdate 只借用空闲的救援条，保留原位置、填充和文字。
    private static void DrawStruggleBar(RatController rat, in Frame state, float now)
    {
        var bar = _screen.StatusBar;
        if (!bar || rat.GetCurrentInteractable() || (_screen.StatusBarText && !string.IsNullOrEmpty(_screen.StatusBarText.text)))
        {
            SetStruggleBar(null);
            return;
        }
        bool half = state.Struggle % 2 != 0;
        if (_struggleBar != bar || _lastSkill.Job != state.Job || half)
            _fullUntil = 0;
        else if (_lastSkill.Presses != state.Struggle)
            _fullUntil = now + .14f;
        SetStruggleBar(bar);
        bar.fillAmount = half ? .5f : now < _fullUntil ? 1f : 0f;
        bar.transform.parent.localScale = Vector3.one;
    }

    internal static void HideStruggleBar()
    {
        var bar = _struggleBar;
        SetStruggleBar(null);
        if (!bar)
            return;
        var actor = GameManager.instance ? GameManager.instance.GetControlledPlayerController() : null;
        if ((!actor || !actor.GetCurrentInteractable()) &&
            (!_screen || !_screen.StatusBarText || string.IsNullOrEmpty(_screen.StatusBarText.text)))
        {
            bar.fillAmount = 0;
            bar.transform.parent.localScale = Vector3.zero;
        }
    }

    private static string HeldHint(string id, string key, int count)
    {
        // 原版行能同时列出两种设备。短提示始终只写当前设备的绑定。
        key ??= HudArt.Binding("Taunt");
        if (key == Unbound)
            return Text["binding.taunt-missing"];
        if (key.Length <= 10)
            return Text.Format(id, key, count);

        // 技能条每 0.07 秒刷新。长键名只保留最近一行的测量结果，换字库、尺寸或文案后再量。
        float width = _hint.rectTransform.rect.width;
        var size = _screen.transform is RectTransform canvas ? canvas.rect.size : Vector2.zero;
        var input = (id, key, count, _language, _hint.font, _hint.fontSizeMin, _hint.fontSizeMax, width, size);
        if (_heldHint.Input == input)
            return _heldHint.Label;
        string hint = Text.Format(id, key, count);
        // 特别长的设备名称在最小字号下仍放不进一行时，保留原版键帽，说明里用操作名。
        if (_hint.GetPreferredValues(hint).x * _hint.fontSizeMin > width * _hint.fontSizeMax)
            hint = Text.Format(id, Text["binding.taunt"], count);
        _heldHint = (input, hint);
        return hint;
    }

    private static void DrawHeld(in Frame state, bool primary, float wait, float age, bool refresh)
    {
        string action = _lastSkill.Taunt == Unbound ? null : Text[_heldSwap ? "action.swap" : "action.struggle"];
        string key = ActionPrompt("Taunt", action);
        bool fighter = state.Job == Job.Fighter;
        bool escape = fighter && state.Wait == 0 && state.EscapeLock == 0;
        int count = _lastSkill.OrdinaryHalf ? 0 : state.Struggle;
        if (refresh)
        {
            _hint.color = Color.white;
            string id = _heldSwap ? "swap.held" : escape ? _lastSkill.OrdinaryHalf ? "struggle.finish" : "struggle.escape" :
                fighter ? "struggle.wait" : "struggle.tug";
            int amount = _heldSwap ? state.Tuning.SwapCost : state.Tuning.FighterTugs - count;
            HudArt.Set(_hint, HeldHint(id, key, amount));
        }
        if (!primary)
            return;
        float ratio = _heldSwap ? 1f : escape ? count / (float)state.Tuning.FighterTugs :
            state.Job is not (Job.Scout or Job.Medium) && state.Wait > 0 && state.Cooldown > 0 ? 1f - wait / state.Cooldown : 0f;
        _primary.Set(ratio, escape ? Coral : Amber);
        if (!refresh)
            return;
        _primary.Root.localScale = Vector3.one;
        _primary.Root.anchoredPosition = Vector2.zero;
        string value = _heldSwap ? Text["action.swap"] : escape ? Text.Format("meter.struggle", count, state.Tuning.FighterTugs) :
            state.Wait > 0 ? Text.Format("meter.cooldown", Mathf.Max(1, Mathf.CeilToInt(wait))) :
            fighter ? Text.Format("meter.immunity", Mathf.Max(1, Mathf.CeilToInt(state.EscapeLock - age))) :
            Text["blocked.held"];
        _primary.Label(Words.JobName(state.Job), value, null);
    }

    private static void DrawWisp(RatController rat, bool reading, bool blocked, bool refresh, bool tug)
    {
        // 与厨师看到的鼠身共用同一个值。百分比变化或读条开始时不等普通文案刷新。
        float visibility = Wisp.Opacity(rat);
        _primary.Set(visibility, Lilac);
        int percent = Mathf.RoundToInt(visibility * 100f);
        if (_wispLabel == null || percent != _wispPercent)
        {
            _wispPercent = percent;
            _wispLabel = Text.Format("wisp.visibility", percent);
        }
        else if (!refresh)
            return;
        _primary.Root.localScale = Vector3.one;
        _primary.Root.anchoredPosition = Vector2.zero;
        _primary.Label(Words.JobName(Job.Wisp), _wispLabel, null);
        if (tug)
            return;
        _hint.color = Color.white;
        string hint;
        if (reading)
            hint = Text[visibility < 1f ? "wisp.rescue" : "wisp.reading"];
        else if (blocked || !RatStatus.Free(rat))
            hint = "";
        else if (rat.HeldObject)
            hint = Text["wisp.item"];
        else if (WispRules.MinOpacity == 0f)
            hint = Text["wisp.passive-hidden"];
        else if (percent == 0)
            hint = Text["wisp.hidden"];
        else if (visibility > WispRules.MinOpacity)
            hint = Text["wisp.passive"];
        else
        {
            string key = HudArt.Binding("Sprint");
            hint = key == Unbound ? MissingBinding : Text.Format("wisp.still", key);
        }
        HudArt.Set(_hint, hint);
    }

    private static void DrawPuppet(RatController rat, bool carrying, bool cooling, string value)
    {
        var tuning = Tuning.Current;
        string action = null;
        string hint = "";
        if (carrying)
        {
            // 这时 F 仍可解除伪装。不要把下一次发动的倒计时显示成剩余时长。
            bool prop = Puppet.IsPropActor(rat);
            action = Text[prop ? "action.drop-item" : "action.drop-disguise"];
            hint = prop ? Text["puppet.item-active"] : Puppet.Shell.RatStateVar.Value switch
            {
                RatController.RatState.Dead => Text["puppet.corpse"],
                RatController.RatState.Stunned => Text["puppet.stunned"],
                _ => Text["puppet.ally"]
            };
        }
        else if (!cooling)
        {
            var blocked = Blocked(rat, Job.Puppeteer);
            // 和技能文案一起刷新。没有可套身的目标时，F 仍显示原版嘲讽。
            if (blocked.Status != null)
            {
                value = blocked.Status;
                hint = blocked.Hint ?? "";
            }
            else
            {
                bool target = Puppet.PreviewTarget(rat, out bool prop);
                if (target)
                    action = Text[prop ? "action.wear-item" : "action.disguise"];
                else
                    value = Text["puppet.no-target"];
                string detail = !target ? "puppet.aim" : prop ? "puppet.item-ready" : "puppet.ready";
                hint = Text.Format("puppet.cost", tuning.PuppetCost, Text[detail]);
            }
        }
        if (rat.EnteredObject is RatEnterable bowl && bowl && bowl.EnteredBy == rat)
            hint = Text.Format("puppet.bowl", Balance.PuppetBoostSeconds);
        if (carrying)
            hint = Text.Format("puppet.drain", tuning.PuppetDrainTenths / 10f, hint);
        string key = ActionPrompt("Taunt", action);
        _primary.Label(Words.JobName(Job.Puppeteer), action ?? value, key);
        HudArt.Set(_hint, hint);
    }

    private static void DrawChance(RatController rat, ChefController gambler, in Frame state,
        bool cooling, bool interacting, string value)
    {
        string action = null, hint = "";
        if (!cooling)
        {
            if (gambler ? gambler.IsHoldingItem : rat.HeldObject)
                value = Text["blocked.hands"];
            else if (interacting)
                value = Text["blocked.busy"];
            else if (gambler)
            {
                // 只检查本人。范围里是否有鼠由房主在按下时判定。
                if (Gamble.CanUse(gambler))
                {
                    action = Text["action.gamble"];
                    hint = Text.Format("gamble.ready", state.Tuning.GambleRange, state.Tuning.GambleSeconds);
                }
                else
                    value = Text["blocked.unavailable"];
            }
            else
            {
                var target = Tarot.Aim(rat);
                if (!target)
                {
                    var blocked = Blocked(rat, Job.Tarot);
                    value = blocked.Status ?? Text["blocked.unavailable"];
                    hint = blocked.Hint ?? "";
                }
                else if (target == rat)
                {
                    action = Text["action.tarot"];
                    hint = Text["tarot.self"];
                }
                else
                {
                    action = Text["action.tarot-ally"];
                    hint = Text.Format("tarot.ally", TarotHud.Name(target));
                }
            }
        }
        string key = ActionPrompt(gambler ? "Sprint" : "Taunt", action);
        _primary.Label(gambler ? StyleName(ChefStyle.Gambler) : Words.JobName(Job.Tarot), action ?? value, key);
        HudArt.Set(_hint, key == Unbound ? MissingBinding : hint);
    }

    private static void DrawHunter(ChefController chef, in Frame state, float hunt, bool following, string value,
        float grip, string control)
    {
        string action = null;
        string hint;
        if (hunt > 0)
        {
            value = Text.Format("hunt.active", Mathf.Max(.1f, hunt));
            int speed = HuntRules.Speed(state.HuntTier);
            if (chef.IsHoldingItem)
                hint = Text[Hunt.Analyzed ? "hunt.hands" : "hunt.free"];
            else if (Hunt.Analyzed)
                hint = following ? Text["hunt.used"] : Text.Format("hunt.follow", speed);
            else if (control == UseControl)
            {
                if (HudArt.Binding(control, pathOnly: true) != Unbound)
                    action = Text["action.analyze"];
                hint = MissingBinding;
            }
            else
                hint = following ? Text["hunt.near"] : Text.Format("hunt.analyze", speed);
        }
        else
        {
            hint = Hint(chef, state, 0, state.Wait, grip);
            if (state.Wait == 0)
            {
                if (chef.IsHoldingItem)
                    value = Text["blocked.hands"];
                else
                    action = Text["action.hunt"];
            }
        }
        string key = ActionPrompt(control, action);
        if (hunt > 0 && action != null)
            hint = AnalysisHint(action, key);
        _primary.Label(StyleName(state.Style), hunt > 0 ? value : action ?? value, key);
        HudArt.Set(_hint, key == Unbound ? MissingBinding : hint);
    }

    // 追猎计时始终保留。只有右下没有可用交互行时，才用副行和键帽提示分析。
    private static string AnalysisHint(string action, string key) =>
        key == null ? Text["hunt.once"] : key == Unbound ? MissingBinding : action;

    internal static void ShepherdJumped(bool success)
    {
        _nextText = 0;
        if (!success)
            Denied();
        Say(Text[success ? "shepherd.jumped" : "shepherd.blocked"]);
    }

    private static void DrawShepherd(ChefController chef, in Frame state, bool recruitHeld, bool recruited, float jump)
    {
        string action = null;
        string hint, value;
        // 抱着新目标时，Shift 只负责策反。松手后仍可用剩下的传送时间。
        if (recruitHeld)
        {
            value = action = Text[recruited ? "action.replace-mole" : "action.recruit"];
            hint = Text[recruited ? "shepherd.replace" : "shepherd.ally"];
        }
        else if (recruited)
        {
            value = Text["shepherd.used"];
            if (chef.HeldRat && Shepherd.IsMole(Plugin.Seat(chef.HeldRat)))
            {
                string use = HudArt.Binding(UseControl);
                hint = use == Unbound ? MissingBinding : Text.Format("shepherd.release", use);
            }
            else if (jump > 0f)
            {
                float left = Mathf.CeilToInt(jump * 10f) / 10f;
                value = Text.Format("shepherd.jump", left);
                if (_shepherdCue.Key == "shepherd.callout-ready")
                {
                    action = Text["action.shepherd-jump"];
                    hint = Text["shepherd.nearest"];
                }
                else if (_shepherdCue.Key == "shepherd.callout-unbound")
                    hint = MissingBinding;
                else if (_shepherdCue.Key == "shepherd.callout-blocked")
                    hint = Text["shepherd.blocked"];
                else
                {
                    value = Text.Format(chef.HeldRat ? "shepherd.jump-hands" : "shepherd.jump-busy", left);
                    hint = "";
                }
            }
            else
                hint = Text.Format(state.Tuning.MoleBoost == 0 ? "shepherd.window" : "shepherd.pace", ShepherdJump.Seconds);
        }
        else
        {
            value = Text["shepherd.empty"];
            hint = state.Cue == Cue.MoleDown ? Text["shepherd.vacant"] : Text["shepherd.ready"];
        }
        string key = ActionPrompt("Sprint", action);
        _primary.Label(StyleName(state.Style), value, key);
        HudArt.Set(_hint, hint);
    }

    private static void DrawCloak(CloakPhase phase, double elapsed, bool refresh)
    {
        _primary.Set(1f - CloakRules.Opacity(phase, elapsed), Lilac);
        if (!refresh)
            return;
        string label = StyleName(ChefStyle.Cloak);
        if (phase == CloakPhase.Hidden)
        {
            string key = HudArt.Binding("Sprint");
            string use = HudArt.Binding("Interact_Use");
            string reveal = key == Unbound ? use : key;
            _primary.Label(label, Text["cloak.hidden"], reveal);
            HudArt.Set(_hint, reveal == Unbound ? MissingBinding :
                key == Unbound || use == Unbound || key == use ? Text.Format("cloak.reveal-one", reveal) :
                Text.Format("cloak.reveal", key, use));
            return;
        }

        bool entering = phase == CloakPhase.Entering;
        double left = (entering ? CloakRules.EnterSeconds : CloakRules.ExitSeconds) - elapsed;
        string status = entering
            ? left > 0 ? Text.Format("cloak.enter-time", left) : Text["cloak.enter"]
            : left > 0 ? Text.Format("cloak.exit-time", left) : Text["cloak.exit"];
        _primary.Label(label, status, "—");
        HudArt.Set(_hint, entering ? Text["cloak.enter-hint"] : Text["cloak.exit-hint"]);
    }

    private static void DrawBreath(Frame state, float age, double server, float decoy, bool refresh)
    {
        float hidden = Left(state.HiddenUntil, server);
        bool self = state.HiddenActor == state.Actor && hidden > 0f;
        float rest = Mathf.Max(0, state.BreathWait - age);
        float charge = state.BreathCharge > 0 ? Mathf.Min(1, state.BreathCharge + age / (float)Breath.Windup) : 0;
        float fill = hidden > 0 ? hidden / (float)Breath.Duration : charge > 0 ? charge : 1 - rest / (float)Breath.Cooldown;
        _breath.Set(fill, self ? Speed : Blue);
        if (refresh)
        {
            string text = decoy > 0 ? Text["breath.decoy"] : self ? Text.Format("meter.remaining", hidden) :
                rest > 0 ? Text.Format("meter.cooldown", Mathf.CeilToInt(rest)) :
                charge > 0 ? Text["breath.charging"] : Text["breath.ready"];
            _breath.Label(Text["breath.name"], text, HudArt.Binding("Prone"));
        }
    }

    private static float Left(double until, double now) => Mathf.Max(0f, (float)(until - now));

    // 使用原版当前任务列表和目标引用，只显示已揭晓的任务，不泄露后续抽签。
    private static readonly AccessTools.FieldRef<GameManager, Dictionary<GameGoal, IGameGoalObject>> Targets =
        AccessTools.FieldRefAccess<GameManager, Dictionary<GameGoal, IGameGoalObject>>("goalToObject");
    private static AlertMessageElement _objective;
    private static GameGoal _markedGoal;
    private static int _markedStatus;
    private static TextMeshProUGUI _objectiveLabel;
    private static TextMeshProUGUI _cageLabel;
    private static int _cageSite;

    private static void ShowObjectives(RatController rat)
    {
        if (!rat && !_objective)
            return;
        Component nearest = null;
        GameGoal selected = default;
        if (rat)
        {
            var game = GameManager.instance;
            Vector3 origin = rat.CharacterController.transform.position;
            float shortest = float.PositiveInfinity;
            var items = Targets(game);
            foreach (var goal in game.GetCurrentGoals())
            {
                var target = ServiceTask.IsCustom(goal) ? ServiceTask.FindNearest(goal, origin) :
                    items.TryGetValue(goal, out var item) ? item as Component : null;
                if (!target)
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
            HudArt.DestroyOwned(_objective);
            _objective = null;
            _objectiveLabel = null;
        }
        if (!nearest)
            return;
        // 沿用标记。进度或客机收到的布局改变时，才刷新短标题。
        int status = ServiceTask.IsCustom(selected) ? TaskBook.DisplayRevision(selected) : Restaurant.Layout;
        if (!_objective)
        {
            _markedGoal = selected;
            _objective = Pin("ratlab-goal-" + selected, PlanElement.GetGoalText(selected, preferShort: true),
                out _objectiveLabel, ServiceTask.IsCustom(selected) ? 380 : 290);
            Signpost(_objective, _objectiveLabel);
        }
        else if (_markedStatus != status)
            HudArt.Set(_objectiveLabel, PlanElement.GetGoalText(selected, preferShort: true));
        _markedStatus = status;
        _objective.WorldPos = nearest.transform.position;
        _objective.ResetTime();
    }

    static partial void Signpost(AlertMessageElement marker, TextMeshProUGUI label);
    static partial void LastPosition(AlertMessageElement marker);

    private static AlertMessageElement Pin(string id, string caption, out TextMeshProUGUI label, float width = 290)
    {
        var screen = GameCanvas.instance.GetScreen<GameScreen>();
        var marker = Object.Instantiate(screen.AlertMessageElementPrefab);
        marker.Id = id;
        marker.transform.SetParentClean(screen.AlertMessageParent);
        marker.SetAngle = false;
        foreach (var icon in marker.GetComponentsInChildren<Image>(true))
            icon.color = HudArt.Gold;
        label = HudArt.SingleLine(HudArt.Rect(marker.transform, "Goal", HudArt.Mid, 0, -42, width, 34),
            22, 16, HudArt.Gold, TextAlignmentOptions.Center, true);
        HudArt.Set(label, caption);
        return marker;
    }

    internal static void CageMoved(int site)
    {
        string place = CageMove.Name(site);
        RatLab.API.Panel.Notify(Text.Format("cage.moved", place));
        _cageSite = site;
        var marker = Pin("ratlab-cage", Text.Format("cage.marker", place), out _cageLabel);
        Signpost(marker, _cageLabel);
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

    public static void Echo(Cast cast) => PointMarker(cast, false);

    internal static AlertMessageElement HuntMarker(Cast cast) => PointMarker(cast, true);

    private static AlertMessageElement PointMarker(Cast cast, bool hunt)
    {
        var game = GameManager.instance;
        if (!game || game.GetControlledPlayerController() is not ChefController chef || !GameCanvas.instance)
            return null;
        float left = Left(cast.Start, game.NetworkManager.ServerTime.Time);
        if (left <= 0f)
            return null;
        var screen = GameCanvas.instance.GetScreen<GameScreen>();
        if (!screen)
            return null;
        var point = new Vector3(cast.X, cast.Y, cast.Z);
        if (hunt)
            return ReportPoint(screen, point, $"ratlab-hunt-{cast.Actor}-{Time.frameCount}", left, sound: HuntSound);

        // 监听首个命中可能先于本帧的监听状态到达。一次敲锅只响一次，后续位置与内鬼报点静默。
        bool current = LocalView.TryGetState(chef, out var state);
        left = Mathf.Min(left, current && state.Style == ChefStyle.Shepherd ? ShepherdJump.MarkerSeconds : Listen.MarkerSeconds);
        if (current && state.Style == ChefStyle.Listen &&
            state.Cue is Cue.Windup or Cue.Listening or Cue.Heard && _heardSequence != state.Sequence)
        {
            _heardSequence = state.Sequence;
            return ReportPoint(screen, point, $"ratlab-echo-{cast.Actor}-{state.Sequence}", left, sound: true);
        }
        var marker = ReportPoint(screen, point, $"ratlab-echo-{cast.Actor}", left, sound: false);
        ChefMovement.Report(marker, cast);
        return marker;
    }

#if !RATLAB_PRACTICE
    private const bool HuntSound = true;

    private static AlertMessageElement ReportPoint(GameScreen screen, Vector3 point, string id, float seconds, bool sound) =>
        sound ? Alert(screen, point, id, seconds) : NewPoint(screen, point, id, seconds);
#endif

    private static AlertMessageElement NewPoint(GameScreen screen, Vector3 point, string id, float seconds)
    {
        var marker = Object.Instantiate(screen.AlertMessageElementPrefab);
        marker.Id = id;
        marker.transform.SetParentClean(screen.AlertMessageParent);
        marker.WorldPos = point;
        marker.MaxTime = seconds;
        return marker;
    }

    // 原版在显示方向标记时一并播放警报。只在接收端调用，不广播给其他人。
    private static AlertMessageElement Alert(GameScreen screen, Vector3 point, string id, float seconds)
    {
        screen.ShowAlertMessage(point, id);
        var group = screen.AlertMessageParent;
        if (group.childCount == 0)
            return null;
        var marker = group.GetChild(group.childCount - 1).GetComponent<AlertMessageElement>();
        if (!marker || marker.Id != id)
            return null;
        marker.MaxTime = seconds;
        return marker;
    }

    internal static void Sentry(Vector3 point)
    {
        var game = GameManager.instance;
        if (!game || game.GetControlledPlayerController() is not ChefController ||
            !GameCanvas.instance || GameCanvas.instance.CurrentScreen is not GameScreen screen)
            return;
        Alert(screen, point, null, 1.5f);
        Say(Text["sentry.alert"]);
    }

    private static void MarkSound(in Frame state, float signal)
    {
        // 第二声首个位置随命中帧到达。原版碰到同名标记只重置计时。
        string id = $"ratlab-{_screen.GetInstanceID()}-{state.Sequence}-{(int)state.Cue}";
        ReportPoint(_screen, new Vector3(state.X, state.Y, state.Z), id, Mathf.Min(signal, Listen.MarkerSeconds), sound: true);
    }

    private static void Feedback(in Frame state, bool chef, Cue cue, float signal, float now, bool refresh)
    {
        // 机器厨师按当前视线逐帧显示。视线中断或报警后立即撤下，不走敲锅的响铃和延时消息。
        if (cue == Cue.Watched)
        {
            _pending = null;
            HudArt.Visible(_callout, true);
            if (refresh)
            {
                HudArt.Set(_warning, Text.Format("sentry.watched", Mathf.CeilToInt(signal * 10f) / 10f));
                _warning.color = Coral;
                _callout.localScale = Vector3.one;
            }
            return;
        }
        bool winding = cue is Cue.Windup or Cue.FollowWindup;
        bool listening = cue == Cue.Listening;
        bool rooted = !chef && cue == Cue.Rooted;
        if (cue != Cue.None && (_lastSequence != state.Sequence || _lastCue != cue))
        {
            _lastSequence = state.Sequence;
            _lastCue = cue;
            if (winding || listening || rooted)
                _pending = null;
            if (winding)
            {
                var bell = Object.FindAnyObjectByType<BellInteractable>();
                if (bell)
                    bell.BellSound.Play();
            }
            if (chef && cue == Cue.MoleDown)
            {
                if (_pending == Text["round.recruited"])
                    _pending = null;
                RatLab.API.Panel.Notify(Text["shepherd.down"]);
            }
            if (chef && cue == Cue.Heard)
                Say(Text["listen.heard"], Mathf.Min(signal, 1f));
            if (chef && cue == Cue.Rooted)
            {
                MarkSound(state, signal);
                Say(Text["listen.hit"], Mathf.Min(signal, 1f));
            }
            if (cue == Cue.Miss)
                Say(Text["listen.miss"]);
            if (cue == Cue.Detected)
                Say(Text["listen.detected"], Mathf.Min(1.4f, signal));
            if (cue == Cue.Quiet)
                Say(Text["listen.quiet"]);
        }
        bool visible = winding || listening || rooted || (now < _until && _pending != null);
        HudArt.Visible(_callout, visible);
        if (!visible)
            return;
        if (cue == Cue.Windup || listening)
        {
            if (refresh)
            {
                string key = listening ? chef ? "listen.chef" : "listen.rat" :
                    chef ? "listen.warn-chef" : "listen.warn-rat";
                HudArt.Set(_warning, Text.Format(key, Mathf.CeilToInt(signal * 10f) / 10f));
            }
        }
        else
            HudArt.Set(_warning, cue == Cue.FollowWindup ? chef ? Text["listen.follow-chef"] : Text["listen.follow-rat"] :
                rooted ? Text["listen.rooted"] : _pending);
        float power = winding ? Mathf.Abs(Mathf.Sin(signal * 12f)) : listening || rooted ? 1f : Mathf.Clamp01((_until - now) * 4f);
        _warning.color = winding ? Color.Lerp(HudArt.Gold, Color.white, power) : listening && !chef ? Coral : HudArt.Gold;
        _callout.localScale = Vector3.one * (winding ? 1 + .07f * power : Mathf.SmoothStep(0f, 1f, power));
    }


    internal static string StyleName(ChefStyle style) => Words.StyleName(style);

    private static (string Status, string Hint) Blocked(RatController rat, Job job)
    {
        if (rat.IsStunnedOrDead())
            return (Text["blocked.unavailable"], Text["blocked.stunned"]);
        if (rat.IsHeldByChef)
            return (Text["blocked.held"], Text["blocked.held-hint"]);
        if (job == Job.Magician)
        {
            if (!Swap.Free(rat))
                return (Text["blocked.unavailable"], Text["blocked.swap"]);
            if (!SwapRules.CanPay(rat.HungerAmountVar.Value))
                return (Text["blocked.hungry"], Text.Format("blocked.swap-cost", Tuning.Current.SwapCost));
            return default;
        }
        if (rat.GetCurrentTeleport() || (rat.EnteredObject && (job != Job.Trickster || !RatStatus.CanDecoy(rat))))
            return (Text["blocked.unavailable"], Text["blocked.hidden"]);
        if (rat.HeldObject && job is Job.Medium or Job.Trickster or Job.Glider or Job.Puppeteer)
            return (Text["blocked.hands"], Text["blocked.hands-hint"]);
        if (job == Job.Puppeteer && !Puppet.CanPay(rat.HungerAmountVar.Value))
            return (Text["blocked.hungry"], Text.Format("blocked.puppet-cost", Tuning.Current.PuppetCost));
        if (job == Job.Glider && Movement.NeedsLanding)
            return (Text["blocked.exhausted"], Text["blocked.land"]);
        if (job == Job.Medium && rat.GetCurrentInteractable())
            return (Text["blocked.busy"], Text["blocked.project"]);
        return default;
    }

    private static string GlideHint()
    {
        if (Movement.Climbing)
            return Text["glide.climb"];
        if (!Movement.Gliding)
            return Text["glide.ready"];
        var tuning = Tuning.Current;
        if (Movement.FastGlide)
            return Text["glide.fast"];
        if (tuning.GlideSprint != 0)
        {
            string sprint = HudArt.Binding("Sprint");
            if (sprint != Unbound)
                return Text.Format("glide.sprint", sprint);
        }
#if RATLAB_PRACTICE
        if (Movement.PracticeDive && !Movement.PracticeClassic)
            return RatLab.Practice.FlightPitchCourse.SteeringHint;
#endif
        return Text["glide.wall"];
    }

    private static string Hint(PlayerController actor, Frame s, float active, float wait, float grip)
    {
        if (actor is GhostController ghost)
        {
            if (Projection.VesselFor(ghost))
            {
                string key = HudArt.Binding("Taunt");
                return key == Unbound ? MissingBinding : Text.Format("spirit.possess", key);
            }
            var body = Projection.BodyOf(ghost);
            if (!body)
                return Text["spirit.lost"];
            float distance = Vector3.Distance(ghost.CharacterController.transform.position, body.CharacterController.transform.position);
            if (body.IsHeldByChef)
                return Text.Format("spirit.held", distance);
            if (distance > RatStatus.Reach)
                return Text.Format("spirit.far", distance);
            if (!RatStatus.ClearPath(ghost, body))
                return Text["spirit.blocked"];
            if (body.IsInCage())
                return Text["spirit.caged"];
            return ghost.HeldObject ? Text["spirit.drop"] : Text["spirit.return"];
        }
        if (actor is ChefController chef)
        {
            bool primary = s.Style != ChefStyle.None;
            bool breath = s.BreathWait >= 0;
            if (Recall.Pending(s.Actor))
                return Text[RatLab.Advanced.Sentry.Holding ? "chef.recalling-held" : "chef.recalling"];
            if (grip > 0)
                return Text["chef.no-grab"];
            if (chef.IsHoldingItem && s.Style == ChefStyle.Hunter)
                return "";
            if (chef.IsHoldingItem)
                return primary ? Text["chef.empty-hands"] : breath ? Text["chef.breath-empty"] : "";

            if (breath && s.HiddenActor == s.Actor && s.HiddenUntil > actor.NetworkManager.ServerTime.Time)
                return primary ? Text["chef.breath-skill"] : Text["chef.breath"];
            if (s.Style == ChefStyle.Scarecrow && FieldEffects.DecoyFor(s.Actor))
            {
                if (!RatLab.Advanced.Sentry.Holding)
                    return Text["chef.recall"];
                return _recallHint.Text;
            }

            if (!primary || wait > 0)
                return "";
            return s.Style switch
            {
                ChefStyle.Cloak => Text.Format("chef.cloak", CloakRules.Cooldown),
                ChefStyle.Scarecrow => Text.Format("chef.scarecrow", Balance.ScarecrowSeconds),
                ChefStyle.Hunter => Text.Format("hunt.ready", Tuning.Current.HuntSeconds),
                _ => Text.Format("chef.listen", Listen.Windup, Listen.ScanSeconds)
            };
        }
        if (s.Job == Job.Glider)
            return GlideHint();
        if (s.Job == Job.Mole)
            return s.Wait > 0 ? Text.Format("mole.meal", Shepherd.MealReduction) : Text["mole.report"];
        if (s.Job == Job.Scout && active > 0)
            return Text["scout.active"];
        if (s.Job is Job.Scout or Job.Medium && active == 0f &&
            s.Energy < (s.Job == Job.Scout ? Balance.ScanSeconds : Balance.SpiritSeconds))
        {
            // 储备足够就能重开，回充等待只管何时开始补充。起手仍等房主确认。
            if (s.Wait > 0f && wait <= 0f)
                return Text["blocked.unavailable"];
            int delay = Mathf.CeilToInt(s.Cooldown);
            if (wait <= 0f)
                return delay > 0 ? Text.Format("meter.recharge", delay) : Text["meter.recharging"];
            int ready = Mathf.CeilToInt(wait);
            return delay > 0 ? Text.Format("meter.recharge-wait", delay, ready) : Text.Format("meter.wait", ready);
        }
        if (s.Job is Job.Trickster or Job.Fighter && active > 0)
            return "";
        if (s.Job == Job.Fighter && wait > 0)
            return Text.Format("fighter.shared", Tuning.Current.FighterCd);
        if (wait > 0)
            return "";
        var mouse = (RatController)actor;

        return s.Job switch
        {
            Job.None when s.RotationAt > 0 => Text["wildcard.idle"],
            Job.Fighter when s.EscapeLock > 0 => Text["fighter.immune"],
            Job.Fighter => Text.Format("fighter.ready", Balance.StaminaSeconds),
            Job.Trickster => Text.Format(mouse.EnteredObject ? "trickster.bowl" : "trickster.ready", Balance.BoostSeconds),
            Job.Scout => Text["scout.ready"],
            Job.Shaman => Text["shaman.ready"],
            Job.Medium => Text["spirit.ready"],
            Job.Magician when mouse.IsInCage() => Text.Format("swap.caged", Tuning.Current.SwapCost),
            Job.Magician => Text.Format("swap.ready", Tuning.Current.SwapCost),
            _ => ""
        };
    }
}
