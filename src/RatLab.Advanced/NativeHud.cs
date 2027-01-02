using System;
using System.Collections.Generic;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace RatLab.Advanced;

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
    private static readonly SpareActionRow QuietStepRow = new();
    private static StatusLine _result, _boost, _immunity, _injury, _hunt, _huntCost, _cageMove, _silent, _warden;
    private static string _originalPrompt, _promptAction, _promptControl, _promptTerm;
    private static (Job Job, ChefStyle Style, bool Busy, bool Tug, int Presses, int EscapePresses, bool Immune,
        bool Hunting, bool Following, bool CanAnalyze, byte Tier, Cue Cue, bool Unavailable, bool Interacting,
        double JumpUntil, string Taunt, bool ChefStunned, bool NoGrab, bool Center) _lastSkill;
    private static SlicedFilledImage _struggleBar;
    private static Image _struggleTrack;
    private static (string Language, bool Escape, int Left, string Label) _struggleText;
    private static Color _trackColor;
    private static float _fullUntil;
    private static ((string Id, string Key, string Language, TMP_FontAsset Font,
        float Min, float Max, float Width, Vector2 Canvas) Input, string Label) _heldHint;
    private static (string Language, string Path, string Binding, string Text)
        _takeHint;
    private static string _watchingHint;
    private static (string StatusKey, int Seconds, string Key, string Language) _lastCageBar;
    private static GameScreen _screen;
    private static Meter _primary, _secondary;
    // _cooledAt 是上一帧看到的冷却几时走完。
    private static float _pop, _denied, _until, _nextText, _cooledAt;
    private static int _lastSequence;
    private static uint _announcedRound;
    private static (uint Epoch, Job Viewer, ulong Mole) _announcedRecruit;
    private static (uint Epoch, ulong Actor, double Until) _announcedPuppet;
    private static bool _carried;
    private static Cue _lastCue;
    private static CloakPhase _lastCloak;
    private static bool _cooling;
    private static string _pending, _language, _bannerText, _runWhenFree;
    private static float _bannerUntil;
    private static bool _bannerUrgent;
    private static WildcardCueState _wildcardCue;
    private static readonly Color Amber = new Color32(255, 201, 72, 255);
    private static readonly Color Speed = new Color32(129, 232, 148, 255);
    private static readonly Color Unavailable = new Color32(165, 170, 177, 255);
    // 条上方最多三行，太多就没人看了。谁先画谁占位，刚才的结果总留一行。
    private const int MaxRows = 3;
    private static int _rows, _rowLimit;
    private static Color SkillColor(bool ready, bool active = false) => active ? Amber : ready ? Speed : Unavailable;

    // 保留文档与静态检查使用的职责入口，具体标记在 HudMarkers.cs。
    private static void ShowObjectives(RatController rat) => DrawObjectives(rat);
    internal static void Echo(Cast cast) => DrawEcho(cast);
    internal static void CageMoved(int site) => DrawCageMoved(site);
    internal static void Sentry(Vector3 point) => DrawSentry(point);

    // 原版按动作名缓存显示键。重绑后使这一个缓存失效，隐藏 HUD 时同步退订。
    private sealed class BindingRefresh : MonoBehaviour
    {
        private void OnEnable() => InputSystem.onActionChange += OnChange;
        private void OnDisable()
        {
            InputSystem.onActionChange -= OnChange;
            HudArt.ClearBindings();
        }

        private void OnChange(object source, InputActionChange change)
        {
            if (change != InputActionChange.BoundControlsChanged)
                return;
            HudArt.ClearBindings();
            if (InputController.instance)
                InputController.instance.ClearBindingDisplayCache();
        }
    }

    private sealed class Meter
    {
        public readonly RectTransform Root;
        private readonly RectTransform _cap;
        private readonly SlicedFilledImage _fill;
        private readonly Image _paper;
        private readonly RawImage _icon;
        private string _iconKey;
        private readonly TextMeshProUGUI _name, _value, _key;

        public Meter(float bottom, float width)
        {
            Root = HudArt.Rect(_root, "Ability", Vector2.zero, 0, bottom, width, 45);
            Root.localRotation = Quaternion.Euler(0, 0, 1.5f);
            HudArt.Paint(Root, HudArt.Edge(_screen), Color.black);
            _paper = HudArt.Paint(HudArt.Rect(Root, "Paper", HudArt.Mid, 0, 0, width - 10, 35), _screen.SprintBar.sprite, Unavailable);
            var meter = HudArt.Rect(Root, "Reserve", HudArt.Mid, 0, 0, width - 10, 35);
            _fill = meter.gameObject.AddComponent<SlicedFilledImage>();
            _fill.sprite = _screen.SprintBar.sprite;
            _fill.fillDirection = SlicedFilledImage.FillDirection.Right;
            _fill.raycastTarget = false;
            _icon = RoleIcons.Create(HudArt.Rect(Root, "Role", Vector2.zero, -2, -5.5f, 56, 56));
            _name = HudArt.SingleLine(HudArt.Rect(Root, "Skill", Vector2.zero, 0, 1, 0, 43),
                24, 14, HudArt.Ink);
            _value = HudArt.SingleLine(HudArt.Rect(Root, "Time", Vector2.zero, 0, 1, 0, 43),
                22, 14, HudArt.Ink, TextAlignmentOptions.Right);
            Layout(false);
            _cap = HudArt.Rect(Root, "Keycap", Vector2.zero, width + 8, 2, 84, 41);
            HudArt.Paint(_cap, _screen.SprintBar.sprite, Color.black);
            _key = HudArt.SingleLine(HudArt.Rect(_cap, "Key", HudArt.Mid, 0, 0, 80, 41),
                22, 10, Color.white, TextAlignmentOptions.Center);
        }

        public void Icon(in Frame state) => Icon(state.Job == Job.Chef
            ? Words.StyleKey(state.Style) : Words.JobKey(state.Job));

        public void Icon(string key)
        {
            if (_iconKey == key)
                return;
            _iconKey = key;
            bool hadIcon = _icon.enabled;
            if (key == null)
                _icon.enabled = false;
            else
                RoleIcons.Set(_icon, key);
            if (hadIcon != _icon.enabled)
                Layout(_icon.enabled);
        }

        // 百变鼠轮换和厨师搬笼共用副条。没有图标时，把位置还给名称和读数。
        private void Layout(bool icon)
        {
            _name.rectTransform.SetInsetAndSizeFromParentEdge(RectTransform.Edge.Left, icon ? 58 : 14, icon ? 119 : 144);
            float time = icon ? 179 : 168;
            _value.rectTransform.SetInsetAndSizeFromParentEdge(RectTransform.Edge.Left, time, Root.sizeDelta.x - 14 - time);
        }

        public void Fill(float ratio) => _fill.fillAmount = Mathf.Clamp01(ratio);

        // 状态与读数分离。储备、可见度或进度为零时，底带仍能显示当前状态。
        public void Tint(Color color)
        {
            _fill.color = color;
            _paper.color = Color.Lerp(color, Color.white, .42f);
        }

        public void Set(float ratio, Color color)
        {
            Fill(ratio);
            Tint(color);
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
        private (string Key, string Language, float Value) _last;

        public StatusLine(string name, bool danger = false)
        {
            _label = HudArt.Row(HudArt.Rect(_root, name, Vector2.zero, 6, 0, 660, HudArt.RowHeight));
            if (danger)
                _label.color = HudArt.Danger;
        }

        private bool Place(ref float bottom, bool show)
        {
            show &= _rows < _rowLimit;
            HudArt.Visible(_label, show);
            if (!show)
                return false;
            _rows++;
            if (_label.rectTransform.anchoredPosition.y != bottom)
                _label.rectTransform.anchoredPosition = new Vector2(6, bottom);
            bottom += _label.rectTransform.sizeDelta.y;
            return true;
        }

        public void ShowText(ref float bottom, string text)
        {
            _last = default;
            if (!Place(ref bottom, text != null))
                return;
            HudArt.Set(_label, text);
        }

        public void Draw(ref float bottom, string key, float value = 0)
        {
            if (!Place(ref bottom, key != null))
                return;
            var current = (key, _language, value);
            if (current == _last)
                return;
            _last = current;
            HudArt.Set(_label, Text.Format(key, value));
        }
    }

    private static void Build(GameScreen screen)
    {
        HideStruggleBar();
        HudArt.DestroyOwned(_root);
        HudArt.DestroyOwned(_callout);
        HudArt.DestroyOwned(_goalLock);
        _lockSeconds = 0;
        _screen = screen;
        _root = HudArt.Rect(screen.transform, "RatLab Skill", Vector2.zero, 10, 110, 484, 144);
        _root.gameObject.AddComponent<BindingRefresh>();
        // 和原版饥饿、体力两条一样长，三条对齐。
        var native = (RectTransform)screen.SprintBar.transform.parent;
        float width = native.rect.width * native.lossyScale.x / screen.transform.lossyScale.x;
        _primary = new Meter(0, width);
        _secondary = new Meter(50, width);
        _hint = HudArt.Row(HudArt.Rect(_root, "Hint", Vector2.zero, 6, 59, 660, HudArt.RowHeight));
        _result = new StatusLine("Result");
        _boost = new StatusLine("Boost");
        _immunity = new StatusLine("Immunity");
        _injury = new StatusLine("Injury", danger: true);
        _warden = new StatusLine("Warden");
        _silent = new StatusLine("Silent");
        _hunt = new StatusLine("Hunt", danger: true);
        _huntCost = new StatusLine("HuntCost");
        _cageMove = new StatusLine("CageMove");
        // 跟着原版的任务清单走，它说的是清单上的任务，离开清单就看不懂了。
        _goalLock = HudArt.Row(HudArt.Rect(screen.transform, "RatLab Goal Lock", HudArt.Left, 10, -10, 396, HudArt.RowHeight));
        _callout = HudArt.Rect(screen.transform, "Skill feedback", HudArt.Mid, 0, 132, 830, 65);
        // 正中只放要立刻反应的事，比原版 26 号的状态字大一半。
        // 名字最长 32 个字符，写不下整句时宁可缩小，也不能截掉句尾的「你被抓着」。
        _warning = HudArt.SingleLine(HudArt.Rect(_callout, "Feedback", HudArt.Mid, 0, 0, 815, 60),
            40, 16, Color.white, TextAlignmentOptions.Center, true);
        Hide();
    }

    public static void Reset()
    {
        RestoreMoleMap();
        TaskOutline.Reset();
        _lastSkill = default;
        _lastCageBar = default;
        _lastSequence = 0;
        _lastCue = Cue.None;
        _lastCloak = CloakPhase.None;
        _cooling = false;
        _until = _denied = _pop = _nextText = _bannerUntil = 0;
        _pending = _bannerText = _runWhenFree = null;
        _bannerUrgent = false;
        RoleIntro.Hide();
        Hide();
        ChefChoiceHud.Reset();
        ScoutAlert.Reset();
    }

    public static void Hide()
    {
        HudArt.Visible(_duelRibbon, false);
        HideSkills();
    }

    private static void HideSkills()
    {
        _lastCageBar = default;
        _heldHint = default;
        _takeHint = default;
        HideStruggleBar();
        ChefChoiceHud.Hide();
        TarotHud.Hide();
        RoleIntro.Hide(dismiss: false);
        ClearMoleMarks();
        ClearShepherdTarget();
        ActionPrompt(null, null);
        QuietStepRow.Release();
        _nextText = 0;
        ScoutVision.Hide();
        ScoutAlert.Hide();
        ShowObjectives(null);
        DrawPoisoned(null);
        HudArt.Visible(_root, false);
        HudArt.Visible(_goalLock, false);
        HudArt.Visible(_callout, false);
    }

    public static void Denied()
    {
        _denied = Time.unscaledTime + .28f;
        _nextText = 0;
    }

    // 冷却开始或走完时技能条跳一下，走完还响一声。
    internal static void Pulse(bool ready)
    {
        _pop = Time.unscaledTime + .29f;
        _nextText = 0f;
        if (ready && AudioManager.instance)
            AudioManager.instance.Checkbox_Check.Play();
    }

    internal static void AnalysisStarted()
    {
        _nextText = 0;
        _pop = Time.unscaledTime + .29f;
        Say(Hunter.Text["hunter.found"]);
    }

    private static void RefreshLanguage()
    {
        string language = RatLab.API.TextTable.Language;
        if (_language == language)
            return;
        _language = language;
        _watchingHint = null;
        _nextText = _until = _bannerUntil = 0;
        _pending = _bannerText = _runWhenFree = null;
        _bannerUrgent = false;
        HudArt.ClearBindings();
        if (InputController.instance)
            InputController.instance.ClearBindingDisplayCache();
        ActionPrompt(null, null);
        ShowObjectives(null);
        DrawPoisoned(null);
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
        ClearShepherdTarget();
        // 搬笼标记仍按原版倒计时，换语言只更新文字。
        if (_cageLabel)
        {
            HudArt.ApplyFont(_cageLabel, source, false);
            _cageLabel.fontStyle = FontStyles.Normal;
            HudArt.Set(_cageLabel, Text["cage.marker"]);
        }
    }

    public static void Say(string text, float duration = 1.4f)
    {
        RefreshLanguage();
        _pending = text;
        _until = Time.unscaledTime + duration;
    }

    internal static void Refused(string text)
    {
        Denied();
        Say(text, HudCueRules.ReadSeconds(text, 2f));
    }

    // 突发变化（如被魔术师换走、百变鼠换招）用正中横幅，不顶掉仍在显示的紧急提醒。
    internal static void Announce(string text, bool urgent = false, float duration = 0f, bool whenFree = false)
    {
        RefreshLanguage();
        float now = Time.unscaledTime;
        if (!HudCueRules.CanShowBanner(urgent, now, _bannerUrgent, _bannerUntil))
            return;
        _runWhenFree = whenFree ? text : null;
        _bannerText = whenFree ? null : text;
        _bannerUrgent = urgent;
        _bannerUntil = now + (duration > 0f ? duration : HudCueRules.ReadSeconds(text, 1.5f));
        _nextText = 0f;
    }

    // 只在任务清单下显示实时剩余秒数，避免另一个固定时长的通知与它冲突。
    private static void DrawGoalLock(double until, double server)
    {
        int left = GoalLockRules.DisplaySeconds(until - server);
        HudArt.Visible(_goalLock, left > 0);
        if (left == 0)
            return;
        if (left != _lockSeconds)
        {
            _lockSeconds = left;
            HudArt.Set(_goalLock, Text.Format("goals.lock", left));
        }
        _goalLock.rectTransform.anchoredPosition = new Vector2(10, -HudArt.TaskBottom(_screen) - 10);
    }

    // 原生交互行可能同时显示两套设备。这里按当前设备的有效路径更新单键提示。
    private static string BoundHint(string control, string key,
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

    // 越靠前越贴近技能条，三行写满以后的不写。
    private static void DrawEffects(ref float bottom, in Frame state, RatController rat, ChefController chef,
        float hunt, bool boosted, double server)
    {
        // 只按实际的脱身加速提示。主动解除和技能冷却都不能触发通知。
        if (boosted && state.Job == Job.Puppeteer && Flight.Active(state.BoostUntil - server, Balance.PuppetBoostSeconds))
        {
            var current = (Session.Epoch, state.Actor, state.BoostUntil);
            if (_announcedPuppet != current)
            {
                _announcedPuppet = current;
                Announce(Text[PuppetEscape], urgent: true);
            }
        }

        _injury.ShowText(ref bottom, rat && state.TrapMeters > 0 ? CareHint.Injury : null);
        bool waiting = chef && FieldEffects.DecoyFor(state.Actor) && RatLab.Advanced.Sentry.Holding &&
            !Recall.Pending(state.Actor);
        _warden.ShowText(ref bottom, waiting ? chef.IsHoldingItem || chef.HeldRat ? Text["sentry.hands"] :
            BoundHint(UseControl, "sentry.take", ref _takeHint) :
            rat && RatLab.Advanced.Sentry.Held(rat) ? Text["sentry.held"] : null);

        int seconds = rat ? Mathf.CeilToInt(hunt) : 0;
        _hunt.Draw(ref bottom, seconds > 0 ? "hunt.warning" : null, seconds);
        _silent.Draw(ref bottom, hunt > 0f && HuntRules.Silent(state.HuntTier) ? rat ? "hunt.silent" : "hunt.silent-chef" : null);
        if (chef && chef.HeldRat && state.CarryBoost > 0)
            _boost.Draw(ref bottom, "chef.carry", state.CarryBoost);
        else
            _boost.Draw(ref bottom, chef && state.Style == ChefStyle.Hunter && hunt > 0 && !chef.IsHoldingItem &&
                Hunt.OnTrail && Hunter.Synced ? "hunt.faster" : null);
        bool tiring = seconds > 0 && !(boosted && state.Job == Job.Fighter) && !rat.IsHeldByChef &&
            Hunter.Synced && HuntRules.Pressure(state.HuntTier, Hunter.PressurePerRat) > 0;
        _huntCost.Draw(ref bottom, tiring ? "hunt.drain" : null);
    }

    public static void Draw(PlayerController actor, Frame state, float age, bool? knownInCage = null)
    {
        RefreshLanguage();
        var screen = GameCanvas.instance.GetScreen<GameScreen>();
        if (!_root || _screen != screen || _root.parent != screen.transform)
            Build(screen);
        double server = actor.NetworkManager.ServerTime.Time;
        var duel = DrawDuel(state, server);
        if (GambleView.Active || Exile.Contains(state.Actor) || duel is DuelPhase.Active or DuelPhase.Hit ||
            (duel == DuelPhase.Lost && state.Job == Job.Chef))
        {
            // 只收起进场者的技能。放逐者留在餐厅，仍能看到自己的冷却和搬笼。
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
        if (!LocalView.IsMole)
            GoalLock.Hint(actor, screen, Text);
        bool roles = state.Phase == Phase.Match;
        bool chef = roles ? state.Job == Job.Chef : actor is ChefController;
        bool ghost = actor is GhostController;
        var role = roles ? RoleRuntime.Of(state) : null;
        bool dead = state.Job == Job.Ghost || (ghost && role == null) ||
            (actor is RatController mouse && mouse.RatStateVar.Value == RatController.RatState.Dead);
        bool watching = roles && !dead && actor is RatController shell && PuppetView.Watching(shell);
        if (watching != _carried)
        {
            // 突然动不了，或替他挨了一抓，都要当场知道。
            _carried = watching;
            if (watching)
                Announce(Text.Format("puppet.taken", Words.JobName(Job.Puppeteer)), urgent: true);
            else if (roles && !dead && actor is RatController { IsHeldByChef: true })
                Announce(Text["puppet.blocked"], urgent: true);
        }
        bool playing = roles && !dead && !watching;
        bool mole = playing && state.Job == Job.Mole;
        var shepherd = playing && chef && state.Style == ChefStyle.Shepherd ? actor as ChefController : null;
        bool recruited = shepherd && state.MoleOwnerPlusOne != 0 && state.Cue != Cue.MoleDown;
        var localRat = playing ? actor as RatController : null;
        DrawQuietStep(screen, state.Job == Job.Wisp ? localRat : null);
        bool tug = localRat && localRat.IsHeldByChef && InputController.instance && GameCamera.instance &&
            localRat.CanControlCharacter() && Tug.CanPull(localRat);
        bool taunt = localRat && (tug || (role != null ? !role.Passive : state.Job != Job.None));
        bool hunting = playing && role == RoleRuntime.Of(ChefStyle.Hunter) && state.HuntUntil > server;
        bool canAnalyze = hunting && Hunt.CanAnalyze;
        // 放开 Ghost 的职业变成幽灵后也按同一个键。
        string control = taunt || (playing && role is { Side: RatLab.API.RoleSide.Rats, Passive: false }) ? "Taunt" :
            canAnalyze ? UseControl : null;
        if (control == null && _promptAction != null)
        {
            ActionPrompt(null, null);
            _nextText = 0;
        }
        bool primary = playing && (chef ? state.Style != ChefStyle.None : state.Job != Job.None);
        bool cageMove = playing && chef && state.MoveWait >= 0;
        bool wildcard = playing && !mole && state.RotationAt > 0;
        bool teach = playing && !ghost && duel == DuelPhase.None && !ChefChoice.Pending &&
            !GameManager.instance.InTestModeVar.Value && InputController.instance;
        var recruit = (Session.Epoch, state.Job, state.MoleOwnerPlusOne);
        // 登记过的职业等本局数值到了再教，文案里的数字才不会先显示默认值。
        if (teach && (role == null || RoleRuntime.Sheet != null) &&
            ((_announcedRound != Session.Epoch && actor.CanControlCharacter()) ||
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
            RatLab.API.Panel.Notify(Text["round.released"]);
        }
        if (_lastCue == Cue.MoleDown && state.Cue != Cue.MoleDown)
            _lastCue = Cue.None;
        if ((mole || recruited) && _announcedRecruit != recruit)
        {
            _announcedRecruit = recruit;
            _nextText = 0;
            if (mole)
                Announce(Text["round.mole"], duration: 2.5f);
            else
                Say(Text["round.recruited"], 2.5f);
        }
        RoleIntro.Draw(screen, state, teach);
        HudArt.Visible(_root, true);
        HudArt.Visible(_primary.Root, primary);
        HudArt.Visible(_secondary.Root, cageMove || wildcard);
        _secondary.Root.anchoredPosition = new Vector2(0, primary ? 50 : 0);
        float top = (primary ? 50 : 0) + (cageMove || wildcard ? 50 : 0) + 9;
        _rows = 0;
        _rowLimit = Time.unscaledTime < _until ? MaxRows - 1 : MaxRows;
        // 自己的技能为什么用不了排在最下面，贴着技能条。没字就不占位，上面的字才不会悬空。
        bool hinted = roles && !dead && !string.IsNullOrEmpty(_hint.text);
        HudArt.Visible(_hint, hinted);
        if (hinted)
        {
            _hint.rectTransform.anchoredPosition = new Vector2(6, top);
            top += HudArt.RowHeight;
            _rows++;
        }
        float hunt = Left(state.HuntUntil, server);
        var cloak = chef && state.Cloak != CloakPhase.None && state.CloakActor == state.Actor
            ? CloakRules.AtTime(state.Cloak, Math.Max(0d, server - state.CloakAt), Phantom.EnterSeconds, Phantom.ExitSeconds)
            : CloakPhase.None;
        float active = Left(state.BoostUntil, server);
        float signal = chef && !primary ? 0 : Left(state.CueUntil, server);
        // 内鬼死亡或掉线没有 CueUntil。机器厨师数完倒计时仍在追，看不见了房主才撤。
        var cue = signal > 0 || state.Cue is Cue.MoleDown or Cue.Watched ? state.Cue : Cue.None;
        if (cue == Cue.Watched && !localRat)
            cue = Cue.None;
        bool targeted = localRat && cue is Cue.Windup or Cue.Listening or Cue.Detected or Cue.FollowWindup or Cue.Rooted or Cue.Watched;
        bool escaped = localRat && _runWhenFree != null && Time.unscaledTime < _bannerUntil;
        // 侦察员的剪影和警觉都不等房主的收招帧，进笼当帧就收。
        bool inCage = localRat && (state.Job == Job.Scout || hunt > 0 || targeted || state.TrapMeters > 0 || escaped) &&
            (knownInCage ?? localRat.IsInCage());
        bool canRun = (targeted || escaped) && !inCage && !localRat.IsStunnedOrDead() && RatStatus.Free(localRat);
        // 成功消息可能先于原版松手或出笼。能跑了才提醒，一旦再被抓就收掉，不在下一次放手时补播。
        if (escaped)
        {
            if (canRun)
                _bannerText = _runWhenFree;
            else if (_bannerText != null)
                _bannerUntil = 0;
        }
        if (targeted && !canRun)
            cue = Cue.None;
        bool boosted = localRat && active > 0 && !inCage && !localRat.IsHeldByChef && !localRat.IsStunnedOrDead();
        DrawEffects(ref top, state, localRat, chef ? actor as ChefController : null,
            inCage ? 0 : hunt, boosted, server);
        int immunity = chef ? Mathf.CeilToInt(state.EscapeLock - age) : 0;
        _immunity.Draw(ref top, immunity > 0 ? "chef.immune" : null, immunity);
        // 左下只排个人状态。任务倒计时随左上清单移动。
        DrawGoalLock(Plugin.Active ? GoalLock.Until : state.GoalLockUntil, server);
        // 灵体和普通鼠都按房主发给本人的倍率显示，离体时不再查原身周围的碰撞体。
        int multiplier = HudCueRules.CageMultiplier(state, playing);
        if (multiplier > 0)
            _cageMove.Draw(ref top, "cage.hunger", multiplier);
        else
            _cageMove.Draw(ref top, chef ? CageHint.Reason(actor as ChefController) : null);
        ScoutAlert.Draw(screen, state.Job == Job.Scout ? localRat : null, inCage);
        DrawPoisoned(playing ? localRat : null);
        var view = (RectTransform)screen.transform;
        var area = view.rect;
        if (!playing)
        {
            HudCueRules.ObserveWildcard(Session.Epoch, false, 0d, server, ref _wildcardCue);
            _result.ShowText(ref top, null);
            PlaceRoot(screen, view, area, chef, ghost, top);
            ShowObjectives(null);
            HideStruggleBar();
            ClearMoleMarks();
            ClearShepherdTarget();
            ScoutVision.Hide();
            HudArt.Visible(_callout, false);
            if (watching)
            {
                _hint.color = Color.white;
                _watchingHint ??= Text.Format("puppet.watching", Words.JobName(Job.Puppeteer));
                HudArt.Set(_hint, _watchingHint);
                _nextText = 0;
            }
            return;
        }

        float now = Time.unscaledTime;
        // 被抱或眩晕可能先于房主的收招帧。剪影通过本机复核后，才给同一只鼠标任务。
        RatController scout = null;
        if (state.Job == Job.Scout && active > 0f)
        {
            if (ScoutVision.Show(inCage: inCage))
                scout = localRat;
        }
        else if (recruited)
            ScoutVision.ShowMole(shepherd, state);
        // 离体和死后借尸时，原身和鼠尸的轮廓由 MediumView 画，这里不能再清掉。
        else if (ghost && state.Job == Job.Medium)
        {
        }
        // 守望者隔着墙也看得到自己的机器厨师，从派出到退场都算，抓着鼠等接手时也在。机器一撤，下面的分支当帧收掉。
        else if (actor && HudCueRules.SeesWarden(chef, actor.NetworkObjectId, FieldEffects.WardenOwner))
            ScoutVision.ShowMachine(FieldEffects.ChefDouble);
        // 选中自己就不描边。
        else if (role != null && RoleRuntime.View.Target is { } chosen && chosen && chosen.NetworkObjectId != state.Actor)
            ScoutVision.ShowTarget(chosen);
        else
            ScoutVision.Hide();
        ShowObjectives(scout);

        float wait = Mathf.Max(0f, state.Wait - age);
        bool charged = role?.Reserve != null;
        // 服务器截止时刻已过、收招帧尚未到达时，不能把上一帧的余量当作可用储备。
        if (role?.Reserve is { } store && state.BoostUntil > 0 && active == 0f && RoleRuntime.Sheet is { } sheet)
        {
            float rest = sheet.Of(store.Rest);
            state.Energy = 0f;
            state.Cooldown = Left(state.BoostUntil + rest, server);
            state.Wait = rest + store.MinStart * sheet.Of(store.Refill);
            wait = Left(state.BoostUntil + state.Wait, server);
        }
        else if (charged)
            state.Cooldown = Mathf.Max(0f, state.Cooldown - age);
        float grip = Mathf.Max(0f, state.GripLock - age);
        // 厨师主技能和被抱时也能放的技能，动作提示与按键共用本帧剩余时间。
        if (chef || (tug && role != null && RoleGate.TakesTug(role)))
            state.Wait = wait;
        bool cooling = primary && !recruited && state.Wait > 0f;
        if (cooling != _cooling)
        {
            _cooling = cooling;
            // 自己管冷却的职业可能没走完就先收起倒计时，枪手放下枪时就是。那不算好了，不响。一秒以内是两边时钟的出入。
            bool early = role is { OwnCooldown: true } && now < _cooledAt - 1f;
            Pulse(ready: !cooling && !early);
        }
        _cooledAt = now + state.Wait;
        // 换招、拿放物品、被抓和追猎结束时，立即撤下上一帧的动作名。
        bool busy = actor is ChefController chefActor ? chefActor.IsHoldingItem || chefActor.HeldRat :
            localRat && (localRat.IsHeldByChef || localRat.HeldObject || localRat.EnteredObject);
        // 同轮报点可能标出多只鼠。只用本人帧里的传送截止时间提示一次。
        double jumpUntil = recruited && ShepherdJump.Revealing(shepherd, state.BoostUntil) ? state.BoostUntil : 0;
        if (jumpUntil > 0 && jumpUntil != _lastSkill.JumpUntil)
        {
            _pop = now + .29f;
            if (AudioManager.instance)
                AudioManager.instance.Checkbox_Check.Play();
        }
        bool interacting = jumpUntil > 0 && actor.GetCurrentInteractable();
        bool following = hunting && !busy && Hunt.OnTrail;
        bool stunned = localRat && localRat.IsStunnedOrDead();
        bool unavailable = stunned || (localRat && RatStatus.Restrained(localRat));
        float chefStun = chef && actor is ChefController stunChef ? ChefStun.Left(stunChef) : 0f;
        bool noGrab = chef && grip > 0f && !Recall.Pending(state.Actor);
        // 和房主采用相同的先后：被抱时也能放的技能先试，此刻放不成才写怎么挣扎。一次按键不能提示两个动作。
        bool struggling = tug && (role == null || !RoleGate.TakesTug(role) || cooling || RoleRuntime.View.BlockedBy != null);
        string tauntPath = tug ? HudArt.Binding("Taunt", pathOnly: true) : null;
        // 冷却或免疫时开始的半组先按完，下一组才从零开始累计挣脱。
        int escapePresses = struggling && state.Job == Job.Fighter && state.Wait == 0 && state.EscapeLock == 0 &&
            !LocalView.OrdinaryHalf ? Fighter.EscapePresses : 0;
        if (struggling && tauntPath != Unbound)
            DrawStruggleBar(localRat, state, now, escapePresses);
        else
            HideStruggleBar();
        var skill = (state.Job, state.Style, busy, tug, state.Struggle, escapePresses,
            state.EscapeLock > 0, hunting, following, canAnalyze, state.HuntTier, cue, unavailable, interacting, jumpUntil,
            tauntPath, chefStun > 0f, noGrab, _struggleBar != null);
        bool refresh = now >= _nextText || skill != _lastSkill || cloak != _lastCloak;
        float calloutScale = PlaceCallout(area);
        TickMoleMarks(mole, server);
        TickShepherdTarget(shepherd, jumpUntil > 0 ? active : 0f, server, refresh, interacting);
        if (refresh)
        {
            if (primary)
                _primary.Icon(state);
            _lastSkill = skill;
            _lastCloak = cloak;
            _nextText = now + .07f;
        }
        if (cageMove)
            DrawCageMove(state, age, cloak != CloakPhase.None, refresh, busy);
        else
        {
            _lastCageBar = default;
            if (wildcard)
            {
                float left = Left(state.RotationAt, server);
                float rotation = RoleRuntime.Number(Job.Wildcard, Wildcard.Rotation);
                _secondary.Set(left / rotation, left > 0 && primary ? Amber : Unavailable);
                if (refresh)
                {
                    string value = left > 0 ? Text.Format("wildcard.next", Mathf.CeilToInt(left)) :
                        ghost ? Text["wildcard.return"] : Text["wildcard.switching"];
                    _secondary.Icon(Words.JobKey(Job.Wildcard));
                    _secondary.Label(Words.JobName(Job.Wildcard), value, null);
                }
            }
        }
        var (warnWildcard, rotatedWildcard) = HudCueRules.ObserveWildcard(Session.Epoch, wildcard, state.RotationAt, server,
            ref _wildcardCue);
        if (warnWildcard && AudioManager.instance)
            AudioManager.instance.Popup_Appear.Play();
        if (rotatedWildcard)
        {
            string switched = state.Job == Job.None ? Text["wildcard.rotated-none"]
                : Text.Format("wildcard.rotated", Words.JobName(state.Job));
            Announce(switched, urgent: false, duration: HudCueRules.ReadSeconds(switched, 1.5f));
        }
        if (chefStun <= 0f && TryDrawShepherdCallout(cue))
            _callout.localScale *= calloutScale;
        else
            Feedback(state, chef, chefStun, cue, signal, refresh, calloutScale, localRat && !mole && AimFx.GambleThreatens(localRat));
        _rowLimit = MaxRows;
        _result.ShowText(ref top, now < _until ? _pending : null);
        PlaceRoot(screen, view, area, chef, ghost, top);
        // 傀儡师的 BoostUntil 给脱身加速和效果栏，技能条是否正在生效看当前是否披着伪装。
        float roleActive = state.Job == Job.Puppeteer
            ? localRat && (Puppet.IsActor(localRat) || Puppet.IsPropActor(localRat)) ? float.PositiveInfinity : 0f
            : active;
        if (struggling)
        {
            // 普通鼠没有技能条，有些被动职业保留自己的条。被抱时的操作说明都要写。
            bool own = OwnBar(role);
            if (own)
                DrawRole(role, actor, state, roleActive, wait, grip, refresh);
            DrawHeld(state, primary && !own, wait, age, refresh);
            return;
        }
        // 真人抱鼠优先显示挣扎或换位。其余受困时保留解夹和机器厨师提示，撤下旧技能动作。
        if (unavailable && !OwnBar(role))
        {
            ActionPrompt(null, null);
            if (primary)
            {
                _primary.Set(0, Unavailable);
                _primary.Label(Words.JobName(state.Job), Text["blocked.unavailable"], null);
            }
            string hint = "";
            if (Puppet.IsShell(localRat))
                hint = Text["puppet.carried"];
            else if (primary && stunned)
                hint = Text["blocked.stunned"];
            else if (primary && state.Job == Job.Magician)
                hint = Magician.Text["magician.blocked"];
            HudArt.Set(_hint, hint);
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
        _hint.color = Color.Lerp(Color.white, HudArt.Danger, deny);

        if (role != null)
            DrawRole(role, actor, state, roleActive, wait, grip, refresh);
    }

    // 鼠的原版按键栏没有厨师的趴下键。只借空行，判定和包扎优先。
    private static void DrawQuietStep(GameScreen screen, RatController rat)
    {
        if (rat && TimingCheck.Ready && !TimingCheckHud.Visible && !BreakFree.Visible && Wisp.CanShowStep(rat))
        {
            string key = HudArt.Binding("Prone");
            if (key != Unbound)
            {
                QuietStepRow.Show(screen, key, Wisp.Text[QuietStep.On(rat) ? "wisp.stop" : "wisp.start"]);
                return;
            }
        }
        QuietStepRow.Release();
    }

    // 原版画面和行自身都会调用 UpdateText。覆盖词非空时，每次都会写回默认动作。
    [HarmonyPrefix, HarmonyPatch(typeof(InteractElement), nameof(InteractElement.UpdateText))]
    private static bool KeepAction(InteractElement __instance, ref string ___lastControlName)
    {
        if (!__instance.Enable || string.IsNullOrEmpty(__instance.ControlName))
            return true;
        if (IsControl(__instance, "ShowTodo") && LocalView.IsMole)
        {
            // 内鬼仍能按原键看平面图。归队时让原版重新取任务键的说明。
            ___lastControlName = null;
            HudArt.Set(__instance.ControlText, InputController.instance.GetActionDisplayString(__instance.ControlName));
            HudArt.Set(__instance.InteractText, SokTerms.label_floorplan.Translate());
            return false;
        }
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
        var input = InputController.instance;
        if (!LocalView.HasRoles || !__instance.ControlText || !input)
            return true;

        // 从物品行切回默认动作时，原版可能仍缓存旧键名。只让这一行重新取键和描述。
        string text = input.GetActionDisplayString(__instance.ControlName);
        if (__instance.ControlText.text != text ||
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
        var input = InputController.instance;
        string key = action != null && input && !string.IsNullOrEmpty(control) ? input.GetActionDisplayString(control) : null;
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

    // GameScreen.Update 每帧先清文字，再写原版交互。同一帧重画时也认得自己刚写的那一句。
    private static bool CanUseStruggleBar(PlayerController actor, SlicedFilledImage bar)
    {
        if (!bar || !_screen || _screen.StatusBar != bar || !_screen.StatusBarText || (actor && actor.GetCurrentInteractable()))
            return false;
        string text = _screen.StatusBarText.text;
        return string.IsNullOrEmpty(text) || (_struggleBar == bar && text == _struggleText.Label);
    }

    private static void DrawStruggleBar(RatController rat, in Frame state, float now, int escapePresses)
    {
        var bar = _screen.StatusBar;
        if (!CanUseStruggleBar(rat, bar))
        {
            SetStruggleBar(null);
            return;
        }
        bool escape = escapePresses > 0;
        // 普通挣扎按完两下时房主计数已归零，短暂亮满一次。格斗家只画整次挣脱的累计进度。
        if (escape || state.Struggle != 0 || _struggleBar != bar || _lastSkill.Job != state.Job)
            _fullUntil = 0;
        else if (_lastSkill.Presses == 1 && _lastSkill.EscapePresses == 0)
            _fullUntil = now + .14f;
        SetStruggleBar(bar);
        int total = escape ? escapePresses : 2;
        int count = now < _fullUntil ? total : state.Struggle;
        int left = total - count;
        if (_struggleText.Language != _language || _struggleText.Escape != escape || _struggleText.Left != left)
        {
            string label = left == 0 ? Text["action.struggle"] :
                left == 1 ? Text[escape ? "escape.last" : "struggle.last"] :
                Text.Format(escape ? "escape.more" : "struggle.more", left);
            _struggleText = (_language, escape, left, label);
        }
        HudArt.Set(_screen.StatusBarText, _struggleText.Label);
        bar.fillAmount = count / (float)total;
        bar.transform.parent.localScale = Vector3.one;
    }

    // 同帧松手又抓回时，本机可能从未见过自由状态。连同上次的满条一起撤掉待播提示。
    internal static void NewGrip()
    {
        if (_runWhenFree != null)
            _bannerUntil = 0;
        HideStruggleBar();
    }

    private static void HideStruggleBar()
    {
        var bar = _struggleBar;
        if (ReferenceEquals(bar, null))
            return;
        var actor = GameManager.instance ? GameManager.instance.GetControlledPlayerController() : null;
        if (CanUseStruggleBar(actor, bar))
        {
            HudArt.Set(_screen.StatusBarText, string.Empty);
            bar.fillAmount = 0;
            bar.transform.parent.localScale = Vector3.zero;
        }
        SetStruggleBar(null);
    }

    private static string HeldHint(string id, string key)
    {
        // 原版行能同时列出两种设备。短提示始终只写当前设备的绑定。
        key ??= HudArt.Binding("Taunt");
        if (key == Unbound)
            return Text["binding.taunt-missing"];
        if (key.Length <= 10)
            return Text.Format(id, key);

        // 技能条每 0.07 秒刷新。长键名只保留最近一行的测量结果，换字库、尺寸或文案后再量。
        float width = _hint.rectTransform.rect.width;
        var size = _screen.transform is RectTransform canvas ? canvas.rect.size : Vector2.zero;
        var input = (id, key, _language, _hint.font, _hint.fontSizeMin, _hint.fontSizeMax, width, size);
        if (_heldHint.Input == input)
            return _heldHint.Label;
        string hint = Text.Format(id, key);
        // 特别长的设备名称在最小字号下仍放不进一行时，保留原版键帽，说明里用操作名。
        if (_hint.GetPreferredValues(hint).x * _hint.fontSizeMin > width * _hint.fontSizeMax)
            hint = Text.Format(id, Text["binding.taunt"]);
        _heldHint = (input, hint);
        return hint;
    }

    private static void DrawHeld(in Frame state, bool primary, float wait, float age, bool refresh)
    {
        string action = _lastSkill.Taunt == Unbound ? null : Text["action.struggle"];
        string key = ActionPrompt("Taunt", action);
        int required = _lastSkill.EscapePresses;
        bool showEscape = required > 0 && !_lastSkill.Center;
        if (refresh)
        {
            _hint.color = Color.white;
            // 救援条让给别的交互时，左下角才补按键说明和挣脱进度。
            HudArt.Set(_hint, _lastSkill.Center ? "" : HeldHint(showEscape ? "struggle.escape" : "struggle.tug", key));
        }
        if (!primary)
            return;
        float ratio = showEscape ? state.Struggle / (float)required :
            RoleRuntime.Of(state)?.Reserve == null && state.Wait > 0 && state.Cooldown > 0 ? 1f - wait / state.Cooldown : 0f;
        _primary.Set(ratio, SkillColor(required > 0 && _lastSkill.Taunt != Unbound));
        if (!refresh)
            return;
        _primary.Root.localScale = Vector3.one;
        _primary.Root.anchoredPosition = Vector2.zero;
        string value = showEscape ? Text.Format("meter.struggle", state.Struggle, required) :
            state.Wait > 0 ? Text.Format("meter.cooldown", Mathf.Max(1, Mathf.CeilToInt(wait))) :
            state.Job == Job.Fighter && state.EscapeLock > 0 ?
                Text.Format("meter.immunity", Mathf.Max(1, Mathf.CeilToInt(state.EscapeLock - age))) :
            Text["blocked.held"];
        _primary.Label(Words.JobName(state.Job), value, null);
    }

    internal static void ShepherdJumped(bool success)
    {
        _nextText = 0;
        if (!success)
            Denied();
        Say(ShepherdRole.Text[success ? "shepherd.jumped" : "shepherd.blocked"]);
    }

    private static void DrawCageMove(in Frame state, float age, bool cloaked, bool refresh, bool holding)
    {
        string key = HudArt.Binding(UseControl);
        var bar = HudCueRules.CageMoveBar(true, true, state.MoveWait, age, Tuning.Current.CageCd, holding, cloaked,
            key != Unbound);
        _secondary.Set(bar.Fill, SkillColor(bar.Ready));
        var shown = (bar.StatusKey, bar.CooldownSeconds, key, _language);
        if (refresh || shown != _lastCageBar)
        {
            _lastCageBar = shown;
            string text = bar.CooldownSeconds > 0
                ? Text.Format(bar.StatusKey, bar.CooldownSeconds)
                : Text[bar.StatusKey];
            _secondary.Icon(null);
            _secondary.Label(Text["cage.name"], text, key);
        }
    }

    private static float Left(double until, double now) => Mathf.Max(0f, (float)(until - now));

    private static void PlaceRoot(GameScreen screen, RectTransform view, Rect area, bool chef, bool ghost, float contentHeight)
    {
        float rootScale = HudArt.FitWidthScale(area, 666f);
        float topLimit = area.height - 16f;
        float taskBottom = HudArt.TaskBottom(screen);
        if (taskBottom > 0f)
            topLimit = Mathf.Min(topLimit, area.height - taskBottom - 12f);
        if (_goalLock && _goalLock.gameObject.activeSelf)
            topLimit = Mathf.Min(topLimit,
                area.height + _goalLock.rectTransform.anchoredPosition.y - _goalLock.rectTransform.sizeDelta.y - 12f);

        float rootX = 10f;
        float rootY = ghost ? 15f : 110f;
        if (chef)
        {
            var panel = screen.RatStatusPanel;
            float desiredY = panel ? Mathf.Max(180f, panel.rect.height + 20f) : 180f;
            float maxY = Mathf.Max(110f, topLimit - contentHeight * rootScale);
            if (desiredY <= maxY)
                rootY = desiredY;
            else if (panel && panel.gameObject.activeInHierarchy)
            {
                // 16 人局鼠状态栏过高时，技能栏让到状态栏右侧并贴近底边，避免在宽屏上撞到左上任务锁。
                float panelRight = view.InverseTransformPoint(panel.TransformPoint(panel.rect.max)).x - area.xMin;
                float shiftedX = Mathf.Max(10f, panelRight + 14f);
                float rightRoom = area.width - shiftedX - 12f;
                if (rightRoom >= 484f * .75f)
                {
                    rootX = shiftedX;
                    rootScale = HudArt.FitWidthScale(new Rect(0f, 0f, rightRoom + 24f, area.height), 666f);
                    rootY = Mathf.Min(110f, Mathf.Max(15f, area.height - 16f - contentHeight * rootScale));
                }
                else
                    rootY = maxY;
            }
            else
                rootY = maxY;
        }
        else
            rootY = Mathf.Min(rootY, Mathf.Max(15f, topLimit - contentHeight * rootScale));

        _root.localScale = Vector3.one * rootScale;
        _root.anchoredPosition = new Vector2(rootX, rootY);
    }

    private static float PlaceCallout(Rect area)
    {
        float scale = HudArt.FitWidthScale(area, _callout.sizeDelta.x);
        float halfH = _callout.sizeDelta.y * .5f * 1.07f * scale;
        float y = TimingCheckHud.Visible || BreakFree.Visible
            ? Mathf.Min(area.height * .2f + 46f + 12f + halfH, area.height * .5f - halfH - 10f)
            : Mathf.Min(132f, area.height * .14f);
        var position = new Vector2(0f, y);
        if (_callout.anchoredPosition != position)
            _callout.anchoredPosition = position;
        return scale;
    }

    internal static string StyleName(ChefStyle style) => Words.StyleName(style);

    private static string Hint(PlayerController actor, Frame s, float active, float wait, float grip)
    {
        if (actor is ChefController)
            return grip > 0 ? Text["chef.no-grab"] : "";
        if (wait > 0)
            return "";

        return s.Job switch
        {
            Job.None when s.RotationAt > 0 => Text["wildcard.idle"],
            _ => ""
        };
    }
}
