using RatLab.Advanced;
using TMPro;
using UnityEngine;

namespace RatLab.Practice;

internal static class PracticeHud
{
    private static readonly string[] Names =
    {
        "诱饵短冲", "被抓挣脱", "侦察救援", "抓鼠送笼",
        "数独越狱", "敲锅听声", "打烊前 60 秒", "静步躲避",
        "飞鼠滑翔", "灵魂出窍", "萨满呼雷"
    };
    private static readonly string[] Hints =
    {
        "按住 W + Shift，跑起来再按 F",
        "被抓住半秒后按 F 挣脱",
        "按 F 看见厨师，再按 F 收回",
        "按 E 抓鼠，按 T 到笼边，再按 E",
        "对准中间空格按 E 填 1",
        "按左 Shift 敲锅，留意声源方向",
        "60 秒内抓 3 只鼠，不可传送",
        "3 秒后厨师敲锅，听见后立即停步",
        "按住空格滑翔，松开落地",
        "F 离体，飞近奶酪按 E 拿放",
        "按 F 呼雷，掩盖任务警报 4 秒"
    };

    private static RectTransform _root, _menu, _banner;
    private static TextMeshProUGUI _title, _instruction, _hint;
    private static readonly TextMeshProUGUI[] Items = new TextMeshProUGUI[Names.Length];
    private const string Keys = "1234567890-";
    private static int _previous;
    private static float _changed;
    internal static bool Preview;

    private static void Build(GameScreen screen)
    {
        _root = HudArt.Rect(screen.transform, "Room practice", HudArt.Left, 24, -24, 600, 180);
        _banner = HudArt.Rect(_root, "Course", HudArt.Left, 0, 0, 340, 60);
        _banner.localRotation = Quaternion.Euler(0, 0, 1.8f);
        HudArt.Ribbon(screen, _banner, HudArt.Gold);
        _title = HudArt.Label(HudArt.Rect(_banner, "Title", HudArt.Mid, 0, 0, 315, 56),
            30, HudArt.Ink, TextAlignmentOptions.Center);
        _instruction = HudArt.Label(HudArt.Rect(_root, "Goal", HudArt.Left, 6, -61, 684, 48), 30,
            Color.white, TextAlignmentOptions.Left, true);
        _hint = HudArt.Label(HudArt.Rect(_root, "Action", HudArt.Left, 6, -109, 668, 40), 24,
            HudArt.Gold, TextAlignmentOptions.Left, true);
        var buttons = HudArt.Label(HudArt.Rect(_root, "Controls", HudArt.Left, 6, -151, 544, 36),
            22, Color.white, TextAlignmentOptions.Left, true);
        buttons.text = "H  练习菜单      R  重练";

        _menu = HudArt.Rect(_root, "Courses", HudArt.Left, 0, -204, 350, 536);
        _menu.localRotation = Quaternion.Euler(0, 0, 1f);
        HudArt.Ribbon(screen, _menu, HudArt.Milk);
        for (int i = 0; i < Items.Length; i++)
        {
            var label = HudArt.Rect(_menu, "Course " + (i + 1), HudArt.Left, 22, -14 - i * 46, 310, 44);
            Items[i] = HudArt.Label(label, 26, HudArt.Ink);
        }
    }

    public static void Hide() => HudArt.Visible(_root, false);

    public static void Draw(Course course, bool menu)
    {
        var screen = GameCanvas.instance.GetScreen<GameScreen>();
        if (!_root)
            Build(screen);
        // Replace only the hint in the solo room. Holding Tab still opens the game's task sheet.
        HudArt.Visible(screen.TodoText, false);
        if (InputController.instance.GetShowTodo())
        {
            Hide();
            return;
        }
        HudArt.Visible(_root, true);
        HudArt.Visible(_menu, menu || Preview);
        int number = (int)course;
        if (_previous != number)
        {
            _previous = number;
            _changed = Time.unscaledTime;
            _title.text = $"[ {Keys[number - 1]} ]     {Names[number - 1]}";
            _instruction.text = Hints[number - 1];
            for (int i = 0; i < Items.Length; i++)
            {
                Items[i].text = $"{Keys[i]}     {Names[i]}";
                Items[i].color = i + 1 == number ? new Color32(180, 54, 22, 255) : HudArt.Ink;
            }
        }
        _banner.localScale = Vector3.one * (1f + .08f * Mathf.Sin(Mathf.Clamp01((Time.unscaledTime - _changed) * 4f) * Mathf.PI));
        string hint = course switch
        {
            Course.Sprint => "短冲时仍会被抓，空手才能发动",
            Course.Escape => "离笼子太近时不能挣脱",
            Course.Rescue => $"长按 E 救援    V 对比开锁    {Exercises.LiveStatus}",
            Course.Capture => "G 辅助抓鼠或送笼",
            Course.Sudoku => "按 G 自动补上最后一格",
            Course.Listening => Exercises.Moving ? "G 停住陪练    C 趴下屏息" : "G 恢复跑动    C 趴下屏息",
            Course.ClosingTime => Exercises.ChallengeText,
            Course.Flight => "G 回到空中，注意落差",
            Course.Spirit => "飞回身边按 F，超时死亡    G 模拟被抓",
            Course.Thunder => "保留个人雷电设置",
            _ => "停步、躲进容器或离开范围都能避开"
        };
        HudArt.Set(_hint, hint);
    }
}
