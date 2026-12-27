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
    private static RectTransform _root, _lobby, _callout;
    private static TextMeshProUGUI _hint, _ovens, _choice, _preview, _warning;
    private static GameScreen _screen;
    private static Meter _primary, _breath;
    private static float _pop, _denied, _until, _nextText;
    private static int _lastSequence;
    private static uint _announcedRound;
    private static Cue _lastCue;
    private static bool _cooling;
    private static string _pending;
    private static readonly Color Amber = new Color32(255, 201, 72, 255);
    private static readonly Color Speed = new Color32(129, 232, 148, 255);
    private static readonly Color Blue = new Color32(134, 223, 240, 255);
    private static readonly Color Coral = new Color32(255, 155, 88, 255);
    private static readonly Color Lilac = new Color32(204, 162, 255, 255);

    private sealed class Meter
    {
        public readonly RectTransform Root;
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
            var cap = HudArt.Rect(Root, "Keycap", Vector2.zero, 368, 2, 84, 41);
            HudArt.Paint(cap, _screen.SprintBar.sprite, Color.black);
            _key = HudArt.Label(HudArt.Rect(cap, "Key", HudArt.Mid, 0, 0, 80, 41), 22, Color.white, TextAlignmentOptions.Center);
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
        _ovens = HudArt.Label(HudArt.Rect(_root, "Twin ovens", Vector2.zero, 6, 95, 450, 36), 23,
            HudArt.Gold, TextAlignmentOptions.Left, true);
        _ovens.textWrappingMode = TextWrappingModes.NoWrap;
        _ovens.enableAutoSizing = true;
        _ovens.fontSizeMax = 23;
        _ovens.fontSizeMin = 18;
        _callout = HudArt.Rect(screen.transform, "Skill feedback", HudArt.Mid, 0, 132, 830, 65);
        _warning = HudArt.Label(HudArt.Rect(_callout, "Feedback", HudArt.Mid, 0, 0, 815, 60),
            35, HudArt.Gold, TextAlignmentOptions.Center, true);
        Hide();
    }

    public static void Reset()
    {
        _lastSequence = 0;
        _lastCue = Cue.None;
        _cooling = false;
        _until = _denied = _pop = _nextText = 0;
        _pending = null;
        Hide();
    }

    public static void Hide()
    {
        ScoutVision.Hide();
        ShowObjectives(false);
        HudArt.Visible(_root, false);
        HudArt.Visible(_lobby, false);
        HudArt.Visible(_callout, false);
    }

    public static void Lobby(Frame frame, bool synced)
    {
        ScoutVision.Hide();
        ShowObjectives(false);
        HudArt.Visible(_root, false);
        HudArt.Visible(_callout, false);
        var screen = GameCanvas.instance.CurrentScreen;
        if (!_lobby)
        {
            var game = GameCanvas.instance.GetScreen<GameScreen>();
            _lobby = HudArt.Rect(screen.transform, "RatLab Roles", Vector2.one, -28, -34, 652, 96);
            _lobby.localRotation = Quaternion.Euler(0, 0, -1.5f);
            HudArt.Ribbon(game, _lobby, HudArt.Gold);
            _choice = HudArt.Label(HudArt.Rect(_lobby, "Choice", HudArt.Mid, 0, 17, 632, 42), 24,
                HudArt.Ink, TextAlignmentOptions.Center);
            _preview = HudArt.Label(HudArt.Rect(_lobby, "Preview", HudArt.Mid, 0, -17, 632, 33), 20,
                HudArt.Ink, TextAlignmentOptions.Center);
        }
        if (_lobby.parent != screen.transform)
            _lobby.SetParent(screen.transform, false);
        HudArt.Visible(_lobby, true);
        string state = synced ? $"已确认 {frame.Confirmed}/{frame.Players}" : "确认中";
        HudArt.Set(_choice, $"进阶对抗     ·     {state}");
        HudArt.Set(_preview, "开局从房主开启的鼠职和厨师流派中分配");
    }

    public static void Off()
    {
        Hide();
        if (_lastSequence == -1)
            return;
        _lastSequence = -1;
        RatLab.API.Panel.Notify("全员确认未完成，本局不开启职业。");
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

    private static void DrawOvens(OvenProgress progress, float bottom)
    {
        HudArt.Visible(_ovens, progress != OvenProgress.Off);
        if (progress == OvenProgress.Off)
            return;
        _ovens.rectTransform.anchoredPosition = new Vector2(6, bottom);
        _ovens.color = progress == OvenProgress.Done ? Speed : HudArt.Gold;
        HudArt.Set(_ovens, progress switch
        {
            OvenProgress.Idle => "双炉齐鸣  0/2  ·  厨房、储藏室微波炉同时运转",
            OvenProgress.Kitchen => "双炉齐鸣  1/2  ·  还需开启储藏室微波炉",
            OvenProgress.Storage => "双炉齐鸣  1/2  ·  还需开启厨房微波炉",
            OvenProgress.Done => "双炉齐鸣  2/2  ·  已完成",
            _ => ""
        });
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
        bool primary = !dead && (chef ? state.Style != ChefStyle.None : state.Job != Job.None);
        bool breath = chef && state.BreathWait >= 0;
        if (_announcedRound != Session.Members.Epoch && !dead && !ghost)
        {
            _announcedRound = Session.Members.Epoch;
            if (!GameManager.instance.InTestModeVar.Value)
            {
                if (primary)
                    Say(chef ? $"本局厨师  ·  {StyleName(state.Style)}" : $"{JobDraw.Duty(state.Job)}  ·  {Name(state.Job)}", 2.5f);
                else
                    RatLab.API.Panel.Notify(chef ? "本局是普通厨师，未分配流派" : "本局是普通鼠，未分配鼠职");
            }
        }
        HudArt.Visible(_lobby, false);
        HudArt.Visible(_root, true);
        HudArt.Visible(_primary.Root, primary);
        HudArt.Visible(_breath.Root, breath);
        HudArt.Visible(_hint, !dead);
        _root.anchoredPosition = new Vector2(10, chef ? Mathf.Max(180, screen.RatStatusPanel.rect.height + 20) : ghost ? 15 : 110);
        _breath.Root.anchoredPosition = new Vector2(0, primary ? 50 : 0);
        float top = (primary ? 50 : 0) + (breath ? 50 : 0) + 9;
        _hint.rectTransform.anchoredPosition = new Vector2(6, top);
        DrawOvens(state.Ovens, dead ? top : top + 36);
        ShowObjectives(!dead && state.Job == Job.Scout && state.BoostUntil > actor.NetworkManager.ServerTime.Time);
        if (dead)
        {
            ScoutVision.Hide();
            HudArt.Visible(_callout, false);
            return;
        }

        float now = Time.unscaledTime;
        double server = actor.NetworkManager.ServerTime.Time;
        float signal = chef && !primary ? 0 : Left(state.CueUntil, server);
        bool winding = signal > 0 && state.Cue == Cue.Windup;
        float active = Left(state.BoostUntil, server);
        float decoy = chef && state.Style == ChefStyle.Scarecrow ? FieldEffects.ScarecrowLeft(state.Actor, server) : 0;
        float hunt = Left(state.HuntUntil, server);
        bool straining = state.Job == Job.Fighter && actor is RatController fighter && fighter.IsHeldByChef &&
            state.Wait == 0 && state.EscapeLock == 0;
        if (state.Job == Job.Scout && active > 0f)
            ScoutVision.Show();
        else if (state.Job == Job.Medium && actor is GhostController spirit &&
            Projection.BodyOf(spirit) is RatController body && body)
            ScoutVision.Show(body.NetworkObjectId);
        else if (chef && state.Style == ChefStyle.Hunt && state.HuntPhase == 2 && hunt > 0)
            ScoutVision.Show(state.HuntTarget);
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
            if (!cooling && AudioManager.instance)
                AudioManager.instance.Checkbox_Check.Play();
        }
        bool refresh = now >= _nextText || (winding && state.Cue != _lastCue);
        if (refresh)
            _nextText = now + .07f;
        bool pad = InputController.instance.CurrentSchemeIsController;
        if (breath)
            DrawBreath(state, age, server, decoy, refresh, pad);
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

        Color tint = state.Job switch
        {
            Job.Trickster or Job.Glider => Speed,
            Job.Scout => Blue,
            Job.Medium or Job.Shaman => Lilac,
            Job.Fighter => Coral,
            _ => Amber
        };
        bool charged = state.Job is Job.Scout or Job.Medium;
        float ratio = 1 - wait / Mathf.Max(1f, state.Cooldown);
        if (chef && winding)
            ratio = signal / Listen.Windup;
        if (straining)
            ratio = state.Struggle / (float)Struggle.Required;
        if (decoy > 0)
            ratio = decoy / Balance.ScarecrowSeconds;
        if (chef && state.HuntPhase == 1)
            ratio = 1 - hunt / (float)HuntRules.Focus;
        if (chef && state.HuntPhase == 2)
            ratio = hunt / (float)HuntRules.Duration;
        if (!straining && state.Job is Job.Trickster or Job.Fighter && active > 0f)
            ratio = active / (state.Job == Job.Trickster ? Balance.BoostSeconds : Balance.StaminaSeconds);

        if (state.Job == Job.Glider)
            ratio = ((RatController)actor).SprintAmountVar.Value;
        if (charged)
            ratio = (active > 0 ? active : state.Energy) / (state.Job == Job.Scout ? Balance.ScanSeconds : Balance.SpiritSeconds);
        if (grip > 0f)
            ratio = 1 - grip / Balance.GrabLockSeconds;
        if (state.Job == Job.Medium && ghost && active < 3)
            tint = Coral;
        _primary.Set(ratio, Color.Lerp(tint, Color.white, pulse));

        if (refresh)
        {
            string key = chef ? (pad ? "RT" : "Shift") : state.Job == Job.Glider ? (pad ? "A" : "空格") : (pad ? "→" : "F");
            const string scope = "冷却";
            string value = cooling ? $"{scope} {Mathf.Max(1, Mathf.CeilToInt(wait))} 秒" : "就绪";
            if (state.Job == Job.Fighter && !cooling && state.EscapeLock > 0)
                value = $"厨师免疫 {Mathf.CeilToInt(state.EscapeLock)} 秒";
            if (charged)
                value = $"储备 {state.Energy:F1} 秒";
            if (active > 0f)
                value = $"剩 {active:F1} 秒";

            if (state.Job == Job.Glider)
                value = $"{Mathf.CeilToInt(ratio * 100f)}% 体力";
            if (chef && winding)
                value = $"听声 {signal:F1} 秒";
            if (straining)
                value = $"挣脱 {state.Struggle} / {Struggle.Required}";
            if (decoy > 0)
                value = $"替身 {decoy:F1} 秒";
            if (chef && state.HuntPhase is 1 or 2)
                value = state.HuntPhase == 1 ? $"瞄准 {hunt:F1} 秒" : $"追踪 {hunt:F1} 秒";
            if (grip > 0)
                value = $"禁抓 {grip:F1} 秒";
            string label = ghost ? "灵魂出窍" : chef ? StyleName(state.Style) : Name(state.Job);
            string hint = Hint(actor, state, active, wait, grip);
            if (actor is RatController rat && !cooling && active == 0f && state.EscapeLock <= 0)
            {
                var blocked = Blocked(rat, state.Job);
                if (blocked.Status != null)
                {
                    value = blocked.Status;
                    if (state.HuntPhase == 0)
                        hint = blocked.Hint;
                }
            }
            _primary.Label(label, value, key);
            HudArt.Set(_hint, hint);
        }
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
        bool move = chef && state.MoveWait == 0 && !winding && now >= _until &&
            GameManager.instance.GetControlledPlayerController() is ChefController cook && !cook.IsHoldingItem &&
            Listening.CageDistance(cook) <= Balance.CageMoveReach && CageReady();
        bool visible = move || winding || (now < _until && _pending != null);
        HudArt.Visible(_callout, visible);
        if (!visible)
            return;
        HudArt.Set(_warning, move ? "[ G ]  把空笼搬到另一处笼位" : winding ? (chef ? "听声中…" : "停下！厨师正在听声") : _pending);
        float power = move ? 1f : winding ? Mathf.Abs(Mathf.Sin(signal * 12f)) : Mathf.Clamp01((_until - now) * 4f);
        _warning.color = winding ? Color.Lerp(HudArt.Gold, Color.white, power) : HudArt.Gold;
        _callout.localScale = Vector3.one * (winding ? 1 + .07f * power : Mathf.SmoothStep(0f, 1f, power));
    }


    private static bool CageReady()
    {
        var cage = GameManager.instance.RatCage;
        return cage && !cage.CageDoorInteractable.IsOpenVar.Value && !cage.CageDoorInteractable.IsTimingVar.Value &&
            cage.GetRatReport().CaughtCount == 0;
    }

    internal static string StyleName(ChefStyle style) => style switch
    {
        ChefStyle.None => "普通厨师",
        ChefStyle.Scarecrow => "稻草人",
        ChefStyle.Hunt => "追猎",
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
        if (rat.IsInCage())
            return ("笼内不可用", "出笼后才能使用");
        if (rat.EnteredObject || rat.GetCurrentTeleport())
            return ("暂不可用", "先离开藏身处或管道");
        if (rat.HeldObject && job is Job.Medium or Job.Trickster or Job.Glider)
            return ("需要空手", "先放下手里的东西");
        if (job == Job.Glider && Movement.NeedsLanding)
            return ("体力耗尽", "落地或攀爬后才能再次滑翔");
        if (job == Job.Medium && rat.GetCurrentInteractable())
            return ("正在交互", "结束操作后才能离体");
        return default;
    }

    private static string Hint(PlayerController actor, Frame s, float active, float wait, float grip)
    {
        if (s.HuntPhase != 0 && s.HuntUntil > actor.NetworkManager.ServerTime.Time &&
            (actor is not ChefController || s.Style == ChefStyle.Hunt))
        {
            if (actor is ChefController)
                return s.HuntPhase == 1 ? "稳住准星" : s.HuntPhase == 2 ? "已锁定" : wait > 0 ? "追猎已结束" : "未锁定，可立即重试";
            return s.HuntPhase == 1 ? "厨师在瞄你，快找掩体！" : s.HuntPhase == 2 ? "被追猎！钻碗或进管道解除" : "已摆脱追猎";
        }
        if (actor is GhostController ghost)
        {
            var body = Projection.BodyOf(ghost);
            if (!body)
                return "身体已失去联系";
            float distance = Vector3.Distance(ghost.CharacterController.transform.position, body.CharacterController.transform.position);
            if (body.IsHeldByChef)
                return $"身体被抱走，暂不能归位  ·  相距 {distance:F1}";
            if (distance > Projection.Reach)
                return $"飞回紫色身体旁  ·  相距 {distance:F1}  ·  超时死亡";
            if (!Projection.ClearPath(ghost, body))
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
            if (grip > 0)
                return "被打断，暂时不能抓鼠";
            if (chef.IsHoldingItem)
                return primary ? "空手才能施放" : breath ? "空手才能屏息" : "";
            if (s.MoveWait >= 0 && Listening.CageDistance(chef) <= Balance.CageMoveReach)
                return s.MoveWait > 0 ? $"搬笼冷却 {Mathf.CeilToInt(s.MoveWait)} 秒" : CageReady() ? "搬走后全员能看到新笼位" : "笼子清空并关门后才能搬走";

            if (breath && s.HiddenActor == s.Actor && s.HiddenUntil > actor.NetworkManager.ServerTime.Time)
                return primary ? "屏息中，起身或用主技能会暴露" : "屏息中，起身会暴露";
            if (s.Style == ChefStyle.Scarecrow && FieldEffects.DecoyFor(s.Actor))
                return "心跳留在替身上  ·  拿物会结束";
            if (s.EscapeLock > 0)
                return $"可以抓鼠  ·  {Mathf.CeilToInt(s.EscapeLock)} 秒内免疫挣脱";

            return !primary || wait > 0 ? "" : s.Style == ChefStyle.Hunt ? $"瞄准 {HuntRules.Focus:0.#} 秒，隔墙追踪 {HuntRules.Duration:0.#} 秒" :
                s.Style == ChefStyle.Scarecrow ? $"留下假人，把心跳交给它 {Balance.ScarecrowSeconds:0.#} 秒" :
                $"全图听声，{Listen.Windup:0.#} 秒后标记仍在跑动的鼠";
        }
        if (s.Job == Job.Glider)
            return Movement.Gliding ? "滑翔中" : "空手下落时按住跳跃";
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
            Job.Fighter when s.EscapeLock > 0 => "这位厨师暂时免疫挣脱",
            Job.Fighter when mouse.IsHeldByChef => $"连按 {Struggle.Required} 次挣脱",
            Job.Fighter => $"冲刺 {Balance.StaminaSeconds} 秒不耗体力  ·  被抓后可挣脱",
            Job.Trickster => $"镜像假身  ·  冲刺加速 {Balance.BoostSeconds} 秒",
            Job.Scout => "隔墙看厨师和最近的任务",
            Job.Shaman => "全图落雷  ·  震落厨师手里的鼠或物品",
            Job.Magician when mouse.IsHeldByChef => $"花 {Tuning.Current.SwapCost}% 饱食度换队友到厨师手里",
            Job.Medium => "离体可搬物，超时未归位会死亡",
            Job.Magician when mouse.IsInCage() => $"花 {Tuning.Current.SwapCost}% 饱食度换队友进笼  ·  门不会开",
            Job.Magician => $"随机换位  ·  消耗 {Tuning.Current.SwapCost}% 饱食度",
            _ => ""
        };
    }
}
