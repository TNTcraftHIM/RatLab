using RatLab.API;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace RatLab.Advanced;

// 与三选一共用顶部留白和原版纸条。没有输入焦点，也不占用中央紧急警告。
internal static class RoleIntro
{
    private static readonly TextTable Copy = new(typeof(RoleIntro), "intro");
    private static RectTransform _root;
    private static RawImage _icon;
    private static TextMeshProUGUI _title, _action, _tip;
    private static float _until;
    private static string _language;
    private static (Job Job, ChefStyle Style, bool Wildcard, string First, string Second, string Struggle) _shown;

    private static TextMeshProUGUI Label(RectTransform parent, float y, float width, float height, int size,
        bool outline, bool wrap = false)
    {
        var rect = HudArt.Rect(parent, "Text", HudArt.Mid, 0, y, width, height);
        var label = HudArt.SingleLine(rect, size, 15, outline ? Color.white : HudArt.Ink, TextAlignmentOptions.Center, outline);
        if (wrap)
            label.textWrappingMode = TextWrappingModes.Normal;
        return label;
    }

    private static void Build(GameScreen screen)
    {
        HudArt.DestroyOwned(_root);
        _root = HudArt.Rect(screen.transform, "RatLab role intro", HudArt.Top, 0, -16, 864, 160);
        var ribbon = HudArt.Rect(_root, "Role", HudArt.Mid, 0, 56, 406, 46);
        HudArt.Ribbon(screen, ribbon, HudArt.Gold);
        _icon = RoleIcons.Create(HudArt.Rect(ribbon, "Icon", HudArt.Mid, -173, 0, 32, 32));
        _title = Label(ribbon, 0, 380, 37, 26, false);
        _action = Label(_root, 3, 856, 52, 26, true, wrap: true);
        _tip = Label(_root, -53, 856, 52, 23, true, wrap: true);
        _tip.color = HudArt.Milk;
        _language = TextTable.Language;
    }

    internal static void Show(GameScreen screen, in Frame frame)
    {
        if (!InputController.instance)
            return;
        _until = Time.unscaledTime + 11f;
        _shown = default;
        Draw(screen, frame, true);
    }

    private static void UpdateText(GameScreen screen, in Frame frame)
    {
        bool chef = frame.Job == Job.Chef;
        bool wildcard = !chef && frame.Job != Job.Mole && frame.RotationAt > 0;
        bool ordinaryRat = frame.Job == Job.None && !wildcard;
        var role = RoleRuntime.Of(frame);
        (string primary, string secondary) = (frame.Job, frame.Style) switch
        {
            _ when role != null => (role.Side == RoleSide.Chef ? "Sprint" : "Taunt", null),
            (Job.Chef, ChefStyle.None) => ("Interact_Use", null),
            (Job.Chef, ChefStyle.Gunslinger) => ("Sprint", "Interact_LMB"),
            (Job.Chef, ChefStyle.Hunter or ChefStyle.Cloak or ChefStyle.Gambler or ChefStyle.Scarecrow) =>
                ("Sprint", "Interact_Use"),
            (Job.Chef, _) => ("Sprint", null),
            (Job.Glider, _) => ("Jump", "Sprint"),
            (Job.Trickster, _) => ("Taunt", "Sprint"),
            (Job.None, _) when ordinaryRat => ("ShowTodo", "Interact_Use"),
            (Job.None, _) => (null, null),
            (Job.Wisp, _) => ("Prone", null),
            _ => ("Taunt", null)
        };
        static string Binding(string input, bool pathOnly = false) =>
            input == null ? null : HudArt.Binding(input, pathOnly);

        // 只比较当前设备的有效按键路径。改键和百变轮换更新说明，不延长显示期限。
        var current = (frame.Job, frame.Style, wildcard, Binding(primary, true), Binding(secondary, true),
            ordinaryRat ? HudArt.Binding("Taunt", true) : null);
        if (!_root || _root.parent != screen.transform || _language != TextTable.Language)
            Build(screen);
        else if (_shown == current)
            return;
        _shown = current;
        var title = chef ? Words.StyleName(frame.Style) : Words.JobName(frame.Job);
        if (wildcard)
            title = frame.Job == Job.None ? Words.JobName(Job.Wildcard) : Words.JobName(Job.Wildcard) + " · " + title;
        else if (!chef && frame.Job is not (Job.None or Job.Mole))
            title = Words.Duty(frame.Job) + " · " + title;
        string key = chef ? Words.StyleKey(frame.Style) : Words.JobKey(frame.Job);
        RoleIcons.Set(_icon, wildcard && frame.Job == Job.None ? Words.JobKey(Job.Wildcard) : key);
        _title.rectTransform.anchoredPosition = new Vector2(_icon.enabled ? 20 : 0, 0);
        _title.rectTransform.sizeDelta = new Vector2(_icon.enabled ? 340 : 380, 37);
        var tuning = Tuning.Current;
        var first = Binding(primary);
        var second = Binding(secondary);
        string Line(string id, string button)
        {
            if ((button == NativeHud.Unbound && Copy[id].Contains("{0}")) ||
                (second == NativeHud.Unbound && Copy[id].Contains("{1}")))
                return NativeHud.MissingBinding;
            // 前两格留给当前设备的按键。动作和提示各自取数，百变鼠只借用动作。
            double interval = tuning.HuntIntervalTenths / 10d;
            return id switch
            {
                "job.fighter" => Copy.Format(id, button, second, tuning.Stamina),
                "job.fighter.tip" => Copy.Format(id, button, second, tuning.FighterTugs),
                "job.magician" => Copy.Format(id, button, second, tuning.SwapCost),
                "job.wisp" => Copy.Format(id, button, second, tuning.WispOpacity),
                "job.wildcard" => Copy.Format(id, button, second, tuning.RotationSeconds),
                "style.listen.tip" => Copy.Format(id, button, second, tuning.ListenFollow),
                "style.shepherd.tip" => Copy.Format(id, button, second, tuning.MoleSwapTenths / 10d),
                "style.hunter" => Copy.Format(id, button, second, tuning.HuntSeconds),
                "style.hunter.tip" => Copy.Format(id, button, second, interval, 2 * interval),
                "style.gunslinger" => Copy.Format(id, button, second, tuning.DuelSeconds, tuning.DuelShots),
                "style.gunslinger.tip" => Copy.Format(id, button, second, tuning.DuelStunTenths / 10d, DuelSupply.RewardRounds),
                "style.exile" => Copy.Format(id, button, second, tuning.ExileSeconds),
                "style.exile.tip" => Copy.Format(id, button, second, tuning.ExileMissCost),
                "style.gambler" => Copy.Format(id, button, second, tuning.GambleRange),
                "style.gambler.tip" => Copy.Format(id, button, second, tuning.GambleSeconds, GambleRules.ChaseSeconds),
                _ => Copy.Format(id, button, second)
            };
        }
        HudArt.Set(_title, title);
        if (role != null)
        {
            string Own(string row) => !role.Words.Contains(row) ? "" : RoleRuntime.Sheet is not { } sheet ? "" :
                first == NativeHud.Unbound && role.Words[row].Contains("{key}") ? NativeHud.MissingBinding :
                sheet.Fill(role.Words[row], first);
            string use = Own(role.Name + ".use"), more = wildcard ? Line("job.wildcard", first) : Own(role.Name + ".tip");
            HudArt.Set(_action, use);
            HudArt.Set(_tip, more == use ? "" : more);
            return;
        }
        var actionKey = frame.Job switch
        {
            Job.None when wildcard => "job.gap",
            Job.Glider when tuning.GlideSprint == 0 || second == NativeHud.Unbound => "job.glide-only",
            Job.Chef when frame.Style == ChefStyle.Shepherd && tuning.MoleBoost == 0 => "style.shepherd-recruit",
            _ => key
        };
        string action = Line(actionKey, first);
        string tip = Line(wildcard ? "job.wildcard" : key + ".tip", ordinaryRat ? HudArt.Binding("Taunt") : first);
        HudArt.Set(_action, action);
        HudArt.Set(_tip, tip == action ? "" : tip);
    }

    internal static void Draw(GameScreen screen, in Frame frame, bool visible)
    {
        if (_until <= 0)
            return;
        if (_until <= Time.unscaledTime || !visible || !InputController.instance)
        {
            Hide();
            return;
        }
        UpdateText(screen, frame);
        HudArt.PlaceOpening(screen, _root, _root.sizeDelta.x, 16, 24);
        // 判定期间给操作条与中央警报让位，结束后仍可读完剩余的开场说明。
        HudArt.Visible(_root, !InputController.instance.GetShowTodo() && !TimingCheckHud.Visible && !BreakFree.Visible);
    }

    internal static RectTransform Panel => _root;
    internal static bool Showing => _root && _root.gameObject.activeInHierarchy;
    // 左下角搬笼教学仍只占前 8 秒，最后 3 秒留给顶部职业说明。
    internal static bool ShowCageTip => Showing && Time.unscaledTime < _until - 3f;

    internal static void Hide(bool dismiss = true)
    {
        if (dismiss)
            _until = 0;
        HudArt.Visible(_root, false);
    }
}
