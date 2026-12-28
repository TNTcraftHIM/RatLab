using RatLab.API;
using TMPro;
using UnityEngine;

namespace RatLab.Advanced;

// 与三选一共用顶部留白和原版纸条。没有输入焦点，也不占用中央紧急警告。
internal static class RoleIntro
{
    private static readonly TextTable Copy = new(typeof(RoleIntro), "intro");
    private static RectTransform _root;
    private static TextMeshProUGUI _title, _action, _tip;
    private static float _until;
    private static string _language;
    private static bool _controller;

    private static TextMeshProUGUI Label(RectTransform parent, float y, float width, int size, bool outline)
    {
        var rect = HudArt.Rect(parent, "Text", HudArt.Mid, 0, y, width, 37);
        var label = HudArt.Label(rect, size, outline ? Color.white : HudArt.Ink, TextAlignmentOptions.Center, outline);
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.fontSizeMin = 15;
        label.fontSizeMax = size;
        label.enableAutoSizing = true;
        return label;
    }

    private static void Build(GameScreen screen)
    {
        if (_root)
            Object.Destroy(_root.gameObject);
        _root = HudArt.Rect(screen.transform, "RatLab role intro", HudArt.Top, 0, -16, 864, 124);
        var ribbon = HudArt.Rect(_root, "Role", HudArt.Mid, 0, 38, 406, 46);
        HudArt.Ribbon(screen, ribbon, HudArt.Gold);
        _title = Label(ribbon, 0, 380, 26, false);
        _action = Label(_root, -6, 856, 26, true);
        _tip = Label(_root, -41, 856, 23, true);
        _tip.color = HudArt.Milk;
        _language = TextTable.Language;
    }

    internal static void Show(GameScreen screen, in Frame frame)
    {
        if (!InputController.instance)
            return;
        if (!_root || _root.parent != screen.transform || _language != TextTable.Language)
            Build(screen);
        _controller = InputController.instance.CurrentSchemeIsController;
        bool chef = frame.Job == Job.Chef;
        bool wildcard = !chef && frame.Job != Job.Mole && frame.RotationAt > 0;
        var title = chef ? Words.StyleName(frame.Style) : Words.JobName(frame.Job);
        if (wildcard)
            title = frame.Job == Job.None ? Words.JobName(Job.Wildcard) : Words.JobName(Job.Wildcard) + " · " + title;
        else if (!chef && frame.Job is not (Job.None or Job.Mole))
            title = Words.Duty(frame.Job) + " · " + title;
        string key = chef ? "style." + frame.Style.ToString().ToLowerInvariant() :
            "job." + frame.Job.ToString().ToLowerInvariant();
        string primary = chef ? frame.Style == ChefStyle.None ? "Interact_Use" : "Sprint" :
            frame.Job switch { Job.Glider => "Jump", Job.None => "ShowTodo", _ => "Taunt" };
        string secondary = frame.Job is Job.Glider or Job.Trickster ? "Sprint" : "Interact_Use";
        int value = chef ? frame.Style == ChefStyle.Shepherd ? ShepherdSwap.Seconds : (int)Listen.FollowWindow :
            frame.Job == Job.Fighter ? frame.Tuning.Stamina : frame.Tuning.SwapCost;
        var first = HudArt.Binding(primary);
        var second = HudArt.Binding(secondary);
        HudArt.Set(_title, title);
        HudArt.Set(_action, wildcard && frame.Job == Job.None ? Copy["job.gap"] : Copy.Format(key, first, second, value));
        HudArt.Set(_tip, wildcard ? Copy.Format("job.wildcard", first, second, frame.Tuning.RotationSeconds) :
            Copy.Format(key + ".tip", first, second, value));
        _until = Time.unscaledTime + 8f;
        HudArt.Visible(_root, true);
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
        if (!_root || _root.parent != screen.transform || _language != TextTable.Language ||
            _controller != InputController.instance.CurrentSchemeIsController)
        {
            float until = _until;
            Show(screen, frame);
            _until = until;
        }
        if (screen.transform is RectTransform canvas)
            _root.localScale = Vector3.one * Mathf.Clamp01((canvas.rect.width - 24) / 864f);
        HudArt.Visible(_root, !InputController.instance.GetShowTodo());
    }

    internal static void Hide()
    {
        _until = 0;
        HudArt.Visible(_root, false);
    }
}
