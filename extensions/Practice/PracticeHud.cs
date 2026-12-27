using RatLab.Advanced;
using TMPro;
using UnityEngine;

namespace RatLab.Practice;

internal static class PracticeHud
{
    private static readonly string[] Names =
    {
        "假鼠分身", "截击与挣脱", "隔墙侦察", "抓鼠送笼",
        "数独越狱", "厨师流派", "打烊前 60 秒", "静步躲避",
        "飞鼠滑翔", "灵魂出窍", "萨满呼雷", "随机餐厅", "魔术师", "魔术师救援"
    };
    private static readonly string[] Hints =
    {
        "朝前按 F 放出假鼠，向旁边冲刺",
        "被抱半秒后，连续按 4 次 F",
        "按 F 隔墙看厨师，再按 F 收回",
        "按 E 抓鼠，按 T 到笼边，再按 E",
        "对准中间空格按 E 填 1",
        "左 Shift 主技能    V 切换厨师流派",
        "60 秒内抓 3 只鼠，不可传送",
        "3 秒后厨师敲锅，听见后立即停步",
        "按住空格滑翔，松开落地",
        "F 离体，飞近奶酪按 E 拿放",
        "F 全图落雷，震落厨师手里的鼠或物品",
        "任务和法阵每局换位",
        "按 F 和随机队友换位，被抱着也能用",
        "F 换位，回头对准笼门长按 E 救他"
    };

    private static RectTransform _root, _menu, _banner;
    private static TextMeshProUGUI _title, _instruction, _hint;
    private static readonly TextMeshProUGUI[] Items = new TextMeshProUGUI[Names.Length];
    private const string Keys = "1234567890-=XJ";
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

        _menu = HudArt.Rect(_root, "Courses", HudArt.Left, 0, -204, 350, 30 + 46 * Names.Length);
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
            Course.Sprint => "按住 Shift 加速 2 秒    假鼠碰墙消失",
            Course.Escape => "G 切到厨师面前，按 F 试截击",
            Course.Rescue => "G 回到书柜    T 到笼前长按 E 救援",
            Course.Capture => "G 辅助抓鼠或送笼",
            Course.Sudoku => "按 G 自动补上最后一格",
            Course.Listening => "B 拿奶酪    T 到笼前    G 放诱饵或搬笼",
            Course.Swap => (Exercises.SwapScene switch
            {
                1 => "从笼里换到厨师手里",
                2 => "从手里换进笼子",
                _ => "随机换位"
            }) + "    G 换场景    J 练救援",
            Course.RescueRelay => Exercises.RelayText,
            Course.Layout => Exercises.Station,
            Course.ClosingTime => Exercises.ChallengeText,
            Course.Flight => "G 回到空中，注意落差",
            Course.Spirit => "飞回紫色身体按 F    T 换走身体    G 模拟被抓",
            Course.Thunder => "G 切换抱鼠或奶酪    R 重练    任务掩护 4 秒",
            _ => "停步、躲进容器或离开范围都能避开"
        };
        HudArt.Set(_hint, hint);
    }
}
