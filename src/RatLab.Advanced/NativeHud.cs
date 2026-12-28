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
        ApplyFont(label, source, outlined);
        label.fontSize = size;
        label.color = color;
        label.fontStyle = FontStyles.Bold | FontStyles.Italic;
        label.alignment = align;
        label.raycastTarget = false;
        label.richText = false;
        return label;
    }

    internal static void ApplyFont(TextMeshProUGUI label, TextMeshProUGUI source, bool outlined)
    {
        label.font = FontManager.instance.GetFont(FontType.Regular);
        if (source && source.font == label.font && source.fontSharedMaterial)
            label.fontSharedMaterial = source.fontSharedMaterial;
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
    private static readonly RatLab.API.TextTable Text = new(typeof(NativeHud), "hud");
    internal static string Unbound => Text["binding.unbound"];
    internal static string MissingBinding => Text["binding.missing"];

    private static RectTransform _root, _callout;
    private static TextMeshProUGUI _hint, _warning, _prompt;
    private static StatusLine _boost, _immunity, _injury, _hunt, _huntCost, _echo, _goalLock;
    private static string _originalPrompt, _promptAction, _promptControl;
    private static (Job Job, ChefStyle Style, bool Caged, bool Busy, bool Tug, bool Aiming,
        bool Hunting, bool Following, byte Tier, Cue Cue, bool Stunned, bool Interacting) _lastSkill;
    private static GameScreen _screen;
    private static Meter _primary, _breath;
    private static float _pop, _denied, _until, _nextText;
    private static int _lastSequence;
    private static uint _announcedRound;
    private static (uint Epoch, Job Viewer, ulong Mole) _announcedRecruit;
    private static (uint Epoch, double Until) _announcedHunt;
    private static (uint Epoch, double Until) _announcedLock;
    private static GameMessageElement _lockNotice;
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
            _name = HudArt.Label(HudArt.Rect(Root, "Skill", Vector2.zero, 15, 1, 145, 43), 24, HudArt.Ink);
            _value = HudArt.Label(HudArt.Rect(Root, "Time", Vector2.zero, 165, 1, 176, 43), 22, HudArt.Ink, TextAlignmentOptions.Right);
            _cap = HudArt.Rect(Root, "Keycap", Vector2.zero, 368, 2, 84, 41);
            HudArt.Paint(_cap, _screen.SprintBar.sprite, Color.black);
            FitSingleLine(_name, 16);
            FitSingleLine(_value, 16);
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

    // 每种效果保留自己的文本对象。数值或语言变化时才格式化，结束后不占行。
    private sealed class StatusLine
    {
        private readonly TextMeshProUGUI _label;
        private readonly Color _normal;
        private (string Key, string Language, float Value, int Extra) _last;

        public StatusLine(string name, Color color, int size = 20)
        {
            _normal = color;
            _label = HudArt.Label(HudArt.Rect(_root, name, Vector2.zero, 6, 0, 600, size + 7), size,
                color, TextAlignmentOptions.Left, true);
            FitSingleLine(_label, 16);
        }

        public bool Draw(ref float bottom, string key, float value = 0, int extra = 0, bool negative = false)
        {
            HudArt.Visible(_label, key != null);
            if (key == null)
                return false;
            if (_label.rectTransform.anchoredPosition.y != bottom)
                _label.rectTransform.anchoredPosition = new Vector2(6, bottom);
            bottom += _label.rectTransform.sizeDelta.y;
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
        _screen = screen;
        _root = HudArt.Rect(screen.transform, "RatLab Skill", Vector2.zero, 10, 110, 458, 144);
        _primary = new Meter(0);
        _breath = new Meter(50);
        _hint = HudArt.Label(HudArt.Rect(_root, "Hint", Vector2.zero, 6, 59, 660, 36), 23, Color.white, TextAlignmentOptions.Left, true);
        _boost = new StatusLine("Boost", Speed);
        _immunity = new StatusLine("Immunity", Speed);
        _injury = new StatusLine("Injury", Coral);
        _hunt = new StatusLine("Hunt", HudArt.Gold);
        _huntCost = new StatusLine("HuntCost", HudArt.Gold);
        _echo = new StatusLine("Echo", Coral);
        _goalLock = new StatusLine("GoalLock", Amber, 27);
        FitSingleLine(_hint);
        _callout = HudArt.Rect(screen.transform, "Skill feedback", HudArt.Mid, 0, 132, 830, 65);
        _warning = HudArt.Label(HudArt.Rect(_callout, "Feedback", HudArt.Mid, 0, 0, 815, 60),
            35, HudArt.Gold, TextAlignmentOptions.Center, true);
        FitSingleLine(_warning, 24);
        Hide();
    }

    public static void Reset()
    {
        _lastSequence = 0;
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
        ChefChoiceHud.Hide();
        RoleIntro.Hide(dismiss: false);
        ClearMoleMarks();
        ClearLockNotice();
        ActionPrompt(null, null);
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

    private static void RefreshLanguage()
    {
        string language = RatLab.API.TextTable.Language;
        if (_language == language)
            return;
        _language = language;
        _nextText = _until = 0;
        _pending = null;
        ActionPrompt(null, null);
        ShowObjectives(false);
        // 切语言时，原版会换字库。旧材质只能配原来的字库。
        var source = _screen && _screen.SprintBar ? _screen.SprintBar.GetComponentInChildren<TextMeshProUGUI>(true) : null;
        if (_root)
            foreach (var label in _root.GetComponentsInChildren<TextMeshProUGUI>(true))
                HudArt.ApplyFont(label, source, label.transform.parent == _root);
        if (_warning)
            HudArt.ApplyFont(_warning, source, true);
        RefreshMoleMarks(source);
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

    private static void ClearLockNotice()
    {
        if (_lockNotice)
            Object.Destroy(_lockNotice.gameObject);
        _lockNotice = null;
    }

    // 用原版消息区，给稻草人和敲锅留出中央警告。换身体、重复收帧都不重播。
    private static void DrawGoalLock(ref float bottom, double until, double server)
    {
        int left = GoalLockRules.DisplaySeconds(until - server);
        _goalLock.Draw(ref bottom, left > 0 ? "goals.lock" : null, left);
        if (left == 0)
        {
            ClearLockNotice();
            return;
        }
        var current = (Session.Epoch, until);
        if (_announcedLock == current)
            return;
        _announcedLock = current;
        ClearLockNotice();
        _lockNotice = Object.Instantiate(_screen.GameMessageElementPrefab, _screen.GameMessageParent, false);
        _lockNotice.PlaySoundOnDestroy = false;
        _lockNotice.Timer = 8f; // 原版计到 10 秒收起，短锁到期会提前移除。
        _lockNotice.MessageText.text = Text.Format("goals.paused", left);
    }

    private static void DrawEffects(ref float bottom, in Frame state, RatController rat, ChefController chef,
        float hunt, bool boosted, CloakPhase cloak)
    {
        bool hunting = chef && state.Style == ChefStyle.Hunter && hunt > 0;
        bool freeSprint = boosted && state.Job is Job.Fighter or Job.Strongman;
        int cloakSpeed = CloakRules.SpeedPercent(cloak);
        if (chef && ChefStun.Active(chef))
            _boost.Draw(ref bottom, "strong.stun", negative: true);
        else if (cloakSpeed != 0)
            _boost.Draw(ref bottom, cloakSpeed > 0 ? "cloak.faster" : "cloak.slower", Math.Abs(cloakSpeed), negative: cloakSpeed < 0);
        else if (chef && chef.HeldRat && state.CarryBoost > 0)
            _boost.Draw(ref bottom, "chef.carry", state.CarryBoost);
        else if (hunting && !chef.IsHoldingItem && Hunt.OnTrail)
            _boost.Draw(ref bottom, "hunt.faster", HuntRules.Speed(state.HuntTier));
        else if (freeSprint && state.Job == Job.Strongman)
            _boost.Draw(ref bottom, "strong.fed", Mathf.CeilToInt(Left(state.BoostUntil, rat.NetworkManager.ServerTime.Time)));
        else if (freeSprint)
            _boost.Draw(ref bottom, "fighter.active");
        else if (boosted && state.Job == Job.Trickster && !rat.HeldObject && RatStatus.Free(rat))
            _boost.Draw(ref bottom, "trickster.active", Tuning.Current.Acceleration);
        else
            _boost.Draw(ref bottom, null);

        bool injured = rat && state.TrapMeters > 0;
        string injury = !injured ? null : !RatStatus.Free(rat) ? "trap.paused" :
            rat.IsStunnedOrDead() ? "trap.stunned" : "trap.help";
        _injury.Draw(ref bottom, injury, Mathf.CeilToInt(state.TrapMeters * 10) / 10f);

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

    public static void Draw(PlayerController actor, Frame state, float age)
    {
        RefreshLanguage();
        var screen = GameCanvas.instance.GetScreen<GameScreen>();
        if (!_root || _screen != screen)
            Build(screen);
        if (actor is ChefController owner && ChefChoice.Showing(owner, out var offer, out int seconds))
            ChefChoiceHud.Draw(screen, offer, seconds);
        else
            ChefChoiceHud.Hide();
        GoalLock.Hint(actor, screen, Text);
        bool chef = state.Job == Job.Chef;
        bool ghost = actor is GhostController;
        bool dead = state.Job == Job.Ghost || (ghost && state.Job != Job.Medium) ||
            (actor is RatController mouse && mouse.RatStateVar.Value == RatController.RatState.Dead);
        bool watching = !dead && actor is RatController shell && PuppetView.Watching(shell);
        bool playing = !dead && !watching;
        var puppet = playing && state.Job == Job.Puppeteer ? actor as RatController : null;
        bool mole = playing && state.Job == Job.Mole;
        bool heldSkill = playing && chef && state.Style is ChefStyle.Shepherd or ChefStyle.Bowler;
        var hunter = playing && chef && state.Style == ChefStyle.Hunter ? actor as ChefController : null;
        bool recruited = chef && state.Style == ChefStyle.Shepherd && state.MoleOwnerPlusOne != 0 && state.Cue != Cue.MoleDown;
        bool taunt = playing && actor is RatController && state.Job is not (Job.Glider or Job.None);
        string control = taunt ? "Taunt" : heldSkill || hunter ? "Sprint" : null;
        if (control == null && _promptAction != null)
        {
            ActionPrompt(null, null);
            _nextText = 0;
        }
        bool primary = playing && (chef ? state.Style != ChefStyle.None : state.Job != Job.None);
        bool breath = chef && state.BreathWait >= 0;
        bool wildcard = playing && !mole && state.RotationAt > 0;
        bool teach = playing && !ghost && !ChefChoice.Pending && !GameManager.instance.InTestModeVar.Value && InputController.instance;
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
        if (state.Cue == Cue.MoleDown && _pending == Text["round.recruited"])
            _pending = null;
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
        HudArt.Visible(_hint, !dead);
        _root.anchoredPosition = new Vector2(10, chef ? Mathf.Max(180, screen.RatStatusPanel.rect.height + 20) : ghost ? 15 : 110);
        _breath.Root.anchoredPosition = new Vector2(0, primary ? 50 : 0);
        float top = (primary ? 50 : 0) + (breath || wildcard ? 50 : 0) + 9;
        double server = actor.NetworkManager.ServerTime.Time;
        float hunt = Left(state.HuntUntil, server);
        double cloakElapsed = Math.Max(0d, server - state.CloakAt);
        var cloak = chef && state.Style == ChefStyle.Cloak && state.CloakActor == state.Actor
            ? CloakRules.AtTime(state.Cloak, cloakElapsed) : CloakPhase.None;
        float active = Left(state.BoostUntil, server);
        float signal = chef && !primary ? 0 : Left(state.CueUntil, server);
        // 内鬼死亡是持续状态，没有 CueUntil。复活或换人时要立即撤掉再次策反的按键。
        var cue = signal > 0 || state.Cue == Cue.MoleDown ? state.Cue : Cue.None;
        // 原版 IsInCage 会查询周围的碰撞体。技能限制和追猎提示共用一次结果。
        var localRat = playing ? actor as RatController : null;
        bool checkCage = primary && !SkillRules.CanUseInCage(state.Job);
        if (cue is Cue.Watched or Cue.Devour && !localRat)
            cue = Cue.None;
        bool targeted = localRat && cue is Cue.Detected or Cue.Rooted or Cue.Watched or Cue.Devour;
        bool inCage = localRat && (checkCage || hunt > 0 || targeted) && localRat.IsInCage();
        if (targeted && (inCage || localRat.IsStunnedOrDead() || !RatStatus.Free(localRat)))
            cue = Cue.None;
        if (cue != Cue.Detected && _lastCue == Cue.Detected && _pending == Text["listen.detected"])
            _pending = null;
        int heard = localRat && cue == Cue.Detected ? Mathf.CeilToInt(signal) : 0;
        bool cageBlocked = checkCage && inCage;
        bool boosted = localRat && active > 0 && !inCage && !localRat.IsHeldByChef && !localRat.IsStunnedOrDead();
        DrawEffects(ref top, state, localRat, chef ? actor as ChefController : null, inCage || mole ? 0 : hunt, boosted, cloak);
        int immunity = chef ? Mathf.CeilToInt(state.EscapeLock - age) : 0;
        _immunity.Draw(ref top, immunity > 0 ? "chef.immune" : null, immunity);
        _echo.Draw(ref top, heard > 0 ? "listen.risk" : null, heard);
        _hint.rectTransform.anchoredPosition = new Vector2(6, top);
        // 左下角从下向上排。锁定另占白色操作说明上方的一行，出现时不挤动其他状态。
        if (!dead)
            top += _hint.rectTransform.sizeDelta.y + 4;
        DrawGoalLock(ref top, Plugin.Active ? GoalLock.Until : state.GoalLockUntil, server);
        ShowObjectives(playing && state.Job == Job.Scout && state.BoostUntil > server);
        TickMoleMarks(mole, server);
        if (!playing)
        {
            ScoutVision.Hide();
            HudArt.Visible(_callout, false);
            if (watching)
            {
                _hint.color = HudArt.Gold;
                HudArt.Set(_hint, Text.Format("puppet.watching", Words.JobName(Job.Puppeteer)));
                _nextText = 0;
            }
            return;
        }

        float now = Time.unscaledTime;
        bool winding = cue is Cue.Windup or Cue.FollowWindup;
        bool followUp = chef && state.Style == ChefStyle.Listen && cue == Cue.Heard;
        float decoy = chef && state.Style == ChefStyle.Scarecrow ? FieldEffects.ScarecrowLeft(state.Actor, server) : 0;
        float recall = chef ? Recall.Left(state.Actor, server) : 0;
        bool straining = state.Job == Job.Fighter && actor is RatController fighter && fighter.IsHeldByChef &&
            state.Wait == 0 && state.EscapeLock == 0;
        if (state.Job == Job.Scout && active > 0f)
            ScoutVision.Show();
        else if (state.Job == Job.Medium && actor is GhostController spirit &&
            Projection.BodyOf(spirit) is RatController body && body)
            ScoutVision.Show(body.NetworkObjectId);
        else if (recruited && actor is ChefController shepherd)
            ScoutVision.ShowMole(shepherd, state);
        else
            ScoutVision.Hide();

        float wait = Mathf.Max(0f, state.Wait - age);
        float grip = Mathf.Max(0f, state.GripLock - age);
        var strong = state.Job == Job.Strongman ? localRat : null;
        // 被抱时消耗同一条力量。冲锋的倒计时仍由房主维护，不妨碍拉扯。
        ChefController holder = null;
        bool held = strong && strong.HeldByVar.Value.TryGet(out holder) && holder;
        bool tug = held && holder.IsSpawned && !holder.IsBotVar.Value && holder.HeldRat == strong && !strong.IsStunnedOrDead();
        bool cooling = primary && !recruited && !tug && state.Wait > 0f;
        bool lowPower = strong && state.Energy < (tug ? Tuning.Current.PullCost : Tuning.Current.StrongCost);
        if (cooling != _cooling)
        {
            _cooling = cooling;
            _pop = now + .29f;
            _nextText = 0f;
            if (!cooling && !tug && !cageBlocked && !lowPower && AudioManager.instance)
                AudioManager.instance.Checkbox_Check.Play();
        }
        bool carrying = puppet && Puppet.IsActor(puppet);
        if (puppet && _carrying && !carrying && puppet.HungerAmountVar.Value <= 0 && !winding && now >= _until)
            Say(Text["puppet.exhausted"]);
        // 换招、拿放物品、被抓和追猎结束时，立即撤下上一帧的动作名。
        bool busy = actor is ChefController chefActor ? chefActor.IsHoldingItem || Recall.Pending(state.Actor) :
            localRat && (localRat.IsHeldByChef || localRat.HeldObject || localRat.EnteredObject || lowPower);
        bool interacting = (state.Job == Job.Medium || chef && state.Style == ChefStyle.Bowler) && actor.GetCurrentInteractable();
        bool hunting = hunter && hunt > 0;
        bool following = hunting && !busy && Hunt.OnTrail;
        bool aiming = heldSkill && state.Style == ChefStyle.Bowler && Bowling.Aiming;
        bool stunned = localRat ? localRat.IsStunnedOrDead() : actor is ChefController stunnedChef && ChefStun.Active(stunnedChef);
        var skill = (state.Job, state.Style, cageBlocked, busy, tug, aiming, hunting, following, state.HuntTier, cue, stunned, interacting);
        bool refresh = now >= _nextText || skill != _lastSkill || cloak != _lastCloak || carrying != _carrying;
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
        Feedback(state, chef, cue, signal, now, refresh);
        // 眩晕时原版不接受嘲讽，厨师主技能也被禁用。保留警告和读条，不让旧动作占用按键行。
        if (stunned)
        {
            ActionPrompt(null, null);
            if (primary)
            {
                _primary.Set(0, Coral);
                _primary.Label(chef ? StyleName(state.Style) : Words.JobName(state.Job), Text["blocked.unavailable"], null);
            }
            HudArt.Set(_hint, !chef && primary ? Text["blocked.stunned"] : "");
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
            _primary.Set(signal / Listen.FollowWindow, busy ? Amber : Speed);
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
        bool charged = state.Job is Job.Scout or Job.Medium;
        float ratio = state.Cooldown > 0f ? 1f - wait / state.Cooldown : 1f;
        if (recruited)
            ratio = Mathf.Clamp01(active / ShepherdSwap.Seconds);
        if (puppet && (carrying || !cooling))
        {
            ratio = puppet.HungerAmountVar.Value;
            if (!carrying && !Puppet.CanPay(ratio))
                tint = Coral;
        }
        if (chef && winding)
            ratio = signal / (cue == Cue.FollowWindup ? Listen.FollowWindup : Listen.Windup);
        if (decoy > 0)
            ratio = decoy / Balance.ScarecrowSeconds;
        if (!straining && state.Job is Job.Trickster or Job.Fighter && active > 0f)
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
        if (state.Job == Job.Strongman)
        {
            ratio = tug ? state.Struggle / (float)Struggle.Required : state.Energy / Tuning.MaxPower;
            tint = lowPower ? Coral : cooling ? Amber : Speed;
        }
        if (hunting)
        {
            ratio = hunt / Tuning.Current.HuntSeconds;
            tint = following ? Speed : Blue;
        }
        _primary.Set(ratio, Color.Lerp(tint, Color.white, pulse));

        // 原版键位和交互行可能在两次文案刷新之间变化。
        if (control != null && !refresh)
            _primary.Key(ActionPrompt(control, _promptAction));
        if (refresh)
        {
            string value = cooling ? Text.Format("meter.cooldown", Mathf.Max(1, Mathf.CeilToInt(wait))) : Text["meter.ready"];
            if (puppet)
            {
                DrawPuppet(puppet, carrying, cooling, value);
                return;
            }
            if (strong)
            {
                DrawStrongman(strong, state, tug, lowPower, cooling, value);
                return;
            }
            if (hunter)
            {
                DrawHunter(hunter, state, hunt, following, value, grip);
                return;
            }
            if (heldSkill && actor is ChefController cook)
            {
                DrawHeldSkill(cook, state, cooling, aiming, value);
                return;
            }
            string key = control == null ? HudArt.Binding(chef ? "Sprint" : ghost ? "Taunt" : "Jump") : null;
            if (state.Job == Job.Fighter && !cooling && state.EscapeLock > 0)
                value = Text.Format("meter.immunity", Mathf.CeilToInt(state.EscapeLock));
            if (active > 0f)
                value = Text.Format("meter.remaining", active);
            else if (charged)
                value = Text.Format("meter.reserve", state.Energy);

            if (state.Job == Job.Glider)
                value = Text.Format("meter.stamina", Mathf.CeilToInt(ratio * 100f));
            if (chef && cue == Cue.Windup)
                value = Text.Format("meter.listen", signal);
            if (chef && cue == Cue.FollowWindup)
            {
                value = Text.Format("meter.root", Mathf.CeilToInt(signal * 10) / 10f);
                key = null;
            }
            if (straining)
                value = Text["action.escape"];
            if (decoy > 0)
                value = Text.Format("meter.decoy", decoy);
            if (grip > 0)
                value = Text.Format("meter.no-grab", grip);
            if (recall > 0f)
                value = Text.Format("meter.recall", recall);
            string label = ghost ? Text["meter.spirit"] : chef ? StyleName(state.Style) : Words.JobName(state.Job);
            string hint = Hint(actor, state, active, wait, grip);
            bool ready = !cooling && !(state.Job == Job.Fighter && state.EscapeLock > 0);
            if (actor is RatController rat && !cooling && active == 0f && state.EscapeLock <= 0)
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
                    Job.Trickster => Text["action.decoy"],
                    Job.Fighter when straining => Text["action.escape"],
                    Job.Fighter => Text["action.burst"],
                    Job.Scout when active > 0f => Text["action.stop-scout"],
                    Job.Scout => Text["action.scout"],
                    Job.Medium => Text["action.project"],
                    Job.Shaman => Text["action.lightning"],
                    Job.Magician => Text["action.swap"],
                    _ => null
                };
                key = ActionPrompt(control, ready ? action : null);
            }
            _primary.Label(label, value, key);
            HudArt.Set(_hint, hint);
        }
    }

    // 原版的 UpdateText 会反复把 taunt 行改回“挑衅”。只处理同一个动作，保留拿放和语音。
    [HarmonyPostfix, HarmonyPatch(typeof(InteractElement), nameof(InteractElement.UpdateText))]
    private static void RestoreAction(InteractElement __instance)
    {
        if (!__instance.Enable || string.IsNullOrEmpty(__instance.ControlName))
            return;
        // 原版会把同一行借给拿放物品。切回表情时可能仍缓存 E，跟随当前绑定还原。
        if (LocalView.InMatch && __instance.ControlText && InputController.instance &&
            (IsControl(__instance, "Taunt") || IsControl(__instance, "Emote")))
            HudArt.Set(__instance.ControlText, InputController.instance.GetActionDisplayString(__instance.ControlName));

        if (PuppetView.Watching(Puppet.Shell))
        {
            if (IsControl(__instance, "Taunt") || IsControl(__instance, "Emote"))
                __instance.Enable = false;
            return;
        }
        if (_promptAction != null && _prompt && __instance.InteractText == _prompt &&
            IsControl(__instance, _promptControl))
            SetPrompt(_prompt, _promptAction);
    }

    private static bool IsControl(InteractElement row, string control) =>
        string.Equals(row.ControlName, control, StringComparison.OrdinalIgnoreCase) &&
        (control == "Taunt" || control == "Emote" || string.IsNullOrEmpty(row.ControlDescriptionOverrideTerm));

    private static void SetPrompt(TextMeshProUGUI label, string action)
    {
        if (label != _prompt || label.text != _promptAction)
            _originalPrompt = label.text;
        HudArt.Set(label, action);
    }

    // 原版每帧按交互对象重排右下角。只改同一绑定的动作名，行被原版征用后不写回旧字。
    private static string ActionPrompt(string control, string action)
    {
        string key = action == null || !InputController.instance ? null : InputController.instance.GetActionDisplayString(control);
        TextMeshProUGUI label = null;
        if (!string.IsNullOrWhiteSpace(key) && _screen.InteractElements != null)
            foreach (var row in _screen.InteractElements)
                if (row && row.Enable && row.isActiveAndEnabled && row.ControlText && row.ControlText.text == key &&
                    IsControl(row, control) && row.InteractText)
                {
                    label = row.InteractText;
                    break;
                }
        if (_prompt && _prompt != label && _prompt.text == _promptAction)
            HudArt.Set(_prompt, _originalPrompt);
        if (label)
            SetPrompt(label, action);
        _prompt = label;
        _promptControl = control;
        _promptAction = action;
        if (label || action == null)
            return null;
        return HudArt.Binding(control);
    }

    private static void DrawPuppet(RatController rat, bool carrying, bool cooling, string value)
    {
        var tuning = Tuning.Current;
        string action = null;
        string hint = "";
        if (carrying)
        {
            // 这时 F 仍可解除伪装。不要把下一次发动的倒计时显示成剩余时长。
            action = Text["action.drop-disguise"];
            value = Text.Format("puppet.drain", tuning.PuppetDrainTenths / 10f);
            hint = Puppet.Shell.RatStateVar.Value == RatController.RatState.Dead
                ? Text["puppet.corpse"] : Text["puppet.ally"];
        }
        else if (!cooling)
        {
            var blocked = Blocked(rat, Job.Puppeteer);
            if (blocked.Status == null)
                action = Text["action.disguise"];
            value = blocked.Status ?? Text.Format("puppet.cost", tuning.PuppetCost);
            hint = blocked.Hint ?? Text["puppet.ready"];
        }
        string key = ActionPrompt("Taunt", action);
        string name = carrying ? Text["puppet.active"] : Words.JobName(Job.Puppeteer);
        _primary.Label(key != null ? action : name, value, key);
        HudArt.Set(_hint, hint);
    }

    private static void DrawStrongman(RatController rat, in Frame state, bool tug, bool lowPower, bool cooling, string value)
    {
        // 吃饱也能蓄力。手里可能正拿着食物，力量不足时不要提示玩家先扔掉它。
        var blocked = tug ? default : Blocked(rat, Job.Strongman);
        string hint = cooling ? blocked.Status : blocked.Hint;
        string action = null;
        if (tug)
        {
            if (!lowPower)
                action = Text["action.tug"];
            int cost = Tuning.Current.PullCost;
            int power = Mathf.FloorToInt(state.Energy);
            hint = lowPower ? Text.Format("strong.tug-cost", cost) :
                power < Struggle.PowerNeeded(Tuning.Current, state.Struggle)
                    ? Text.Format("strong.tug-short", power / cost)
                    : Text.Format("strong.tug", power, cost);
        }
        else if (hint == null)
        {
            if (lowPower)
                hint = Text.Format("strong.eat", Tuning.Current.StrongCost);
            else if (rat.HeldObject)
                hint = Text["blocked.hands-hint"];
            else if (!cooling)
            {
                action = Text["action.rush"];
                hint = Text.Format("strong.ready", Tuning.Current.StrongCost);
            }
        }
        if (cooling)
            hint = hint == null ? value : Text.Format("label.pair", value, hint);
        string key = ActionPrompt("Taunt", action);
        _primary.Label(key == null ? Words.JobName(Job.Strongman) : action,
            tug ? Text.Format("meter.struggle", state.Struggle, Struggle.Required) :
                Text.Format("meter.power", Mathf.FloorToInt(state.Energy)), key);
        HudArt.Set(_hint, hint);
    }

    private static void DrawHunter(ChefController chef, in Frame state, float hunt, bool following, string value, float grip)
    {
        string action = null;
        string hint;
        if (hunt > 0)
        {
            value = Text.Format("hunt.active", Mathf.Max(.1f, hunt));
            int speed = HuntRules.Speed(state.HuntTier);
            hint = chef.IsHoldingItem ? Text["hunt.hands"] : following ? "" : Text.Format("hunt.follow", speed);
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
        string key = ActionPrompt("Sprint", action);
        _primary.Label(StyleName(state.Style), key == null ? value : action, key);
        HudArt.Set(_hint, hint);
    }

    private static void DrawHeldSkill(ChefController chef, Frame state, bool cooling, bool aiming, string value)
    {
        string action = null;
        string hint = "";
        if (state.Style == ChefStyle.Shepherd)
        {
            if (state.MoleOwnerPlusOne != 0 && state.Cue != Cue.MoleDown)
            {
                value = Text["shepherd.used"];
                hint = Text["shepherd.pace"];
                if (ShepherdSwap.Revealing(chef, state.BoostUntil))
                {
                    float left = Left(state.BoostUntil, chef.NetworkManager.ServerTime.Time);
                    hint = Text.Format("shepherd.swap", Mathf.Max(.1f, left));
                    if (Shepherd.CanSwap(chef))
                        action = Text["action.mole-swap"];
                    else
                        value = Text[chef.IsHoldingItem ? "blocked.hands" : "blocked.busy"];
                }
            }
            else if (!chef.HeldRat || chef.HeldRat.IsStunnedOrDead() || chef.HeldObject)
            {
                value = Text["shepherd.empty"];
                hint = state.Cue == Cue.MoleDown ? Text["shepherd.vacant"] : Text["shepherd.ready"];
            }
            else if (!cooling)
            {
                action = Text["action.recruit"];
                hint = Text["shepherd.ally"];
            }
        }
        else if (!cooling)
        {
            if (!Bowling.Ready(chef))
            {
                value = chef.HeldObject is RatPoison poison && poison.UsesLeftVar.Value == 0
                    ? Text["bowler.empty-bottle"] : Text["bowler.empty"];
                hint = Text["bowler.ready"];
            }
            else if (chef.GetCurrentInteractable())
                value = Text["blocked.busy"];
            else
            {
                action = aiming ? Text["action.release"] : Text["action.aim"];
                if (aiming)
                    value = Text["bowler.aiming"];
                if (chef.HeldRat)
                    hint = chef.HeldRat.RatStateVar.Value == RatController.RatState.Dead ? Text["bowler.corpse"] : Text["bowler.live"];
                else if (chef.HeldObject is RatPoison)
                    hint = Text["bowler.bottle"];
                else
                    hint = Text[chef.HeldObject.TryGetComponent<GunInteractable>(out _) ? "bowler.gun" : "bowler.food"];
            }
        }
        string key = ActionPrompt("Sprint", action);
        _primary.Label(StyleName(state.Style), key == null ? value : action, key);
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

    private static void ShowObjectives(bool active)
    {
        if (!active && !_objective)
            return;
        var game = GameManager.instance;
        Component nearest = null;
        GameGoal selected = default;
        if (active && game.GetControlledPlayerController() is RatController rat)
        {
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
            _objective.gameObject.SetActive(false);
            Object.Destroy(_objective.gameObject);
            _objective = null;
            _objectiveLabel = null;
        }
        if (!nearest)
            return;
        // 沿用标记。进度或客机收到的布局改变时，才刷新短标题。
        int status = ServiceTask.IsCustom(selected) ? ServiceTask.Status(selected) : Restaurant.Layout;
        if (!_objective)
        {
            _markedGoal = selected;
            _objective = Pin("ratlab-goal-" + selected, PlanElement.GetGoalText(selected, preferShort: true),
                out _objectiveLabel, ServiceTask.IsCustom(selected) ? 380 : 290);
        }
        else if (_markedStatus != status)
            HudArt.Set(_objectiveLabel, PlanElement.GetGoalText(selected, preferShort: true));
        _markedStatus = status;
        _objective.WorldPos = nearest.transform.position;
        _objective.ResetTime();
    }

    private static AlertMessageElement Pin(string id, string caption, out TextMeshProUGUI label, float width = 290)
    {
        var screen = GameCanvas.instance.GetScreen<GameScreen>();
        var marker = Object.Instantiate(screen.AlertMessageElementPrefab);
        marker.Id = id;
        marker.transform.SetParentClean(screen.AlertMessageParent);
        marker.SetAngle = false;
        foreach (var icon in marker.GetComponentsInChildren<Image>(true))
            icon.color = HudArt.Gold;
        label = HudArt.Label(HudArt.Rect(marker.transform, "Goal", HudArt.Mid, 0, -42, width, 34),
            22, HudArt.Gold, TextAlignmentOptions.Center, true);
        FitSingleLine(label, 16);
        HudArt.Set(label, caption);
        return marker;
    }

    internal static void CageMoved(int site)
    {
        string place = CageMove.Name(site);
        RatLab.API.Panel.Notify(Text.Format("cage.moved", place));
        _cageSite = site;
        var marker = Pin("ratlab-cage", Text.Format("cage.marker", place), out _cageLabel);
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
        ChefMovement.Report(marker, cast);
    }

    // 原版在显示方向标记时一并播放警报。只在接收端调用，不广播给其他人。
    private static void Alert(GameScreen screen, Vector3 point, string id, float seconds)
    {
        screen.ShowAlertMessage(point, id);
        var group = screen.AlertMessageParent;
        if (group.childCount == 0)
            return;
        var marker = group.GetChild(group.childCount - 1).GetComponent<AlertMessageElement>();
        if (marker && marker.Id == id)
            marker.MaxTime = seconds;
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
        // 首声的截止时间是追加窗口的终点。迟包只显示标记剩下的时间。
        float left = state.Cue == Cue.Heard ? signal - Listen.FollowWindow + Listen.MarkerSeconds : signal;
        if (left <= 0)
            return;
        // 原版碰到同名标记只重置计时。两声的位置可能不同。
        string id = $"ratlab-{_screen.GetInstanceID()}-{state.Sequence}-{(int)state.Cue}";
        Alert(_screen, new Vector3(state.X, state.Y, state.Z), id, Mathf.Min(left, Listen.MarkerSeconds));
    }

    private static void Feedback(in Frame state, bool chef, Cue cue, float signal, float now, bool refresh)
    {
        // 稻草人按当前视线逐帧显示。视线中断或报警后立即撤下，不走敲锅的响铃和延时消息。
        if (cue is Cue.Watched or Cue.Devour)
        {
            _pending = null;
            HudArt.Visible(_callout, true);
            if (refresh)
            {
                HudArt.Set(_warning, cue == Cue.Devour ? Text["strong.danger"] :
                    Text.Format("sentry.watched", Mathf.CeilToInt(signal * 10f) / 10f));
                _warning.color = Coral;
                _callout.localScale = Vector3.one;
            }
            return;
        }
        bool winding = cue is Cue.Windup or Cue.FollowWindup;
        bool rooted = !chef && cue == Cue.Rooted;
        if (cue != Cue.None && (_lastSequence != state.Sequence || _lastCue != cue))
        {
            _lastSequence = state.Sequence;
            _lastCue = cue;
            if (winding || rooted)
                _pending = null;
            if (winding)
            {
                var bell = Object.FindAnyObjectByType<BellInteractable>();
                if (bell)
                    bell.BellSound.Play();
            }
            if (chef && cue is Cue.Heard or Cue.Rooted)
            {
                MarkSound(state, signal);
                Say(cue == Cue.Heard ? Text["listen.heard"] : Text["listen.hit"], Mathf.Min(signal, 1f));
            }
            if (cue == Cue.Miss)
                Say(Text["listen.miss"]);
            if (cue == Cue.Detected)
                Say(Text["listen.detected"], Mathf.Min(1.4f, signal));
            if (cue == Cue.Quiet)
                Say(Text["listen.quiet"]);
        }
        bool visible = winding || rooted || (now < _until && _pending != null);
        HudArt.Visible(_callout, visible);
        if (!visible)
            return;
        string message = cue switch
        {
            Cue.Windup => chef ? Text["listen.chef"] : Text["listen.rat"],
            Cue.FollowWindup => chef ? Text["listen.follow-chef"] : Text["listen.follow-rat"],
            Cue.Rooted when !chef => Text["listen.rooted"],
            _ => _pending
        };
        HudArt.Set(_warning, message);
        float power = winding ? Mathf.Abs(Mathf.Sin(signal * 12f)) : rooted ? 1f : Mathf.Clamp01((_until - now) * 4f);
        _warning.color = winding ? Color.Lerp(HudArt.Gold, Color.white, power) : HudArt.Gold;
        _callout.localScale = Vector3.one * (winding ? 1 + .07f * power : Mathf.SmoothStep(0f, 1f, power));
    }


    internal static string StyleName(ChefStyle style) => Words.StyleName(style);

    private static (string Status, string Hint) Blocked(RatController rat, Job job)
    {
        if (rat.IsStunnedOrDead())
            return (Text["blocked.unavailable"], Text["blocked.stunned"]);
        if (job == Job.Magician)
        {
            if (!Swap.Free(rat))
                return (Text["blocked.unavailable"], Text["blocked.swap"]);
            if (!SwapRules.CanPay(rat.HungerAmountVar.Value))
                return (Text["blocked.hungry"], Text.Format("blocked.swap-cost", Tuning.Current.SwapCost));
            return default;
        }
        if (rat.IsHeldByChef)
        {
            if (job != Job.Fighter)
                return (Text["blocked.held"], Text["blocked.held-hint"]);
            return default;
        }
        if (rat.GetCurrentTeleport() || rat.EnteredObject)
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
        if (tuning.GlideSprint == 0)
            return Text["glide.wall"];
        string sprint = HudArt.Binding("Sprint");
        return sprint == Unbound ? Text["glide.wall"] : Text.Format("glide.sprint", sprint);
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
                return Text["chef.recalling"];
            if (grip > 0)
                return Text["chef.no-grab"];
            if (chef.IsHoldingItem && s.Style == ChefStyle.Hunter)
                return "";
            if (chef.IsHoldingItem)
                return primary ? Text["chef.empty-hands"] : breath ? Text["chef.breath-empty"] : "";

            if (breath && s.HiddenActor == s.Actor && s.HiddenUntil > actor.NetworkManager.ServerTime.Time)
                return primary ? Text["chef.breath-skill"] : Text["chef.breath"];
            if (s.Style == ChefStyle.Scarecrow && FieldEffects.DecoyFor(s.Actor))
                return Text["chef.recall"];

            if (!primary || wait > 0)
                return "";
            return s.Style switch
            {
                ChefStyle.Cloak => Text["chef.cloak"],
                ChefStyle.Scarecrow => Text.Format("chef.scarecrow", Balance.ScarecrowSeconds),
                ChefStyle.Hunter => Text.Format("hunt.ready", Tuning.Current.HuntSeconds),
                _ => Text.Format("chef.listen", Listen.Windup)
            };
        }
        if (s.Job == Job.Glider)
            return GlideHint();
        if (s.Job == Job.Mole)
            return s.Wait > 0 ? Text.Format("mole.meal", Shepherd.MealReduction) : Text["mole.report"];
        if (s.Job == Job.Scout && active > 0)
            return Text["scout.active"];
        if (s.Job is Job.Trickster or Job.Fighter && active > 0)
            return "";
        if (s.Job == Job.Fighter && wait > 0)
            return Text.Format("fighter.shared", Tuning.Current.FighterCd);
        if (wait > 0)
            return s.Job is Job.Scout or Job.Medium ? Text.Format("meter.wait", Mathf.CeilToInt(wait)) : "";
        var mouse = (RatController)actor;

        return s.Job switch
        {
            Job.None when s.RotationAt > 0 => Text["wildcard.idle"],
            Job.Fighter when s.EscapeLock > 0 => Text["fighter.immune"],
            Job.Fighter when mouse.IsHeldByChef => Text["fighter.struggle"],
            Job.Fighter => Text.Format("fighter.ready", Balance.StaminaSeconds),
            Job.Trickster => Text.Format("trickster.ready", Balance.BoostSeconds),
            Job.Scout => Text["scout.ready"],
            Job.Shaman => Text["shaman.ready"],
            Job.Magician when mouse.IsHeldByChef => Text.Format("swap.held", Tuning.Current.SwapCost),
            Job.Medium => Text["spirit.ready"],
            Job.Magician when mouse.IsInCage() => Text.Format("swap.caged", Tuning.Current.SwapCost),
            Job.Magician => Text.Format("swap.ready", Tuning.Current.SwapCost),
            _ => ""
        };
    }
}
